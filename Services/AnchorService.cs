using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using ClipTyper.Models;
using ClipTyper.Native;

namespace ClipTyper.Services;

public sealed record AnchorProbeResult(
    AnchorTarget Target,
    ScreenRect? HighlightBounds);

public sealed record AnchorFocusResult(
    bool Success,
    IntPtr ActivatedRootHwnd,
    string ErrorMessage);

/// <summary>
/// 锚点探测（WindowFromPoint + 可选 UIA 控件识别）、相对坐标换算与安全聚焦服务。
/// </summary>
public sealed class AnchorService
{
    private static readonly int InputSize = Marshal.SizeOf<Win32Api.INPUT>();
    private readonly uint _selfPid = (uint)Environment.ProcessId;

    public AnchorProbeResult? ProbeAtScreenPoint(int screenX, int screenY, bool includeUia)
    {
        var pt = new Win32Api.POINT { X = screenX, Y = screenY };
        var hitHwnd = Win32Api.WindowFromPoint(pt);
        if (hitHwnd == IntPtr.Zero) return null;

        var rootHwnd = Win32Api.GetAncestor(hitHwnd, Win32Api.GA_ROOT);
        if (rootHwnd == IntPtr.Zero) rootHwnd = hitHwnd;

        _ = Win32Api.GetWindowThreadProcessId(rootHwnd, out var pid);
        if (pid == 0 || pid == _selfPid) return null;

        if (!Win32Api.GetWindowRect(rootHwnd, out var winRect)) return null;

        var processName = TryGetProcessName(pid);
        var windowTitle = Win32Api.ReadWindowTitle(rootHwnd);
        var relX = screenX - winRect.Left;
        var relY = screenY - winRect.Top;
        var width = Math.Max(1, winRect.Width);
        var height = Math.Max(1, winRect.Height);

        var controlType = string.Empty;
        var controlName = string.Empty;
        ScreenRect? highlightBounds = null;

        if (includeUia)
        {
            try
            {
                var elem = AutomationElement.FromPoint(new System.Windows.Point(screenX, screenY));
                if (elem != null)
                {
                    var current = elem.Current;
                    controlType = current.ControlType?.ProgrammaticName?.Replace("ControlType.", string.Empty) ?? string.Empty;
                    controlName = current.Name ?? string.Empty;

                    var rect = current.BoundingRectangle;
                    if (!rect.IsEmpty &&
                        rect.Width is >= 16 and <= 1200 &&
                        rect.Height is >= 14 and <= 420)
                    {
                        highlightBounds = new ScreenRect(
                            (int)Math.Round(rect.Left),
                            (int)Math.Round(rect.Top),
                            (int)Math.Round(rect.Right),
                            (int)Math.Round(rect.Bottom));
                    }
                }
            }
            catch
            {
                // UIA 在部分自绘/远程桌面/高权限窗口可能抛出异常，静默降级为纯相对坐标模式
            }
        }

        var target = new AnchorTarget
        {
            RootHwnd = rootHwnd,
            ProcessName = processName,
            WindowTitle = windowTitle,
            RelativeX = relX,
            RelativeY = relY,
            RelativeXRatio = (double)relX / width,
            RelativeYRatio = (double)relY / height,
            CapturedWindowWidth = width,
            CapturedWindowHeight = height,
            ScreenX = screenX,
            ScreenY = screenY,
            ControlType = controlType,
            ControlName = controlName,
            IsTargetElevated = ElevationService.IsProcessElevated(pid)
        };

        return new AnchorProbeResult(target, highlightBounds);
    }

