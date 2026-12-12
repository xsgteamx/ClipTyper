using System.Runtime.InteropServices;
using ClipTyper.Models;

namespace ClipTyper.Native;

/// <summary>
/// 基于 Windows SendInput 的双模式（Unicode / ScanCode）模拟键盘输入引擎。
/// 严格只输入文本内容，绝不主动发送回车键。
/// </summary>
public sealed class SendInputTransport : ITypingTransport
{
    private static readonly int InputSize = Marshal.SizeOf<Win32Api.INPUT>();

    public string Name => "Windows SendInput";

    public async Task<TypingOutcome> TypeAsync(
        TypingRequest request,
        IProgress<(int Typed, int Total)>? progress,
        CancellationToken cancellationToken)
    {
        var text = request.Text;
        if (string.IsNullOrEmpty(text))
        {
            return new TypingOutcome(TypingOutcomeStatus.AbortedClipboardEmpty, "剪贴板无可输入文本。");
        }

        // 等待物理修饰键（如全局热键残留的 Ctrl/Alt/Shift/Win）释放，防止误触发目标软件快捷键
        if (!await WaitForModifiersReleasedAsync(650, cancellationToken))
        {
            return new TypingOutcome(TypingOutcomeStatus.CancelledByUser, "已取消输入。");
        }

        // 锁定输入起始时的前台顶层窗口，用于输入期间的“焦点突变熔断”检测
        var lockedRootHwnd = request.ExpectedForegroundRootHwnd != IntPtr.Zero
            ? request.ExpectedForegroundRootHwnd
            : Win32Api.GetForegroundRootWindow();

        var fgHwnd = Win32Api.GetForegroundWindow();
        var fgThread = fgHwnd != IntPtr.Zero ? Win32Api.GetWindowThreadProcessId(fgHwnd, out _) : 0;
        var keyboardLayout = Win32Api.GetKeyboardLayout(fgThread);

        var baseInterval = Math.Clamp(request.KeyIntervalMs, 0, 500);
        var total = text.Length;

        for (var i = 0; i < total; i++)
        {
            if (cancellationToken.IsCancellationRequested || Win32Api.IsKeyDown(Win32Api.VK_ESCAPE))
            {
                return new TypingOutcome(
                    TypingOutcomeStatus.CancelledByUser,
                    $"已按 Esc 中止（已输入 {i}/{total} 字符）。",
                    i,
                    total);
            }

            if (request.AbortOnFocusChange && lockedRootHwnd != IntPtr.Zero)
            {
                var currentRoot = Win32Api.GetForegroundRootWindow();
                if (currentRoot != IntPtr.Zero && currentRoot != lockedRootHwnd)
                {
                    return new TypingOutcome(
                        TypingOutcomeStatus.AbortedFocusChanged,
                        $"检测到前台窗口变化，已在第 {i}/{total} 字符处安全熔断！",
                        i,
                        total);
                }
            }

            var ch = text[i];

            // 安全底线：绝不主动发送回车或换行
            if (ch == '\r' || ch == '\n')
            {
                continue;
            }

            var ok = request.EngineMode == TypingEngineMode.Unicode
                ? SendUnicodeChar(ch)
                : SendScanCodeChar(ch, keyboardLayout);

            if (!ok)
            {
                var err = Marshal.GetLastWin32Error();
                return new TypingOutcome(
                    TypingOutcomeStatus.Failed,
                    $"SendInput 发送失败（错误码 {err}）。若目标为管理员权限窗口，请点击顶部「提权」后重试。",
                    i,
                    total);
            }

            progress?.Report((i + 1, total));

            if (i < total - 1)
            {
                var delay = ComputeStepDelayMs(baseInterval, request.HumanizeJitter);
                if (delay > 0)
                {
                    try
                    {
                        await Task.Delay(delay, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return new TypingOutcome(
                            TypingOutcomeStatus.CancelledByUser,
                            $"已中止输入（已输入 {i + 1}/{total} 字符）。",
                            i + 1,
                            total);
                    }
                }
            }
        }

        return new TypingOutcome(
            TypingOutcomeStatus.Success,
            $"输入完成，共输入 {total} 个字符。",
            total,
            total);
    }

    private static int ComputeStepDelayMs(int baseInterval, bool humanizeJitter)
    {
        if (!humanizeJitter) return baseInterval;
        var min = Math.Max(4, baseInterval - Math.Max(4, baseInterval / 3));
        var max = Math.Max(min + 12, baseInterval + Math.Max(10, baseInterval / 2));
        return Random.Shared.Next(min, max + 1);
    }

    private static async Task<bool> WaitForModifiersReleasedAsync(int maxWaitMs, CancellationToken ct)
    {
        var waited = 0;
        const int step = 15;
        while (waited < maxWaitMs)
        {
            if (ct.IsCancellationRequested || Win32Api.IsKeyDown(Win32Api.VK_ESCAPE))
            {
                return false;
            }

            var anyModifierDown =
                Win32Api.IsKeyDown(Win32Api.VK_CONTROL) ||
                Win32Api.IsKeyDown(Win32Api.VK_MENU) ||
                Win32Api.IsKeyDown(Win32Api.VK_SHIFT) ||
                Win32Api.IsKeyDown(Win32Api.VK_LWIN) ||
                Win32Api.IsKeyDown(Win32Api.VK_RWIN);

            if (!anyModifierDown)
            {
                return true;
            }

            try
            {
                await Task.Delay(step, ct);
            }
            catch (OperationCanceledException)
            {
                return false;
            }

            waited += step;
        }

        return !ct.IsCancellationRequested && !Win32Api.IsKeyDown(Win32Api.VK_ESCAPE);
    }

    private static bool SendUnicodeChar(char ch)
    {
        var inputs = new[]
        {
            CreateUnicodeKeyInput(ch, keyUp: false),
            CreateUnicodeKeyInput(ch, keyUp: true)
        };

        var sent = Win32Api.SendInput((uint)inputs.Length, inputs, InputSize);
        return sent == inputs.Length;
    }

    private static bool SendScanCodeChar(char ch, IntPtr hkl)
    {
        var vkAndShift = Win32Api.VkKeyScanExW(ch, hkl);
        if (vkAndShift == -1)
        {
            // 当前键盘布局无法直接映射的字符，降级走 Unicode 发送
            return SendUnicodeChar(ch);
        }

        var vk = (byte)(vkAndShift & 0xFF);
        var shiftState = (byte)((vkAndShift >> 8) & 0xFF);
        var needShift = (shiftState & 0x01) != 0;
        var needCtrl = (shiftState & 0x02) != 0;
        var needAlt = (shiftState & 0x04) != 0;

        // 若目标处于 CapsLock 开启状态，对英文字母自动反转 Shift 以确保大小写完全一致
        if (char.IsAsciiLetter(ch) && Win32Api.IsCapsLockOn())
        {
            needShift = !needShift;
        }

        var scanCode = Win32Api.MapVirtualKeyExW(vk, Win32Api.MAPVK_VK_TO_VSC, hkl);
        if (scanCode == 0)
        {
            return SendUnicodeChar(ch);
        }

        var list = new List<Win32Api.INPUT>(8);

        if (needCtrl) list.Add(CreateScanCodeInput(Win32Api.VK_LCONTROL, hkl, keyUp: false));
        if (needAlt) list.Add(CreateScanCodeInput(Win32Api.VK_LMENU, hkl, keyUp: false));
        if (needShift) list.Add(CreateScanCodeInput(Win32Api.VK_LSHIFT, hkl, keyUp: false));

        var ext = (scanCode & 0xFF00) == 0xE000;
        var sc = (ushort)(scanCode & 0xFF);
        list.Add(CreateRawScanInput(sc, ext, keyUp: false));
        list.Add(CreateRawScanInput(sc, ext, keyUp: true));

        if (needShift) list.Add(CreateScanCodeInput(Win32Api.VK_LSHIFT, hkl, keyUp: true));
        if (needAlt) list.Add(CreateScanCodeInput(Win32Api.VK_LMENU, hkl, keyUp: true));
        if (needCtrl) list.Add(CreateScanCodeInput(Win32Api.VK_LCONTROL, hkl, keyUp: true));

        var arr = list.ToArray();
        var sent = Win32Api.SendInput((uint)arr.Length, arr, InputSize);
        return sent == arr.Length;
    }

    private static Win32Api.INPUT CreateUnicodeKeyInput(char ch, bool keyUp)
    {
        return new Win32Api.INPUT
        {
            type = Win32Api.INPUT_KEYBOARD,
            u = new Win32Api.INPUTUNION
            {
                ki = new Win32Api.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = ch,
                    dwFlags = Win32Api.KEYEVENTF_UNICODE | (keyUp ? Win32Api.KEYEVENTF_KEYUP : 0),
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }

    private static Win32Api.INPUT CreateScanCodeInput(ushort vk, IntPtr hkl, bool keyUp)
    {
        var sc = (ushort)(Win32Api.MapVirtualKeyExW(vk, Win32Api.MAPVK_VK_TO_VSC, hkl) & 0xFF);
        return CreateRawScanInput(sc, extended: false, keyUp: keyUp);
    }

    private static Win32Api.INPUT CreateRawScanInput(ushort scanCode, bool extended, bool keyUp)
    {
        var flags = Win32Api.KEYEVENTF_SCANCODE;
        if (extended) flags |= Win32Api.KEYEVENTF_EXTENDEDKEY;
        if (keyUp) flags |= Win32Api.KEYEVENTF_KEYUP;

        return new Win32Api.INPUT
        {
            type = Win32Api.INPUT_KEYBOARD,
            u = new Win32Api.INPUTUNION
            {
                ki = new Win32Api.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = scanCode,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }
}
