using System.Windows.Interop;
using ClipTyper.Native;

namespace ClipTyper.Services;

/// <summary>
/// 统一挂接主窗口消息循环：管理全局热键（Ctrl+Alt+V 输入 / Ctrl+Alt+A 打点）与剪贴板变化通知。
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int HotkeyIdType = 0x5101;
    private const int HotkeyIdPinAnchor = 0x5102;

    private const uint VkV = 0x56;
    private const uint VkA = 0x41;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private bool _clipboardListenerRegistered;
    private bool _disposed;

    public bool TypeHotkeyRegistered { get; private set; }
    public bool AnchorHotkeyRegistered { get; private set; }

    public event Action? TypeHotkeyPressed;
    public event Action? PinAnchorHotkeyPressed;
    public event Action? ClipboardChanged;

    public void Attach(IntPtr hwnd)
    {
        if (_hwnd != IntPtr.Zero) return;

        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);

        var mods = Win32Api.MOD_CONTROL | Win32Api.MOD_ALT | Win32Api.MOD_NOREPEAT;
        TypeHotkeyRegistered = Win32Api.RegisterHotKey(_hwnd, HotkeyIdType, mods, VkV);
        AnchorHotkeyRegistered = Win32Api.RegisterHotKey(_hwnd, HotkeyIdPinAnchor, mods, VkA);
        _clipboardListenerRegistered = Win32Api.AddClipboardFormatListener(_hwnd);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Api.WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            if (id == HotkeyIdType)
            {
                TypeHotkeyPressed?.Invoke();
                handled = true;
            }
            else if (id == HotkeyIdPinAnchor)
            {
                PinAnchorHotkeyPressed?.Invoke();
                handled = true;
            }
        }
        else if (msg == Win32Api.WM_CLIPBOARDUPDATE)
        {
            ClipboardChanged?.Invoke();
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_hwnd != IntPtr.Zero)
        {
            if (TypeHotkeyRegistered) Win32Api.UnregisterHotKey(_hwnd, HotkeyIdType);
            if (AnchorHotkeyRegistered) Win32Api.UnregisterHotKey(_hwnd, HotkeyIdPinAnchor);
            if (_clipboardListenerRegistered) Win32Api.RemoveClipboardFormatListener(_hwnd);
        }

        _source?.RemoveHook(WndProc);
        _source = null;
        _hwnd = IntPtr.Zero;
    }
}
