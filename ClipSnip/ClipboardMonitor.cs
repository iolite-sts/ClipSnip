using System.Windows.Interop;
using static ClipSnip.NativeMethods;

namespace ClipSnip;

/// <summary>
/// クリップボードの変更を監視する。
/// 画面に出ないメッセージ専用ウィンドウを作り、Windows から変更通知を受け取る。
/// </summary>
public sealed class ClipboardMonitor : IDisposable
{
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly HwndSource _source;

    /// <summary>クリップボードの内容が変わったとき（UIスレッドで呼ばれる）</summary>
    public event Action? Changed;

    public ClipboardMonitor()
    {
        var parameters = new HwndSourceParameters("ClipSnipClipboardMonitor")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = HWND_MESSAGE,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
        AddClipboardFormatListener(_source.Handle);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
        {
            Changed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        RemoveClipboardFormatListener(_source.Handle);
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
