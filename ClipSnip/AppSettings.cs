using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace ClipSnip;

/// <summary>
/// アプリの設定。保存先：%APPDATA%\ClipSnip\settings.json
/// 自動起動だけは Windows のレジストリ（ユーザーごとの「スタートアップ」）が正となる。
/// </summary>
public sealed class AppSettings
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "ClipSnip";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>クリップボード（履歴）を開くキー</summary>
    public TapKey HistoryKey { get; set; } = TapKey.Ctrl;

    /// <summary>定型文を開くキー</summary>
    public TapKey SnippetKey { get; set; } = TapKey.Shift;

    /// <summary>2回連続押しの判定時間（ミリ秒）</summary>
    public int IntervalMs { get; set; } = 300;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipSnip", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions);
                if (s is not null)
                {
                    s.IntervalMs = Math.Clamp(s.IntervalMs, 150, 800);
                    return s;
                }
            }
        }
        catch (Exception)
        {
            // 壊れていたら初期値で始める
        }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, FilePath, overwrite: true);
    }

    /// <summary>Windows 起動時に自動で起動するか</summary>
    [JsonIgnore]
    public static bool AutoStart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (value)
            {
                key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\"");
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
    }
}
