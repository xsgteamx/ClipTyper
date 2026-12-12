using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ClipTyper.Models;
using ClipTyper.Native;

namespace ClipTyper.Views;

/// <summary>
/// 用于拖拽准星时高亮 UIA 控件边框，以及预览锚点位置时闪烁定位准星的无焦点透明层。
/// 使用 Win32 SetWindowPos 以物理像素精准定位，兼容多屏混合 DPI。
/// </summary>
public partial class HighlightOverlayWindow : Window
{
    private IntPtr _hwnd;
    private CancellationTokenSource? _flashCts;

    public HighlightOverlayWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        var exStyle = Win32Api.GetWindowLongPtr(_hwnd, Win32Api.GWL_EXSTYLE).ToInt64();
        exStyle |= Win32Api.WS_EX_NOACTIVATE | Win32Api.WS_EX_TRANSPARENT | Win32Api.WS_EX_TOOLWINDOW;
        Win32Api.SetWindowLongPtr(_hwnd, Win32Api.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public void ShowBox(ScreenRect physicalRect, bool isElevatedWarning = false)
    {
        _flashCts?.Cancel();
        CrosshairRing.Visibility = Visibility.Collapsed;
        BoxOutline.Visibility = Visibility.Visible;

        var stroke = isElevatedWarning
            ? System.Windows.Media.Color.FromRgb(245, 158, 11)
            : System.Windows.Media.Color.FromRgb(56, 189, 248);
        var fill = isElevatedWarning
            ? System.Windows.Media.Color.FromArgb(36, 245, 158, 11)
            : System.Windows.Media.Color.FromArgb(30, 56, 189, 248);

        BoxOutline.BorderBrush = new SolidColorBrush(stroke);
        BoxOutline.Background = new SolidColorBrush(fill);

        EnsureShownAndPosition(
            physicalRect.Left,
            physicalRect.Top,
            Math.Max(16, physicalRect.Width),
            Math.Max(16, physicalRect.Height));
    }

    public void ShowPointMarker(int physicalX, int physicalY)
    {
        _flashCts?.Cancel();
        BoxOutline.Visibility = Visibility.Collapsed;
        CrosshairRing.Visibility = Visibility.Visible;

        const int size = 36;
        EnsureShownAndPosition(physicalX - size / 2, physicalY - size / 2, size, size);
    }

    public async Task FlashPointAsync(int physicalX, int physicalY)
    {
        _flashCts?.Cancel();
        _flashCts = new CancellationTokenSource();
        var ct = _flashCts.Token;

        BoxOutline.Visibility = Visibility.Collapsed;
        CrosshairRing.Visibility = Visibility.Visible;

        const int size = 36;
        try
        {
            for (var i = 0; i < 3; i++)
            {
                EnsureShownAndPosition(physicalX - size / 2, physicalY - size / 2, size, size);
                await Task.Delay(220, ct);
                Hide();
                await Task.Delay(140, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // ignore
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                Hide();
            }
        }
    }

    public void HideHighlight()
    {
        _flashCts?.Cancel();
        if (IsVisible)
        {
            Hide();
        }
    }

    private void EnsureShownAndPosition(int x, int y, int width, int height)
    {
        if (!IsVisible)
        {
            Show();
        }

        if (_hwnd == IntPtr.Zero)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
        }

        if (_hwnd != IntPtr.Zero)
        {
            Win32Api.SetWindowPos(
                _hwnd,
                Win32Api.HWND_TOPMOST,
                x,
                y,
                width,
                height,
                Win32Api.SWP_NOACTIVATE | Win32Api.SWP_SHOWWINDOW);
        }
    }
}
