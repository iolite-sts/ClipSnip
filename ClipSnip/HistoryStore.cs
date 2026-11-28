using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClipSnip;

/// <summary>
/// クリップボード履歴の管理と保存。
/// 保存先：%APPDATA%\ClipSnip\history.dat（一覧）、images\*.bin（画像本体）
/// どちらも SecureStorage（DPAPI）で暗号化して保存する。
/// </summary>
public sealed class HistoryStore
{
    public const int MaxItems = 50;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _historyFile; // 暗号化した一覧
    private readonly string _legacyFile;  // 暗号化前の版の一覧（平文）。見つかったら移行して削除する
    private readonly string _imageDir;

    /// <summary>履歴（新しいものが先頭）</summary>
    public ObservableCollection<HistoryItem> Items { get; } = new();

    public HistoryStore()
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipSnip");
        _historyFile = Path.Combine(dataDir, "history.dat");
        _legacyFile = Path.Combine(dataDir, "history.json");
        _imageDir = Path.Combine(dataDir, "images");
        Directory.CreateDirectory(_imageDir);
    }

    public void Load()
    {
        List<HistoryItem>? loaded = null;
        bool migrating = false;

        if (File.Exists(_historyFile))
        {
            try
            {
                var json = Encoding.UTF8.GetString(SecureStorage.Unprotect(File.ReadAllBytes(_historyFile)));
                loaded = JsonSerializer.Deserialize<List<HistoryItem>>(json, JsonOptions);
            }
            catch (Exception)
            {
                // 壊れている／別ユーザー・別PCで暗号化されたものは読めないので、退避して空から始める
                File.Copy(_historyFile, _historyFile + ".broken", overwrite: true);
            }
        }
        else if (File.Exists(_legacyFile))
        {
            try
            {
                loaded = JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(_legacyFile), JsonOptions);
                migrating = true;
            }
            catch (Exception)
            {
                File.Copy(_legacyFile, _legacyFile + ".broken", overwrite: true);
            }
        }

        foreach (var item in loaded ?? new())
        {
            if (item.Kind == HistoryKind.Image)
            {
                if (item.ImageFile is null)
                {
                    continue;
                }
                if (migrating && !TryMigrateImage(item))
                {
                    continue;
                }
                item.ImagePath = Path.Combine(_imageDir, item.ImageFile);
                if (!File.Exists(item.ImagePath))
                {
                    continue; // 画像ファイルが無いものは捨てる
                }
            }
            else if (string.IsNullOrEmpty(item.Text))
            {
                continue;
            }
            Items.Add(item);
        }

        bool trimmed = Trim();
        if (migrating || trimmed)
        {
            Save();
        }
        if (migrating)
        {
            // 暗号化して保存し直したので、平文の一覧と画像を消す
            TryDelete(_legacyFile);
            foreach (var png in Directory.GetFiles(_imageDir, "*.png"))
            {
                TryDelete(png);
            }
        }
    }

    /// <summary>平文のPNG画像を暗号化した .bin に置き換える</summary>
    private bool TryMigrateImage(HistoryItem item)
    {
        if (item.ImageFile is null || !item.ImageFile.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            return true; // すでに移行済み
        }
        var pngPath = Path.Combine(_imageDir, item.ImageFile);
        if (!File.Exists(pngPath))
        {
            return false;
        }
        try
        {
            var newName = item.Id + ".bin";
            File.WriteAllBytes(Path.Combine(_imageDir, newName), SecureStorage.Protect(File.ReadAllBytes(pngPath)));
            item.ImageFile = newName;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void AddText(string text)
    {
        var hash = ComputeHash(Encoding.UTF8.GetBytes(text));
        if (MoveToTopIfExists(hash))
        {
            return;
        }
        Items.Insert(0, new HistoryItem { Kind = HistoryKind.Text, Text = text, Hash = hash });
        Trim();
        Save();
    }

    public void AddImage(byte[] png, int width, int height)
    {
        var hash = ComputeHash(png);
        if (MoveToTopIfExists(hash))
        {
            return;
        }

        var item = new HistoryItem
        {
            Kind = HistoryKind.Image,
            Hash = hash,
            ImageWidth = width,
            ImageHeight = height,
        };
        item.ImageFile = item.Id + ".bin";
        item.ImagePath = Path.Combine(_imageDir, item.ImageFile);
        File.WriteAllBytes(item.ImagePath, SecureStorage.Protect(png));

        Items.Insert(0, item);
        Trim();
        Save();
    }

    /// <summary>指定の履歴を先頭へ移動する（貼り付けたときなど）</summary>
    public void MoveToTop(HistoryItem item)
    {
        int index = Items.IndexOf(item);
        if (index < 0)
        {
            return;
        }
        item.CopiedAt = DateTime.Now;
        if (index > 0)
        {
            Items.Move(index, 0);
        }
        Save();
    }

    public void Remove(HistoryItem item)
    {
        if (Items.Remove(item))
        {
            DeleteImageFile(item);
            Save();
        }
    }

    private bool MoveToTopIfExists(string hash)
    {
        var existing = Items.FirstOrDefault(i => i.Hash == hash);
        if (existing is null)
        {
            return false;
        }
        MoveToTop(existing);
        return true;
    }

    /// <summary>上限を超えた古い履歴を消す。消したら true</summary>
    private bool Trim()
    {
        bool trimmed = false;
        while (Items.Count > MaxItems)
        {
            var last = Items[^1];
            Items.RemoveAt(Items.Count - 1);
            DeleteImageFile(last);
            trimmed = true;
        }
        return trimmed;
    }

    private static void DeleteImageFile(HistoryItem item)
    {
        if (item.ImagePath is not null)
        {
            TryDelete(item.ImagePath);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch
        {
            // 削除できなくても動作に支障はない
        }
    }

    /// <summary>暗号化して、一時ファイルに書いてから置き換える（書き込み途中で落ちても壊れないように）</summary>
    private void Save()
    {
        var json = JsonSerializer.Serialize(Items.ToList(), JsonOptions);
        var tmp = _historyFile + ".tmp";
        File.WriteAllBytes(tmp, SecureStorage.Protect(Encoding.UTF8.GetBytes(json)));
        File.Move(tmp, _historyFile, overwrite: true);
    }

    private static string ComputeHash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}
