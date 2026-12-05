using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Path = System.Windows.Shapes.Path;

namespace NotchX
{
    internal sealed class NotchController : IDisposable
    {
        private const double HostWidth = 780.0;
        private const double HostHeight = 420.0;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const int HotkeyToggleId = 0x4E58; // Alt+N
        private const int HotkeyRadialId = 0x4E51; // Alt+Q

        private readonly Window window;
        private readonly NotchSettings settings;
        private readonly PersistentData persistent;

        private readonly MediaAdapter media = new MediaAdapter();
        private readonly LyricsService lyrics = new LyricsService();
        private readonly WeatherService weather = new WeatherService();
        private readonly GitHubService github = new GitHubService();
        private readonly TelemetryService telemetry = new TelemetryService();
        private readonly AiMonitorService aiMonitor = new AiMonitorService();

        private readonly Stopwatch focusWatch = new Stopwatch();
        private readonly DispatcherTimer tick = new DispatcherTimer();
        private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        private readonly Forms.ContextMenuStrip trayMenu = new Forms.ContextMenuStrip();
        private readonly System.Drawing.Icon appIcon;

        private readonly SpringAnimator animator;
        private readonly TranslateTransform tabTransition = new TranslateTransform();
        private SolidColorBrush visualizerBrush;
        private bool backdropCapturePending, audioSamplePending, disposed;

        // Core shell elements
        private readonly Grid pillHost, clippedSurface, compactLayer, expandedLayer, moduleHost, toastStrip;
        private readonly Border shadowPlate;
        private readonly Button compactBtn;
        private readonly Path shellFill, shellRim, modeToggleIcon, playIcon, shuffleIcon, repeatIcon;
        private readonly LinearGradientBrush shellGradient;
        private readonly GradientStop fillStop0, fillStop1, rimStop0, rimStop1;
        private readonly Image backdropImage, albumWash;
        private readonly ScaleTransform shadowScale, compactScale, expandedScale;
        private readonly TranslateTransform shadowTranslate, compactTranslate, expandedTranslate, hideSlideTransform;

        // Compact elements
        private readonly Path compactMark;
        private readonly Border compactArtWrap, compactArt, toastBarBg, toastBarFill;
        private readonly TextBlock compactStatusText, toastLabel;
        private readonly Canvas visualizerCanvas;

        // Header & tabs
        private readonly StackPanel tabStrip;
        private readonly Button modeToggleBtn, collapseBtn;
        private readonly TextBlock modeToggleLabel;
        private readonly Dictionary<PanelTab, Grid> tabPanels = new Dictionary<PanelTab, Grid>();
        private readonly Dictionary<PanelTab, UIElement> tabControls = new Dictionary<PanelTab, UIElement>();
        private readonly Dictionary<PanelTab, Button> tabButtons = new Dictionary<PanelTab, Button>();

        // Media tab
        private readonly Border mediaArt, lyricsBar;
        private readonly TextBlock mediaSourceBadge, progressStyleLabel, mediaTrack, mediaArtist;
        private readonly TextBlock lyricCurrentLine, lyricNextLine, lyricsToggleLabel, mediaElapsed, mediaDuration;
        private readonly Button shuffleBtn, prevBtn, playBtn, nextBtn, repeatBtn, progressStyleCycleBtn, toggleFullLyricsBtn;
        private readonly Canvas progressCanvas;
        private bool fullLyricsExpanded;

        // Widgets tab
        private readonly TextBlock focusStatusText, focusCountdownText, weatherTempText, weatherRangeText, weatherCityText;
        private readonly TextBlock teleCpuText, teleRamText, teleNetBatText;
        private readonly Path weatherIconPath;
        private readonly Button focusStartBtn, focusResetBtn, weatherRefreshBtn, reminderAddBtn;
        private readonly Canvas cpuSparkline;
        private readonly TextBox reminderInput;
        private readonly StackPanel remindersList;

        // Shelf tab
        private readonly StackPanel shelfList;
        private readonly Button shelfAddBtn, shelfExplorerBtn, shelfClearBtn;
        private readonly List<ShelfFileItem> shelfItems = new List<ShelfFileItem>();
        private Point shelfDragStart;

        // Clipboard tab
        private readonly StackPanel clipFilterBar, clipboardList;
        private readonly TextBox clipSearchInput;
        private readonly Button clipClearBtn;
        private readonly List<ClipboardItem> clipboardItems = new List<ClipboardItem>();
        private ClipboardCategory activeClipCategory = ClipboardCategory.All;
        private string lastClipSignature = "";
        private bool suppressClipEvent;

        // Controls tab
        private readonly Slider volumeSlider, brightnessSlider;
        private readonly TextBlock volumeValText, brightnessValText, ctrlMicLabel, ctrlAwakeLabel;
        private readonly Button muteToggleBtn, ctrlMicBtn, ctrlAwakeBtn, ctrlSnipBtn, ctrlColorBtn, ctrlConvertBtn, ctrlLockBtn;
        private bool updatingSliders;

        // Terminal tab
        private readonly Button termShellBtn, termClearBtn, termRunBtn;
        private readonly TextBlock termCwdText;
        private readonly ScrollViewer termScroll;
        private readonly StackPanel termOutputList;
        private readonly TextBox termInput;
        private readonly List<TerminalLine> termLines = new List<TerminalLine>();
        private readonly List<string> termHistory = new List<string>();
        private int termHistoryIndex = -1;
        private bool termRunning;

        // GitHub tab
        private readonly TextBox ghUserInput;
        private readonly Button ghLoadBtn, ghPrevYearBtn, ghNextYearBtn;
        private readonly TextBlock ghStatusText, ghYearText, ghStatTotal, ghStatToday, ghStatStreak, ghStatBest;
        private readonly Canvas gitHubCanvas;
        private int ghSelectedYear = DateTime.Today.Year;

        // AI tab
        private readonly UniformGrid aiToolsGrid;
        private readonly TextBlock aiResponseText;
        private readonly TextBox aiPromptInput;
        private readonly Button aiAskBtn;
        private List<AiToolInfo> aiTools = new List<AiToolInfo>();

        // Settings tab
        private readonly Button setModeNotchBtn, setModeIslandBtn, toggleVizStyleBtn, cycleFocusDurBtn, cycleMotionBtn, setSaveCityBtn;
        private readonly WrapPanel themeSwatchesPanel, restingModePanel, behaviorTogglesPanel;
        private readonly TextBox setWeatherCityInput;

        // State
        private PanelTab activeTab = PanelTab.Media;
        private bool expanded;
        private bool hovered;
        private bool openedByHover;
        private bool fullscreenHidden;
        private bool focusFinished;
        private bool hotkeysRegistered;
        private bool clipboardListening;
        private bool suppressDeactivateCollapse;
        private bool hasRenderedShell;
        private IntPtr handle;
        private int tickCount;
        private ImageSource lastArtwork;
        private double audioPeak;
        private double smoothedAudioPeak;
        private double wavePhase;
        private readonly Rectangle[] vizPixels = new Rectangle[12];
        private readonly Rectangle[] vizBars = new Rectangle[4];
        private int builtVizStyle = -1;
        private float measuredBackdropLum = 0.2f;
        private DateTime lastBackdropCapture = DateTime.MinValue;
        private DateTime toastUntil = DateTime.MinValue;
        private DateTime hoverLeaveSince = DateTime.MaxValue;
        private DateTime suppressHoverOpenUntil = DateTime.MinValue;
        private double toastBarPercent = -1;

        public NotchController(Window view)
        {
            window = view;
            settings = StorageManager.LoadSettings();
            persistent = StorageManager.LoadState();
            Native.SetKeepAwake(settings.KeepAwake);

            // Bind XAML elements
            pillHost = Find<Grid>("PillHost");
            clippedSurface = Find<Grid>("ClippedSurface");
            shadowPlate = Find<Border>("ShadowPlate");
            compactBtn = Find<Button>("CompactBtn");
            compactLayer = Find<Grid>("CompactLayer");
            expandedLayer = Find<Grid>("ExpandedLayer");
            moduleHost = Find<Grid>("ModuleHost");
            moduleHost.RenderTransform = tabTransition;
            toastStrip = Find<Grid>("ToastStrip");
            shellFill = Find<Path>("ShellFill");
            shellRim = Find<Path>("ShellRim");
            shellGradient = Find<LinearGradientBrush>("ShellGradient");
            fillStop0 = Find<GradientStop>("FillStop0");
            fillStop1 = Find<GradientStop>("FillStop1");
            rimStop0 = Find<GradientStop>("RimStop0");
            rimStop1 = Find<GradientStop>("RimStop1");
            backdropImage = Find<Image>("BackdropImage");
            albumWash = Find<Image>("AlbumWash");
            shadowScale = Find<ScaleTransform>("ShadowScale");
            shadowTranslate = Find<TranslateTransform>("ShadowTranslate");
            compactScale = Find<ScaleTransform>("CompactScale");
            compactTranslate = Find<TranslateTransform>("CompactTranslate");
            expandedScale = Find<ScaleTransform>("ExpandedScale");
            expandedTranslate = Find<TranslateTransform>("ExpandedTranslate");
            hideSlideTransform = Find<TranslateTransform>("HideSlideTransform");

            compactMark = Find<Path>("CompactMark");
            compactArtWrap = Find<Border>("CompactArtWrap");
            compactArt = Find<Border>("CompactArt");
            compactStatusText = Find<TextBlock>("CompactStatusText");
            toastLabel = Find<TextBlock>("ToastLabel");
            toastBarBg = Find<Border>("ToastBarBg");
            toastBarFill = Find<Border>("ToastBarFill");
            visualizerCanvas = Find<Canvas>("VisualizerCanvas");

            tabStrip = Find<StackPanel>("TabStrip");
            modeToggleBtn = Find<Button>("ModeToggleBtn");
            modeToggleIcon = Find<Path>("ModeToggleIcon");
            modeToggleLabel = Find<TextBlock>("ModeToggleLabel");
            collapseBtn = Find<Button>("CollapseBtn");

            // Tab panels
            tabControls[PanelTab.Media] = Find<UIElement>("PanelMedia");
            tabControls[PanelTab.Widgets] = Find<UIElement>("PanelWidgets");
            tabControls[PanelTab.Shelf] = Find<UIElement>("PanelShelf");
            tabControls[PanelTab.Clipboard] = Find<UIElement>("PanelClipboard");
            tabControls[PanelTab.Controls] = Find<UIElement>("PanelControls");
            tabControls[PanelTab.Terminal] = Find<UIElement>("PanelTerminal");
            tabControls[PanelTab.GitHub] = Find<UIElement>("PanelGitHub");
            tabControls[PanelTab.AI] = Find<UIElement>("PanelAI");
            tabControls[PanelTab.Settings] = Find<UIElement>("PanelSettings");

            // Media
            mediaArt = Find<Border>("MediaArt");
            lyricsBar = Find<Border>("LyricsBar");
            mediaSourceBadge = Find<TextBlock>("MediaSourceBadge");
            progressStyleLabel = Find<TextBlock>("ProgressStyleLabel");
            mediaTrack = Find<TextBlock>("MediaTrack");
            mediaArtist = Find<TextBlock>("MediaArtist");
            lyricCurrentLine = Find<TextBlock>("LyricCurrentLine");
            lyricNextLine = Find<TextBlock>("LyricNextLine");
            lyricsToggleLabel = Find<TextBlock>("LyricsToggleLabel");
            mediaElapsed = Find<TextBlock>("MediaElapsed");
            mediaDuration = Find<TextBlock>("MediaDuration");
            shuffleBtn = Find<Button>("ShuffleBtn");
            shuffleIcon = Find<Path>("ShuffleIcon");
            prevBtn = Find<Button>("PrevBtn");
            playBtn = Find<Button>("PlayBtn");
            playIcon = Find<Path>("PlayIcon");
            nextBtn = Find<Button>("NextBtn");
            repeatBtn = Find<Button>("RepeatBtn");
            repeatIcon = Find<Path>("RepeatIcon");
            progressStyleCycleBtn = Find<Button>("ProgressStyleCycleBtn");
            toggleFullLyricsBtn = Find<Button>("ToggleFullLyricsBtn");
            progressCanvas = Find<Canvas>("ProgressCanvas");

            // Widgets
            focusStatusText = Find<TextBlock>("FocusStatusText");
            focusCountdownText = Find<TextBlock>("FocusCountdownText");
            focusStartBtn = Find<Button>("FocusStartBtn");
            focusResetBtn = Find<Button>("FocusResetBtn");
            weatherIconPath = Find<Path>("WeatherIconPath");
            weatherTempText = Find<TextBlock>("WeatherTempText");
            weatherRangeText = Find<TextBlock>("WeatherRangeText");
            weatherCityText = Find<TextBlock>("WeatherCityText");
            weatherRefreshBtn = Find<Button>("WeatherRefreshBtn");
            teleCpuText = Find<TextBlock>("TeleCpuText");
            teleRamText = Find<TextBlock>("TeleRamText");
            teleNetBatText = Find<TextBlock>("TeleNetBatText");
            cpuSparkline = Find<Canvas>("CpuSparkline");
            reminderInput = Find<TextBox>("ReminderInput");
            reminderAddBtn = Find<Button>("ReminderAddBtn");
            remindersList = Find<StackPanel>("RemindersList");

            // Shelf
            shelfList = Find<StackPanel>("ShelfList");
            shelfAddBtn = Find<Button>("ShelfAddBtn");
            shelfExplorerBtn = Find<Button>("ShelfExplorerBtn");
            shelfClearBtn = Find<Button>("ShelfClearBtn");

            // Clipboard
            clipFilterBar = Find<StackPanel>("ClipFilterBar");
            clipboardList = Find<StackPanel>("ClipboardList");
            clipSearchInput = Find<TextBox>("ClipSearchInput");
            clipClearBtn = Find<Button>("ClipClearBtn");

            // Controls
            volumeSlider = Find<Slider>("VolumeSlider");
            brightnessSlider = Find<Slider>("BrightnessSlider");
            volumeValText = Find<TextBlock>("VolumeValText");
            brightnessValText = Find<TextBlock>("BrightnessValText");
            muteToggleBtn = Find<Button>("MuteToggleBtn");
            ctrlMicBtn = Find<Button>("CtrlMicBtn");
            ctrlMicLabel = Find<TextBlock>("CtrlMicLabel");
            ctrlAwakeBtn = Find<Button>("CtrlAwakeBtn");
            ctrlAwakeLabel = Find<TextBlock>("CtrlAwakeLabel");
            ctrlSnipBtn = Find<Button>("CtrlSnipBtn");
            ctrlColorBtn = Find<Button>("CtrlColorBtn");
            ctrlConvertBtn = Find<Button>("CtrlConvertBtn");
            ctrlLockBtn = Find<Button>("CtrlLockBtn");

            // Terminal
            termShellBtn = Find<Button>("TermShellBtn");
            termCwdText = Find<TextBlock>("TermCwdText");
            termClearBtn = Find<Button>("TermClearBtn");
            termScroll = Find<ScrollViewer>("TermScroll");
            termOutputList = Find<StackPanel>("TermOutputList");
            termInput = Find<TextBox>("TermInput");
            termRunBtn = Find<Button>("TermRunBtn");

            // GitHub
            ghUserInput = Find<TextBox>("GhUserInput");
            ghLoadBtn = Find<Button>("GhLoadBtn");
            ghPrevYearBtn = Find<Button>("GhPrevYearBtn");
            ghNextYearBtn = Find<Button>("GhNextYearBtn");
            ghStatusText = Find<TextBlock>("GhStatusText");
            ghYearText = Find<TextBlock>("GhYearText");
            ghStatTotal = Find<TextBlock>("GhStatTotal");
            ghStatToday = Find<TextBlock>("GhStatToday");
            ghStatStreak = Find<TextBlock>("GhStatStreak");
            ghStatBest = Find<TextBlock>("GhStatBest");
            gitHubCanvas = Find<Canvas>("GitHubCanvas");

            // AI
            aiToolsGrid = Find<UniformGrid>("AiToolsGrid");
            aiResponseText = Find<TextBlock>("AiResponseText");
            aiPromptInput = Find<TextBox>("AiPromptInput");
            aiAskBtn = Find<Button>("AiAskBtn");

            // Settings
            setModeNotchBtn = Find<Button>("SetModeNotchBtn");
            setModeIslandBtn = Find<Button>("SetModeIslandBtn");
            themeSwatchesPanel = Find<WrapPanel>("ThemeSwatchesPanel");
            restingModePanel = Find<WrapPanel>("RestingModePanel");
            toggleVizStyleBtn = Find<Button>("ToggleVizStyleBtn");
            cycleFocusDurBtn = Find<Button>("CycleFocusDurBtn");
            cycleMotionBtn = Find<Button>("CycleMotionBtn");
            behaviorTogglesPanel = Find<WrapPanel>("BehaviorTogglesPanel");
            setWeatherCityInput = Find<TextBox>("SetWeatherCityInput");
            setSaveCityBtn = Find<Button>("SetSaveCityBtn");

            bool isIsland = settings.Shape == (int)NotchShape.Island;
            double cw = GetCompactWidth();
            double ch = GetCompactHeight();
            animator = new SpringAnimator(cw, ch, isIsland, OnAnimationFrame);

            appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            SetupTray();
            BuildTabStrip();
            BuildClipFilterBar();
            BuildSettingsControls();
            LoadPersistedShelfAndClips();
            WireEvents();
            ApplyTheme(false);
            ApplyShapeModeVisuals();
            SelectTab(PanelTab.Media, false);
            UpdateFocusUI();
            Task.Run(delegate
            {
                float dummy;
                BrightnessController.TryGetBrightness(out dummy);
                window.Dispatcher.BeginInvoke(new Action(UpdateControlsUI));
            });
            RefreshAiTools();
            RefreshRemindersUI();
            AppendTerminalLine("NotchX Shell ready. Type PowerShell or CMD commands below.", false, false);

            if (!string.IsNullOrWhiteSpace(settings.GitHubUsername))
            {
                ghUserInput.Text = settings.GitHubUsername;
                github.Fetch(settings.GitHubUsername, ghSelectedYear, false, OnGitHubUpdated);
            }
            weather.Refresh(settings.WeatherCity, false, OnWeatherUpdated);
            media.Refresh();
            telemetry.Sample();

            // Render initial shell immediately before first animation frame
            OnAnimationFrame(0, 0.007, true);

            tick.Interval = TimeSpan.FromMilliseconds(60);
            tick.Tick += OnTick;
            tick.Start();
        }

