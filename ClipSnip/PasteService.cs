using static ClipSnip.NativeMethods;

namespace ClipSnip;

/// <summary>元のアプリに戻して Ctrl+V を送る</summary>
public static class PasteService
{
    public static async Task PasteToAsync(IntPtr targetWindow)
    {
        if (targetWindow != IntPtr.Zero)
        {
            SetForegroundWindow(targetWindow);
        }

        // 前面の切り替わりを待つ
        await Task.Delay(60);

        // 修飾キーが押されたままだと Ctrl+V 以外の操作になるので、離されるまで待つ（最大1秒）
        for (int i = 0; i < 50 && IsAnyModifierDown(); i++)
        {
            await Task.Delay(20);
        }

        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        keybd_event(VK_V, 0, 0, UIntPtr.Zero);
        keybd_event(VK_V, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    private static bool IsAnyModifierDown()
    {
        static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
        return Down(VK_SHIFT) || Down(VK_CONTROL) || Down(VK_MENU) || Down(VK_LWIN) || Down(VK_RWIN);
    }
}
