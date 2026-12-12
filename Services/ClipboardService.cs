using System.Runtime.InteropServices;
using System.Windows;

namespace ClipTyper.Services;

public sealed record ClipboardSnapshot(
    bool HasText,
    string SanitizedText,
    int RawLength,
    int StrippedLineBreakCount)
{
    public int Length => SanitizedText.Length;

    public string MaskedPreview
    {
        get
        {
            if (!HasText || Length == 0) return "（剪贴板无文本）";
            var dots = Math.Min(Length, 20);
            return new string('●', dots) + (Length > 20 ? "…" : string.Empty);
        }
    }
}

/// <summary>
/// 剪贴板安全读取、脱敏、去换行（防误触回车）与清空服务。
/// 绝不将剪贴板内容写入任何磁盘文件或日志。
/// </summary>
public sealed class ClipboardService
{
    public ClipboardSnapshot ReadSnapshot(bool stripLineBreaks)
    {
        var raw = TryGetClipboardTextWithRetry();
        if (string.IsNullOrEmpty(raw))
        {
            return new ClipboardSnapshot(false, string.Empty, 0, 0);
        }

        if (!stripLineBreaks)
        {
            // 即使关闭 stripLineBreaks，也不允许保留回车换行用于提交，仍统计但不自动按回车
            var noCrLf = raw.Replace("\r", string.Empty).Replace("\n", string.Empty);
            return new ClipboardSnapshot(true, noCrLf, raw.Length, raw.Length - noCrLf.Length);
        }

        var cleaned = raw.Replace("\r", string.Empty).Replace("\n", string.Empty);
        var stripped = raw.Length - cleaned.Length;
        return new ClipboardSnapshot(cleaned.Length > 0, cleaned, raw.Length, stripped);
    }

    public bool ClearSafely()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                System.Windows.Clipboard.Clear();
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    private static string TryGetClipboardTextWithRetry()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (!System.Windows.Clipboard.ContainsText(System.Windows.TextDataFormat.UnicodeText) &&
                    !System.Windows.Clipboard.ContainsText())
                {
                    return string.Empty;
                }

                return System.Windows.Clipboard.GetText(System.Windows.TextDataFormat.UnicodeText);
            }
            catch (COMException)
            {
                // Windows 剪贴板被其他程序短暂占用时重试
                Thread.Sleep(25);
            }
            catch
            {
                return string.Empty;
            }
        }

        return string.Empty;
    }
}