        private T Find<T>(string name) where T : class { return (T)window.FindName(name); }
        private static string StartupCommand() { return "\"" + Assembly.GetExecutingAssembly().Location + "\""; }

        private double GetCompactWidth()
        {
            if (expanded) return GetExpandedSize(activeTab).Width;
            double baseW = settings.SlimIdle ? 174.0 : 228.0;
            if (DateTime.UtcNow < toastUntil) baseW = 264.0;
            if (hovered) baseW += 22.0;
            return baseW;
        }

        private double GetCompactHeight()
        {
            if (expanded) return GetExpandedSize(activeTab).Height;
            double baseH = settings.SlimIdle ? 25.0 : 34.0;
            if (hovered) baseH += 5.0;
            return baseH;
        }

        private Size GetExpandedSize(PanelTab tab)
        {
            switch (tab)
            {
                case PanelTab.Media: return new Size(518, fullLyricsExpanded ? 298 : 222);
                case PanelTab.Widgets: return new Size(578, 266);
                case PanelTab.Shelf: return new Size(554, 266);
                case PanelTab.Clipboard: return new Size(564, 282);
                case PanelTab.Controls: return new Size(534, 252);
                case PanelTab.Terminal: return new Size(676, 330);
                case PanelTab.GitHub: return new Size(648, 276);
                case PanelTab.AI: return new Size(590, 290);
                case PanelTab.Settings: return new Size(598, 326);
                default: return new Size(518, 222);
            }
        }

