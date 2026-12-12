using ClipTyper.Models;
using ClipTyper.Native;

namespace ClipTyper.Services;

public sealed record TypingSessionOptions(
    string Text,
    double DelaySeconds,
    TypingEngineMode EngineMode,
    int KeyIntervalMs,
    bool HumanizeJitter,
    bool AbortOnFocusChange,
    bool AutoClearClipboard,
    AnchorMode AnchorMode,
    AnchorTarget? AnchorTarget,
    bool RestoreCursorAfterAnchorClick);

/// <summary>
/// 调度倒计时 -> 锚点聚焦 -> 模拟输入 -> 事后清理的完整状态机。
/// </summary>
public sealed class TypingOrchestrator
{
    private readonly ITypingTransport _transport;
    private readonly AnchorService _anchorService;
    private readonly ClipboardService _clipboardService;
    private CancellationTokenSource? _cts;

    public TypingPhase Phase { get; private set; } = TypingPhase.Idle;
    public bool IsBusy => Phase != TypingPhase.Idle;

    public event Action<TypingPhase, string>? PhaseChanged;
    public event Action<double>? CountdownUpdated;
    public event Action<int, int>? TypingProgressUpdated;

    public TypingOrchestrator(
        ITypingTransport transport,
        AnchorService anchorService,
        ClipboardService clipboardService)
    {
        _transport = transport;
        _anchorService = anchorService;
        _clipboardService = clipboardService;
    }

    public void CancelCurrent()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // ignore
        }
    }

    public async Task<TypingOutcome> RunAsync(TypingSessionOptions options)
    {
        if (IsBusy)
        {
            return new TypingOutcome(TypingOutcomeStatus.Failed, "当前正在执行输入任务。");
        }

        if (string.IsNullOrEmpty(options.Text))
        {
            return new TypingOutcome(TypingOutcomeStatus.AbortedClipboardEmpty, "剪贴板中无可输入的文本内容。");
        }

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            // 1. 倒计时阶段（随时检测 Esc 键取消）
            var delaySec = Math.Clamp(options.DelaySeconds, 0, 60);
            if (delaySec > 0.05)
            {
                SetPhase(TypingPhase.CountingDown, $"倒计时 {delaySec:0.0}s");
                var deadline = DateTime.UtcNow.AddSeconds(delaySec);

                while (true)
                {
                    if (ct.IsCancellationRequested || Win32Api.IsKeyDown(Win32Api.VK_ESCAPE))
                    {
                        return new TypingOutcome(TypingOutcomeStatus.CancelledByUser, "已取消倒计时。");
                    }

                    var remaining = (deadline - DateTime.UtcNow).TotalSeconds;
                    if (remaining <= 0)
                    {
                        CountdownUpdated?.Invoke(0);
                        break;
                    }

                    CountdownUpdated?.Invoke(remaining);

                    var sleepMs = (int)Math.Min(50, Math.Max(15, remaining * 1000));
                    try
                    {
                        await Task.Delay(sleepMs, ct);
                    }
                    catch (OperationCanceledException)
                    {
                        return new TypingOutcome(TypingOutcomeStatus.CancelledByUser, "已取消倒计时。");
                    }
                }
            }

            // 2. 锚点定位阶段（若启用了锚点模式）
            var expectedRootHwnd = IntPtr.Zero;
            if (options.AnchorMode == AnchorMode.PinnedAnchor && options.AnchorTarget != null)
            {
                SetPhase(TypingPhase.FocusingAnchor, $"正在定位锚点：{options.AnchorTarget.ProcessName}");
                var focusResult = await _anchorService.FocusAnchorAsync(
                    options.AnchorTarget,
                    options.RestoreCursorAfterAnchorClick,
                    ct);

                if (!focusResult.Success)
                {
                    return new TypingOutcome(TypingOutcomeStatus.AbortedAnchorMissing, focusResult.ErrorMessage);
                }

                expectedRootHwnd = focusResult.ActivatedRootHwnd;
            }
            else
            {
                // 当前焦点模式：锁定此刻的前台窗口句柄作为熔断基准
                expectedRootHwnd = Win32Api.GetForegroundRootWindow();
            }

            // 3. 模拟键盘输入阶段（在后台线程运行，避免阻塞 WPF UI 渲染悬浮窗进度）
            SetPhase(TypingPhase.Typing, $"正在输入 (0/{options.Text.Length})...");

            var progress = new Progress<(int Typed, int Total)>(p =>
            {
                TypingProgressUpdated?.Invoke(p.Typed, p.Total);
            });

            var request = new TypingRequest(
                Text: options.Text,
                EngineMode: options.EngineMode,
                KeyIntervalMs: options.KeyIntervalMs,
                HumanizeJitter: options.HumanizeJitter,
                AbortOnFocusChange: options.AbortOnFocusChange,
                ExpectedForegroundRootHwnd: expectedRootHwnd);

            var outcome = await Task.Run(() => _transport.TypeAsync(request, progress, ct), ct);

            // 4. 成功后可选自动清空剪贴板（需要回到 STA UI 线程执行）
            if (outcome.Status == TypingOutcomeStatus.Success && options.AutoClearClipboard)
            {
                _clipboardService.ClearSafely();
            }

            return outcome;
        }
        catch (OperationCanceledException)
        {
            return new TypingOutcome(TypingOutcomeStatus.CancelledByUser, "已取消输入。");
        }
        finally
        {
            SetPhase(TypingPhase.Idle, "就绪");
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void SetPhase(TypingPhase phase, string message)
    {
        Phase = phase;
        PhaseChanged?.Invoke(phase, message);
    }
}
