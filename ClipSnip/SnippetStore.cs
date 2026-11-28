using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace ClipSnip;

/// <summary>
/// 定型文の管理と保存。
/// 保存先：%APPDATA%\ClipSnip\snippets.json
/// 変更があると少し待ってから自動で保存する。
/// </summary>
public sealed class SnippetStore
{
    private readonly string _file;
    private readonly DispatcherTimer _saveTimer;

    /// <summary>定型文（ユーザーが決めた順）</summary>
    public ObservableCollection<Snippet> Items { get; } = new();

    public SnippetStore()
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipSnip");
        Directory.CreateDirectory(dataDir);
        _file = Path.Combine(dataDir, "snippets.json");

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => SaveNow();

        Items.CollectionChanged += OnCollectionChanged;
    }

    public void Load()
    {
        if (!File.Exists(_file))
        {
            return;
        }

        List<Snippet>? loaded;
        try
        {
            loaded = JsonSerializer.Deserialize<List<Snippet>>(File.ReadAllText(_file));
        }
        catch (Exception)
        {
            // 壊れている場合は退避して空から始める（元ファイルは上書きされる前に残す）
            File.Copy(_file, _file + ".broken", overwrite: true);
            return;
        }

        foreach (var s in loaded ?? new())
        {
            Items.Add(s);
        }
        _saveTimer.Stop(); // 読み込みでは保存しない
    }

    public Snippet Add()
    {
        var snippet = new Snippet();
        Items.Add(snippet);
        return snippet;
    }

    public void Remove(Snippet snippet) => Items.Remove(snippet);

    public void Move(int from, int to)
    {
        if (from != to && from >= 0 && to >= 0 && from < Items.Count && to < Items.Count)
        {
            Items.Move(from, to);
        }
    }

    /// <summary>タイトルも本文も空のものを取り除く（編集画面を閉じるとき）</summary>
    public void RemoveEmpty()
    {
        foreach (var s in Items.Where(s => string.IsNullOrWhiteSpace(s.Title) && string.IsNullOrWhiteSpace(s.Body)).ToList())
        {
            Items.Remove(s);
        }
    }

    /// <summary>保存待ちの変更があればすぐ保存する</summary>
    public void SaveNow()
    {
        _saveTimer.Stop();
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Items.ToList()));
        File.Move(tmp, _file, overwrite: true);
    }

    public void Flush()
    {
        if (_saveTimer.IsEnabled)
        {
            SaveNow();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            foreach (Snippet s in e.NewItems) s.PropertyChanged += OnItemChanged;
        }
        if (e.OldItems is not null)
        {
            foreach (Snippet s in e.OldItems) s.PropertyChanged -= OnItemChanged;
        }
        ScheduleSave();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 保存対象はタイトルと本文だけ（表示用の状態変化では保存しない）
        if (e.PropertyName is nameof(Snippet.Title) or nameof(Snippet.Body))
        {
            ScheduleSave();
        }
    }

    /// <summary>テキストを本文とする定型文を末尾に追加する。同じ本文が既にあれば追加せず false</summary>
    public bool AddFromText(string text)
    {
        if (Items.Any(s => s.Body == text))
        {
            return false;
        }
        Items.Add(new Snippet { Body = text });
        return true;
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }
}
