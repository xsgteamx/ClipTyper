using System.Text.Json.Serialization;

namespace ClipTyper.Models;

public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>
/// 运行时锁定的输入锚点（包含窗口句柄、相对偏移与可选 UIA 控件信息）。
/// </summary>
public sealed class AnchorTarget
{
    [JsonIgnore]
    public IntPtr RootHwnd { get; set; }

    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;

    /// <summary>
    /// 相对目标顶层窗口左上角的物理像素偏移。
    /// </summary>
    public int RelativeX { get; set; }
    public int RelativeY { get; set; }

    /// <summary>
    /// 相对窗口宽高的比例（当目标窗口尺寸变化时用于兜底参考）。
    /// </summary>
    public double RelativeXRatio { get; set; }
    public double RelativeYRatio { get; set; }

    /// <summary>
    /// 捕获时的窗口物理像素尺寸。
    /// </summary>
    public int CapturedWindowWidth { get; set; }
    public int CapturedWindowHeight { get; set; }

    /// <summary>
    /// 捕获时的绝对物理像素坐标（仅在窗口匹配信息不足时作为参考）。
    /// </summary>
    public int ScreenX { get; set; }
    public int ScreenY { get; set; }

    /// <summary>
    /// 可选 UI Automation 控件元数据。
    /// </summary>
    public string ControlType { get; set; } = string.Empty;
    public string ControlName { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsTargetElevated { get; set; }

    public string DisplaySummary
    {
        get
        {
            var proc = string.IsNullOrWhiteSpace(ProcessName) ? "未知进程" : ProcessName;
            var ctrl = string.IsNullOrWhiteSpace(ControlType) ? string.Empty : $" · {ControlType}";
            return $"{proc}{ctrl} ({RelativeX}, {RelativeY})";
        }
    }

    public SavedAnchorPreset ToPreset() => new()
    {
        ProcessName = ProcessName,
        WindowTitleHint = WindowTitle,
        RelativeX = RelativeX,
        RelativeY = RelativeY,
        RelativeXRatio = RelativeXRatio,
        RelativeYRatio = RelativeYRatio,
        CapturedWindowWidth = CapturedWindowWidth,
        CapturedWindowHeight = CapturedWindowHeight,
        ControlType = ControlType,
        ControlName = ControlName
    };
}

/// <summary>
/// 按应用持久化的非敏感锚点坐标预设（绝不包含密码）。
/// </summary>
public sealed class SavedAnchorPreset
{
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitleHint { get; set; } = string.Empty;
    public int RelativeX { get; set; }
    public int RelativeY { get; set; }
    public double RelativeXRatio { get; set; }
    public double RelativeYRatio { get; set; }
    public int CapturedWindowWidth { get; set; }
    public int CapturedWindowHeight { get; set; }
    public string ControlType { get; set; } = string.Empty;
    public string ControlName { get; set; } = string.Empty;

    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(WindowTitleHint)
            ? $"{ProcessName} ({RelativeX}, {RelativeY})"
            : $"{ProcessName} - {Truncate(WindowTitleHint, 22)}";

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
