using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ClipTyper.Native;

namespace ClipTyper.Views;

/// <summary>
/// 极简无焦点悬浮胶囊窗口（WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW）。
/// 绝不夺取目标密码框的输入焦点。
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly DispatcherTimer _autoHideTimer;
    private IntPtr _hwnd;

    public OverlayWindow()
    {
        InitializeComponent();
        _autoHideTimer = new DispatcherTimer();
        _autoHideTimer.Tick += (_, _) =>
        {
            _autoHideTimer.Stop();
            HideOverlay();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = Win32Api.GetWindowLongPtr(_hwnd, Win32Api.GWL_EXSTYLE).ToInt64();
        exStyle |= Win32Api.WS_EX_NOACTIVATE | Win32Api.WS_EX_TRANSPARENT | Win32Api.WS_EX_TOOLWINDOW;
        Win32Api.SetWindowLongPtr(_hwnd, Win32Api.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public void ShowStatus(
        string title,
        string subtitle,
        System.Windows.Media.Color accentColor,
        double? progressPercent = null,
        int? autoHideMs = null,
        bool nearCursor = false)
    {
        _autoHideTimer.Stop();

        var accentBrush = new SolidColorBrush(accentColor);
        StatusDot.Fill = accentBrush;
        TitleText.Text = title;
        SubText.Text = subtitle;
        SubText.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;

        if (progressPercent.HasValue)
        {
            ProgressBar.Visibility = Visibility.Visible;
            ProgressBar.Foreground = accentBrush;
            ProgressBar.Value = Math.Clamp(progressPercent.Value, 0, 100);
        }
        else
        {
            ProgressBar.Visibility = Visibility.Collapsed;
        }

        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        PositionWithoutActivating(nearCursor);

        if (autoHideMs.HasValue && autoHideMs.Value > 0)
        {
            _autoHideTimer.Interval = TimeSpan.FromMilliseconds(autoHideMs.Value);
            _autoHideTimer.Start();
        }
    }

    public void HideOverlay()
    {
        _autoHideTimer.Stop();
        if (IsVisible)
        {
            Hide();
        }
    }

    private void PositionWithoutActivating(bool nearCursor)
    {
        if (_hwnd == IntPtr.Zero)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
        }

        if (_hwnd == IntPtr.Zero) return;

        var dpi = VisualTreeHelper.GetDpi(this);
        var pxW = Math.Max(230, (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX));
        var pxH = Math.Max(54, (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));

        int pxX;
        int pxY;

        if (nearCursor && Win32Api.GetCursorPos(out var pt))
        {
            pxX = pt.X + 18;
            pxY = pt.Y + 22;
        }
        else
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea
                ?? new System.Drawing.Rectangle(0, 0, 1920, 1080);
            pxX = screen.Left + (screen.Width - pxW) / 2;
            pxY = screen.Top + 26;
        }

        Win32Api.SetWindowPos(
            _hwnd,
            Win32Api.HWND_TOPMOST,
            pxX,
            pxY,
            pxW,
            pxH,
            Win32Api.SWP_NOACTIVATE | Win32Api.SWP_SHOWWINDOW);
    }
}
