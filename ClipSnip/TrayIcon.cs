using System.Drawing;
using Forms = System.Windows.Forms;

namespace ClipSnip;

/// <summary>タスクトレイのアイコンと右クリックメニュー</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Icon _icon;

    public TrayIcon(Action onOpen, Action onEditSnippets, Action onSettings, Action onHelp, Action onExit)
    {
        _icon = LoadIcon();

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem("定型文の編集", null, (_, _) => onEditSnippets()));
        menu.Items.Add(new Forms.ToolStripMenuItem("設定", null, (_, _) => onSettings()));
        menu.Items.Add(new Forms.ToolStripMenuItem("ヘルプ", null, (_, _) => onHelp()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("終了", null, (_, _) => onExit()));

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "ClipSnip",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                onOpen();
            }
        };
    }

    /// <summary>exe と同じアイコンから、トレイの表示サイズに合うものを読み込む</summary>
    private static Icon LoadIcon()
    {
        var uri = new Uri("pack://application:,,,/ClipSnip.ico");
        using var stream = System.Windows.Application.GetResourceStream(uri).Stream;
        return new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
