using System.IO;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace ClipSnip;

/// <summary>クリップボードから読み取った内容</summary>
public sealed record ClipContent(string? Text, byte[]? Png, int Width, int Height);

/// <summary>クリップボードの読み書き</summary>
public static class ClipboardService
{
    /// <summary>
    /// クリップボードの内容を読み取る。記録しないもの（空・対象外の形式・記録拒否の指定あり）は null。
    /// 他アプリが使用中で開けないときは例外（ExternalException）になるので、呼び出し側で再試行する。
    /// </summary>
    public static ClipContent? Read()
    {
        var data = Forms.Clipboard.GetDataObject();
        if (data is null)
        {
            return null;
        }

        // パスワード管理ソフトなどが付ける「履歴に残さないで」の指定を守る
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")
            || data.GetDataPresent("Clipboard Viewer Ignore"))
        {
            return null;
        }
        if (data.GetDataPresent("CanIncludeInClipboardHistory")
            && data.GetData("CanIncludeInClipboardHistory") is MemoryStream flag
            && flag.Length >= 4)
        {
            var buf = new byte[4];
            flag.ReadExactly(buf);
            if (BitConverter.ToInt32(buf) == 0)
            {
                return null;
            }
        }

        // テキストを優先（Excel のセルなどはテキストと画像の両方を持つため）
        if (data.GetDataPresent(Forms.DataFormats.UnicodeText)
            && data.GetData(Forms.DataFormats.UnicodeText) is string text
            && !string.IsNullOrWhiteSpace(text))
        {
            return new ClipContent(text, null, 0, 0);
        }

        // 画像：PNG 形式があればそのまま使う（透明部分も保てる）
        if (data.GetDataPresent("PNG") && data.GetData("PNG") is MemoryStream pngStream)
        {
            var png = pngStream.ToArray();
            if (TryGetPngSize(png, out int w, out int h))
            {
                return new ClipContent(null, png, w, h);
            }
        }

        // 画像：ビットマップ形式
        if (Forms.Clipboard.ContainsImage())
        {
            using var image = Forms.Clipboard.GetImage();
            if (image is not null)
            {
                using var ms = new MemoryStream();
                image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return new ClipContent(null, ms.ToArray(), image.Width, image.Height);
            }
        }

        return null;
    }

    /// <summary>テキストをクリップボードに入れる</summary>
    public static void SetText(string text)
    {
        var data = new Forms.DataObject();
        data.SetData(Forms.DataFormats.UnicodeText, text);
        Forms.Clipboard.SetDataObject(data, true, 10, 50);
    }

    /// <summary>履歴の1件をクリップボードに入れる</summary>
    public static void Set(HistoryItem item)
    {
        if (item.Kind == HistoryKind.Text && item.Text is not null)
        {
            SetText(item.Text);
        }
        else if (item.Kind == HistoryKind.Image && item.LoadImageBytes() is { } png)
        {
            using var bitmap = new System.Drawing.Bitmap(new MemoryStream(png));
            var data = new Forms.DataObject();
            data.SetData(Forms.DataFormats.Bitmap, true, bitmap); // 一般的なアプリ向け
            data.SetData("PNG", false, new MemoryStream(png));    // PNG 対応アプリ向け（透明部分を保つ）
            Forms.Clipboard.SetDataObject(data, true, 10, 50);
        }
    }

    /// <summary>PNG のヘッダーから幅と高さを読む</summary>
    private static bool TryGetPngSize(byte[] png, out int width, out int height)
    {
        width = height = 0;
        if (png.Length < 24 || png[0] != 0x89 || png[1] != 0x50 || png[2] != 0x4E || png[3] != 0x47)
        {
            return false;
        }
        width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return width > 0 && height > 0;
    }

    /// <summary>クリップボード操作中の一時的な失敗かどうか</summary>
    public static bool IsBusyError(Exception ex) => ex is ExternalException;
}