    public (IntPtr RootHwnd, int ScreenX, int ScreenY)? ResolveTargetPoint(AnchorTarget anchor)
    {
        var hwnd = ResolveLiveWindowHandle(anchor);
        if (hwnd == IntPtr.Zero || !Win32Api.GetWindowRect(hwnd, out var rect))
        {
            return null;
        }

        var currentW = Math.Max(1, rect.Width);
        var currentH = Math.Max(1, rect.Height);

        int offsetX;
        int offsetY;

        // 如果窗口尺寸与记录时相近（误差 <= 24px），直接使用精确相对像素偏移；
        // 若窗口被用户大幅缩放，则按相对比例换算并安全夹紧在窗口边界内。
        if (anchor.CapturedWindowWidth > 0 &&
            Math.Abs(currentW - anchor.CapturedWindowWidth) <= 24 &&
            Math.Abs(currentH - anchor.CapturedWindowHeight) <= 24)
        {
            offsetX = anchor.RelativeX;
            offsetY = anchor.RelativeY;
        }
        else if (anchor.RelativeXRatio > 0 && anchor.RelativeYRatio > 0)
        {
            offsetX = (int)Math.Round(currentW * anchor.RelativeXRatio);
            offsetY = (int)Math.Round(currentH * anchor.RelativeYRatio);
        }
        else
        {
            offsetX = anchor.RelativeX;
            offsetY = anchor.RelativeY;
        }

        offsetX = Math.Clamp(offsetX, 4, Math.Max(4, currentW - 4));
        offsetY = Math.Clamp(offsetY, 4, Math.Max(4, currentH - 4));

        return (hwnd, rect.Left + offsetX, rect.Top + offsetY);
    }

    public async Task<AnchorFocusResult> FocusAnchorAsync(
        AnchorTarget anchor,
        bool restoreCursor,
        CancellationToken ct)
    {
        var resolved = ResolveTargetPoint(anchor);
        if (resolved is null)
        {
            return new AnchorFocusResult(
                false,
                IntPtr.Zero,
                $"找不到锚定窗口（{anchor.ProcessName}），可能已关闭，已取消输入。");
        }

        var (hwnd, targetX, targetY) = resolved.Value;
        anchor.RootHwnd = hwnd;

        _ = Win32Api.GetCursorPos(out var originalCursor);

        // 1. 恢复最小化并前置目标窗口
        if (Win32Api.IsIconic(hwnd))
        {
            Win32Api.ShowWindow(hwnd, Win32Api.SW_RESTORE);
            await Task.Delay(120, ct);
            // 还原后重新读取窗口矩形
            resolved = ResolveTargetPoint(anchor);
            if (resolved is null)
            {
                return new AnchorFocusResult(false, IntPtr.Zero, "还原窗口后无法定位锚点，已取消输入。");
            }
            (hwnd, targetX, targetY) = resolved.Value;
        }

        ActivateWindowReliably(hwnd);
        await Task.Delay(70, ct);

        // 2. 移动鼠标到锚点并单击聚焦（兼容 UIA 不可用的远程桌面/游戏/自绘输入框）
        Win32Api.SetCursorPos(targetX, targetY);
        await Task.Delay(25, ct);
        SendLeftClick();

        if (restoreCursor)
        {
            await Task.Delay(35, ct);
            Win32Api.SetCursorPos(originalCursor.X, originalCursor.Y);
        }

        // 等待目标控件稳定接收输入焦点
        await Task.Delay(110, ct);

        var fgRoot = Win32Api.GetForegroundRootWindow();
        if (fgRoot == IntPtr.Zero)
        {
            return new AnchorFocusResult(false, IntPtr.Zero, "无法激活目标窗口，请确认窗口未被遮挡或提权后重试。");
        }

        return new AnchorFocusResult(true, hwnd, string.Empty);
    }

    public AnchorTarget FromSavedPreset(SavedAnchorPreset preset)
    {
        var target = new AnchorTarget
        {
            ProcessName = preset.ProcessName,
            WindowTitle = preset.WindowTitleHint,
            RelativeX = preset.RelativeX,
            RelativeY = preset.RelativeY,
            RelativeXRatio = preset.RelativeXRatio,
            RelativeYRatio = preset.RelativeYRatio,
            CapturedWindowWidth = preset.CapturedWindowWidth,
            CapturedWindowHeight = preset.CapturedWindowHeight,
            ControlType = preset.ControlType,
            ControlName = preset.ControlName
        };

        var live = ResolveLiveWindowHandle(target);
        target.RootHwnd = live;
        if (live != IntPtr.Zero)
        {
            _ = Win32Api.GetWindowThreadProcessId(live, out var pid);
            target.IsTargetElevated = ElevationService.IsProcessElevated(pid);
        }

        return target;
    }

