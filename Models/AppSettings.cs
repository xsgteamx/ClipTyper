namespace ClipTyper.Models;

/// <summary>
/// 持久化用户偏好设置（仅保存非敏感配置，绝不存储任何剪贴板/密码内容）。
/// </summary>
public sealed class AppSettings
{
    public double DelaySeconds { get; set; } = 3.0;
    public TypingEngineMode EngineMode { get; set; } = TypingEngineMode.Unicode;
    public int KeyIntervalMs { get; set; } = 15;
    public bool HumanizeJitter { get; set; } = false;

    /// <summary>
    /// 始终不自动按回车，且默认去除文本中的换行符以防误触表单提交。
    /// </summary>
    public bool StripLineBreaks { get; set; } = true;
    public bool AutoClearClipboardAfterTyping { get; set; } = false;
    public bool AbortOnFocusChange { get; set; } = true;
    public bool RestoreCursorAfterAnchorClick { get; set; } = true;

    public int MaxPasswordLength { get; set; } = 256;
    public bool TopMost { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public bool DarkTheme { get; set; } = false;

    public List<SavedAnchorPreset> SavedAnchors { get; set; } = [];
}
