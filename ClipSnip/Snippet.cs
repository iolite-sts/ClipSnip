using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ClipSnip;

/// <summary>定型文の1件</summary>
public sealed class Snippet : INotifyPropertyChanged
{
    private string _title = string.Empty;
    private string _body = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>タイトル（任意）</summary>
    public string Title
    {
        get => _title;
        set
        {
            if (_title == value) return;
            _title = value;
            OnChanged();
            OnChanged(nameof(HasTitle));
            OnChanged(nameof(DisplayTitle));
        }
    }

    /// <summary>本文（貼り付ける内容）</summary>
    public string Body
    {
        get => _body;
        set
        {
            if (_body == value) return;
            _body = value;
            OnChanged();
            OnChanged(nameof(PreviewBody));
            OnChanged(nameof(DisplayTitle));
        }
    }

    [JsonIgnore]
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    private bool _isConfirmingDelete;

    /// <summary>ポップアップで削除の確認を表示中か（保存しない）</summary>
    [JsonIgnore]
    public bool IsConfirmingDelete
    {
        get => _isConfirmingDelete;
        set
        {
            if (_isConfirmingDelete == value) return;
            _isConfirmingDelete = value;
            OnChanged();
        }
    }

    /// <summary>一覧に出す名前：タイトルがあればタイトル、空なら本文の1行目</summary>
    [JsonIgnore]
    public string DisplayTitle
    {
        get
        {
            if (HasTitle)
            {
                return Title.Trim();
            }
            var firstLine = Body.TrimStart('\r', '\n').Split('\n')[0].TrimEnd('\r');
            return string.IsNullOrWhiteSpace(firstLine) ? "（新しい定型文）" : firstLine;
        }
    }

    /// <summary>ポップアップに出す本文（先頭の空行を除き、長すぎる分は切り詰める）</summary>
    [JsonIgnore]
    public string PreviewBody
    {
        get
        {
            var s = Body.TrimStart('\r', '\n');
            return s.Length > 300 ? s[..300] : s;
        }
    }

    private void OnChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
