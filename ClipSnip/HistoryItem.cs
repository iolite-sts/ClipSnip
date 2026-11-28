using System.IO;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipSnip;

public enum HistoryKind
{
    Text,
    Image,
}

/// <summary>クリップボード履歴の1件</summary>
public sealed class HistoryItem : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    private string? _notice;

    /// <summary>カードに一時的に出すお知らせ（「定型文に追加しました」など。保存しない）</summary>
    [JsonIgnore]
    public string? Notice
    {
        get => _notice;
        set
        {
            _notice = value;
            PropertyChanged?.Invoke(this, new(nameof(Notice)));
            PropertyChanged?.Invoke(this, new(nameof(HasNotice)));
        }
    }

    [JsonIgnore]
    public bool HasNotice => !string.IsNullOrEmpty(_notice);

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public HistoryKind Kind { get; set; }

    /// <summary>テキストの内容（Kind = Text のとき）</summary>
    public string? Text { get; set; }

    /// <summary>画像ファイル名（Kind = Image のとき。images フォルダ内）</summary>
    public string? ImageFile { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }

    /// <summary>重複判定用のハッシュ</summary>
    public string Hash { get; set; } = string.Empty;

    public DateTime CopiedAt { get; set; } = DateTime.Now;

    /// <summary>画像ファイルのフルパス（読み込み時に設定）</summary>
    [JsonIgnore]
    public string? ImagePath { get; set; }

    /// <summary>一覧に表示するテキスト（先頭の空行を除き、長すぎる分は切り詰める）</summary>
    [JsonIgnore]
    public string PreviewText
    {
        get
        {
            if (Text is null)
            {
                return string.Empty;
            }
            var s = Text.TrimStart('\r', '\n');
            return s.Length > 500 ? s[..500] : s;
        }
    }

    /// <summary>画像ファイルを復号してPNGのバイト列を返す。読めなければ null</summary>
    public byte[]? LoadImageBytes()
    {
        if (ImagePath is null || !File.Exists(ImagePath))
        {
            return null;
        }
        try
        {
            return SecureStorage.Unprotect(File.ReadAllBytes(ImagePath));
        }
        catch
        {
            return null;
        }
    }

    private BitmapImage? _thumbnail;

    /// <summary>一覧に表示するサムネイル（初回表示時に読み込む）</summary>
    [JsonIgnore]
    public ImageSource? Thumbnail
    {
        get
        {
            if (_thumbnail is null && LoadImageBytes() is { } png)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (ImageWidth > 640)
                    {
                        bmp.DecodePixelWidth = 640;
                    }
                    bmp.StreamSource = new MemoryStream(png);
                    bmp.EndInit();
                    bmp.Freeze();
                    _thumbnail = bmp;
                }
                catch
                {
                    // 壊れた画像は表示しない
                }
            }
            return _thumbnail;
        }
    }
}
