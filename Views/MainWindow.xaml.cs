using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClipTyper.Models;
using ClipTyper.Native;
using ClipTyper.Services;

namespace ClipTyper.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly ClipboardService _clipboardService = new();
    private readonly AnchorService _anchorService = new();
    private readonly GlobalHotkeyService _hotkeyService = new();
    private readonly TypingOrchestrator _orchestrator;
    private readonly TrayService _trayService = new();
    private readonly OverlayWindow _overlayWindow = new();
    private readonly HighlightOverlayWindow _highlightWindow = new();

    private readonly CliStartupOptions _cliOptions;
    private AppSettings _settings;
    private string _currentInputText = string.Empty;
    private int _lastStrippedLineBreaks;
    private bool _isManualInputMode;
    private bool _isPlainTextVisible;
    private bool _isSyncingInputControls;
    private bool _isSettingsTabActive;
    private AnchorMode _anchorMode = AnchorMode.CurrentFocus;
    private AnchorTarget? _currentAnchor;

    private bool _isInitializing = true;
    private bool _isPickingAnchor;
    private bool _isExplicitExit;
    private bool _shownTrayBalloonOnce;
    private long _lastDragProbeTick;

    public MainWindow(CliStartupOptions cliOptions)
    {
        _cliOptions = cliOptions;
        _settings = _settingsService.Load();
        _orchestrator = new TypingOrchestrator(new SendInputTransport(), _anchorService, _clipboardService);

        InitializeComponent();
        ApplyCliOverrides();
        ApplyTheme(_settings.DarkTheme);
        ApplySettingsToUi();
        WireOrchestratorEvents();
        WireTrayEvents();
        RefreshElevationUi();
        SyncFromClipboard(forceOverrideManual: true);
        RefreshAnchorUi();
        RefreshSavedPresetsUi();
        SwitchTab(settingsTab: false);

        _isInitializing = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32Api.SetTitleBarDarkMode(hwnd, _settings.DarkTheme);

        _hotkeyService.Attach(hwnd);
        _hotkeyService.TypeHotkeyPressed += () => Dispatcher.InvokeAsync(HandleTriggerOrCancel);
        _hotkeyService.PinAnchorHotkeyPressed += () => Dispatcher.InvokeAsync(PinAnchorAtCurrentCursor);
        _hotkeyService.ClipboardChanged += () => Dispatcher.InvokeAsync(() => SyncFromClipboard(forceOverrideManual: false));

        UpdateHotkeyStatusText();
        SyncFromClipboard(forceOverrideManual: false);

        if (_cliOptions.TriggerImmediately)
        {
            Dispatcher.InvokeAsync(HandleTriggerOrCancel);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExplicitExit && _settings.MinimizeToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        CleanupResources();
        base.OnClosing(e);
    }

    public void HideToTray()
    {
        Hide();
        if (!_shownTrayBalloonOnce)
        {
            _shownTrayBalloonOnce = true;
            _trayService.ShowBalloon(
                "ClipTyper 已最小化到托盘",
                "可随时按 Ctrl+Alt+V 延迟输入，或按 Ctrl+Alt+A 锁定锚点。");
        }
    }

    private void ApplyCliOverrides()
    {
        if (_cliOptions.DelaySeconds.HasValue)
        {
            _settings.DelaySeconds = _cliOptions.DelaySeconds.Value;
        }

        if (_cliOptions.AutoClearClipboard.HasValue)
        {
            _settings.AutoClearClipboardAfterTyping = _cliOptions.AutoClearClipboard.Value;
        }
    }

    private void ApplyTheme(bool dark)
    {
        var res = System.Windows.Application.Current.Resources;

        void SetBrush(string key, string hex) =>
            res[key] = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

        if (dark)
        {
            SetBrush("BgMain", "#18181B");
            SetBrush("BgSurface", "#202024");
            SetBrush("BgSurface2", "#27272C");
            SetBrush("BorderSubtle", "#2E2E35");
            SetBrush("BorderStrong", "#3F3F48");
            SetBrush("TextPrimary", "#F4F4F5");
            SetBrush("TextSecondary", "#A1A1AA");
            SetBrush("TextMuted", "#71717A");
            SetBrush("AccentPrimary", "#2563EB");
            SetBrush("AccentPrimaryHover", "#3B82F6");
            SetBrush("AccentSoft", "#243B82F6");
            SetBrush("AccentGreen", "#10B981");
            SetBrush("AccentGreenSoft", "#1E10B981");
            SetBrush("AccentAmber", "#F59E0B");
            SetBrush("AccentRed", "#EF4444");
            SetBrush("WarningBg", "#291F0B");
            SetBrush("WarningBorder", "#D97706");
            SetBrush("WarningText", "#FCD34D");
        }
        else
        {
            SetBrush("BgMain", "#F6F7F9");
            SetBrush("BgSurface", "#FFFFFF");
            SetBrush("BgSurface2", "#ECEFF4");
            SetBrush("BorderSubtle", "#E2E5EC");
            SetBrush("BorderStrong", "#CBD2DF");
            SetBrush("TextPrimary", "#111827");
            SetBrush("TextSecondary", "#525B6B");
            SetBrush("TextMuted", "#8C95A6");
            SetBrush("AccentPrimary", "#2563EB");
            SetBrush("AccentPrimaryHover", "#1D4ED8");
            SetBrush("AccentSoft", "#EFF6FF");
            SetBrush("AccentGreen", "#059669");
            SetBrush("AccentGreenSoft", "#ECFDF5");
            SetBrush("AccentAmber", "#D97706");
            SetBrush("AccentRed", "#DC2626");
            SetBrush("WarningBg", "#FFFBEB");
            SetBrush("WarningBorder", "#F59E0B");
            SetBrush("WarningText", "#B45309");
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32Api.SetTitleBarDarkMode(hwnd, dark);
        }

        RefreshSegmentHighlights();
        UpdateTopMostAppearance();
        RefreshElevationUi();
        UpdateInputStatusUi();
    }

    private void ApplySettingsToUi()
    {
        DelaySecondsTextBox.Text = _settings.DelaySeconds.ToString("0.#", CultureInfo.InvariantCulture);
        IntervalMsTextBox.Text = _settings.KeyIntervalMs.ToString(CultureInfo.InvariantCulture);
        AbortOnFocusChangeCheck.IsChecked = _settings.AbortOnFocusChange;
        HumanizeJitterCheck.IsChecked = _settings.HumanizeJitter;
        AutoClearClipboardCheck.IsChecked = _settings.AutoClearClipboardAfterTyping;
        RestoreCursorCheck.IsChecked = _settings.RestoreCursorAfterAnchorClick;
        MinimizeToTrayCheck.IsChecked = _settings.MinimizeToTray;
        Topmost = _settings.TopMost;

        UpdateTopMostAppearance();
        RefreshSegmentHighlights();
        UpdateStartButtonText();
    }

    private void StyleSegment(System.Windows.Controls.Button button, bool active)
    {
        if (active)
        {
            button.Background = (System.Windows.Media.Brush)FindResource("BgSurface");
            button.Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary");
        }
        else
        {
            button.Background = System.Windows.Media.Brushes.Transparent;
            button.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary");
        }
    }

    private void RefreshSegmentHighlights()
    {
        StyleSegment(TabInputButton, !_isSettingsTabActive);
        StyleSegment(TabSettingsButton, _isSettingsTabActive);

        StyleSegment(ModeFocusButton, _anchorMode == AnchorMode.CurrentFocus);
        StyleSegment(ModeAnchorButton, _anchorMode == AnchorMode.PinnedAnchor);

        var delay = ParseDelaySeconds();
        StyleSegment(DelayChip0, Math.Abs(delay - 0) < 0.01);
        StyleSegment(DelayChip2, Math.Abs(delay - 2) < 0.01);
        StyleSegment(DelayChip3, Math.Abs(delay - 3) < 0.01);
        StyleSegment(DelayChip5, Math.Abs(delay - 5) < 0.01);

        StyleSegment(ThemeLightButton, !_settings.DarkTheme);
        StyleSegment(ThemeDarkButton, _settings.DarkTheme);

        StyleSegment(EngineUnicodeButton, _settings.EngineMode == TypingEngineMode.Unicode);
        StyleSegment(EngineScanCodeButton, _settings.EngineMode == TypingEngineMode.ScanCode);

        var ms = ParseIntervalMs();
        StyleSegment(MsChip0, ms == 0);
        StyleSegment(MsChip15, ms == 15);
        StyleSegment(MsChip40, ms == 40);
    }

    private void SwitchTab(bool settingsTab)
    {
        _isSettingsTabActive = settingsTab;
        InputView.Visibility = settingsTab ? Visibility.Collapsed : Visibility.Visible;
        SettingsView.Visibility = settingsTab ? Visibility.Visible : Visibility.Collapsed;
        RefreshSegmentHighlights();
    }

    private void WireOrchestratorEvents()
    {
        _orchestrator.PhaseChanged += (phase, message) =>
        {
            Dispatcher.Invoke(() =>
            {
                if (phase == TypingPhase.Idle)
                {
                    StartStopButton.ClearValue(BackgroundProperty);
                    StartStopShortcutHint.Visibility = Visibility.Visible;
                    UpdateStartButtonText();
                }
                else
                {
                    StartStopButton.Background = (System.Windows.Media.Brush)FindResource("AccentRed");
                    StartStopLabel.Text = "取消当前任务";
                    StartStopShortcutHint.Text = "Esc";
                    StartStopShortcutHint.Visibility = Visibility.Visible;
                }

                if (phase == TypingPhase.FocusingAnchor)
                {
                    _overlayWindow.ShowStatus(
                        message,
                        "正在激活并聚焦目标输入框...",
                        System.Windows.Media.Color.FromRgb(59, 130, 246));
                }
            });
        };

        _orchestrator.CountdownUpdated += remaining =>
        {
            Dispatcher.Invoke(() =>
            {
                var sub = "按 Esc 随时取消";
                if (_settings.EngineMode == TypingEngineMode.ScanCode && Win32Api.IsCapsLockOn())
                {
                    sub = "CapsLock 已开启（ScanCode 模式自动补偿） · Esc 取消";
                }
                else if (_anchorMode == AnchorMode.PinnedAnchor && _currentAnchor != null)
                {
                    sub = $"将定位至 {_currentAnchor.ProcessName} · Esc 取消";
                }
                else
                {
                    sub = "请将光标放在目标输入框内 · Esc 取消";
                }

                var total = Math.Max(0.1, _settings.DelaySeconds);
                var pct = (1.0 - Math.Clamp(remaining / total, 0, 1)) * 100.0;

                _overlayWindow.ShowStatus(
                    $"{remaining:0.1}s 后输入（{_currentInputText.Length} 字符）",
                    sub,
                    System.Windows.Media.Color.FromRgb(59, 130, 246),
                    progressPercent: pct);
            });
        };

        _orchestrator.TypingProgressUpdated += (typed, total) =>
        {
            Dispatcher.Invoke(() =>
            {
                var pct = total > 0 ? typed * 100.0 / total : 100.0;
                _overlayWindow.ShowStatus(
                    $"正在输入（{typed}/{total}）",
                    _settings.AbortOnFocusChange ? "焦点保护开启 · Esc 中止" : "Esc 紧急中止",
                    System.Windows.Media.Color.FromRgb(16, 185, 129),
                    progressPercent: pct);
            });
        };
    }

    private void WireTrayEvents()
    {
        _trayService.ShowWindowRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _trayService.TriggerTypeRequested += () => Dispatcher.InvokeAsync(HandleTriggerOrCancel);
        _trayService.ExitRequested += () => Dispatcher.Invoke(() =>
        {
            _isExplicitExit = true;
            Close();
        });
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
    }

    private void RefreshElevationUi()
    {
        var isAdmin = ElevationService.IsCurrentProcessAdmin();
        if (isAdmin)
        {
            ElevateButton.Background = (System.Windows.Media.Brush)FindResource("AccentGreenSoft");
            ShieldIconPath.Stroke = (System.Windows.Media.Brush)FindResource("AccentGreen");
            ElevateButton.ToolTip = "当前已以管理员身份运行";
        }
        else
        {
            ElevateButton.Background = System.Windows.Media.Brushes.Transparent;
            ShieldIconPath.Stroke = (System.Windows.Media.Brush)FindResource("TextSecondary");
            ElevateButton.ToolTip = "以管理员身份重启（支持向管理员权限窗口输入）";
        }
    }

    private void UpdateTopMostAppearance()
    {
        if (Topmost)
        {
            TopMostButton.Background = (System.Windows.Media.Brush)FindResource("AccentSoft");
            PinIconPath.Stroke = (System.Windows.Media.Brush)FindResource("AccentPrimary");
            TopMostButton.ToolTip = "已置顶（点击取消置顶）";
        }
        else
        {
            TopMostButton.Background = System.Windows.Media.Brushes.Transparent;
            PinIconPath.Stroke = (System.Windows.Media.Brush)FindResource("TextSecondary");
            TopMostButton.ToolTip = "窗口置顶";
        }
    }

    private void UpdateHotkeyStatusText()
    {
        if (_hotkeyService.TypeHotkeyRegistered && _hotkeyService.AnchorHotkeyRegistered)
        {
            HotkeyInfoText.Text = "全局热键：Ctrl+Alt+V 输入  ·  Ctrl+Alt+A 锁定锚点  ·  Esc 中止";
            HotkeyInfoText.Foreground = (System.Windows.Media.Brush)FindResource("TextMuted");
        }
        else
        {
            var missing = new List<string>();
            if (!_hotkeyService.TypeHotkeyRegistered) missing.Add("Ctrl+Alt+V");
            if (!_hotkeyService.AnchorHotkeyRegistered) missing.Add("Ctrl+Alt+A");
            HotkeyInfoText.Text = $"热键 {string.Join(" / ", missing)} 被其他软件占用，可直接在界面点击触发";
            HotkeyInfoText.Foreground = (System.Windows.Media.Brush)FindResource("AccentAmber");
        }
    }

    private void SyncFromClipboard(bool forceOverrideManual)
    {
        if (_isManualInputMode && !forceOverrideManual)
        {
            return;
        }

        var snapshot = _clipboardService.ReadSnapshot(_settings.StripLineBreaks);
        _isManualInputMode = false;
        _currentInputText = snapshot.HasText ? snapshot.SanitizedText : string.Empty;
        _lastStrippedLineBreaks = snapshot.StrippedLineBreakCount;
        SetInputControlsText(_currentInputText);
        UpdateInputStatusUi();
    }

    private void SetInputControlsText(string text)
    {
        _isSyncingInputControls = true;
        try
        {
            if (MaskedPasswordInput.Password != text)
            {
                MaskedPasswordInput.Password = text;
            }
            if (PlainPasswordInput.Text != text)
            {
                PlainPasswordInput.Text = text;
            }
        }
        finally
        {
            _isSyncingInputControls = false;
        }
    }

    private void UpdateInputStatusUi()
    {
        var len = _currentInputText.Length;
        InputPlaceholderText.Visibility = len == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (len == 0)
        {
            SourceStatusDot.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
            SourceStatusText.Text = "等待输入或复制";
            SourceStatusText.ToolTip = null;
            InputHintText.Visibility = Visibility.Collapsed;
            return;
        }

        var isTooLong = len > _settings.MaxPasswordLength;
        if (isTooLong)
        {
            SourceStatusDot.Fill = (System.Windows.Media.Brush)FindResource("AccentAmber");
        }
        else if (_isManualInputMode)
        {
            SourceStatusDot.Fill = (System.Windows.Media.Brush)FindResource("AccentPrimary");
        }
        else
        {
            SourceStatusDot.Fill = (System.Windows.Media.Brush)FindResource("AccentGreen");
        }

        SourceStatusText.Text = _isManualInputMode
            ? $"手动内容 · {len} 字符"
            : $"剪贴板 · {len} 字符";
        SourceStatusText.ToolTip = _isManualInputMode
            ? "已锁定手动编辑内容，不会被外部剪贴板覆盖；点击「同步剪贴板」可恢复跟随"
            : "当前自动跟随系统剪贴板；直接编辑或粘贴即可切换为手动内容";

        var hints = new List<string>();
        if (_lastStrippedLineBreaks > 0)
        {
            hints.Add($"已过滤 {_lastStrippedLineBreaks} 个换行符，防止误触回车");
        }
        if (isTooLong)
        {
            hints.Add($"超过 {_settings.MaxPasswordLength} 字符安全阈值，触发前将二次确认");
        }

        if (hints.Count > 0)
        {
            InputHintText.Text = string.Join("；", hints);
            InputHintText.Visibility = Visibility.Visible;
        }
        else
        {
            InputHintText.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplyManualEdit(string rawText)
    {
        var cleaned = rawText.Replace("\r", string.Empty).Replace("\n", string.Empty);
        _lastStrippedLineBreaks = rawText.Length - cleaned.Length;
        _currentInputText = cleaned;
        _isManualInputMode = cleaned.Length > 0;

        SetInputControlsText(cleaned);
        if (cleaned != rawText && _isPlainTextVisible)
        {
            PlainPasswordInput.CaretIndex = cleaned.Length;
        }

        UpdateInputStatusUi();
    }

    private void RefreshAnchorUi()
    {
        RefreshSegmentHighlights();

        var showBar = _anchorMode == AnchorMode.PinnedAnchor;
        AnchorInfoBar.Visibility = showBar ? Visibility.Visible : Visibility.Collapsed;

        if (!showBar)
        {
            ElevationWarningBar.Visibility = Visibility.Collapsed;
            return;
        }

        if (_currentAnchor == null)
        {
            AnchorBarDot.Fill = (System.Windows.Media.Brush)FindResource("TextMuted");
            AnchorBarText.Text = "按住上方「拾取」拖到输入框，或按 Ctrl+Alt+A";
            AnchorBarText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary");
            AnchorActionIcons.Visibility = Visibility.Collapsed;
            ElevationWarningBar.Visibility = Visibility.Collapsed;
            return;
        }

        AnchorBarDot.Fill = (System.Windows.Media.Brush)FindResource("AccentPrimary");
        AnchorBarText.Text = _currentAnchor.DisplaySummary;
        AnchorBarText.Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary");
        AnchorBarText.ToolTip = string.IsNullOrWhiteSpace(_currentAnchor.WindowTitle)
            ? _currentAnchor.DisplaySummary
            : $"{_currentAnchor.WindowTitle} — {_currentAnchor.DisplaySummary}";
        AnchorActionIcons.Visibility = Visibility.Visible;

        var showElevWarn = _currentAnchor.IsTargetElevated && !ElevationService.IsCurrentProcessAdmin();
        ElevationWarningBar.Visibility = showElevWarn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshSavedPresetsUi()
    {
        SavedPresetsSection.Visibility = _settings.SavedAnchors.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        SavedPresetsList.ItemsSource = null;
        SavedPresetsList.ItemsSource = _settings.SavedAnchors;
    }

    private void UpdateStartButtonText()
    {
        if (_orchestrator.IsBusy) return;
        var sec = ParseDelaySeconds();
        StartStopLabel.Text = sec <= 0.05
            ? "立即模拟输入"
            : $"开始倒计时输入 ({sec:0.#}s)";
        StartStopShortcutHint.Text = "Ctrl+Alt+V";
    }

    private double ParseDelaySeconds()
    {
        if (double.TryParse(DelaySecondsTextBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
        {
            return Math.Clamp(val, 0, 60);
        }
        return _settings.DelaySeconds;
    }

    private int ParseIntervalMs()
    {
        if (int.TryParse(IntervalMsTextBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var val))
        {
            return Math.Clamp(val, 0, 500);
        }
        return _settings.KeyIntervalMs;
    }

    private void SaveCurrentSettings()
    {
        if (_isInitializing) return;
        _settings.DelaySeconds = ParseDelaySeconds();
        _settings.KeyIntervalMs = ParseIntervalMs();
        _settings.AbortOnFocusChange = AbortOnFocusChangeCheck.IsChecked == true;
        _settings.HumanizeJitter = HumanizeJitterCheck.IsChecked == true;
        _settings.AutoClearClipboardAfterTyping = AutoClearClipboardCheck.IsChecked == true;
        _settings.RestoreCursorAfterAnchorClick = RestoreCursorCheck.IsChecked == true;
        _settings.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
        _settings.TopMost = Topmost;
        _settingsService.Save(_settings);
    }

    private async Task HandleTriggerOrCancel()
    {
        if (_orchestrator.IsBusy)
        {
            _orchestrator.CancelCurrent();
            return;
        }

        SaveCurrentSettings();
        if (!_isManualInputMode)
        {
            SyncFromClipboard(forceOverrideManual: false);
        }

        if (string.IsNullOrEmpty(_currentInputText))
        {
            SetFooterStatus("无待输入内容，请先复制密码或直接输入。", isError: true);
            _overlayWindow.ShowStatus(
                "无待输入内容",
                "请先复制密码或在输入框手动输入",
                System.Windows.Media.Color.FromRgb(245, 158, 11),
                autoHideMs: 2000);
            return;
        }

        if (_currentInputText.Length > _settings.MaxPasswordLength)
        {
            var confirm = System.Windows.MessageBox.Show(
                $"当前待输入文本长达 {_currentInputText.Length} 个字符（超过安全阈值 {_settings.MaxPasswordLength}）。\n\n确认要模拟键盘逐字输入这段内容吗？",
                "ClipTyper 安全确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm != MessageBoxResult.Yes)
            {
                SetFooterStatus("已取消长文本输入。");
                return;
            }
        }

        if (_anchorMode == AnchorMode.PinnedAnchor && _currentAnchor == null)
        {
            SetFooterStatus("请先按住「拾取」拖到输入框，或按 Ctrl+Alt+A 锁定锚点。", isError: true);
            return;
        }

        var session = new TypingSessionOptions(
            Text: _currentInputText,
            DelaySeconds: _settings.DelaySeconds,
            EngineMode: _settings.EngineMode,
            KeyIntervalMs: _settings.KeyIntervalMs,
            HumanizeJitter: _settings.HumanizeJitter,
            AbortOnFocusChange: _settings.AbortOnFocusChange,
            AutoClearClipboard: _settings.AutoClearClipboardAfterTyping,
            AnchorMode: _anchorMode,
            AnchorTarget: _currentAnchor,
            RestoreCursorAfterAnchorClick: _settings.RestoreCursorAfterAnchorClick);

        var outcome = await _orchestrator.RunAsync(session);

        if (outcome.Status == TypingOutcomeStatus.Success && _settings.AutoClearClipboardAfterTyping)
        {
            _isManualInputMode = false;
            _currentInputText = string.Empty;
            _lastStrippedLineBreaks = 0;
            SetInputControlsText(string.Empty);
            UpdateInputStatusUi();
        }
        else if (!_isManualInputMode)
        {
            SyncFromClipboard(forceOverrideManual: false);
        }

        switch (outcome.Status)
        {
            case TypingOutcomeStatus.Success:
                var clearNote = _settings.AutoClearClipboardAfterTyping ? " · 已自动清空" : string.Empty;
                SetFooterStatus($"输入完成（{outcome.TypedCount} 字符{clearNote}）");
                _overlayWindow.ShowStatus(
                    $"输入完成（{outcome.TypedCount} 字符）",
                    _settings.AutoClearClipboardAfterTyping ? "已自动清空内容" : "未自动按回车",
                    System.Windows.Media.Color.FromRgb(16, 185, 129),
                    autoHideMs: 1600);
                break;

            case TypingOutcomeStatus.CancelledByUser:
                SetFooterStatus(outcome.Message);
                _overlayWindow.ShowStatus(
                    "已中止输入",
                    outcome.Message,
                    System.Windows.Media.Color.FromRgb(161, 161, 170),
                    autoHideMs: 1500);
                break;

            case TypingOutcomeStatus.AbortedFocusChanged:
                SetFooterStatus(outcome.Message, isError: true);
                _overlayWindow.ShowStatus(
                    "前台窗口变化 · 已熔断",
                    outcome.Message,
                    System.Windows.Media.Color.FromRgb(239, 68, 68),
                    autoHideMs: 3000);
                break;

            default:
                SetFooterStatus(outcome.Message, isError: true);
                _overlayWindow.ShowStatus(
                    "输入未完成",
                    outcome.Message,
                    System.Windows.Media.Color.FromRgb(239, 68, 68),
                    autoHideMs: 2800);
                break;
        }
    }

    private void PinAnchorAtCurrentCursor()
    {
        if (!Win32Api.GetCursorPos(out var pt)) return;

        var probe = _anchorService.ProbeAtScreenPoint(pt.X, pt.Y, includeUia: true);
        if (probe == null)
        {
            _overlayWindow.ShowStatus(
                "无法在此位置锁定锚点",
                "请将鼠标移至外部目标软件的输入框再按 Ctrl+Alt+A",
                System.Windows.Media.Color.FromRgb(245, 158, 11),
                autoHideMs: 2200,
                nearCursor: true);
            return;
        }

        _currentAnchor = probe.Target;
        _anchorMode = AnchorMode.PinnedAnchor;
        RefreshAnchorUi();
        SetFooterStatus($"已锁定锚点：{_currentAnchor.DisplaySummary}");

        _ = _highlightWindow.FlashPointAsync(pt.X, pt.Y);
        _overlayWindow.ShowStatus(
            $"锚点已锁定：{_currentAnchor.ProcessName}",
            $"相对坐标 ({_currentAnchor.RelativeX}, {_currentAnchor.RelativeY})",
            System.Windows.Media.Color.FromRgb(59, 130, 246),
            autoHideMs: 1800,
            nearCursor: true);
    }

    private void SetFooterStatus(string text, bool isError = false)
    {
        StatusFooterText.Text = text;
        StatusFooterText.Foreground = (System.Windows.Media.Brush)FindResource(isError ? "AccentRed" : "TextMuted");
    }

    // --- 事件处理器 ---

    private void TabInputButton_Click(object sender, RoutedEventArgs e) => SwitchTab(settingsTab: false);

    private void TabSettingsButton_Click(object sender, RoutedEventArgs e) => SwitchTab(settingsTab: true);

    private async void StartStopButton_Click(object sender, RoutedEventArgs e) => await HandleTriggerOrCancel();

    private void TopMostButton_Click(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        UpdateTopMostAppearance();
        SaveCurrentSettings();
    }

    private void ElevateButton_Click(object sender, RoutedEventArgs e)
    {
        if (ElevationService.IsCurrentProcessAdmin())
        {
            SetFooterStatus("当前已处于管理员权限。");
            return;
        }

        if (ElevationService.TryRestartAsAdministrator())
        {
            _isExplicitExit = true;
            Close();
        }
        else
        {
            SetFooterStatus("未获取管理员权限（已取消 UAC）。", isError: true);
        }
    }

    private void SyncClipboardButton_Click(object sender, RoutedEventArgs e)
    {
        SyncFromClipboard(forceOverrideManual: true);
        SetFooterStatus(_currentInputText.Length > 0
            ? $"已同步剪贴板（{_currentInputText.Length} 字符）"
            : "剪贴板为空，已恢复自动同步");
    }

    private void ToggleRevealButton_Click(object sender, RoutedEventArgs e)
    {
        _isPlainTextVisible = !_isPlainTextVisible;
        if (_isPlainTextVisible)
        {
            MaskedPasswordInput.Visibility = Visibility.Collapsed;
            PlainPasswordInput.Visibility = Visibility.Visible;
            EyeOpenPath.Visibility = Visibility.Collapsed;
            EyeOffPath.Visibility = Visibility.Visible;
            PlainPasswordInput.Focus();
            PlainPasswordInput.CaretIndex = PlainPasswordInput.Text.Length;
        }
        else
        {
            PlainPasswordInput.Visibility = Visibility.Collapsed;
            MaskedPasswordInput.Visibility = Visibility.Visible;
            EyeOffPath.Visibility = Visibility.Collapsed;
            EyeOpenPath.Visibility = Visibility.Visible;
            MaskedPasswordInput.Focus();
        }
    }

    private void MaskedPasswordInput_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_isSyncingInputControls) return;
        ApplyManualEdit(MaskedPasswordInput.Password);
    }

    private void PlainPasswordInput_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isSyncingInputControls) return;
        ApplyManualEdit(PlainPasswordInput.Text);
    }

    private void ClearInputButton_Click(object sender, RoutedEventArgs e)
    {
        _isManualInputMode = false;
        _currentInputText = string.Empty;
        _lastStrippedLineBreaks = 0;
        SetInputControlsText(string.Empty);
        _clipboardService.ClearSafely();
        UpdateInputStatusUi();
        SetFooterStatus("已清空输入框与剪贴板");
    }

    private void ModeFocusButton_Click(object sender, RoutedEventArgs e)
    {
        _anchorMode = AnchorMode.CurrentFocus;
        RefreshAnchorUi();
        SetFooterStatus("当前焦点模式：倒计时结束直接输入到活动框");
    }

    private void ModeAnchorButton_Click(object sender, RoutedEventArgs e)
    {
        _anchorMode = AnchorMode.PinnedAnchor;
        RefreshAnchorUi();
        SetFooterStatus(_currentAnchor != null
            ? $"锚点模式：{_currentAnchor.DisplaySummary}"
            : "按住「拾取」拖到目标输入框，或按 Ctrl+Alt+A 打点");
    }

    private void CrosshairPicker_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isPickingAnchor = true;
        _lastDragProbeTick = 0;
        CrosshairPickerButton.CaptureMouse();
        Mouse.OverrideCursor = System.Windows.Input.Cursors.Cross;
        CrosshairPickerButton.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentPrimary");
        SetFooterStatus("拖动到目标输入框后松开鼠标左键...");
    }

    private void CrosshairPicker_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isPickingAnchor) return;

        var now = Environment.TickCount64;
        if (now - _lastDragProbeTick < 55) return;
        _lastDragProbeTick = now;

        if (!Win32Api.GetCursorPos(out var pt)) return;

        var probe = _anchorService.ProbeAtScreenPoint(pt.X, pt.Y, includeUia: true);
        if (probe == null)
        {
            _highlightWindow.HideHighlight();
            return;
        }

        var isElevatedWarn = probe.Target.IsTargetElevated && !ElevationService.IsCurrentProcessAdmin();
        if (probe.HighlightBounds.HasValue)
        {
            _highlightWindow.ShowBox(probe.HighlightBounds.Value, isElevatedWarn);
        }
        else
        {
            _highlightWindow.ShowPointMarker(pt.X, pt.Y);
        }

        _overlayWindow.ShowStatus(
            probe.Target.DisplaySummary,
            isElevatedWarn ? "目标为管理员权限窗口，建议提权" : $"相对坐标 ({probe.Target.RelativeX}, {probe.Target.RelativeY})",
            isElevatedWarn ? System.Windows.Media.Color.FromRgb(245, 158, 11) : System.Windows.Media.Color.FromRgb(59, 130, 246),
            nearCursor: true);
    }

    private void CrosshairPicker_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPickingAnchor) return;
        FinishCrosshairPick(commit: true);
    }

    private void CrosshairPicker_LostMouseCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isPickingAnchor) return;
        FinishCrosshairPick(commit: false);
    }

    private void FinishCrosshairPick(bool commit)
    {
        _isPickingAnchor = false;
        if (CrosshairPickerButton.IsMouseCaptured)
        {
            CrosshairPickerButton.ReleaseMouseCapture();
        }
        Mouse.OverrideCursor = null;
        CrosshairPickerButton.BorderBrush = (System.Windows.Media.Brush)FindResource("BorderSubtle");
        _highlightWindow.HideHighlight();
        _overlayWindow.HideOverlay();

        if (!commit || !Win32Api.GetCursorPos(out var pt)) return;

        var probe = _anchorService.ProbeAtScreenPoint(pt.X, pt.Y, includeUia: true);
        if (probe == null)
        {
            SetFooterStatus("未命中外部窗口，请拖至目标软件输入框再松开。", isError: true);
            return;
        }

        _currentAnchor = probe.Target;
        _anchorMode = AnchorMode.PinnedAnchor;
        RefreshAnchorUi();
        SetFooterStatus($"已锁定锚点：{_currentAnchor.DisplaySummary}");
    }

    private async void PreviewAnchorButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentAnchor == null) return;
        var resolved = _anchorService.ResolveTargetPoint(_currentAnchor);
        if (resolved is null)
        {
            SetFooterStatus($"找不到目标窗口（{_currentAnchor.ProcessName}），可能已关闭。", isError: true);
            return;
        }

        SetFooterStatus($"正在预览锚点位置 ({resolved.Value.ScreenX}, {resolved.Value.ScreenY})");
        await _highlightWindow.FlashPointAsync(resolved.Value.ScreenX, resolved.Value.ScreenY);
    }

    private void SavePresetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentAnchor == null) return;

        var preset = _currentAnchor.ToPreset();
        _settings.SavedAnchors.RemoveAll(p =>
            p.ProcessName.Equals(preset.ProcessName, StringComparison.OrdinalIgnoreCase) &&
            p.WindowTitleHint.Equals(preset.WindowTitleHint, StringComparison.OrdinalIgnoreCase));
        _settings.SavedAnchors.Insert(0, preset);
        _settingsService.Save(_settings);

        RefreshSavedPresetsUi();
        SetFooterStatus($"已保存应用锚点：{preset.ProcessName}（可在「设置」页管理）");
    }

    private void ClearAnchorButton_Click(object sender, RoutedEventArgs e)
    {
        _currentAnchor = null;
        _anchorMode = AnchorMode.CurrentFocus;
        RefreshAnchorUi();
        SetFooterStatus("已清除锚点，切回当前焦点模式");
    }

    private void ApplyPresetItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not SavedAnchorPreset preset) return;
        _currentAnchor = _anchorService.FromSavedPreset(preset);
        _anchorMode = AnchorMode.PinnedAnchor;
        RefreshAnchorUi();
        SwitchTab(settingsTab: false);
        SetFooterStatus($"已应用预设：{_currentAnchor.DisplaySummary}");
    }

    private void DeletePresetItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not SavedAnchorPreset preset) return;
        _settings.SavedAnchors.Remove(preset);
        _settingsService.Save(_settings);
        RefreshSavedPresetsUi();
    }

    private void DelayPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            DelaySecondsTextBox.Text = tag;
            UpdateStartButtonText();
            RefreshSegmentHighlights();
            SaveCurrentSettings();
        }
    }

    private void IntervalPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            IntervalMsTextBox.Text = tag;
            RefreshSegmentHighlights();
            SaveCurrentSettings();
        }
    }

    private void DelaySecondsTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        UpdateStartButtonText();
        RefreshSegmentHighlights();
        SaveCurrentSettings();
    }

    private void ThemeLightButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.DarkTheme = false;
        ApplyTheme(dark: false);
        SaveCurrentSettings();
    }

    private void ThemeDarkButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.DarkTheme = true;
        ApplyTheme(dark: true);
        SaveCurrentSettings();
    }

    private void EngineUnicodeButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.EngineMode = TypingEngineMode.Unicode;
        RefreshSegmentHighlights();
        SaveCurrentSettings();
    }

    private void EngineScanCodeButton_Click(object sender, RoutedEventArgs e)
    {
        _settings.EngineMode = TypingEngineMode.ScanCode;
        RefreshSegmentHighlights();
        SaveCurrentSettings();
    }

    private void SettingControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        RefreshSegmentHighlights();
        SaveCurrentSettings();
    }

    private void CleanupResources()
    {
        _orchestrator.CancelCurrent();
        _hotkeyService.Dispose();
        _trayService.Dispose();
        _overlayWindow.Close();
        _highlightWindow.Close();
        SaveCurrentSettings();
    }
}