        private void WireEvents()
        {
            window.SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(window).Handle;
                Native.ApplyToolWindowStyle(handle);
                Native.SetWindowDisplayAffinity(handle, settings.AllowScreenCapture ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);
                HwndSource.FromHwnd(handle).AddHook(WindowMessage);
                PositionHostWindow();
                RegisterGlobalHotkeys();
                clipboardListening = Native.AddClipboardFormatListener(handle);
                window.Dispatcher.BeginInvoke(new Action(CaptureClipboardChange), DispatcherPriority.Background);
            };
            window.Deactivated += delegate
            {
                if (expanded && !suppressDeactivateCollapse) Collapse();
            };
            window.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && expanded)
                {
                    Collapse();
                    e.Handled = true;
                }
            };

            compactBtn.Click += delegate
            {
                if (!expanded) Open(activeTab, false);
            };
            pillHost.MouseEnter += delegate
            {
                hovered = true;
                hoverLeaveSince = DateTime.MaxValue;
                if (!expanded)
                {
                    if (settings.HoverToOpen && DateTime.UtcNow >= suppressHoverOpenUntil)
                        Open(activeTab, true);
                    else
                        UpdateTargetGeometry();
                }
            };
            pillHost.MouseLeave += delegate
            {
                hovered = false;
                if (!expanded)
                {
                    UpdateTargetGeometry();
                }
                else if (openedByHover || settings.HoverToOpen)
                {
                    if (hoverLeaveSince == DateTime.MaxValue)
                        hoverLeaveSince = DateTime.UtcNow;
                }
            };
            pillHost.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                hoverLeaveSince = DateTime.MaxValue;
                if (expanded && FindParent<TextBox>(e.OriginalSource as DependencyObject) != null)
                {
                    window.Activate();
                }
            };
            pillHost.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                trayMenu.Show(Forms.Cursor.Position);
            };

            // Drag-and-drop onto notch or shelf
            pillHost.DragEnter += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    if (!expanded) Open(PanelTab.Shelf);
                    else SelectTab(PanelTab.Shelf, true);
                }
                else e.Effects = DragDropEffects.None;
                e.Handled = true;
            };
            pillHost.Drop += delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (paths != null) AddShelfPaths(paths);
                }
                e.Handled = true;
            };

            modeToggleBtn.Click += delegate { ToggleNotchIslandMode(); };
            collapseBtn.Click += delegate { Collapse(); };

            // Media buttons
            prevBtn.Click += delegate { media.Previous(); };
            playBtn.Click += delegate { media.TogglePlayPause(); };
            nextBtn.Click += delegate { media.Next(); };
            shuffleBtn.Click += delegate { media.ToggleShuffle(); };
            repeatBtn.Click += delegate { media.ToggleRepeat(); };
            progressStyleCycleBtn.Click += delegate
            {
                settings.ProgressStyle = (settings.ProgressStyle + 1) % 4;
                StorageManager.SaveSettings(settings);
                progressStyleLabel.Text = ((ProgressBarStyle)settings.ProgressStyle).ToString();
                RenderMediaProgress();
            };
            toggleFullLyricsBtn.Click += delegate
            {
                fullLyricsExpanded = !fullLyricsExpanded;
                lyricsToggleLabel.Text = fullLyricsExpanded ? "Compact" : "Lyrics";
                UpdateLyricsDisplay();
                UpdateTargetGeometry();
            };
            progressCanvas.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                var m = media.Current;
                if (!m.HasTimeline || m.Duration.TotalSeconds <= 1 || progressCanvas.ActualWidth <= 10) return;
                double ratio = Math.Max(0.0, Math.Min(1.0, e.GetPosition(progressCanvas).X / progressCanvas.ActualWidth));
                media.SeekTo(TimeSpan.FromSeconds(m.Duration.TotalSeconds * ratio));
                RenderMediaProgress();
            };

            // Focus & Widgets
            focusStartBtn.Click += delegate
            {
                if (focusFinished) { focusWatch.Reset(); focusFinished = false; }
                if (focusWatch.IsRunning) focusWatch.Stop(); else focusWatch.Start();
                UpdateFocusUI();
            };
            focusResetBtn.Click += delegate
            {
                focusWatch.Reset();
                focusFinished = false;
                UpdateFocusUI();
            };
            weatherRefreshBtn.Click += delegate
            {
                weather.Refresh(settings.WeatherCity, true, OnWeatherUpdated);
            };
            reminderAddBtn.Click += delegate { AddReminderFromInput(); };
            reminderInput.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { AddReminderFromInput(); e.Handled = true; }
            };

            // Shelf
            shelfAddBtn.Click += delegate
            {
                suppressDeactivateCollapse = true;
                try
                {
                    var dlg = new Forms.OpenFileDialog { Multiselect = true, Title = "Add files to NotchX Shelf" };
                    if (dlg.ShowDialog() == Forms.DialogResult.OK) AddShelfPaths(dlg.FileNames);
                }
                finally
                {
                    suppressDeactivateCollapse = false;
                }
            };
            shelfExplorerBtn.Click += delegate
            {
                var files = ExplorerSelectionHelper.GetSelectedFiles();
                if (files.Count > 0) AddShelfPaths(files.ToArray());
                else ShowToast("Select files in Explorer first", -1);
            };
            shelfClearBtn.Click += delegate
            {
                shelfItems.Clear();
                SaveShelfAndState();
                RefreshShelfUI();
            };

            // Clipboard
            clipSearchInput.TextChanged += delegate { RefreshClipboardUI(); };
            clipClearBtn.Click += delegate
            {
                clipboardItems.RemoveAll(delegate(ClipboardItem item) { return !item.Pinned; });
                RefreshClipboardUI();
            };

            // Controls
            volumeSlider.ValueChanged += delegate
            {
                if (updatingSliders) return;
                float v = (float)volumeSlider.Value;
                AudioController.SetMasterVolume(v);
                volumeValText.Text = ((int)Math.Round(v)) + "%";
            };
            brightnessSlider.ValueChanged += delegate
            {
                if (updatingSliders || !BrightnessController.IsAvailable) return;
                float b = (float)brightnessSlider.Value;
                BrightnessController.SetBrightness(b);
                brightnessValText.Text = ((int)Math.Round(b)) + "%";
            };
            muteToggleBtn.Click += delegate
            {
                bool muted = AudioController.ToggleMasterMute();
                UpdateControlsUI();
                ShowToast(muted ? "Audio Muted" : "Audio Unmuted", -1);
            };
            ctrlMicBtn.Click += delegate
            {
                bool muted = AudioController.ToggleMicMute();
                UpdateControlsUI();
                ShowToast(muted ? "Mic Muted" : "Mic Live", -1);
            };
            ctrlAwakeBtn.Click += delegate
            {
                settings.KeepAwake = !settings.KeepAwake;
                Native.SetKeepAwake(settings.KeepAwake);
                StorageManager.SaveSettings(settings);
                UpdateControlsUI();
                ShowToast(settings.KeepAwake ? "Keep Awake Enabled" : "Keep Awake Disabled", -1);
            };
            ctrlSnipBtn.Click += delegate
            {
                Collapse();
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchRegionSnip(scr, delegate(string savedPath)
                {
                    AddShelfPaths(new[] { savedPath });
                    ShowToast("Screenshot Saved & Copied", -1);
                });
            };
            ctrlColorBtn.Click += delegate
            {
                Collapse();
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchColorPicker(scr, delegate(string hex)
                {
                    ShowToast("Picked " + hex, -1);
                });
            };
            ctrlConvertBtn.Click += delegate { TriggerRadialConvert(); };
            ctrlLockBtn.Click += delegate { Native.LockWorkStation(); };

            // Terminal
            termShellBtn.Click += delegate
            {
                settings.TerminalShell = settings.TerminalShell == "CMD" ? "PowerShell" : "CMD";
                termShellBtn.Content = settings.TerminalShell;
                StorageManager.SaveSettings(settings);
            };
            termClearBtn.Click += delegate
            {
                termLines.Clear();
                RefreshTerminalUI();
            };
            termRunBtn.Click += delegate { ExecuteTerminalCommand(); };
            termInput.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { ExecuteTerminalCommand(); e.Handled = true; }
                else if (e.Key == Key.Up && termHistory.Count > 0)
                {
                    if (termHistoryIndex < 0) termHistoryIndex = termHistory.Count - 1;
                    else if (termHistoryIndex > 0) termHistoryIndex--;
                    termInput.Text = termHistory[termHistoryIndex];
                    termInput.CaretIndex = termInput.Text.Length;
                    e.Handled = true;
                }
                else if (e.Key == Key.Down && termHistory.Count > 0)
                {
                    if (termHistoryIndex >= 0 && termHistoryIndex < termHistory.Count - 1)
                    {
                        termHistoryIndex++;
                        termInput.Text = termHistory[termHistoryIndex];
                    }
                    else
                    {
                        termHistoryIndex = -1;
                        termInput.Text = "";
                    }
                    termInput.CaretIndex = termInput.Text.Length;
                    e.Handled = true;
                }
            };

            // GitHub
            ghLoadBtn.Click += delegate
            {
                settings.GitHubUsername = ghUserInput.Text.Trim();
                StorageManager.SaveSettings(settings);
                github.Fetch(settings.GitHubUsername, ghSelectedYear, true, OnGitHubUpdated);
            };
            ghUserInput.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter)
                {
                    settings.GitHubUsername = ghUserInput.Text.Trim();
                    StorageManager.SaveSettings(settings);
                    github.Fetch(settings.GitHubUsername, ghSelectedYear, true, OnGitHubUpdated);
                    e.Handled = true;
                }
            };
            ghPrevYearBtn.Click += delegate
            {
                if (ghSelectedYear > 2012)
                {
                    ghSelectedYear--;
                    ghYearText.Text = ghSelectedYear.ToString(CultureInfo.InvariantCulture);
                    github.Fetch(settings.GitHubUsername, ghSelectedYear, true, OnGitHubUpdated);
                }
            };
            ghNextYearBtn.Click += delegate
            {
                if (ghSelectedYear < DateTime.Today.Year)
                {
                    ghSelectedYear++;
                    ghYearText.Text = ghSelectedYear.ToString(CultureInfo.InvariantCulture);
                    github.Fetch(settings.GitHubUsername, ghSelectedYear, true, OnGitHubUpdated);
                }
            };

            // AI
            aiAskBtn.Click += delegate { RunAiPrompt(); };
            aiPromptInput.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { RunAiPrompt(); e.Handled = true; }
            };

            // Settings
            setModeNotchBtn.Click += delegate { SetShapeMode(NotchShape.Notch); };
            setModeIslandBtn.Click += delegate { SetShapeMode(NotchShape.Island); };
            toggleVizStyleBtn.Click += delegate
            {
                settings.VisualizerStyle = settings.VisualizerStyle == (int)VisualizerStyle.Pixels
                    ? (int)VisualizerStyle.Bars
                    : (int)VisualizerStyle.Pixels;
                StorageManager.SaveSettings(settings);
                toggleVizStyleBtn.Content = "Visualizer: " + ((VisualizerStyle)settings.VisualizerStyle).ToString();
            };
            cycleFocusDurBtn.Click += delegate
            {
                int[] presets = new[] { 15, 25, 45, 60 };
                int next = 25;
                for (int i = 0; i < presets.Length; i++)
                {
                    if (presets[i] == settings.FocusMinutes) { next = presets[(i + 1) % presets.Length]; break; }
                }
                settings.FocusMinutes = next;
                StorageManager.SaveSettings(settings);
                cycleFocusDurBtn.Content = "Focus: " + next + "m";
                if (!focusWatch.IsRunning) UpdateFocusUI();
            };
            cycleMotionBtn.Click += delegate
            {
                settings.MotionPreset = (settings.MotionPreset + 1) % 3;
                StorageManager.SaveSettings(settings);
                cycleMotionBtn.Content = "Motion: " + MotionPresetLabel();
                ShowToast("Motion: " + MotionPresetLabel(), -1);
            };
            setSaveCityBtn.Click += delegate
            {
                settings.WeatherCity = setWeatherCityInput.Text.Trim();
                StorageManager.SaveSettings(settings);
                weather.Refresh(settings.WeatherCity, true, OnWeatherUpdated);
                ShowToast("Weather city updated", -1);
            };
        }

        private void SetupTray()
        {
            tray.Icon = appIcon;
            tray.Text = "NotchX — Dynamic Island & Notch";
            trayMenu.Items.Add("Open NotchX").Click += delegate { Open(activeTab); };
            trayMenu.Items.Add("Switch Notch / Island").Click += delegate { ToggleNotchIslandMode(); };
            trayMenu.Items.Add("Region Screenshot").Click += delegate
            {
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchRegionSnip(scr, delegate(string savedPath)
                {
                    AddShelfPaths(new[] { savedPath });
                    ShowToast("Screenshot Saved", -1);
                });
            };
            trayMenu.Items.Add("Screen Color Picker").Click += delegate
            {
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchColorPicker(scr, delegate(string hex) { ShowToast("Picked " + hex, -1); });
            };
            trayMenu.Items.Add("Radial File Convert (Alt+Q)").Click += delegate { TriggerRadialConvert(); };

            var startup = new Forms.ToolStripMenuItem("Start at sign-in");
            trayMenu.Items.Add(startup);
            trayMenu.Opening += delegate
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    startup.Checked = key != null && (string)key.GetValue("NotchX") == StartupCommand();
            };
            startup.Click += delegate
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (startup.Checked) key.DeleteValue("NotchX", false);
                    else key.SetValue("NotchX", StartupCommand());
                }
            };
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("Quit NotchX").Click += delegate { window.Close(); };
            tray.ContextMenuStrip = trayMenu;
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) Open(activeTab);
            };
            tray.Visible = true;
        }

        private void BuildTabStrip()
        {
            tabStrip.Children.Clear();
            tabButtons.Clear();

            var defs = new[]
            {
                new { Tab = PanelTab.Media, Name = "Media", Icon = "M12,3 V13.55 A4,4 0 1,0 14,17 V7 H18 V3 H12 Z" },
                new { Tab = PanelTab.Widgets, Name = "Widgets", Icon = "M3,3 H11 V11 H3 Z M13,3 H21 V11 H13 Z M3,13 H11 V21 H3 Z M13,13 H21 V21 H13 Z" },
                new { Tab = PanelTab.Shelf, Name = "Shelf", Icon = "M10,4 H4 C2.9,4 2,4.9 2,6 V18 C2,19.1 2.9,20 4,20 H20 C21.1,20 22,19.1 22,18 V8 C22,6.9 21.1,6 20,6 H12 L10,4 Z" },
                new { Tab = PanelTab.Clipboard, Name = "Clips", Icon = "M19,3 H14.82 C14.4,1.84 13.3,1 12,1 C10.7,1 9.6,1.84 9.18,3 H5 C3.9,3 3,3.9 3,5 V19 C3,20.1 3.9,21 5,21 H19 C20.1,21 21,20.1 21,19 V5 C21,3.9 20.1,3 19,3 Z M12,3 A1,1 0 1,1 12,5 A1,1 0 1,1 12,3 Z" },
                new { Tab = PanelTab.Controls, Name = "Controls", Icon = "M3,17 V19 H9 V17 H3 Z M3,5 V7 H13 V5 H3 Z M13,21 V19 H21 V17 H13 V15 H11 V21 H13 Z M7,9 V11 H3 V13 H7 V15 H9 V9 H7 Z M21,13 V11 H11 V13 H21 Z M15,9 H17 V7 H21 V5 H17 V3 H15 V9 Z" },
                new { Tab = PanelTab.Terminal, Name = "Term", Icon = "M4,4 H20 C21.1,4 22,4.9 22,6 V18 C22,19.1 21.1,20 20,20 H4 C2.9,20 2,19.1 2,18 V6 C2,4.9 2.9,4 4,4 Z M6,9 L10,12 L6,15 V13.2 L8.3,12 L6,10.8 V9 Z M11,15 H17 V13.5 H11 V15 Z" },
                new { Tab = PanelTab.GitHub, Name = "GitHub", Icon = "M12,2 A10,10 0 0,0 8.84,21.5 C9.34,21.58 9.5,21.27 9.5,21 V19.31 C6.73,19.91 6.14,17.97 6.14,17.97 C5.68,16.81 5.03,16.5 5.03,16.5 C4.12,15.88 5.1,15.9 5.1,15.9 C6.1,15.97 6.63,16.93 6.63,16.93 C7.5,18.45 8.97,18 9.54,17.76 C9.63,17.11 9.89,16.67 10.17,16.42 C7.95,16.17 5.62,15.31 5.62,11.5 C5.62,10.39 6,9.5 6.65,8.79 C6.55,8.54 6.2,7.5 6.75,6.15 C6.75,6.15 7.59,5.88 9.5,7.17 C10.29,6.95 11.15,6.84 12,6.84 C12.85,6.84 13.71,6.95 14.5,7.17 C16.41,5.88 17.25,6.15 17.25,6.15 C17.8,7.5 17.45,8.54 17.35,8.79 C18,9.5 18.38,10.39 18.38,11.5 C18.38,15.32 16.04,16.16 13.81,16.41 C14.17,16.72 14.5,17.33 14.5,18.26 V21 C14.5,21.27 14.66,21.59 15.17,21.5 A10,10 0 0,0 12,2 Z" },
                new { Tab = PanelTab.AI, Name = "AI", Icon = "M12,2 L14.4,9.6 L22,12 L14.4,14.4 L12,22 L9.6,14.4 L2,12 L9.6,9.6 Z" },
                new { Tab = PanelTab.Settings, Name = "Setup", Icon = "M19.14,12.94 C19.18,12.64 19.2,12.33 19.2,12 C19.2,11.67 19.18,11.36 19.14,11.06 L21.16,9.48 C21.34,9.34 21.39,9.07 21.28,8.87 L19.36,5.55 C19.24,5.35 18.99,5.27 18.77,5.35 L16.39,6.31 C15.89,5.93 15.36,5.61 14.77,5.37 L14.41,2.84 C14.37,2.61 14.17,2.45 13.94,2.45 H10.06 C9.83,2.45 9.63,2.61 9.59,2.84 L9.23,5.37 C8.64,5.61 8.11,5.93 7.61,6.31 L5.23,5.35 C5.01,5.27 4.76,5.35 4.64,5.55 L2.72,8.87 C2.61,9.07 2.66,9.34 2.84,9.48 L4.86,11.06 C4.82,11.36 4.8,11.67 4.8,12 C4.8,12.33 4.82,12.64 4.86,12.94 L2.84,14.52 C2.66,14.66 2.61,14.93 2.72,15.13 L4.64,18.45 C4.76,18.65 5.01,18.73 5.23,18.65 L7.61,17.69 C8.11,18.07 8.64,18.39 9.23,18.63 L9.59,21.16 C9.63,21.39 9.83,21.55 10.06,21.55 H13.94 C14.17,21.55 14.37,21.39 14.41,21.16 L14.77,18.63 C15.36,18.39 15.89,18.07 16.39,17.69 L18.77,18.65 C18.99,18.73 19.24,18.65 19.36,18.45 L21.28,15.13 C21.39,14.93 21.34,14.66 21.16,14.52 L19.14,12.94 Z M12,15.6 A3.6,3.6 0 1,1 12,8.4 A3.6,3.6 0 1,1 12,15.6 Z" }
            };

            foreach (var d in defs)
            {
                if (d.Tab != PanelTab.Media && d.Tab != PanelTab.Settings && settings.HiddenTabs != null && settings.HiddenTabs.Contains((int)d.Tab))
                    continue;
                var tab = d.Tab;
                var iconPath = new Path
                {
                    Width = 12,
                    Height = 12,
                    Stretch = Stretch.Uniform,
                    Data = Geometry.Parse(d.Icon)
                };
                iconPath.SetResourceReference(Shape.FillProperty, "ThemeMuted");

                var label = new TextBlock
                {
                    Text = d.Name,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(5, 0, 0, 0),
                    Visibility = Visibility.Collapsed
                };
                label.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");

                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(iconPath);
                sp.Children.Add(label);

                var btn = new Button
                {
                    Style = (Style)window.FindResource("GhostBtn"),
                    Padding = new Thickness(7, 4, 7, 4),
                    Margin = new Thickness(0, 0, 2, 0),
                    Content = sp,
                    ToolTip = d.Name,
                    Tag = new object[] { iconPath, label }
                };
                AutomationProperties.SetName(btn, d.Name);
                btn.Click += delegate { SelectTab(tab, true); };
                tabButtons[tab] = btn;
                tabStrip.Children.Add(btn);
            }
        }

        private void BuildClipFilterBar()
        {
            clipFilterBar.Children.Clear();
            var cats = new[]
            {
                new { Cat = ClipboardCategory.All, Label = "All" },
                new { Cat = ClipboardCategory.Text, Label = "Text" },
                new { Cat = ClipboardCategory.Links, Label = "Links" },
                new { Cat = ClipboardCategory.Images, Label = "Images" },
                new { Cat = ClipboardCategory.Files, Label = "Files" },
                new { Cat = ClipboardCategory.Pinned, Label = "Pinned" }
            };
            foreach (var c in cats)
            {
                var cat = c.Cat;
                var btn = new Button
                {
                    Style = (Style)window.FindResource(cat == activeClipCategory ? "AccentBtn" : "GhostBtn"),
                    Content = c.Label,
                    Padding = new Thickness(8, 3, 8, 3),
                    FontSize = 10.5,
                    Margin = new Thickness(0, 0, 3, 0),
                    Tag = cat
                };
                btn.Click += delegate
                {
                    activeClipCategory = cat;
                    BuildClipFilterBar();
                    RefreshClipboardUI();
                };
                clipFilterBar.Children.Add(btn);
            }
        }

        private void BuildSettingsControls()
        {
            themeSwatchesPanel.Children.Clear();
            foreach (var t in ThemeSpec.All())
            {
                var spec = t;
                var dot = new Border
                {
                    Width = 10,
                    Height = 10,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(spec.SwatchColor),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)),
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 6, 0)
                };
                var lbl = new TextBlock { Text = spec.Name, FontSize = 11 };
                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(dot);
                sp.Children.Add(lbl);
                bool active = settings.Theme == (int)spec.Id;
                var btn = new Button
                {
                    Style = (Style)window.FindResource(active ? "AccentBtn" : "PillBtn"),
                    Content = sp,
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 0, 6, 6)
                };
                AutomationProperties.SetName(btn, spec.Name);
                btn.Click += delegate
                {
                    settings.Theme = (int)spec.Id;
                    StorageManager.SaveSettings(settings);
                    ApplyTheme(true);
                    BuildSettingsControls();
                };
                themeSwatchesPanel.Children.Add(btn);
            }

            restingModePanel.Children.Clear();
            var rModes = new[] { RestingMode.Auto, RestingMode.Lyrics, RestingMode.Clock, RestingMode.Telemetry };
            foreach (var rm in rModes)
            {
                var mode = rm;
                bool active = settings.RestingMode == (int)mode;
                var btn = new Button
                {
                    Style = (Style)window.FindResource(active ? "AccentBtn" : "PillBtn"),
                    Content = mode.ToString(),
                    Padding = new Thickness(8, 4, 8, 4),
                    FontSize = 11,
                    Margin = new Thickness(0, 0, 5, 5)
                };
                btn.Click += delegate
                {
                    settings.RestingMode = (int)mode;
                    StorageManager.SaveSettings(settings);
                    BuildSettingsControls();
                    UpdateCompactTicker();
                };
                restingModePanel.Children.Add(btn);
            }

            toggleVizStyleBtn.Content = "Visualizer: " + ((VisualizerStyle)settings.VisualizerStyle).ToString();
            cycleFocusDurBtn.Content = "Focus: " + settings.FocusMinutes + "m";
            cycleMotionBtn.Content = "Motion: " + MotionPresetLabel();
            setWeatherCityInput.Text = settings.WeatherCity ?? "";

            behaviorTogglesPanel.Children.Clear();
            AddBehaviorToggle("Hide when maximized", settings.HideFullscreen, delegate
            {
                settings.HideFullscreen = !settings.HideFullscreen;
                StorageManager.SaveSettings(settings);
                BuildSettingsControls();
            });
            AddBehaviorToggle("Slim Idle", settings.SlimIdle, delegate
            {
                settings.SlimIdle = !settings.SlimIdle;
                StorageManager.SaveSettings(settings);
                BuildSettingsControls();
                UpdateTargetGeometry();
            });
            AddBehaviorToggle("Hover to Open", settings.HoverToOpen, delegate
            {
                settings.HoverToOpen = !settings.HoverToOpen;
                StorageManager.SaveSettings(settings);
                BuildSettingsControls();
            });
            AddBehaviorToggle("Album Wash", settings.AlbumBackdrop, delegate
            {
                settings.AlbumBackdrop = !settings.AlbumBackdrop;
                StorageManager.SaveSettings(settings);
                BuildSettingsControls();
                UpdateAlbumWashOpacity();
            });
            AddBehaviorToggle("Compact Lyrics", settings.CompactLyrics, delegate
            {
                settings.CompactLyrics = !settings.CompactLyrics;
                StorageManager.SaveSettings(settings);
                BuildSettingsControls();
                UpdateCompactTicker();
            });
            AddBehaviorToggle("Alt+N Hotkey", settings.GlobalHotkeyEnabled, delegate
            {
                settings.GlobalHotkeyEnabled = !settings.GlobalHotkeyEnabled;
                StorageManager.SaveSettings(settings);
                RegisterGlobalHotkeys();
                BuildSettingsControls();
            });
            AddBehaviorToggle("Allow Screenshots", settings.AllowScreenCapture, delegate
            {
                settings.AllowScreenCapture = !settings.AllowScreenCapture;
                StorageManager.SaveSettings(settings);
                if (handle != IntPtr.Zero)
                    Native.SetWindowDisplayAffinity(handle, settings.AllowScreenCapture ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);
                if (settings.AllowScreenCapture) backdropImage.Source = null;
                BuildSettingsControls();
            });
        }

        private void AddBehaviorToggle(string label, bool isOn, Action onClick)
        {
            var btn = new Button
            {
                Style = (Style)window.FindResource(isOn ? "AccentBtn" : "PillBtn"),
                Content = (isOn ? "ON · " : "OFF · ") + label,
                Padding = new Thickness(9, 5, 9, 5),
                FontSize = 11,
                Margin = new Thickness(0, 0, 6, 6)
            };
            btn.Click += delegate { onClick(); };
            AutomationProperties.SetName(btn, label);
            behaviorTogglesPanel.Children.Add(btn);
        }

        private void ApplyTheme(bool refreshRender)
        {
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            window.Resources["ThemeText"] = FreezeBrush(theme.TextPrimary);
            window.Resources["ThemeMuted"] = FreezeBrush(theme.TextMuted);
            window.Resources["ThemeAccent"] = FreezeBrush(theme.Accent);
            window.Resources["ThemeAccentText"] = FreezeBrush(theme.AccentText);
            window.Resources["ThemeCard"] = FreezeBrush(theme.CardFill);
            window.Resources["ThemeBorder"] = FreezeBrush(theme.CardBorder);
            window.Resources["ThemeControl"] = FreezeBrush(theme.ControlFill);

            fillStop0.Color = theme.FillStart;
            fillStop1.Color = theme.FillEnd;
            rimStop0.Color = theme.RimTop;
            rimStop1.Color = theme.RimBottom;

            backdropImage.Opacity = theme.IsGlass ? 0.94 : 0.0;
            Find<Path>("SurfaceReflection").Opacity = theme.IsGlass ? 1 : 0;
            shellGradient.MappingMode = theme.IsGlass ? BrushMappingMode.Absolute : BrushMappingMode.RelativeToBoundingBox;
            shellGradient.EndPoint = theme.IsGlass ? new Point(HostWidth * 0.4, HostHeight) : new Point(0.4, 1);
            UpdateAlbumWashOpacity();
            if (refreshRender)
            {
                RenderMediaProgress();
                if (activeTab == PanelTab.GitHub) OnGitHubUpdated();
                SelectTab(activeTab, false);
            }
        }

        private static SolidColorBrush FreezeBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void UpdateAlbumWashOpacity()
        {
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            bool show = settings.AlbumBackdrop && media.Current.HasSession && media.Current.Artwork != null && !theme.IsLight;
            albumWash.Opacity = show ? (theme.IsGlass ? 0.12 : 0.24) : 0.0;
        }

        private void ToggleNotchIslandMode()
        {
            var next = settings.Shape == (int)NotchShape.Island ? NotchShape.Notch : NotchShape.Island;
            SetShapeMode(next);
        }

        private void SetShapeMode(NotchShape shape)
        {
            settings.Shape = (int)shape;
            StorageManager.SaveSettings(settings);
            ApplyShapeModeVisuals();
            UpdateTargetGeometry();
            ShowToast(shape == NotchShape.Island ? "Floating Island Mode" : "Top Notch Mode", -1);
        }

        private void ApplyShapeModeVisuals()
        {
            bool isIsland = settings.Shape == (int)NotchShape.Island;
            modeToggleLabel.Text = isIsland ? "Island" : "Notch";
            modeToggleIcon.Data = Geometry.Parse(isIsland
                ? "M4,4 H16 A4,4 0 0,1 16,12 H4 A4,4 0 0,1 4,4 Z"
                : "M0,0 L18,0 L15,9 L3,9 Z");
            setModeNotchBtn.Style = (Style)window.FindResource(isIsland ? "PillBtn" : "AccentBtn");
            setModeIslandBtn.Style = (Style)window.FindResource(isIsland ? "AccentBtn" : "PillBtn");
            AutomationProperties.SetName(setModeNotchBtn, "Notch Mode");
            AutomationProperties.SetName(setModeIslandBtn, "Island Mode");
        }

        private void SelectTab(PanelTab tab, bool animateResize)
        {
            activeTab = tab;
            foreach (var kv in tabControls)
            {
                kv.Value.Visibility = kv.Key == tab ? Visibility.Visible : Visibility.Collapsed;
            }
            foreach (var kv in tabButtons)
            {
                bool active = kv.Key == tab;
                var pair = kv.Value.Tag as object[];
                if (pair != null && pair.Length == 2)
                {
                    var icon = (Path)pair[0];
                    var lbl = (TextBlock)pair[1];
                    icon.SetResourceReference(Shape.FillProperty, active ? "ThemeAccentText" : "ThemeMuted");
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, active ? "ThemeAccentText" : "ThemeText");
                    lbl.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
                kv.Value.Style = (Style)window.FindResource(active ? "AccentBtn" : "GhostBtn");
                kv.Value.Padding = active ? new Thickness(9, 4, 10, 4) : new Thickness(7, 4, 7, 4);
            }

            if (tab == PanelTab.Media) { UpdateMediaUI(); RenderMediaProgress(); }
            else if (tab == PanelTab.Widgets) { UpdateFocusUI(); OnWeatherUpdated(); UpdateTelemetryUI(); }
            else if (tab == PanelTab.Shelf) { RefreshShelfUI(); }
            else if (tab == PanelTab.Clipboard) { RefreshClipboardUI(); }
            else if (tab == PanelTab.Controls) { UpdateControlsUI(); }
            else if (tab == PanelTab.GitHub) { OnGitHubUpdated(); }
            else if (tab == PanelTab.AI) { RefreshAiTools(); }

            Size targetExp = GetExpandedSize(tab);
            expandedLayer.Width = Math.Max(120.0, targetExp.Width - 40.0);
            expandedLayer.Height = Math.Max(80.0, targetExp.Height - 24.0);
            expandedTranslate.X = (HostWidth - expandedLayer.Width) * 0.5;

            if (animateResize && expanded)
            {
                animator.TabFade.Snap(0.0);
                animator.TabFade.SetTarget(1.0, 0.27 * GetMotionScale(), 1.0);
                UpdateTargetGeometry();
            }
            else
            {
                animator.TabFade.Snap(1.0);
                moduleHost.Opacity = 1.0;
            }
        }

        private string MotionPresetLabel()
        {
            if (settings.MotionPreset == 0) return "Crisp";
            if (settings.MotionPreset == 2) return "Silky";
            return "Fluid";
        }

        private double GetMotionScale()
        {
            if (settings.MotionPreset == 0) return 0.78;
            if (settings.MotionPreset == 2) return 1.24;
            return 1.0;
        }

        public void Open(PanelTab? tab)
        {
            Open(tab, false);
        }

        public void Open(PanelTab? tab, bool fromHover)
        {
            if (settings.HideFullscreen && Native.IsMaximizedOrFullscreenForeground(handle, Native.GetTargetScreen(settings.MonitorIndex))) return;
            if (tab.HasValue) SelectTab(tab.Value, false);
            if (!window.IsVisible) window.Show();
            pillHost.Visibility = Visibility.Visible;
            fullscreenHidden = false;
            openedByHover = fromHover;
            hoverLeaveSince = DateTime.MaxValue;
            animator.HideProgress.SetTarget(0.0, 0.36 * GetMotionScale(), 0.90);
            expanded = true;
            UpdateTargetGeometry();
            if (!fromHover)
            {
                window.Activate();
                window.Focus();
            }
            media.Refresh();
        }

        public void Collapse()
        {
            if (!expanded) return;
            expanded = false;
            openedByHover = false;
            hoverLeaveSince = DateTime.MaxValue;
            suppressHoverOpenUntil = DateTime.UtcNow.AddMilliseconds(250);
            UpdateTargetGeometry();
        }

        private void UpdateTargetGeometry()
        {
            bool isIsland = settings.Shape == (int)NotchShape.Island;
            double targetW = GetCompactWidth();
            double targetH = GetCompactHeight();
            double targetTopY = isIsland ? (expanded ? 12.0 : 9.0) : 0.0;
            double targetRadius = expanded ? 24.0 : (isIsland ? targetH * 0.5 : (settings.SlimIdle ? 12.5 : 16.0));
            double targetFlare = isIsland ? 0.0 : 1.0;

            double scale = GetMotionScale();
            double sizeResp = (expanded ? 0.38 : (hovered ? 0.28 : 0.32)) * scale;
            double sizeDamp = expanded ? 0.92 : 1.0;

            animator.Width.SetTarget(targetW, sizeResp, sizeDamp);
            animator.Height.SetTarget(targetH, sizeResp, sizeDamp);
            animator.TopY.SetTarget(targetTopY, 0.46 * scale, 0.85);
            animator.CornerRadius.SetTarget(targetRadius, 0.44 * scale, 0.86);
            animator.EarFlare.SetTarget(targetFlare, 0.48 * scale, 0.85);
            animator.ExpandProgress.SetTarget(expanded ? 1.0 : 0.0, (expanded ? 0.42 : 0.34) * scale, 0.91);
            animator.Wake();
        }

        private void OnAnimationFrame(double nowSec, double dt, bool shapeChanged)
        {
            wavePhase = nowSec;
            double w = Math.Max(80.0, animator.Width.Value);
            double h = Math.Max(20.0, animator.Height.Value);
            double topY = Math.Max(0.0, animator.TopY.Value);
            double radius = Math.Max(6.0, animator.CornerRadius.Value);
            double flare = Math.Max(0.0, Math.Min(1.0, animator.EarFlare.Value));
            double ep = Math.Max(0.0, Math.Min(1.0, animator.ExpandProgress.Value));
            double hide = Math.Max(0.0, Math.Min(1.0, animator.HideProgress.Value));

            double originX = (HostWidth - w) * 0.5;
            if (shapeChanged || !hasRenderedShell)
            {
                hasRenderedShell = true;
                var geom = NotchRenderer.BuildShellGeometry(originX, topY, w, h, radius, flare);
                var rimGeom = NotchRenderer.BuildRimGeometry(originX, topY, w, h, radius, flare);
                shellFill.Data = geom;
                shellRim.Data = rimGeom;
                clippedSurface.Clip = geom;

                // GPU-scaled shadow plate aligned to pill rect (zero Path tessellation per frame)
                shadowScale.ScaleX = w / 200.0;
                shadowScale.ScaleY = h / 100.0;
                shadowTranslate.X = originX;
                shadowTranslate.Y = topY + 4.0 + ep * 4.0;

                // Keep compact pill & glass backdrop aligned to animated pill bounds without layout reflow
                double baseCompactW = settings.SlimIdle ? 174.0 : 228.0;
                if (DateTime.UtcNow < toastUntil && !expanded) baseCompactW = 264.0;
                double baseCompactH = settings.SlimIdle ? 25.0 : 34.0;
                if (!expanded && Math.Abs(compactBtn.Width - baseCompactW) > 0.5) compactBtn.Width = baseCompactW;
                if (!expanded && Math.Abs(compactBtn.Height - baseCompactH) > 0.5) compactBtn.Height = baseCompactH;
                compactTranslate.X = (HostWidth - compactBtn.Width) * 0.5;
                compactTranslate.Y = topY + Math.Max(0.0, (h - compactBtn.Height) * 0.16);

            }

            shadowPlate.Opacity = Math.Max(0.0, Math.Min(0.68, (1.0 - flare) * 0.36 + ep * 0.28));
            hideSlideTransform.Y = -46.0 * hide;
            pillHost.Opacity = 1.0 - hide;
            if (fullscreenHidden && hide >= 0.995 && window.IsVisible)
            {
                pillHost.Visibility = Visibility.Collapsed;
                window.Hide();
            }

            if (ep < 0.42)
            {
                double t = Math.Max(0.0, Math.Min(1.0, 1.0 - ep / 0.36));
                double smooth = t * t * (3.0 - 2.0 * t);
                compactBtn.Visibility = Visibility.Visible;
                compactBtn.IsHitTestVisible = ep < 0.25;
                compactBtn.Opacity = smooth;
                double cs = 0.96 + 0.04 * smooth;
                compactScale.ScaleX = cs;
                compactScale.ScaleY = cs;
            }
            else
            {
                compactBtn.Visibility = Visibility.Hidden;
                compactBtn.IsHitTestVisible = false;
                compactBtn.Opacity = 0.0;
            }

            if (ep > 0.04)
            {
                double t = Math.Max(0.0, Math.Min(1.0, (ep - 0.04) / 0.88));
                double smooth = t * t * (3.0 - 2.0 * t);
                expandedLayer.Visibility = Visibility.Visible;
                expandedLayer.IsHitTestVisible = ep > 0.55;
                expandedLayer.Opacity = smooth;
                double scX = 0.97 + 0.03 * smooth;
                double scY = 0.94 + 0.06 * smooth;
                expandedScale.ScaleX = scX;
                expandedScale.ScaleY = scY;
                expandedTranslate.X = (HostWidth - expandedLayer.Width) * 0.5;
                expandedTranslate.Y = topY + 10.0 - 4.0 * (1.0 - smooth);
            }
            else
            {
                expandedLayer.Visibility = Visibility.Hidden;
                expandedLayer.IsHitTestVisible = false;
                expandedLayer.Opacity = 0.0;
            }

            moduleHost.Opacity = Math.Max(0.0, Math.Min(1.0, animator.TabFade.Value));
            tabTransition.Y = 5.0 * (1.0 - moduleHost.Opacity);
            smoothedAudioPeak += (audioPeak - smoothedAudioPeak) * Math.Min(1.0, dt * 11.0);

            if (!expanded && !fullscreenHidden)
            {
                RenderVisualizer(nowSec);
            }
            else if (expanded && activeTab == PanelTab.Media && media.Current.IsPlaying)
            {
                RenderMediaProgress();
            }
        }

        private void EnsureVisualizerVisuals(int style)
        {
            if (builtVizStyle == style) return;
            builtVizStyle = style;
            visualizerCanvas.Children.Clear();
            if (style == (int)VisualizerStyle.Pixels)
            {
                for (int c = 0; c < 4; c++)
                {
                    for (int r = 0; r < 3; r++)
                    {
                        var px = new Rectangle { Width = 3, Height = 3, RadiusX = 1, RadiusY = 1 };
                        Canvas.SetLeft(px, c * 4.5);
                        Canvas.SetTop(px, r * 4.5 + 0.5);
                        vizPixels[c * 3 + r] = px;
                        visualizerCanvas.Children.Add(px);
                    }
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    var bar = new Rectangle { Width = 2.6, Height = 4, RadiusX = 1.3, RadiusY = 1.3 };
                    Canvas.SetLeft(bar, i * 4.5 + 1);
                    Canvas.SetTop(bar, 5);
                    vizBars[i] = bar;
                    visualizerCanvas.Children.Add(bar);
                }
            }
        }

        private void RenderVisualizer(double t)
        {
            EnsureVisualizerVisuals(settings.VisualizerStyle);
            var m = media.Current;
            bool playing = m.IsPlaying && SystemParameters.ClientAreaAnimation;
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            Color barColor = (settings.AlbumBackdrop && m.HasAccentColor) ? m.AccentColor : theme.Accent;
            if (visualizerBrush == null || visualizerBrush.Color != barColor)
                visualizerBrush = FreezeBrush(barColor);
            var brush = visualizerBrush;

            double energy = playing ? Math.Max(0.20, Math.Min(1.0, smoothedAudioPeak * 1.85)) : 0.15;
            if (settings.VisualizerStyle == (int)VisualizerStyle.Pixels)
            {
                int cols = 4, rows = 3;
                for (int c = 0; c < cols; c++)
                {
                    double level = playing
                        ? energy * (0.45 + 0.55 * Math.Abs(Math.Sin(t * 4.4 + c * 1.45)))
                        : (c == 1 || c == 2 ? 0.5 : 0.25);
                    int lit = Math.Max(1, (int)Math.Round(level * rows));
                    for (int r = 0; r < rows; r++)
                    {
                        bool on = (rows - 1 - r) < lit;
                        var px = vizPixels[c * 3 + r];
                        px.Fill = brush;
                        px.Opacity = on ? 1.0 : 0.22;
                    }
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                {
                    double bh = playing
                        ? 3.0 + 10.5 * energy * Math.Abs(Math.Sin(t * 4.8 + i * 1.6))
                        : 3.0 + (i == 1 ? 5.0 : i == 2 ? 8.0 : i * 1.5);
                    var bar = vizBars[i];
                    bar.Fill = brush;
                    bar.Height = bh;
                    Canvas.SetTop(bar, (14.0 - bh) * 0.5);
                }
            }
        }

        private static T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            while (child != null)
            {
                var found = child as T;
                if (found != null) return found;
                child = VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        private bool IsCursorOverPill(double marginDip)
        {
            try
            {
                Native.WinPoint pt;
                if (!Native.GetCursorPos(out pt)) return hovered;
                Point dip = window.PointFromScreen(new Point(pt.X, pt.Y));
                double w = animator.Width.Value;
                double h = animator.Height.Value;
                double left = (HostWidth - w) * 0.5;
                double top = animator.TopY.Value;
                return dip.X >= left - marginDip &&
                       dip.X <= left + w + marginDip &&
                       dip.Y >= top - marginDip &&
                       dip.Y <= top + h + marginDip;
            }
            catch (Exception)
            {
                return hovered;
            }
        }

        private bool IsTypingInTextInput()
        {
            return window.IsActive && Keyboard.FocusedElement is TextBox;
        }

        private void OnTick(object sender, EventArgs e)
        {
            tickCount++;
            var scr = Native.GetTargetScreen(settings.MonitorIndex);

            // Hover auto-collapse check (~60ms cadence): shrink back 300ms after cursor leaves pill bounds
            if (expanded && (openedByHover || settings.HoverToOpen))
            {
                bool keepOpen = IsCursorOverPill(4.0) ||
                                Mouse.LeftButton == MouseButtonState.Pressed ||
                                IsTypingInTextInput() ||
                                suppressDeactivateCollapse;
                if (keepOpen)
                {
                    hoverLeaveSince = DateTime.MaxValue;
                }
                else
                {
                    if (hoverLeaveSince == DateTime.MaxValue)
                        hoverLeaveSince = DateTime.UtcNow;
                    else if ((DateTime.UtcNow - hoverLeaveSince).TotalMilliseconds >= 300)
                        Collapse();
                }
            }

            // Hide over maximized and fullscreen apps every ~240ms.
            if (tickCount % 4 == 0)
            {
                bool isFs = settings.HideFullscreen && Native.IsMaximizedOrFullscreenForeground(handle, scr);
                if (isFs != fullscreenHidden)
                {
                    fullscreenHidden = isFs;
                    if (isFs)
                    {
                        if (expanded) Collapse();
                        animator.HideProgress.SetTarget(1.0, 0.36 * GetMotionScale(), 0.90);
                        animator.Wake();
                    }
                    else
                    {
                        if (!window.IsVisible) window.Show();
                        pillHost.Visibility = Visibility.Visible;
                        animator.HideProgress.SetTarget(0.0, 0.40 * GetMotionScale(), 0.88);
                        animator.Wake();
                    }
                }
            }

            if (tickCount % 6 == 0) media.Refresh();
            var m = media.Current;
            if (m.IsPlaying) RefreshAudioPeak();
            else audioPeak = 0;
            animator.SetContinuous(m.IsPlaying && !fullscreenHidden && SystemParameters.ClientAreaAnimation);

            if (tickCount % 4 == 0 && m.HasSession && !string.IsNullOrWhiteSpace(m.Title))
            {
                lyrics.EnsureLoaded(m.Title, m.Artist, m.Duration.TotalSeconds, delegate
                {
                    window.Dispatcher.BeginInvoke(new Action(UpdateLyricsDisplay));
                });
            }

            if (tickCount % 16 == 0)
            {
                telemetry.Sample();
                if (expanded && activeTab == PanelTab.Widgets) UpdateTelemetryUI();
            }

            // Glass backdrop capture refresh (only when excluded from capture so glass never self-loops)
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            if (theme.IsGlass && !settings.AllowScreenCapture && !fullscreenHidden && animator.IsShapeSettled &&
                !backdropCapturePending && (DateTime.UtcNow - lastBackdropCapture).TotalMilliseconds > 420)
            {
                RefreshBackdropCrop(scr);
            }

            // Toast expiry
            if (toastStrip.Visibility == Visibility.Visible && DateTime.UtcNow >= toastUntil)
            {
                toastStrip.Visibility = Visibility.Collapsed;
                compactStatusText.Visibility = Visibility.Visible;
                if (!expanded) UpdateTargetGeometry();
            }

            if (tickCount % 3 == 0)
            {
                UpdateFocusUI();
                UpdateCompactTicker();
                if (expanded)
                {
                    if (activeTab == PanelTab.Media) { UpdateMediaUI(); UpdateLyricsDisplay(); RenderMediaProgress(); }
                    else if (activeTab == PanelTab.Controls && tickCount % 12 == 0) UpdateControlsUI();
                }
            }
        }

        private void RefreshBackdropCrop(Forms.Screen scr)
        {
            lastBackdropCapture = DateTime.UtcNow;
            try
            {
                var src = PresentationSource.FromVisual(window);
                double sx = 1.0, sy = 1.0;
                if (src != null && src.CompositionTarget != null)
                {
                    sx = src.CompositionTarget.TransformToDevice.M11;
                    sy = src.CompositionTarget.TransformToDevice.M22;
                }
                // Capture the fixed host area. The animated shell clips this image without stretching it.
                int px = (int)Math.Round(window.Left * sx);
                int py = (int)Math.Round(window.Top * sy);
                int pw = (int)Math.Round(HostWidth * sx);
                int ph = (int)Math.Round(HostHeight * sy);
                int theme = settings.Theme;
                double left = window.Left, top = window.Top;
                backdropCapturePending = true;
                Task.Run(delegate
                {
                    float lum;
                    var crop = Native.CaptureScreenCrop(px, py, pw, ph, 3, out lum);
                    try
                    {
                        if (window.Dispatcher.HasShutdownStarted) return;
                        window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                        {
                            backdropCapturePending = false;
                            if (disposed || crop == null || settings.AllowScreenCapture || fullscreenHidden ||
                                theme != settings.Theme ||
                                left != window.Left || top != window.Top) return;
                            // Native capture returns a frozen bitmap, safe to hand to WPF here.
                            backdropImage.Source = crop;
                            measuredBackdropLum = lum;
                        }));
                    }
                    catch (InvalidOperationException) { /* Dispatcher is shutting down. */ }
                });
            }
            catch (Exception) { }
        }

        private void RefreshAudioPeak()
        {
            if (audioSamplePending) return;
            audioSamplePending = true;
            Task.Run(delegate
            {
                float peak = AudioController.GetOutputPeak();
                try
                {
                    if (window.Dispatcher.HasShutdownStarted) return;
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                    {
                        audioSamplePending = false;
                        if (!disposed) audioPeak = media.Current.IsPlaying ? peak : 0;
                    }));
                }
                catch (InvalidOperationException) { /* Dispatcher is shutting down. */ }
            });
        }

        private void PositionHostWindow()
        {
            var scr = Native.GetTargetScreen(settings.MonitorIndex);
            var src = PresentationSource.FromVisual(window);
            double sx = 1.0, sy = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                sx = src.CompositionTarget.TransformFromDevice.M11;
                sy = src.CompositionTarget.TransformFromDevice.M22;
            }
            double monWidthDip = scr.Bounds.Width * sx;
            double monLeftDip = scr.Bounds.Left * sx;
            double monTopDip = scr.Bounds.Top * sy;
            window.Left = Math.Round(monLeftDip + (monWidthDip - HostWidth) * 0.5);
            window.Top = monTopDip;
        }

        private void ShowToast(string message, double barPercent)
        {
            toastLabel.Text = message;
            toastBarPercent = barPercent;
            if (barPercent >= 0)
            {
                toastBarBg.Visibility = Visibility.Visible;
                toastBarFill.Width = Math.Max(0, Math.Min(46.0, 46.0 * (barPercent / 100.0)));
            }
            else
            {
                toastBarBg.Visibility = Visibility.Collapsed;
            }
            toastStrip.Visibility = Visibility.Visible;
            compactStatusText.Visibility = Visibility.Collapsed;
            toastUntil = DateTime.UtcNow.AddSeconds(2.1);
            if (!expanded) UpdateTargetGeometry();
        }

        private void UpdateCompactTicker()
        {
            var m = media.Current;
            if (!Object.ReferenceEquals(lastArtwork, m.Artwork))
            {
                lastArtwork = m.Artwork;
                albumWash.Source = lastArtwork;
                compactArt.Background = lastArtwork == null ? null : new ImageBrush(lastArtwork) { Stretch = Stretch.UniformToFill };
                UpdateAlbumWashOpacity();
            }

            if (m.HasSession && m.Artwork != null)
            {
                compactArtWrap.Visibility = Visibility.Visible;
                compactMark.Visibility = Visibility.Collapsed;
            }
            else
            {
                compactArtWrap.Visibility = Visibility.Collapsed;
                compactMark.Visibility = Visibility.Visible;
            }

            var mode = (RestingMode)settings.RestingMode;
            string text = DateTime.Now.ToString("HH:mm");

            if (mode == RestingMode.Telemetry)
            {
                var t = telemetry.Current;
                text = string.Format("CPU {0:0}% · RAM {1:0}%", t.CpuPercent, t.RamPercent);
            }
            else if (mode == RestingMode.Clock)
            {
                text = focusWatch.IsRunning ? "Focus " + focusCountdownText.Text : DateTime.Now.ToString("ddd HH:mm");
            }
            else if (mode == RestingMode.Lyrics)
            {
                string line = m.HasTimeline ? lyrics.GetActiveLine(m.Position.TotalSeconds) : "";
                text = !string.IsNullOrEmpty(line) ? line : (m.HasSession && !string.IsNullOrWhiteSpace(m.Title) ? m.Title : DateTime.Now.ToString("HH:mm"));
            }
            else // Auto
            {
                if (focusWatch.IsRunning)
                    text = "Focus · " + focusCountdownText.Text;
                else if (m.HasSession && m.IsPlaying)
                {
                    string line = (settings.CompactLyrics && m.HasTimeline) ? lyrics.GetActiveLine(m.Position.TotalSeconds) : "";
                    text = !string.IsNullOrEmpty(line) ? line : (string.IsNullOrWhiteSpace(m.Title) ? "Playing" : m.Title);
                }
                else if (weather.Current.Loaded)
                    text = string.Format("{0}° · {1}", weather.Current.TempC, DateTime.Now.ToString("HH:mm"));
            }
            compactStatusText.Text = text;
        }

        private void UpdateMediaUI()
        {
            var m = media.Current;
            mediaSourceBadge.Text = m.HasSession ? m.SourceApp : "No Session";
            progressStyleLabel.Text = ((ProgressBarStyle)settings.ProgressStyle).ToString();
            mediaTrack.Text = m.HasSession ? (string.IsNullOrWhiteSpace(m.Title) ? "Media session" : m.Title) : "Nothing playing";
            string sub = m.HasSession
                ? (string.IsNullOrWhiteSpace(m.Artist) ? (m.IsPlaying ? "Playing" : "Paused") : m.Artist)
                : "Start Spotify, Chrome, or any Windows media app";
            if (!string.IsNullOrWhiteSpace(m.AlbumTitle)) sub += " · " + m.AlbumTitle;
            mediaArtist.Text = sub;

            mediaArt.Background = m.Artwork == null ? null : new ImageBrush(m.Artwork) { Stretch = Stretch.UniformToFill };
            prevBtn.IsEnabled = m.CanPrevious;
            nextBtn.IsEnabled = m.CanNext;
            playBtn.IsEnabled = m.CanTogglePlayPause;
            shuffleBtn.IsEnabled = m.CanShuffle;
            repeatBtn.IsEnabled = m.CanRepeat;
            shuffleIcon.SetResourceReference(Shape.FillProperty, m.IsShuffleActive ? "ThemeAccent" : "ThemeMuted");
            repeatIcon.SetResourceReference(Shape.FillProperty, m.RepeatMode != Windows.Media.MediaPlaybackAutoRepeatMode.None ? "ThemeAccent" : "ThemeMuted");
            playIcon.Data = Geometry.Parse(m.IsPlaying ? "M6,5 H10 V19 H6 Z M14,5 H18 V19 H14 Z" : "M8,5 V19 L19,12 Z");

            mediaElapsed.Text = m.HasTimeline ? FormatTime(m.Position) : "--:--";
            mediaDuration.Text = m.HasTimeline ? FormatTime(m.Duration) : "--:--";
        }

        private void UpdateLyricsDisplay()
        {
            var m = media.Current;
            var res = lyrics.Current;
            if (!m.HasSession)
            {
                lyricCurrentLine.Text = "Synced karaoke lyrics load automatically when music plays";
                lyricNextLine.Visibility = Visibility.Collapsed;
                return;
            }
            if (res != null && res.HasSynced)
            {
                int idx = lyrics.GetActiveIndex(m.Position.TotalSeconds);
                if (idx < 0) idx = 0;
                lyricCurrentLine.Text = res.SyncedLines[idx].Text;
                if (fullLyricsExpanded && idx + 1 < res.SyncedLines.Count)
                {
                    var nextLines = new StringBuilder();
                    for (int k = idx + 1; k < Math.Min(res.SyncedLines.Count, idx + 4); k++)
                    {
                        if (nextLines.Length > 0) nextLines.Append("\n");
                        nextLines.Append(res.SyncedLines[k].Text);
                    }
                    lyricNextLine.Text = nextLines.ToString();
                    lyricNextLine.Visibility = Visibility.Visible;
                }
                else if (idx + 1 < res.SyncedLines.Count)
                {
                    lyricNextLine.Text = res.SyncedLines[idx + 1].Text;
                    lyricNextLine.Visibility = Visibility.Visible;
                }
                else
                {
                    lyricNextLine.Visibility = Visibility.Collapsed;
                }
            }
            else if (res != null && !string.IsNullOrWhiteSpace(res.PlainText))
            {
                string[] lines = res.PlainText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                lyricCurrentLine.Text = lines.Length > 0 ? lines[0] : "Lyrics available";
                lyricNextLine.Text = lines.Length > 1 ? lines[1] : "";
                lyricNextLine.Visibility = lines.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                lyricCurrentLine.Text = "Searching LRCLIB synced lyrics...";
                lyricNextLine.Visibility = Visibility.Collapsed;
            }
        }

        private void RenderMediaProgress()
        {
            var m = media.Current;
            double ratio = (m.HasTimeline && m.Duration.TotalSeconds > 0.1)
                ? m.Position.TotalSeconds / m.Duration.TotalSeconds
                : 0.0;
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            Color accent = (settings.AlbumBackdrop && m.HasAccentColor) ? m.AccentColor : theme.Accent;
            Color track = theme.IsLight ? Color.FromArgb(42, 15, 23, 42) : Color.FromArgb(48, 255, 255, 255);
            NotchRenderer.RenderProgressBar(progressCanvas, (ProgressBarStyle)settings.ProgressStyle, ratio, wavePhase, accent, track, m.IsPlaying);
        }

        private void UpdateFocusUI()
        {
            int totalSec = Math.Max(60, settings.FocusMinutes * 60);
            int remaining = Math.Max(0, totalSec - (int)focusWatch.Elapsed.TotalSeconds);
            if (remaining == 0 && focusWatch.IsRunning)
            {
                focusWatch.Stop();
                focusFinished = true;
                tray.ShowBalloonTip(4000, "NotchX", "Focus session complete!", Forms.ToolTipIcon.Info);
                ShowToast("Focus Complete!", -1);
            }
            focusCountdownText.Text = FormatTime(TimeSpan.FromSeconds(remaining));
            focusStartBtn.Content = focusWatch.IsRunning ? "Pause" : (focusFinished ? "Restart" : (focusWatch.ElapsedTicks > 0 ? "Resume" : "Start"));
            focusStatusText.Text = focusFinished ? "SESSION COMPLETE" : (focusWatch.IsRunning ? "FOCUSING" : "DEEP FOCUS");
        }

        private void OnWeatherUpdated()
        {
            window.Dispatcher.BeginInvoke(new Action(delegate
            {
                var w = weather.Current;
                if (w.Loaded)
                {
                    weatherTempText.Text = w.TempC + "°";
                    weatherRangeText.Text = string.Format("H {0}°  L {1}°", w.HighC, w.LowC);
                    weatherCityText.Text = w.City + " · " + w.Condition;
                }
                else if (w.Loading)
                {
                    weatherCityText.Text = "Updating weather...";
                }
                else
                {
                    weatherCityText.Text = string.IsNullOrEmpty(w.Error) ? "Weather unavailable" : w.Error;
                }
            }));
        }

        private void UpdateTelemetryUI()
        {
            var t = telemetry.Current;
            teleCpuText.Text = string.Format("CPU {0:0}%", t.CpuPercent);
            teleRamText.Text = string.Format("RAM {0:0}% ({1:0.0} GB)", t.RamPercent, t.RamUsedGb);
            string net = t.NetDownKbps >= 1024 ? string.Format("{0:0.0} MB/s", t.NetDownKbps / 1024f) : string.Format("{0:0} KB/s", t.NetDownKbps);
            if (t.HasBattery) net += string.Format(" · {0}%{1}", t.BatteryPercent, t.IsCharging ? "+" : "");
            teleNetBatText.Text = net;
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            NotchRenderer.RenderSparkline(cpuSparkline, t.CpuHistory, theme.Accent, 100.0);
        }

        private void AddReminderFromInput()
        {
            string txt = reminderInput.Text.Trim();
            if (string.IsNullOrEmpty(txt)) return;
            reminderInput.Text = "";
            persistent.Reminders.Insert(0, new ReminderItem
            {
                Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                Text = txt,
                Done = false
            });
            StorageManager.SaveState(persistent);
            RefreshRemindersUI();
        }

        private void RefreshRemindersUI()
        {
            remindersList.Children.Clear();
            if (persistent.Reminders.Count == 0)
            {
                var empty = new TextBlock { Text = "No reminders yet", FontSize = 10.5, Margin = new Thickness(2, 6, 0, 0) };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                remindersList.Children.Add(empty);
                return;
            }
            foreach (var r in persistent.Reminders)
            {
                var item = r;
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var toggleBtn = new Button
                {
                    Style = (Style)window.FindResource("GhostBtn"),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(2, 2, 4, 2),
                    Content = new TextBlock
                    {
                        Text = (item.Done ? "[x] " : "[ ] ") + item.Text,
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
                        Opacity = item.Done ? 0.55 : 1.0
                    }
                };
                toggleBtn.Click += delegate
                {
                    item.Done = !item.Done;
                    StorageManager.SaveState(persistent);
                    RefreshRemindersUI();
                };
                var delBtn = new Button
                {
                    Style = (Style)window.FindResource("GhostBtn"),
                    Content = "×",
                    FontSize = 12,
                    Padding = new Thickness(5, 0, 5, 0)
                };
                delBtn.Click += delegate
                {
                    persistent.Reminders.Remove(item);
                    StorageManager.SaveState(persistent);
                    RefreshRemindersUI();
                };
                Grid.SetColumn(delBtn, 1);
                row.Children.Add(toggleBtn);
                row.Children.Add(delBtn);
                remindersList.Children.Add(row);
            }
        }

        private void LoadPersistedShelfAndClips()
        {
            foreach (string path in persistent.ShelfPaths)
            {
                if (File.Exists(path) || Directory.Exists(path))
                    AddShelfItemInternal(path);
            }
            foreach (var clip in persistent.PinnedClips)
            {
                clipboardItems.Add(clip);
            }
            RefreshShelfUI();
            RefreshClipboardUI();
        }

        private void AddShelfPaths(string[] paths)
        {
            if (paths == null) return;
            int added = 0;
            foreach (string p in paths)
            {
                if (string.IsNullOrWhiteSpace(p) || (!File.Exists(p) && !Directory.Exists(p))) continue;
                bool exists = false;
                foreach (var cur in shelfItems)
                {
                    if (string.Equals(cur.FullPath, p, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                }
                if (!exists)
                {
                    AddShelfItemInternal(p);
                    added++;
                }
            }
            if (added > 0)
            {
                SaveShelfAndState();
                RefreshShelfUI();
                ShowToast("Added " + added + " to Shelf", -1);
            }
        }

        private void AddShelfItemInternal(string path)
        {
            long size = 0;
            try { if (File.Exists(path)) size = new FileInfo(path).Length; } catch (Exception) { }
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            bool isImg = ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif";
            shelfItems.Insert(0, new ShelfFileItem
            {
                FullPath = path,
                Name = System.IO.Path.GetFileName(path),
                SizeBytes = size,
                IsImage = isImg
            });
        }

        private void SaveShelfAndState()
        {
            persistent.ShelfPaths.Clear();
            foreach (var item in shelfItems) persistent.ShelfPaths.Add(item.FullPath);
            persistent.PinnedClips.Clear();
            foreach (var c in clipboardItems) if (c.Pinned) persistent.PinnedClips.Add(c);
            StorageManager.SaveState(persistent);
        }

        private void RefreshShelfUI()
        {
            shelfList.Children.Clear();
            if (shelfItems.Count == 0)
            {
                var empty = new TextBlock
                {
                    Text = "Shelf is empty. Drop files onto the notch/island, or click '+ Add' / 'Grab Explorer'.",
                    FontSize = 11.5,
                    Margin = new Thickness(6, 18, 6, 18),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                shelfList.Children.Add(empty);
                return;
            }
            foreach (var sf in shelfItems)
            {
                var item = sf;
                var row = new Border
                {
                    Style = (Style)window.FindResource("GlassCard"),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 5),
                    Cursor = Cursors.Hand
                };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var ico = new Image { Width = 22, Height = 22, Source = Native.GetShellFileIcon(item.FullPath), VerticalAlignment = VerticalAlignment.Center };
                var info = new StackPanel { Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                var nameTb = new TextBlock { Text = item.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                var metaTb = new TextBlock { Text = FormatBytes(item.SizeBytes) + " · Drag out", FontSize = 10 };
                metaTb.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                info.Children.Add(nameTb);
                info.Children.Add(metaTb);

                var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var openBtn = new Button { Style = (Style)window.FindResource("GhostBtn"), Content = "Open", Padding = new Thickness(6, 2, 6, 2), FontSize = 10.5 };
                openBtn.Click += delegate { try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch (Exception) { } };
                var convBtn = new Button { Style = (Style)window.FindResource("GhostBtn"), Content = "Convert", Padding = new Thickness(6, 2, 6, 2), FontSize = 10.5 };
                convBtn.Click += delegate
                {
                    var scr = Native.GetTargetScreen(settings.MonitorIndex);
                    OverlayTools.LaunchRadialConverter(scr, item.FullPath, ThemeSpec.Get((SurfaceTheme)settings.Theme), delegate(string outPath)
                    {
                        AddShelfPaths(new[] { outPath });
                        ShowToast("Converted -> " + System.IO.Path.GetFileName(outPath), -1);
                    });
                };
                var delBtn = new Button { Style = (Style)window.FindResource("GhostBtn"), Content = "×", Padding = new Thickness(6, 2, 6, 2), FontSize = 12 };
                delBtn.Click += delegate { shelfItems.Remove(item); SaveShelfAndState(); RefreshShelfUI(); };
                actions.Children.Add(openBtn);
                actions.Children.Add(convBtn);
                actions.Children.Add(delBtn);

                Grid.SetColumn(ico, 0); Grid.SetColumn(info, 1); Grid.SetColumn(actions, 2);
                grid.Children.Add(ico); grid.Children.Add(info); grid.Children.Add(actions);
                row.Child = grid;

                // Two-way drag OUT support
                row.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { shelfDragStart = e.GetPosition(row); };
                row.MouseMove += delegate(object s, MouseEventArgs e)
                {
                    if (e.LeftButton != MouseButtonState.Pressed) return;
                    Point pos = e.GetPosition(row);
                    if (Math.Abs(pos.X - shelfDragStart.X) > 6 || Math.Abs(pos.Y - shelfDragStart.Y) > 6)
                    {
                        if (File.Exists(item.FullPath) || Directory.Exists(item.FullPath))
                        {
                            var data = new DataObject(DataFormats.FileDrop, new[] { item.FullPath });
                            DragDrop.DoDragDrop(row, data, DragDropEffects.Copy);
                        }
                    }
                };
                shelfList.Children.Add(row);
            }
        }

        private void CaptureClipboardChange()
        {
            if (suppressClipEvent) return;
            try
            {
                ClipboardItem newItem = null;
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList();
                    if (files != null && files.Count > 0)
                    {
                        var list = new List<string>();
                        foreach (string f in files) list.Add(f);
                        string sig = "FILES:" + string.Join("|", list.ToArray());
                        if (sig == lastClipSignature) return;
                        lastClipSignature = sig;
                        newItem = new ClipboardItem
                        {
                            Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                            Category = (int)ClipboardCategory.Files,
                            Files = list,
                            Preview = list.Count == 1 ? System.IO.Path.GetFileName(list[0]) : (list.Count + " files"),
                            Info = list[0],
                            TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                        };
                    }
                }
                else if (Clipboard.ContainsImage())
                {
                    var bmp = Clipboard.GetImage();
                    if (bmp != null)
                    {
                        string imgPath = System.IO.Path.Combine(StorageManager.ClipsDir, "clip_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                        using (var fs = new FileStream(imgPath, FileMode.Create))
                        {
                            var enc = new PngBitmapEncoder();
                            enc.Frames.Add(BitmapFrame.Create(bmp));
                            enc.Save(fs);
                        }
                        string sig = "IMG:" + bmp.PixelWidth + "x" + bmp.PixelHeight + ":" + new FileInfo(imgPath).Length;
                        if (sig == lastClipSignature) { try { File.Delete(imgPath); } catch (Exception) { } return; }
                        lastClipSignature = sig;
                        newItem = new ClipboardItem
                        {
                            Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                            Category = (int)ClipboardCategory.Images,
                            ImagePath = imgPath,
                            Preview = string.Format("Image {0} × {1}", bmp.PixelWidth, bmp.PixelHeight),
                            Info = System.IO.Path.GetFileName(imgPath),
                            TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                        };
                    }
                }
                else if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (string.IsNullOrWhiteSpace(txt)) return;
                    string sig = "TXT:" + txt;
                    if (sig == lastClipSignature) return;
                    lastClipSignature = sig;
                    string trimmed = txt.Trim();
                    bool isLink = trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                  trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                    newItem = new ClipboardItem
                    {
                        Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        Category = isLink ? (int)ClipboardCategory.Links : (int)ClipboardCategory.Text,
                        Text = txt,
                        Preview = trimmed.Replace("\r", " ").Replace("\n", " "),
                        Info = txt.Length + " chars",
                        TimestampMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    };
                }

                if (newItem != null)
                {
                    clipboardItems.RemoveAll(delegate(ClipboardItem c)
                    {
                        return !c.Pinned && c.Category == newItem.Category && c.Text == newItem.Text && !string.IsNullOrEmpty(c.Text);
                    });
                    clipboardItems.Insert(0, newItem);
                    while (clipboardItems.Count > 45) clipboardItems.RemoveAt(clipboardItems.Count - 1);
                    if (expanded && activeTab == PanelTab.Clipboard) RefreshClipboardUI();
                }
            }
            catch (Exception) { }
        }

        private void RefreshClipboardUI()
        {
            clipboardList.Children.Clear();
            string q = (clipSearchInput.Text ?? "").Trim().ToLowerInvariant();
            int shown = 0;

            foreach (var c in clipboardItems)
            {
                if (activeClipCategory == ClipboardCategory.Pinned && !c.Pinned) continue;
                if (activeClipCategory != ClipboardCategory.All && activeClipCategory != ClipboardCategory.Pinned &&
                    c.Category != (int)activeClipCategory) continue;
                if (!string.IsNullOrEmpty(q))
                {
                    string hay = ((c.Preview ?? "") + " " + (c.Text ?? "") + " " + (c.Info ?? "")).ToLowerInvariant();
                    if (!hay.Contains(q)) continue;
                }
                shown++;
                var item = c;
                var row = new Border
                {
                    Style = (Style)window.FindResource("GlassCard"),
                    Padding = new Thickness(9, 6, 9, 6),
                    Margin = new Thickness(0, 0, 0, 5)
                };
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (item.Category == (int)ClipboardCategory.Images && File.Exists(item.ImagePath))
                {
                    try
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 64; bi.UriSource = new Uri(item.ImagePath); bi.EndInit();
                        left.Children.Add(new Image { Width = 34, Height = 26, Source = bi, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 8, 0) });
                    }
                    catch (Exception) { }
                }
                var txtPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
                var prev = new TextBlock { Text = item.Preview, FontSize = 11.5, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
                prev.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                var meta = new TextBlock { Text = ((ClipboardCategory)item.Category).ToString() + " · " + item.Info, FontSize = 10 };
                meta.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                txtPanel.Children.Add(prev);
                txtPanel.Children.Add(meta);
                left.Children.Add(txtPanel);

                var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var pinBtn = new Button
                {
                    Style = (Style)window.FindResource(item.Pinned ? "AccentBtn" : "GhostBtn"),
                    Content = item.Pinned ? "Pinned" : "Pin",
                    Padding = new Thickness(7, 2, 7, 2),
                    FontSize = 10
                };
                pinBtn.Click += delegate { item.Pinned = !item.Pinned; SaveShelfAndState(); RefreshClipboardUI(); };
                var copyBtn = new Button { Style = (Style)window.FindResource("PillBtn"), Content = "Copy", Padding = new Thickness(8, 2, 8, 2), FontSize = 10, Margin = new Thickness(4, 0, 0, 0) };
                copyBtn.Click += delegate
                {
                    try
                    {
                        suppressClipEvent = true;
                        if (item.Category == (int)ClipboardCategory.Images && File.Exists(item.ImagePath))
                            Clipboard.SetImage(new BitmapImage(new Uri(item.ImagePath)));
                        else if (item.Category == (int)ClipboardCategory.Files && item.Files.Count > 0)
                        {
                            var col = new System.Collections.Specialized.StringCollection();
                            foreach (string f in item.Files) col.Add(f);
                            Clipboard.SetFileDropList(col);
                        }
                        else if (!string.IsNullOrEmpty(item.Text))
                            Clipboard.SetText(item.Text);
                        ShowToast("Copied to Clipboard", -1);
                    }
                    catch (Exception) { }
                    finally { suppressClipEvent = false; }
                };
                var delBtn = new Button { Style = (Style)window.FindResource("GhostBtn"), Content = "×", Padding = new Thickness(6, 2, 6, 2), FontSize = 12 };
                delBtn.Click += delegate { clipboardItems.Remove(item); SaveShelfAndState(); RefreshClipboardUI(); };

                btns.Children.Add(pinBtn); btns.Children.Add(copyBtn); btns.Children.Add(delBtn);
                Grid.SetColumn(left, 0); Grid.SetColumn(btns, 1);
                grid.Children.Add(left); grid.Children.Add(btns);
                row.Child = grid;
                clipboardList.Children.Add(row);
            }

            if (shown == 0)
            {
                var empty = new TextBlock { Text = "No clipboard items captured yet. Copy any text, link, image, or file.", FontSize = 11.5, Margin = new Thickness(6, 18, 6, 18), HorizontalAlignment = HorizontalAlignment.Center };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                clipboardList.Children.Add(empty);
            }
        }

        private void UpdateControlsUI()
        {
            updatingSliders = true;
            try
            {
                float vol; bool muted;
                if (AudioController.GetMasterVolume(out vol, out muted))
                {
                    volumeSlider.Value = vol;
                    volumeValText.Text = muted ? "MUTED" : ((int)Math.Round(vol) + "%");
                }
                float bright;
                if (BrightnessController.TryGetBrightness(out bright))
                {
                    brightnessSlider.IsEnabled = true;
                    brightnessSlider.Value = bright;
                    brightnessValText.Text = (int)Math.Round(bright) + "%";
                }
                else
                {
                    brightnessSlider.IsEnabled = false;
                    brightnessValText.Text = "External Display";
                }
                bool micMuted = AudioController.GetMicMuted();
                ctrlMicLabel.Text = micMuted ? "Mic Muted" : "Mic Live";
                ctrlAwakeLabel.Text = settings.KeepAwake ? "Keep Awake: ON" : "Keep Awake: Off";
            }
            finally { updatingSliders = false; }
        }

        private void TriggerRadialConvert()
        {
            var scr = Native.GetTargetScreen(settings.MonitorIndex);
            var selected = ExplorerSelectionHelper.GetSelectedFiles();
            string targetFile = selected.Count > 0 ? selected[0] : (shelfItems.Count > 0 ? shelfItems[0].FullPath : null);
            if (string.IsNullOrEmpty(targetFile))
            {
                var dlg = new Forms.OpenFileDialog { Title = "Select file to convert" };
                if (dlg.ShowDialog() != Forms.DialogResult.OK) return;
                targetFile = dlg.FileName;
            }
            if (expanded) Collapse();
            OverlayTools.LaunchRadialConverter(scr, targetFile, ThemeSpec.Get((SurfaceTheme)settings.Theme), delegate(string outPath)
            {
                AddShelfPaths(new[] { outPath });
                ShowToast("Converted -> " + System.IO.Path.GetFileName(outPath), -1);
            });
        }

        private void ExecuteTerminalCommand()
        {
            if (termRunning) return;
            string cmd = termInput.Text.Trim();
            if (string.IsNullOrEmpty(cmd)) return;
            termInput.Text = "";
            termHistory.Add(cmd);
            termHistoryIndex = -1;

            if (string.Equals(cmd, "cls", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cmd, "clear", StringComparison.OrdinalIgnoreCase))
            {
                termLines.Clear();
                RefreshTerminalUI();
                return;
            }

            AppendTerminalLine((settings.TerminalShell == "CMD" ? "cmd> " : "ps> ") + cmd, true, false);

            if (cmd.StartsWith("cd ", StringComparison.OrdinalIgnoreCase))
            {
                string target = cmd.Substring(3).Trim().Trim('"');
                try
                {
                    string resolved = System.IO.Path.GetFullPath(System.IO.Path.IsPathRooted(target)
                        ? target
                        : System.IO.Path.Combine(settings.TerminalCwd, target));
                    if (Directory.Exists(resolved))
                    {
                        settings.TerminalCwd = resolved;
                        termCwdText.Text = resolved;
                        StorageManager.SaveSettings(settings);
                    }
                    else AppendTerminalLine("Directory not found: " + resolved, false, true);
                }
                catch (Exception ex) { AppendTerminalLine(ex.Message, false, true); }
                return;
            }

            termRunning = true;
            termRunBtn.IsEnabled = false;
            string shell = settings.TerminalShell;
            string cwd = Directory.Exists(settings.TerminalCwd) ? settings.TerminalCwd : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            Task.Run(delegate
            {
                try
                {
                    string exe = shell == "CMD" ? "cmd.exe" : "powershell.exe";
                    string args = shell == "CMD"
                        ? "/c " + cmd
                        : "-NoProfile -NonInteractive -Command \"" + cmd.Replace("\"", "\\\"") + "\"";
                    var psi = new ProcessStartInfo(exe, args)
                    {
                        WorkingDirectory = cwd,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (var proc = Process.Start(psi))
                    {
                        string stdout = proc.StandardOutput.ReadToEnd();
                        string stderr = proc.StandardError.ReadToEnd();
                        proc.WaitForExit(15000);
                        window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!string.IsNullOrWhiteSpace(stdout))
                                AppendTerminalBlock(stdout, false);
                            if (!string.IsNullOrWhiteSpace(stderr))
                                AppendTerminalBlock(stderr, true);
                            if (string.IsNullOrWhiteSpace(stdout) && string.IsNullOrWhiteSpace(stderr))
                                AppendTerminalLine("(exit " + proc.ExitCode + ")", false, proc.ExitCode != 0);
                            termRunning = false;
                            termRunBtn.IsEnabled = true;
                        }));
                    }
                }
                catch (Exception ex)
                {
                    window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        AppendTerminalLine(ex.Message, false, true);
                        termRunning = false;
                        termRunBtn.IsEnabled = true;
                    }));
                }
            });
        }

        private void AppendTerminalBlock(string text, bool isError)
        {
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int limit = Math.Min(lines.Length, 40);
            for (int i = 0; i < limit; i++) AppendTerminalLine(lines[i], false, isError);
            if (lines.Length > limit) AppendTerminalLine("... (" + (lines.Length - limit) + " more lines)", false, false);
        }

        private void AppendTerminalLine(string text, bool isCmd, bool isErr)
        {
            termLines.Add(new TerminalLine { Text = text, IsCommand = isCmd, IsError = isErr });
            while (termLines.Count > 140) termLines.RemoveAt(0);
            RefreshTerminalUI();
        }

        private void RefreshTerminalUI()
        {
            termShellBtn.Content = settings.TerminalShell;
            termCwdText.Text = settings.TerminalCwd;
            termOutputList.Children.Clear();
            foreach (var l in termLines)
            {
                var tb = new TextBlock
                {
                    Text = l.Text,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 1, 0, 1)
                };
                if (l.IsError) tb.Foreground = FreezeBrush(Color.FromRgb(248, 113, 113));
                else tb.SetResourceReference(TextBlock.ForegroundProperty, l.IsCommand ? "ThemeAccent" : "ThemeText");
                termOutputList.Children.Add(tb);
            }
            termScroll.ScrollToBottom();
        }

        private void OnGitHubUpdated()
        {
            window.Dispatcher.BeginInvoke(new Action(delegate
            {
                var snap = github.Current;
                ghYearText.Text = ghSelectedYear.ToString(CultureInfo.InvariantCulture);
                if (snap.Loading)
                {
                    ghStatusText.Text = "Loading " + snap.Username + "...";
                    return;
                }
                if (!string.IsNullOrEmpty(snap.Error))
                {
                    ghStatusText.Text = snap.Error;
                    gitHubCanvas.Children.Clear();
                    return;
                }
                if (snap.HasData)
                {
                    ghStatusText.Text = "@" + snap.Username;
                    ghStatTotal.Text = "Total: " + snap.Total;
                    ghStatToday.Text = "Today: " + snap.Today;
                    ghStatStreak.Text = "Streak: " + snap.CurrentStreak + "d";
                    ghStatBest.Text = "Best: " + snap.LongestStreak + "d";
                    var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
                    NotchRenderer.RenderGitHubHeatmap(gitHubCanvas, snap, theme.Accent, theme.IsLight);
                }
            }));
        }

        private void RefreshAiTools()
        {
            Task.Run(delegate
            {
                var scanned = aiMonitor.ScanLocalTools();
                window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    aiTools = scanned;
                    aiToolsGrid.Children.Clear();
                    foreach (var t in aiTools)
                    {
                        var card = new Border
                        {
                            Style = (Style)window.FindResource("GlassCard"),
                            Margin = new Thickness(0, 0, 6, 0),
                            Padding = new Thickness(9, 7, 9, 7)
                        };
                        var sp = new StackPanel();
                        var name = new TextBlock { Text = t.Name, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
                        name.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
                        var status = new TextBlock { Text = t.StatusNote, FontSize = 10, Margin = new Thickness(0, 2, 0, 0) };
                        status.SetResourceReference(TextBlock.ForegroundProperty, t.Installed ? "ThemeAccent" : "ThemeMuted");
                        var tokens = new TextBlock
                        {
                            Text = t.SessionFiles > 0 ? string.Format("{0} files · ~{1}k tok", t.SessionFiles, Math.Max(1, t.EstimatedTokens / 1000)) : "No local logs",
                            FontSize = 9.5,
                            Margin = new Thickness(0, 2, 0, 0)
                        };
                        tokens.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                        sp.Children.Add(name);
                        sp.Children.Add(status);
                        sp.Children.Add(tokens);
                        card.Child = sp;
                        aiToolsGrid.Children.Add(card);
                    }
                }));
            });
        }

        private async void RunAiPrompt()
        {
            string prompt = aiPromptInput.Text.Trim();
            if (string.IsNullOrEmpty(prompt)) return;
            aiAskBtn.IsEnabled = false;
            aiResponseText.Text = "Querying local Ollama...";
            string reply = await aiMonitor.RunQuickPromptAsync(prompt);
            aiResponseText.Text = reply;
            aiAskBtn.IsEnabled = true;
        }

        private void RegisterGlobalHotkeys()
        {
            if (handle == IntPtr.Zero) return;
            if (hotkeysRegistered)
            {
                Native.UnregisterHotKey(handle, HotkeyToggleId);
                Native.UnregisterHotKey(handle, HotkeyRadialId);
                hotkeysRegistered = false;
            }
            if (settings.GlobalHotkeyEnabled)
            {
                bool a = Native.RegisterHotKey(handle, HotkeyToggleId, Native.MOD_ALT | Native.MOD_NOREPEAT, 0x4E); // Alt+N
                bool b = Native.RegisterHotKey(handle, HotkeyRadialId, Native.MOD_ALT | Native.MOD_NOREPEAT, 0x51); // Alt+Q
                hotkeysRegistered = a || b;
            }
        }

        private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // Consume Alt+F4 only when Windows sends it to this notch.
            const int WM_SYSKEYDOWN = 0x0104, VK_F4 = 0x73;
            if (msg == WM_SYSKEYDOWN && wParam.ToInt64() == VK_F4 && (lParam.ToInt64() & (1L << 29)) != 0)
            {
                handled = true;
                return IntPtr.Zero;
            }
            if (msg == Native.WM_KEYDOWN && wParam.ToInt32() == 27 && expanded)
            {
                Collapse();
                handled = true;
            }
            else if (msg == Native.WM_DISPLAYCHANGE || msg == Native.WM_DPICHANGED)
            {
                window.Dispatcher.BeginInvoke(new Action(PositionHostWindow));
            }
            else if (msg == Native.WM_CLIPBOARDUPDATE)
            {
                CaptureClipboardChange();
            }
            else if (msg == Native.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HotkeyToggleId)
                {
                    if (expanded) Collapse(); else Open(activeTab);
                    handled = true;
                }
                else if (id == HotkeyRadialId)
                {
                    TriggerRadialConvert();
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private static string FormatTime(TimeSpan time)
        {
            if (time.TotalHours >= 1) return time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture);
            return ((int)time.TotalMinutes).ToString(CultureInfo.InvariantCulture) + ":" + time.Seconds.ToString("00", CultureInfo.InvariantCulture);
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        public void Dispose()
        {
            disposed = true;
            tick.Stop();
            animator.Dispose();
            media.Dispose();
            Native.SetKeepAwake(false);
            if (handle != IntPtr.Zero)
            {
                if (hotkeysRegistered)
                {
                    Native.UnregisterHotKey(handle, HotkeyToggleId);
                    Native.UnregisterHotKey(handle, HotkeyRadialId);
                }
                if (clipboardListening) Native.RemoveClipboardFormatListener(handle);
            }
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
            appIcon.Dispose();
        }
    }
}
