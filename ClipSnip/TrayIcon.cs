using System.Drawing;
using System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace ClipSnip;

/// <summary>タスクトレイのアイコンと右クリックメニュー</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Icon _icon;

    public TrayIcon(Action onOpen, Action onEditSnippets, Action onSettings, Action onHelp, Action onExit)
    {
        _icon = CreateIcon();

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

    /// <summary>仮のアイコン（青い角丸の四角に白いクリップボード）を描画する</summary>
    private static Icon CreateIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bg = new SolidBrush(Color.FromArgb(0, 120, 212));
            using var bgPath = RoundedRect(new RectangleF(1, 1, 30, 30), 7);
            g.FillPath(bg, bgPath);

            using var white = new SolidBrush(Color.White);
            using var boardPath = RoundedRect(new RectangleF(8, 7, 16, 19), 2.5f);
            g.FillPath(white, boardPath);

            using var clip = new SolidBrush(Color.FromArgb(0, 90, 160));
            g.FillRectangle(clip, 12, 5, 8, 4);
            using var line = new Pen(Color.FromArgb(0, 120, 212), 1.6f);
            g.DrawLine(line, 11, 14, 21, 14);
            g.DrawLine(line, 11, 18, 21, 18);
            g.DrawLine(line, 11, 22, 17, 22);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _icon.Dispose();
    }
}
