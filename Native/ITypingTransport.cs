using ClipTyper.Models;

namespace ClipTyper.Native;

public sealed record TypingRequest(
    string Text,
    TypingEngineMode EngineMode,
    int KeyIntervalMs,
    bool HumanizeJitter,
    bool AbortOnFocusChange,
    IntPtr ExpectedForegroundRootHwnd);

/// <summary>
/// 可扩展的模拟输入后端接口。
/// 当前由 Windows SendInput 实现，后续可无缝插拔 USB/ESP32 硬件 HID 等外部输出通道。
/// </summary>
public interface ITypingTransport
{
    string Name { get; }

    Task<TypingOutcome> TypeAsync(
        TypingRequest request,
        IProgress<(int Typed, int Total)>? progress,
        CancellationToken cancellationToken);
}
