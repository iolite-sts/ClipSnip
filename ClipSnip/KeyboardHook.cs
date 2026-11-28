using System.Runtime.InteropServices;
using static ClipSnip.NativeMethods;

namespace ClipSnip;

/// <summary>2回連続押しの対象にできるキー</summary>
public enum TapKey
{
    None,
    Ctrl,
    Shift,
    Alt,
}

/// <summary>
/// 修飾キーの「2回連続押し」を検知する。
/// 1回の押下〜解放の間にほかのキーやマウス操作が無いものを「タップ」とみなし、
/// 1回目のタップを離してから判定時間内に同じキーが再び押され、そのまま離されたら発火する。
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    /// <summary>2回連続押しを検知したとき（UIスレッドで呼ばれる）</summary>
    public event Action<TapKey>? DoubleTapped;

    /// <summary>マウスボタンが押されたとき（画面座標・物理ピクセル）</summary>
    public event Action<int, int>? MouseButtonDown;

    /// <summary>判定時間（ミリ秒）</summary>
    public int IntervalMs { get; set; } = 300;

    // フックのデリゲートはGCに回収されないようフィールドで保持する
    private readonly LowLevelProc _keyboardProc;
    private readonly LowLevelProc _mouseProc;
    private IntPtr _keyboardHook;
    private IntPtr _mouseHook;

    private TapKey _downKey = TapKey.None;   // 現在押されている（タップ候補の）キー
    private bool _isSecondTap;               // 今押されているのが2回目のタップか
    private TapKey _lastTapKey = TapKey.None; // 直前に完了したタップのキー
    private long _lastTapUpTime;             // 直前のタップを離した時刻

    public KeyboardHook()
    {
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
    }

    public void Start()
    {
        var module = GetModuleHandle(null);
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, module, 0);
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, module, 0);
        if (_keyboardHook == IntPtr.Zero)
        {
            throw new InvalidOperationException($"キーボードフックの登録に失敗しました（エラー {Marshal.GetLastWin32Error()}）");
        }
    }

    private static TapKey ToTapKey(uint vk) => vk switch
    {
        0x11 or 0xA2 or 0xA3 => TapKey.Ctrl,  // VK_CONTROL / VK_LCONTROL / VK_RCONTROL
        0x10 or 0xA0 or 0xA1 => TapKey.Shift, // VK_SHIFT / VK_LSHIFT / VK_RSHIFT
        0x12 or 0xA4 or 0xA5 => TapKey.Alt,   // VK_MENU / VK_LMENU / VK_RMENU
        _ => TapKey.None,
    };

    private void Reset()
    {
        _downKey = TapKey.None;
        _isSecondTap = false;
        _lastTapKey = TapKey.None;
    }

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            // アプリ自身などが送った疑似入力（貼り付け時の Ctrl+V など）は無視する
            if ((data.flags & LLKHF_INJECTED) == 0)
            {
                int msg = wParam.ToInt32();
                bool isDown = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
                bool isUp = msg is WM_KEYUP or WM_SYSKEYUP;
                var key = ToTapKey(data.vkCode);
                long now = Environment.TickCount64;

                if (isDown)
                {
                    if (key == TapKey.None)
                    {
                        Reset(); // 普通のキーが押された → 組み合わせ操作なのでリセット
                    }
                    else if (key == _downKey)
                    {
                        // 押しっぱなしによるキーリピートは無視
                    }
                    else if (_downKey != TapKey.None)
                    {
                        Reset(); // 別の修飾キーと同時押し → リセット
                    }
                    else
                    {
                        _downKey = key;
                        _isSecondTap = _lastTapKey == key && now - _lastTapUpTime <= IntervalMs;
                    }
                }
                else if (isUp && key != TapKey.None && key == _downKey)
                {
                    if (_isSecondTap)
                    {
                        Reset();
                        DoubleTapped?.Invoke(key);
                    }
                    else
                    {
                        _lastTapKey = key;
                        _lastTapUpTime = now;
                        _downKey = TapKey.None;
                    }
                }
            }
        }
        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            // Ctrl+クリックや Ctrl+ホイールなどは組み合わせ操作なのでリセット
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN
                or WM_MOUSEWHEEL or WM_MOUSEHWHEEL)
            {
                Reset();
            }
            if (msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN)
            {
                var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
                MouseButtonDown?.Invoke(data.pt.X, data.pt.Y);
            }
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
    }
}
