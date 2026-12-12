using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ClipTyper.Services;

/// <summary>
/// 系统托盘管理服务（纯原生 WinForms NotifyIcon，零外部图标资源依赖）。
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _notifyIcon;
    private readonly Icon _generatedIcon;
    private bool _disposed;

    public event Action? ShowWindowRequested;
    public event Action? TriggerTypeRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        _generatedIcon = LoadEmbeddedAppIcon() ?? CreateAppIcon();
        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = _generatedIcon,
            Text = "ClipTyper · 密码输入助手",
            Visible = true
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("显示主窗口", null, (_, _) => ShowWindowRequested?.Invoke());
        menu.Items.Add("立即触发延迟输入 (Ctrl+Alt+V)", null, (_, _) => TriggerTypeRequested?.Invoke());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("退出 ClipTyper", null, (_, _) => ExitRequested?.Invoke());

        _notifyIcon.ContextMenuStrip = menu;
        _notifyIcon.DoubleClick += (_, _) => ShowWindowRequested?.Invoke();
    }

    public void ShowBalloon(string title, string message)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(2000, title, message, System.Windows.Forms.ToolTipIcon.Info);
        }
        catch
        {
            // 忽略托盘气泡异常
        }
    }

    private static Icon? LoadEmbeddedAppIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var res = System.Windows.Application.GetResourceStream(uri);
            if (res?.Stream == null) return null;
            using var stream = res.Stream;
            return new Icon(stream, new Size(32, 32));
        }
        catch
        {
            return null;
        }
    }

    private static Icon CreateAppIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(255, 37, 99, 235));
            using var path = RoundedRect(new Rectangle(2, 2, 28, 28), 7);
            g.FillPath(bgBrush, path);

            using var pen = new Pen(Color.White, 2.4f);
            // 锁环
            g.DrawArc(pen, 11, 7, 10, 10, 180, 180);
            // 锁体
            using var bodyBrush = new SolidBrush(Color.White);
            g.FillRectangle(bodyBrush, 9, 14, 14, 10);
            using var holeBrush = new SolidBrush(Color.FromArgb(255, 37, 99, 235));
            g.FillEllipse(holeBrush, 14, 17, 4, 4);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(hIcon).Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _generatedIcon.Dispose();
    }
}