    private IntPtr ResolveLiveWindowHandle(AnchorTarget anchor)
    {
        if (anchor.RootHwnd != IntPtr.Zero &&
            Win32Api.IsWindow(anchor.RootHwnd) &&
            Win32Api.IsWindowVisible(anchor.RootHwnd))
        {
            return anchor.RootHwnd;
        }

        if (string.IsNullOrWhiteSpace(anchor.ProcessName))
        {
            return IntPtr.Zero;
        }

        IntPtr bestMatch = IntPtr.Zero;
        IntPtr fallbackMatch = IntPtr.Zero;

        Win32Api.EnumWindows((hwnd, _) =>
        {
            if (!Win32Api.IsWindowVisible(hwnd)) return true;
            Win32Api.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == _selfPid) return true;

            var procName = TryGetProcessName(pid);
            if (!procName.Equals(anchor.ProcessName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (fallbackMatch == IntPtr.Zero)
            {
                fallbackMatch = hwnd;
            }

            if (!string.IsNullOrWhiteSpace(anchor.WindowTitle))
            {
                var title = Win32Api.ReadWindowTitle(hwnd);
                if (title.Contains(anchor.WindowTitle, StringComparison.OrdinalIgnoreCase) ||
                    anchor.WindowTitle.Contains(title, StringComparison.OrdinalIgnoreCase))
                {
                    bestMatch = hwnd;
                    return false;
                }
            }

            return true;
        }, IntPtr.Zero);

        return bestMatch != IntPtr.Zero ? bestMatch : fallbackMatch;
    }

    private static void ActivateWindowReliably(IntPtr targetHwnd)
    {
        var fgHwnd = Win32Api.GetForegroundWindow();
        var currentThread = Win32Api.GetCurrentThreadId();
        var fgThread = fgHwnd != IntPtr.Zero ? Win32Api.GetWindowThreadProcessId(fgHwnd, out _) : 0;
        var targetThread = Win32Api.GetWindowThreadProcessId(targetHwnd, out _);

        var attachedFg = false;
        var attachedTarget = false;

        try
        {
            if (fgThread != 0 && fgThread != currentThread)
            {
                attachedFg = Win32Api.AttachThreadInput(currentThread, fgThread, true);
            }

            if (targetThread != 0 && targetThread != currentThread && targetThread != fgThread)
            {
                attachedTarget = Win32Api.AttachThreadInput(currentThread, targetThread, true);
            }

            Win32Api.BringWindowToTop(targetHwnd);
            Win32Api.SetForegroundWindow(targetHwnd);
        }
        finally
        {
            if (attachedTarget) Win32Api.AttachThreadInput(currentThread, targetThread, false);
            if (attachedFg) Win32Api.AttachThreadInput(currentThread, fgThread, false);
        }
    }

    private static void SendLeftClick()
    {
        var inputs = new[]
        {
            new Win32Api.INPUT
            {
                type = Win32Api.INPUT_MOUSE,
                u = new Win32Api.INPUTUNION
                {
                    mi = new Win32Api.MOUSEINPUT { dwFlags = Win32Api.MOUSEEVENTF_LEFTDOWN }
                }
            },
            new Win32Api.INPUT
            {
                type = Win32Api.INPUT_MOUSE,
                u = new Win32Api.INPUTUNION
                {
                    mi = new Win32Api.MOUSEINPUT { dwFlags = Win32Api.MOUSEEVENTF_LEFTUP }
                }
            }
        };

        _ = Win32Api.SendInput((uint)inputs.Length, inputs, InputSize);
    }

    private static string TryGetProcessName(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName + ".exe";
        }
        catch
        {
            return $"PID:{pid}";
        }
    }
}
