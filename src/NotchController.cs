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
using System.Windows.Media.Animation;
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

        private readonly TextBlock repeatOne;
        private readonly Stopwatch focusWatch = new Stopwatch();
        private readonly DispatcherTimer tick = new DispatcherTimer();
        private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        private readonly Forms.ContextMenuStrip trayMenu = new Forms.ContextMenuStrip();
        private readonly System.Drawing.Icon appIcon;

        private readonly SpringAnimator animator;
        private static readonly Size ExpandedSize = new Size(648, 290);
        private bool clipboardDirty;
        private DateTime lastAiScan = DateTime.MinValue;
        private SettingsWindow settingsWindow;
        private SolidColorBrush visualizerBrush;
        private bool backdropCapturePending, audioSamplePending, disposed;

        // Core shell elements
        private readonly Grid pillHost, clippedSurface, compactLayer, expandedLayer, moduleHost, toastStrip;
        private readonly TranslateTransform moduleReveal;
        private readonly Border shadowPlate;
        private readonly Button compactBtn;
        private readonly Path shellFill, shellRim, modeToggleIcon, playIcon, shuffleIcon, repeatIcon;
        private readonly LinearGradientBrush shellGradient;
        private readonly GradientStop fillStop0, fillStop1, rimStop0, rimStop1;
        private readonly Image backdropImage, albumWash;
        private readonly ScaleTransform shadowScale, compactScale, expandedScale;
        private readonly TranslateTransform shadowTranslate, compactTranslate, expandedTranslate, hideSlideTransform;

        // Compact elements
        private readonly Viewbox compactArtWrap;
        private readonly Border compactArt, toastBarBg, toastBarFill;
        private readonly TextBlock compactStatusText, toastLabel, playingDate;
        private readonly Grid nowPlaying, titleViewport, playbackTextHost;
        private readonly StackPanel playbackText;
        private readonly Image previousPlaybackText;
        private readonly IndicatorStrip indicators;
        private readonly StackPanel clockArea;
        private double compactWidth, songTextWidth;
        private string measuredSong;
        private DateTime nextWeatherRefresh;
        private readonly TextBlock titleRepeat, trackArtist, trackRemaining;
        private readonly TranslateTransform titleScroll;
        private bool showingLyric;
        private double lyricStart, lyricEnd;
        private double scrollSeconds, measuredViewport, measuredTitle;
        private readonly Ellipse trackProgress;
        private readonly TranslateTransform trackSlide;
        private string displayedTrack;
        private readonly Canvas visualizerCanvas;
        private readonly Grid restRow, daySymbol, batteryGlyph;
        private readonly Path moonSymbol, sunSymbol, chargeBolt, noteSymbol;
        private readonly Border batteryLevel;
        private readonly TextBlock restTime, restDate, restDetail;

        // Header & tabs
        private readonly StackPanel tabStrip;
        private readonly Button modeToggleBtn, collapseBtn;
        private readonly TextBlock modeToggleLabel;
        private readonly Dictionary<PanelTab, Grid> tabPanels = new Dictionary<PanelTab, Grid>();
        private readonly Dictionary<PanelTab, FrameworkElement> tabControls = new Dictionary<PanelTab, FrameworkElement>();
        private readonly Dictionary<PanelTab, Button> tabButtons = new Dictionary<PanelTab, Button>();

        // Media tab
        private readonly Border mediaArt, lyricsBar;
        private readonly Grid expandedLyricsHost;
        private readonly StackPanel expandedLyricsText;
        private readonly Image previousLyricsText;
        private readonly Grid timeline, discFallback;
        private readonly StackPanel transport;
        private readonly TextBlock mediaSourceBadge, mediaTrack, mediaArtist;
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
        private int controlReadVersion;
        private bool controlReadPending;
        private GitHubSnapshot renderedContributions;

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

        // State
        private PanelTab activeTab = PanelTab.Media;
        private bool expanded;
        private bool hovered;
        private bool openedByHover;
        private bool autoHidden;
        private bool fullscreenHidden;
        private bool focusFinished, onBreak;
        private int sessionSeconds;
        private readonly Border focusRail;
        private readonly ScaleTransform focusProgress;
        private MediaSnapshot scrubTrack;
        private double scrubRatio;
        private readonly Geometry playGlyph = Geometry.Parse("M8,5 V19 L19,12 Z");
        private readonly Geometry pauseGlyph = Geometry.Parse("M6,5 H10 V19 H6 Z M14,5 H18 V19 H14 Z");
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
            indicators = new IndicatorStrip(Find<StackPanel>("Indicators"));
            clockArea = Find<StackPanel>("ClockArea");
            indicators.SampleGpu(settings);
            expandedLayer = Find<Grid>("ExpandedLayer");
            moduleHost = Find<Grid>("ModuleHost");
            moduleReveal = new TranslateTransform();
            moduleHost.RenderTransform = moduleReveal;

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

            compactArtWrap = Find<Viewbox>("CompactArtWrap");
            compactArt = Find<Border>("CompactArt");
            compactStatusText = Find<TextBlock>("CompactStatusText");
            nowPlaying = Find<Grid>("NowPlaying");
            titleViewport = Find<Grid>("TitleViewport");
            playbackTextHost = Find<Grid>("PlaybackTextHost");
            playbackText = Find<StackPanel>("PlaybackText");
            previousPlaybackText = Find<Image>("PreviousPlaybackText");
            titleScroll = Find<TranslateTransform>("TitleScroll");
            titleRepeat = Find<TextBlock>("TitleRepeat");
            trackArtist = Find<TextBlock>("TrackArtist");
            trackRemaining = Find<TextBlock>("TrackRemaining");
            playingDate = Find<TextBlock>("PlayingDate");
            trackProgress = Find<Ellipse>("TrackProgress");
            trackSlide = Find<TranslateTransform>("TrackSlide");
            toastLabel = Find<TextBlock>("ToastLabel");
            toastBarBg = Find<Border>("ToastBarBg");
            toastBarFill = Find<Border>("ToastBarFill");
            restRow = Find<Grid>("RestRow");
            daySymbol = Find<Grid>("DaySymbol");
            batteryGlyph = Find<Grid>("BatteryGlyph");
            moonSymbol = Find<Path>("MoonSymbol");
            sunSymbol = Find<Path>("SunSymbol");
            noteSymbol = Find<Path>("NoteSymbol");
            chargeBolt = Find<Path>("ChargeBolt");
            batteryLevel = Find<Border>("BatteryLevel");
            restTime = Find<TextBlock>("RestTime");
            restDate = Find<TextBlock>("RestDate");
            restDetail = Find<TextBlock>("RestDetail");
            visualizerCanvas = Find<Canvas>("VisualizerCanvas");

            tabStrip = Find<StackPanel>("TabStrip");
            modeToggleBtn = Find<Button>("ModeToggleBtn");
            modeToggleIcon = Find<Path>("ModeToggleIcon");
            modeToggleLabel = Find<TextBlock>("ModeToggleLabel");
            collapseBtn = Find<Button>("CollapseBtn");

            // Tab panels
            tabControls[PanelTab.Media] = Find<FrameworkElement>("PanelMedia");
            tabControls[PanelTab.Widgets] = Find<FrameworkElement>("PanelWidgets");
            tabControls[PanelTab.Shelf] = Find<FrameworkElement>("PanelShelf");
            tabControls[PanelTab.Clipboard] = Find<FrameworkElement>("PanelClipboard");
            tabControls[PanelTab.Controls] = Find<FrameworkElement>("PanelControls");
            tabControls[PanelTab.Terminal] = Find<FrameworkElement>("PanelTerminal");
            tabControls[PanelTab.GitHub] = Find<FrameworkElement>("PanelGitHub");
            tabControls[PanelTab.AI] = Find<FrameworkElement>("PanelAI");

            // Media
            timeline = Find<Grid>("Timeline");
            discFallback = Find<Grid>("DiscFallback");
            transport = Find<StackPanel>("Transport");
            mediaArt = Find<Border>("MediaArt");
            lyricsBar = Find<Border>("LyricsBar");
            expandedLyricsHost = Find<Grid>("ExpandedLyricsHost");
            expandedLyricsText = Find<StackPanel>("ExpandedLyricsText");
            previousLyricsText = Find<Image>("PreviousLyricsText");
            mediaSourceBadge = Find<TextBlock>("MediaSourceBadge");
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
            repeatOne = Find<TextBlock>("RepeatOne");
            progressStyleCycleBtn = Find<Button>("ProgressStyleCycleBtn");
            toggleFullLyricsBtn = Find<Button>("ToggleFullLyricsBtn");
            progressCanvas = Find<Canvas>("ProgressCanvas");

            // Widgets
            focusStatusText = Find<TextBlock>("FocusStatusText");
            focusCountdownText = Find<TextBlock>("FocusCountdownText");
            focusRail = Find<Border>("FocusRail");
            focusProgress = (ScaleTransform)Find<Border>("FocusFill").RenderTransform;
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

            bool isIsland = settings.Shape == (int)NotchShape.Island;
            double cw = GetCompactWidth();
            double ch = GetCompactHeight();
            animator = new SpringAnimator(cw, ch, isIsland, OnAnimationFrame);

            appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            SetupTray();
            ButtonMotion.AttachTree(expandedLayer, GetMotionScale);
            BuildTabStrip();
            BuildClipFilterBar();
            LoadPersistedShelfAndClips();
            WireEvents();
            ApplyTheme(false);
            ApplyShapeModeVisuals();
            UpdateExpandedLayout();
            SelectTab(PanelTab.Media, false);
            UpdateFocusUI();
            UpdateControlsUI();
            RefreshAiTools();
            RefreshRemindersUI();
            AppendTerminalLine("notch UnseenN7 Shell ready. Type PowerShell or CMD commands below.", false, false);

            if (!string.IsNullOrWhiteSpace(settings.GitHubUsername))
            {
                ghUserInput.Text = settings.GitHubUsername;
                github.Fetch(settings.GitHubUsername, ghSelectedYear, false, OnGitHubUpdated);
            }
            weather.Refresh(settings.WeatherCity, false, OnWeatherUpdated);
            media.Refresh();
            telemetry.Sample();
            UpdateTelemetryUI();

            UpdateCompactTicker();
            // Render initial shell immediately before first animation frame
            OnAnimationFrame(0, 0.007, true);

            tick.Interval = TimeSpan.FromMilliseconds(60);
            tick.Tick += OnTick;
            tick.Start();
        }

        private T Find<T>(string name) where T : class { return (T)window.FindName(name); }
        private static string StartupCommand() { return "\"" + Assembly.GetExecutingAssembly().Location + "\""; }

        private double RestingWidth
        {
            get { return settings.SlimIdle ? settings.CompactWidth * 174.0 / 228.0 : settings.CompactWidth; }
        }

        private double CompactBodyWidth()
        {
            double width = compactWidth > 0 ? compactWidth : RestingWidth;
            return DateTime.UtcNow < toastUntil ? Math.Max(width, 264.0) : width;
        }

        private double GetCompactWidth()
        {
            return expanded ? ExpandedSize.Width * ExpandedContentScale() : CompactBodyWidth() + (hovered ? 22 : 0);
        }

        private double CompactBodyHeight()
        {
            return settings.SlimIdle ? 25.0 : settings.CompactHeight;
        }

        // Measure metadata once per song. Synced lyrics and live counters must not resize the shell.
        private double MusicTextWidth(MediaSnapshot m)
        {
            string key = TrackKey(m);
            if (measuredSong != key)
            {
                measuredSong = key;
                var title = new FormattedText(m.Title ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(compactStatusText.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    14, Brushes.White, VisualTreeHelper.GetDpi(compactStatusText).PixelsPerDip);
                var artist = new FormattedText(m.Artist ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(trackArtist.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                    11.5, Brushes.White, VisualTreeHelper.GetDpi(trackArtist).PixelsPerDip);
                songTextWidth = Math.Min(336, Math.Max(196, Math.Ceiling(Math.Max(title.Width, artist.Width)) + 12));
            }
            return songTextWidth;
        }

        private void SizeCompactDisplay(MediaSnapshot m, bool track, double metrics)
        {
            // The user's height is independent of music, title length and pinned readings.
            double width = metrics > 0 ? Math.Max(RestingWidth, 224 + metrics) : RestingWidth;
            if (track)
            {
                // Keep a single readable row even on narrow presets. Only the length springs out.
                double required = 358 + metrics;
                if (settings.AdaptiveMusic)
                    required = Math.Max(width + 200, 384 + metrics + MusicTextWidth(m));
                width = Math.Max(width, Math.Min(704, Math.Ceiling(required / 8) * 8));
            }
            if (compactWidth == width) return;
            compactWidth = width;
            if (!expanded && animator != null) UpdateTargetGeometry();
        }

        private double GetCompactHeight()
        {
            if (expanded) return ExpandedSize.Height * ExpandedContentScale();
            return CompactBodyHeight();
        }

        private double ExpandedContentScale()
        {
            return Math.Min(settings.ExpandedSizePercent / 100.0,
                Math.Min((HostWidth - 40) / ExpandedSize.Width, (HostHeight - 48) / ExpandedSize.Height));
        }

        private static bool PointerOver(FrameworkElement area)
        {
            if (!area.IsVisible) return false;
            // A WPF Button captures the mouse before Click, so child IsMouseOver can be false.
            Point point = Mouse.GetPosition(area);
            // The whole height of each column is active when entering from the top or bottom.
            return point.X >= 0 && point.X < area.ActualWidth;
        }

        private PanelTab CompactDestination()
        {
            if (PointerOver(clockArea) && tabButtons.ContainsKey(PanelTab.Widgets)) return PanelTab.Widgets;
            if (PointerOver(nowPlaying)) return PanelTab.Media;
            return activeTab;
        }

        private void WireEvents()
        {
            window.Closed += delegate { if (settingsWindow != null) settingsWindow.View.Close(); };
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
                if (expanded && e.Key == Key.Tab &&
                    (Keyboard.Modifiers == ModifierKeys.Control || Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
                {
                    CycleTab((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape && expanded)
                {
                    Collapse();
                    e.Handled = true;
                }
            };

            compactBtn.Click += delegate
            {
                if (!expanded) Open(CompactDestination(), false);
            };
            pillHost.MouseEnter += delegate
            {
                if (autoHidden) return;
                if (CursorNearCoveredCaption())
                {
                    SetAutoHidden(true);
                    return;
                }
                hovered = true;
                hoverLeaveSince = DateTime.MaxValue;
                if (!expanded)
                {
                    if (settings.HoverToOpen && DateTime.UtcNow >= suppressHoverOpenUntil)
                        Open(CompactDestination(), true);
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
                    if (tabButtons.ContainsKey(PanelTab.Shelf))
                    {
                        if (!expanded) Open(PanelTab.Shelf);
                        else SelectTab(PanelTab.Shelf, true);
                    }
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
                progressStyleCycleBtn.ToolTip = "Change progress style · " + (ProgressBarStyle)settings.ProgressStyle;
                RenderMediaProgress();
            };
            toggleFullLyricsBtn.Click += delegate
            {
                fullLyricsExpanded = !fullLyricsExpanded;
                UpdateLyricsDisplay();
            };
            progressCanvas.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                var m = media.Current;
                if (!m.CanSeek || m.Duration <= TimeSpan.Zero || progressCanvas.ActualWidth <= 10 || !progressCanvas.CaptureMouse()) return;
                scrubTrack = m;
                PreviewSeek(e.GetPosition(progressCanvas).X);
                e.Handled = true;
            };
            progressCanvas.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (scrubTrack != null) PreviewSeek(e.GetPosition(progressCanvas).X);
            };
            progressCanvas.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (scrubTrack == null) return;
                PreviewSeek(e.GetPosition(progressCanvas).X);
                var m = media.Current;
                if (CanFinishSeek(m)) media.SeekTo(m, TimeSpan.FromSeconds(m.Duration.TotalSeconds * scrubRatio));
                CancelSeek();
                e.Handled = true;
            };
            progressCanvas.LostMouseCapture += delegate { scrubTrack = null; };

            // Focus & Widgets
            focusStartBtn.Click += delegate { ToggleFocus(); };
            focusResetBtn.Click += delegate { ResetFocus(); };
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
                    var dlg = new Forms.OpenFileDialog { Multiselect = true, Title = "Add files to notch UnseenN7 Shelf" };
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
                controlReadVersion++;
                float v = (float)volumeSlider.Value;
                AudioController.SetMasterVolume(v);
                volumeValText.Text = ((int)Math.Round(v)) + "%";
            };
            brightnessSlider.ValueChanged += delegate
            {
                if (updatingSliders || !BrightnessController.IsAvailable) return;
                controlReadVersion++;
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
                OverlayTools.LaunchRegionSnip(scr, OnRegionCaptured);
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

        }

        private void OnRegionCaptured(string file, bool copied)
        {
            if (disposed) return;
            if (file == null) { ShowToast("Screenshot could not be saved", -1); return; }
            AddShelfPaths(new[] { file });
            ShowToast(copied ? "Screenshot saved and copied" : "Saved · clipboard unavailable", -1);
        }

        private void SetupTray()
        {
            tray.Icon = appIcon;
            tray.Text = "notch UnseenN7 — Dynamic Island & Notch";
            trayMenu.Items.Add("Open notch UnseenN7").Click += delegate { Open(activeTab); };
            trayMenu.Items.Add("Settings").Click += delegate { ShowSettingsWindow(); };
            trayMenu.Items.Add("Switch Notch / Island").Click += delegate { ToggleNotchIslandMode(); };
            trayMenu.Items.Add("Region Screenshot").Click += delegate
            {
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchRegionSnip(scr, OnRegionCaptured);
            };
            trayMenu.Items.Add("Screen Color Picker").Click += delegate
            {
                var scr = Native.GetTargetScreen(settings.MonitorIndex);
                OverlayTools.LaunchColorPicker(scr, delegate(string hex) { ShowToast("Picked " + hex, -1); });
            };
            trayMenu.Items.Add("Radial File Convert").Click += delegate { TriggerRadialConvert(); };

            var startup = new Forms.ToolStripMenuItem("Start at sign-in");
            trayMenu.Items.Add(startup);
            trayMenu.Opening += delegate
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    startup.Checked = key != null && (string)key.GetValue("UnseenN7") == StartupCommand();
            };
            startup.Click += delegate
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (startup.Checked) key.DeleteValue("UnseenN7", false);
                    else key.SetValue("UnseenN7", StartupCommand());
                }
            };
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("Quit notch UnseenN7").Click += delegate { window.Close(); };
            tray.ContextMenuStrip = trayMenu;
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e)
            {
                if (e.Button == Forms.MouseButtons.Left) Open(activeTab);
            };
            tray.Visible = true;
        }

        private void CycleTab(int direction)
        {
            int count = (int)PanelTab.Settings;
            for (int step = 1; step < count; step++)
            {
                var next = (PanelTab)(((int)activeTab + direction * step + count) % count);
                Button button;
                if (!tabButtons.TryGetValue(next, out button)) continue;
                button.Focus();
                SelectTab(next, true);
                return;
            }
        }

        private void BuildTabStrip()
        {
            tabStrip.Children.Clear();
            tabButtons.Clear();

            var defs = new[]
            {
                new { Tab = PanelTab.Media, Name = "Media", Icon = "M8,16 V5 L20,2 V14 M8,8 L20,5 M8,16 A3.3,3 0 1,1 1.4,16 A3.3,3 0 1,1 8,16 M20,14 A3.3,3 0 1,1 13.4,14 A3.3,3 0 1,1 20,14" },
                new { Tab = PanelTab.Widgets, Name = "Widgets", Icon = "M2,2 H9 V9 H2 Z M14,2 H21 V9 H14 Z M2,14 H9 V21 H2 Z M14,14 H21 V21 H14 Z" },
                new { Tab = PanelTab.Shelf, Name = "Shelf", Icon = "M2,6 Q2,4 4,4 H9 L12,7 H20 Q22,7 22,9 V18 Q22,20 20,20 H4 Q2,20 2,18 Z M3,10 H21" },
                new { Tab = PanelTab.Clipboard, Name = "Clips", Icon = "M8,5 H5 Q4,5 4,7 V20 Q4,22 6,22 H18 Q20,22 20,20 V7 Q20,5 18,5 H16 M8,3 H16 V8 H8 Z M9,13 H15 M9,17 H13" },
                new { Tab = PanelTab.Controls, Name = "Controls", Icon = "M2,6 H6 M12,6 H22 M2,18 H12 M18,18 H22 M6,6 A3,3 0 1,1 12,6 A3,3 0 1,1 6,6 M12,18 A3,3 0 1,1 18,18 A3,3 0 1,1 12,18" },
                new { Tab = PanelTab.Terminal, Name = "Terminal", Icon = "M3,5 L10,12 L3,19 M12,19 H21" },
                new { Tab = PanelTab.GitHub, Name = "GitHub", Icon = "M12,2 A10,10 0 0,0 8.84,21.5 C9.34,21.58 9.5,21.27 9.5,21 V19.31 C6.73,19.91 6.14,17.97 6.14,17.97 C5.68,16.81 5.03,16.5 5.03,16.5 C4.12,15.88 5.1,15.9 5.1,15.9 C6.1,15.97 6.63,16.93 6.63,16.93 C7.5,18.45 8.97,18 9.54,17.76 C9.63,17.11 9.89,16.67 10.17,16.42 C7.95,16.17 5.62,15.31 5.62,11.5 C5.62,10.39 6,9.5 6.65,8.79 C6.55,8.54 6.2,7.5 6.75,6.15 C6.75,6.15 7.59,5.88 9.5,7.17 C10.29,6.95 11.15,6.84 12,6.84 C12.85,6.84 13.71,6.95 14.5,7.17 C16.41,5.88 17.25,6.15 17.25,6.15 C17.8,7.5 17.45,8.54 17.35,8.79 C18,9.5 18.38,10.39 18.38,11.5 C18.38,15.32 16.04,16.16 13.81,16.41 C14.17,16.72 14.5,17.33 14.5,18.26 V21 C14.5,21.27 14.66,21.59 15.17,21.5 A10,10 0 0,0 12,2 Z" },
                new { Tab = PanelTab.AI, Name = "Local AI", Icon = "M2,5 Q2,2 5,2 H19 Q22,2 22,5 V15 Q22,18 19,18 H10 L4,22 V18 Q2,18 2,15 Z M7,8 H17 M7,12 H13" },
                new { Tab = PanelTab.Settings, Name = "Settings", Icon = "M19.14,12.94 C19.18,12.64 19.2,12.33 19.2,12 C19.2,11.67 19.18,11.36 19.14,11.06 L21.16,9.48 C21.34,9.34 21.39,9.07 21.28,8.87 L19.36,5.55 C19.24,5.35 18.99,5.27 18.77,5.35 L16.39,6.31 C15.89,5.93 15.36,5.61 14.77,5.37 L14.41,2.84 C14.37,2.61 14.17,2.45 13.94,2.45 H10.06 C9.83,2.45 9.63,2.61 9.59,2.84 L9.23,5.37 C8.64,5.61 8.11,5.93 7.61,6.31 L5.23,5.35 C5.01,5.27 4.76,5.35 4.64,5.55 L2.72,8.87 C2.61,9.07 2.66,9.34 2.84,9.48 L4.86,11.06 C4.82,11.36 4.8,11.67 4.8,12 C4.8,12.33 4.82,12.64 4.86,12.94 L2.84,14.52 C2.66,14.66 2.61,14.93 2.72,15.13 L4.64,18.45 C4.76,18.65 5.01,18.73 5.23,18.65 L7.61,17.69 C8.11,18.07 8.64,18.39 9.23,18.63 L9.59,21.16 C9.63,21.39 9.83,21.55 10.06,21.55 H13.94 C14.17,21.55 14.37,21.39 14.41,21.16 L14.77,18.63 C15.36,18.39 15.89,18.07 16.39,17.69 L18.77,18.65 C18.99,18.73 19.24,18.65 19.36,18.45 L21.28,15.13 C21.39,14.93 21.34,14.66 21.16,14.52 L19.14,12.94 Z M12,15.6 A3.6,3.6 0 1,1 12,8.4 A3.6,3.6 0 1,1 12,15.6 Z" }
            };

            foreach (var d in defs)
            {
                if (d.Tab != PanelTab.Media && d.Tab != PanelTab.Settings && settings.HiddenTabs != null && settings.HiddenTabs.Contains((int)d.Tab))
                    continue;
                var tab = d.Tab;
                var iconPath = new Path
                {
                    Width = 15,
                    Height = 15,
                    Stretch = Stretch.Uniform,
                    StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeThickness = 1.45,
                    Data = Geometry.Parse(d.Icon)
                };


                var btn = new Button
                {
                    Style = (Style)window.FindResource("NavBtn"),
                    Margin = new Thickness(0, 0, 4, 0),
                    Content = iconPath,
                    ToolTip = d.Name
                };
                ButtonMotion.Attach(btn, GetMotionScale);
                ToolTipService.SetInitialShowDelay(btn, 250);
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
                ButtonMotion.Attach(btn, GetMotionScale);
                btn.Click += delegate
                {
                    activeClipCategory = cat;
                    BuildClipFilterBar();
                    RefreshClipboardUI();
                };
                clipFilterBar.Children.Add(btn);
            }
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
            if (settingsWindow != null) settingsWindow.SyncShape();
            modeToggleLabel.Text = isIsland ? "Island" : "Notch";
            modeToggleIcon.Data = Geometry.Parse(isIsland
                ? "M4,4 H16 A4,4 0 0,1 16,12 H4 A4,4 0 0,1 4,4 Z"
                : "M0,0 L18,0 L15,9 L3,9 Z");
        }

        private void SelectTab(PanelTab tab, bool animate)
        {
            if (tab == PanelTab.Settings) { ShowSettingsWindow(); return; }
            if (animate && expanded && activeTab == tab) return;
            var previousTab = activeTab;
            var previous = tabControls[previousTab];
            if (activeTab != tab && previous.IsKeyboardFocusWithin) window.Focus();
            if (tab != PanelTab.Media) CancelSeek();
            bool transition = animate && expanded && activeTab != tab && SystemParameters.ClientAreaAnimation;
            activeTab = tab;
            var current = tabControls[tab];
            foreach (var panel in tabControls.Values)
            {
                if (!transition || panel == previous || panel == current)
                    SetPanelVisible(panel, panel == current, transition);
            }
            foreach (var kv in tabButtons)
            {
                if (transition && kv.Key != previousTab && kv.Key != tab) continue;
                bool active = kv.Key == tab;
                var icon = (Path)kv.Value.Content;
                bool filled = kv.Key == PanelTab.GitHub || kv.Key == PanelTab.Settings;
                icon.SetResourceReference(filled ? Shape.FillProperty : Shape.StrokeProperty, active ? "ThemeText" : "ThemeMuted");
                icon.Opacity = active ? 1 : 0.86;
                if (active) kv.Value.SetResourceReference(Control.BackgroundProperty, "ThemeControl");
                else kv.Value.ClearValue(Control.BackgroundProperty);
            }

            if (tab == PanelTab.Media) { UpdateMediaUI(); RenderMediaProgress(); }
            else if (tab == PanelTab.Widgets) { UpdateFocusUI(); OnWeatherUpdated(); UpdateTelemetryUI(); }
            else if (tab == PanelTab.Clipboard && clipboardDirty) { RefreshClipboardUI(); }
            else if (tab == PanelTab.Controls) { UpdateControlsUI(); }
            else if (tab == PanelTab.GitHub) { OnGitHubUpdated(); }
            else if (tab == PanelTab.AI) { RefreshAiTools(); }
        }

        private void SetPanelVisible(FrameworkElement panel, bool visible, bool animate)
        {
            // Hidden panels keep their layout. A rapid reversal starts at the current animated opacity.
            double from = panel.Visibility == Visibility.Visible ? panel.Opacity : 0;
            double to = visible ? 1 : 0;
            panel.IsHitTestVisible = visible;
            panel.Opacity = to;
            if (!animate || Math.Abs(from - to) < 0.001)
            {
                panel.BeginAnimation(UIElement.OpacityProperty, null);
                panel.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
                return;
            }
            panel.Visibility = Visibility.Visible;
            var fade = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(175 * GetMotionScale()))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            if (!visible)
            {
                fade.Completed += delegate
                {
                    if (!panel.IsHitTestVisible) panel.Visibility = Visibility.Hidden;
                };
            }
            panel.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void UpdateExpandedLayout()
        {
            expandedLayer.Width = ExpandedSize.Width - 40;
            expandedLayer.Height = ExpandedSize.Height - 24;
            expandedTranslate.X = (HostWidth - expandedLayer.Width) * 0.5;
        }

        private void ApplyPreference(string key)
        {
            switch (key)
            {
                case "Shape": ApplyShapeModeVisuals(); UpdateTargetGeometry(); break;
                case "Size": UpdateExpandedLayout(); UpdateTargetGeometry(); UpdateCompactTicker(); break;
                case "Theme": ApplyTheme(true); UpdateCompactTicker(); break;
                case "SlimIdle": UpdateTargetGeometry(); UpdateCompactTicker(); break;
                case "MenuBar":
                    UpdateCompactTicker();
                    break;
                case "Indicators":
                    indicators.SampleGpu(settings);
                    if (settingsWindow != null) settingsWindow.UpdateIndicators(telemetry.Current, weather.Current, indicators.Device);
                    UpdateCompactTicker();
                    break;
                case "ShowRemaining":
                case "AdaptiveMusic":
                case "RestingMode":
                case "CompactLyrics": UpdateCompactTicker(); break;
                case "AlbumBackdrop": UpdateAlbumWashOpacity(); break;
                case "FocusMinutes": if (!focusWatch.IsRunning) UpdateFocusUI(); break;
                case "Tabs":
                    BuildTabStrip();
                    UpdateCompactTicker();
                    SelectTab(tabButtons.ContainsKey(activeTab) ? activeTab : PanelTab.Media, false);
                    UpdateTargetGeometry();
                    break;
                case "ShowSyncedLyrics": UpdateLyricsDisplay(); break;
                case "ConverterHotkeyEnabled":
                case "GlobalHotkeyEnabled": RegisterGlobalHotkeys(); break;
                case "AllowScreenCapture":
                    if (handle != IntPtr.Zero)
                        Native.SetWindowDisplayAffinity(handle, settings.AllowScreenCapture ? Native.WDA_NONE : Native.WDA_EXCLUDEFROMCAPTURE);
                    if (settings.AllowScreenCapture) backdropImage.Source = null;
                    break;
                case "WeatherCity": weather.Refresh(settings.WeatherCity, true, OnWeatherUpdated); break;
            }
        }

        private void ShowSettingsWindow()
        {
            if (settingsWindow != null)
            {
                settingsWindow.Activate();
                return;
            }
            // Capture the gear before the notch starts folding away. Tray launches use the resting notch.
            var gear = tabButtons[PanelTab.Settings];
            var screen = Native.GetTargetScreen(settings.MonitorIndex);
            var source = PresentationSource.FromVisual(window) ?? HwndSource.FromHwnd(handle);
            var fromPixels = source != null && source.CompositionTarget != null
                ? source.CompositionTarget.TransformFromDevice : Matrix.Identity;
            Point anchor = expanded && gear.IsVisible && window.IsVisible
                ? fromPixels.Transform(gear.PointToScreen(new Point(gear.ActualWidth / 2, gear.ActualHeight / 2)))
                : new Point(window.Left + HostWidth / 2, window.Top + 24);
            var area = screen.WorkingArea;
            var bounds = new Rect(fromPixels.Transform(new Point(area.Left, area.Top)),
                                  fromPixels.Transform(new Point(area.Right, area.Bottom)));
            settingsWindow = new SettingsWindow(settings, window.Resources, ApplyPreference);
            settingsWindow.View.Closed += delegate { settingsWindow = null; };
            Collapse();
            settingsWindow.UpdateIndicators(telemetry.Current, weather.Current, indicators.Device);
            settingsWindow.ShowFrom(anchor, bounds);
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
            if (tab == PanelTab.Settings) { ShowSettingsWindow(); return; }
            if (settings.HideFullscreen && Native.IsMaximizedOrFullscreenForeground(handle, Native.GetTargetScreen(settings.MonitorIndex))) return;
            if (tab.HasValue) SelectTab(tab.Value, false);
            else if (activeTab == PanelTab.Media) UpdateMediaUI();
            else if (activeTab == PanelTab.Clipboard && clipboardDirty) RefreshClipboardUI();
            if (!window.IsVisible) window.Show();
            pillHost.Visibility = Visibility.Visible;
            if (autoHidden) Native.SetClickThrough(handle, false);
            fullscreenHidden = false;
            autoHidden = false;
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
            CancelSeek();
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
            var progress = animator.ExpandProgress;
            bool morphing = progress.Target != (expanded ? 1 : 0) || !progress.IsSettled;
            if (morphing)
            {
                animator.MorphPanel(expanded, targetW, targetH, targetTopY, targetRadius, scale);
            }
            else
            {
                if (expanded)
                    animator.Width.EaseTo(targetW, 0.32 * scale);
                else
                    animator.Width.ResizeLength(targetW, scale);
                animator.Height.EaseTo(targetH, (expanded ? 0.32 : 0.28) * scale);
                animator.TopY.EaseTo(targetTopY, 0.34 * scale);
                animator.CornerRadius.EaseTo(targetRadius, 0.32 * scale);
            }
            animator.EarFlare.SetTarget(targetFlare, 0.48 * scale, 0.85);
            // With animation disabled SetTarget snaps immediately, so Step sees no delta.
            if (!SystemParameters.ClientAreaAnimation) hasRenderedShell = false;
            animator.ContentScale.EaseTo(ExpandedContentScale(), 0.32 * scale);
            animator.Wake();
        }

        private static double SmoothStep(double start, double end, double value)
        {
            double t = Math.Max(0, Math.Min(1, (value - start) / (end - start)));
            return t * t * (3 - 2 * t);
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

                // Keep both ends aligned to the shell without snapping text to whole pixels.
                double baseCompactW = CompactBodyWidth() + (hovered ? 22 : 0);
                double baseCompactH = CompactBodyHeight();
                if (!expanded && ep < 0.01 && !animator.Width.IsSettled)
                    baseCompactW = Math.Max(120, w);
                if (!expanded && Math.Abs(compactBtn.Width - baseCompactW) > 0.001) compactBtn.Width = baseCompactW;
                if (!expanded && Math.Abs(compactBtn.Height - baseCompactH) > 0.5) compactBtn.Height = baseCompactH;
                compactTranslate.X = (HostWidth - compactBtn.Width) * 0.5;
                compactTranslate.Y = topY + Math.Max(0.0, (h - compactBtn.Height) * 0.16);

            }

            shadowPlate.Opacity = Math.Max(0.0, Math.Min(0.68, (1.0 - flare) * 0.36 + ep * 0.28));
            hideSlideTransform.Y = -46.0 * hide;
            pillHost.Opacity = 1.0 - hide;
            if (autoHidden && hide >= 0.995 && window.IsVisible)
            {
                pillHost.Visibility = Visibility.Collapsed;
                window.Hide();
            }

            // Both directions follow the same curve, including interruptions and hover exits.
            double compactAlpha = 1 - SmoothStep(0, 0.44, ep);
            double expandedAlpha = SmoothStep(0.12, 0.92, ep);
            compactBtn.Visibility = compactAlpha > 0 ? Visibility.Visible : Visibility.Hidden;
            compactBtn.IsHitTestVisible = !expanded && ep < 0.25;
            compactBtn.Opacity = compactAlpha;
            compactScale.ScaleX = compactScale.ScaleY = 0.976 + 0.024 * compactAlpha;

            expandedLayer.Visibility = expandedAlpha > 0 ? Visibility.Visible : Visibility.Hidden;
            expandedLayer.IsHitTestVisible = expanded && ep > 0.55;
            moduleHost.IsHitTestVisible = expanded && ep > 0.77;
            expandedLayer.Opacity = expandedAlpha;
            if (expandedAlpha > 0)
            {
                // Uniform scale keeps text and artwork in proportion as the shell reveals them.
                double contentScale = animator.ContentScale.Value;
                expandedScale.ScaleX = expandedScale.ScaleY = contentScale * (0.955 + 0.045 * ep);
                expandedTranslate.X = (HostWidth - expandedLayer.Width) * 0.5;
                expandedTranslate.Y = topY + (10 - 7 * (1 - ep)) * contentScale;
                // The toolbar leads. Reveal the body after its text clears the moving lower edge.
                moduleHost.Opacity = SmoothStep(0.50, 0.94, ep);
                moduleReveal.Y = -Math.Min(12, Math.Max(0, (1 - ep) * 36));
            }

            smoothedAudioPeak += (audioPeak - smoothedAudioPeak) * Math.Min(1.0, dt * 11.0);

            if (!expanded && !autoHidden && nowPlaying.IsVisible)
                ScrollTrackTitle(dt);
            if (!expanded && !autoHidden && visualizerCanvas.IsVisible)
            {
                RenderVisualizer(nowSec);
            }
            else if (expanded && activeTab == PanelTab.Media && timeline.IsVisible && media.Current.IsPlaying)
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
                    var bar = new Rectangle { Width = 2.6, Height = 14, RadiusX = 1.3, RadiusY = 1.3,
                        RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform() };
                    Canvas.SetLeft(bar, i * 4.5 + 1);
                    Canvas.SetTop(bar, 0);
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

            double energy = playing ? Math.Min(1.0, Math.Sqrt(Math.Max(0, smoothedAudioPeak)) * 1.65) : 0.15;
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
                        double amount = level * rows - (rows - 1 - r);
                        px.Opacity = playing ? 0.17 + 0.83 * Math.Max(r == rows - 1 ? 0.38 : 0, Math.Min(1, amount))
                            : (on ? 1.0 : 0.22);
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
                    ((ScaleTransform)bar.RenderTransform).ScaleY = bh / 14.0;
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

        private void SetAutoHidden(bool hide)
        {
            if (hide == autoHidden) return;
            autoHidden = hide;
            Native.SetClickThrough(handle, hide);
            if (hide)
            {
                if (expanded) Collapse();
                animator.HideProgress.SetTarget(1.0, 0.36 * GetMotionScale(), 0.90);
            }
            else
            {
                if (!window.IsVisible) window.Show();
                pillHost.Visibility = Visibility.Visible;
                animator.HideProgress.SetTarget(0.0, 0.40 * GetMotionScale(), 0.88);
            }
            animator.Wake();
        }

        private bool CursorNearCoveredCaption()
        {
            if (expanded || handle == IntPtr.Zero) return false;
            Native.Rect host;
            if (!Native.GetWindowRect(handle, out host)) return false;
            // Use the resting footprint, even while the hide animation moves the pill.
            // Include hover growth and the notch shoulders to avoid oscillating at the edge.
            double scale = (host.Right - host.Left) / (double)HostWidth;
            int center = host.Left + (host.Right - host.Left) / 2;
            bool island = settings.Shape == (int)NotchShape.Island;
            int half = (int)Math.Ceiling((GetCompactWidth() / 2 + (hovered ? 0 : 11) + (island ? 0 : 12)) * scale);
            int top = host.Top + (int)Math.Floor((island ? 9 : 0) * scale);
            int height = (int)Math.Ceiling(GetCompactHeight() * scale);
            Native.WinPoint cursor;
            if (!Native.GetCursorPos(out cursor)) return false;
            // Only test the portion near the pointer. A wider exit margin prevents flicker.
            int radius = (int)Math.Ceiling((autoHidden ? 34 : 20) * scale);
            var pill = new System.Drawing.Rectangle(center - half, top, half * 2, height);
            var nearby = new System.Drawing.Rectangle(cursor.X - radius, cursor.Y - radius, 2 * radius + 1, 2 * radius + 1);
            pill.Intersect(nearby);
            return pill.Width > 0 && pill.Height > 0 &&
                Native.TitleBarUnderPill(handle, pill, (int)Math.Ceiling(44 * scale));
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

            // Track the pointer every tick, keeping the slower fullscreen check separate.
            if (tickCount % 4 == 0)
                fullscreenHidden = settings.HideFullscreen && Native.IsMaximizedOrFullscreenForeground(handle, scr);
            SetAutoHidden(fullscreenHidden || CursorNearCoveredCaption());

            if (tickCount % 6 == 0) media.Refresh();
            var m = media.Current;
            // Avoid audio polling and continuous WPF frames for hidden playback controls.
            bool animateMedia = m.IsPlaying && !autoHidden && SystemParameters.ClientAreaAnimation;
            bool barsVisible = !expanded && visualizerCanvas.IsVisible;
            bool timelineVisible = expanded && activeTab == PanelTab.Media && timeline.IsVisible;
            if (animateMedia && barsVisible) RefreshAudioPeak();
            else audioPeak = 0;
            bool movingTrack = settings.ProgressStyle == (int)ProgressBarStyle.Wave ||
                settings.ProgressStyle == (int)ProgressBarStyle.Comet;
            bool scrolling = !expanded && nowPlaying.IsVisible && titleViewport.OpacityMask != null;
            animator.SetContinuous(animateMedia && (barsVisible || scrolling || (timelineVisible && movingTrack)));

            bool wantsLyrics = settings.ShowSyncedLyrics || settings.RestingMode == (int)RestingMode.Lyrics ||
                (m.IsPlaying && settings.CompactLyrics);
            if (tickCount % 4 == 0 && wantsLyrics && m.HasSession && !string.IsNullOrWhiteSpace(m.Title))
            {
                lyrics.EnsureLoaded(m.Title, m.Artist, m.Duration.TotalSeconds, delegate
                {
                    window.Dispatcher.BeginInvoke(new Action(UpdateLyricsDisplay));
                });
            }

            if (tickCount % 16 == 0)
            {
                telemetry.Sample();
                if (settingsWindow != null) settingsWindow.UpdateIndicators(telemetry.Current, weather.Current, indicators.Device);
                if (tickCount % 48 == 0) indicators.SampleGpu(settings);
                if (settings.PinWeather && DateTime.UtcNow >= nextWeatherRefresh)
                {
                    nextWeatherRefresh = DateTime.UtcNow.AddMinutes(2);
                    weather.Refresh(settings.WeatherCity, false, OnWeatherUpdated);
                }
                if (expanded && activeTab == PanelTab.Widgets) UpdateTelemetryUI();
            }

            // Glass backdrop capture refresh (only when excluded from capture so glass never self-loops)
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            if (theme.IsGlass && !settings.AllowScreenCapture && !autoHidden && animator.IsShapeSettled &&
                !backdropCapturePending && (DateTime.UtcNow - lastBackdropCapture).TotalMilliseconds > 420)
            {
                RefreshBackdropCrop(scr);
            }

            // Toast expiry
            if (toastStrip.Visibility == Visibility.Visible && DateTime.UtcNow >= toastUntil)
            {
                toastStrip.Visibility = Visibility.Collapsed;
                UpdateCompactTicker();
                if (!expanded) UpdateTargetGeometry();
            }

            // Keep lyric changes responsive independently of slower metadata polling.
            if (tickCount % 3 != 0 && m.IsPlaying && m.HasTimeline && lyrics.Current.HasSynced)
            {
                if (expanded && activeTab == PanelTab.Media && settings.ShowSyncedLyrics) UpdateLyricsDisplay();
                else if (!expanded && compactStatusText.IsVisible && wantsLyrics) UpdateCompactTicker();
            }
            if (tickCount % 3 == 0)
            {
                UpdateFocusUI();
                UpdateCompactTicker();
                if (expanded)
                {
                    if (activeTab == PanelTab.Media) { UpdateMediaUI(); RenderMediaProgress(); }
                    else if (activeTab == PanelTab.Controls && tickCount % 12 == 0 && !controlReadPending) UpdateControlsUI();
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
                            if (disposed || crop == null || settings.AllowScreenCapture || autoHidden ||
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
            restRow.Visibility = Visibility.Collapsed;
            toastUntil = DateTime.UtcNow.AddSeconds(2.1);
            if (!expanded) UpdateTargetGeometry();
        }

        private void ResetTitleScroll()
        {
            titleScroll.X = scrollSeconds = measuredTitle = measuredViewport = 0;
            titleRepeat.Visibility = Visibility.Collapsed;
            titleViewport.OpacityMask = null;
        }

        private void ScrollTrackTitle(double dt)
        {
            // Measure the unwrapped title against the available space, excluding the two fade edges.
            double viewport = titleViewport.ActualWidth;
            double title = compactStatusText.ActualWidth;
            if (viewport <= 12 || title <= 0) return;
            bool canScroll = title > viewport - 12 && SystemParameters.ClientAreaAnimation;
            if (animator != null && !animator.Width.IsSettled) return;
            if (viewport != measuredViewport || title != measuredTitle ||
                canScroll != (titleViewport.OpacityMask != null))
            {
                ResetTitleScroll();
                measuredViewport = viewport;
                measuredTitle = title;
                if (showingLyric && title <= viewport - 12)
                    titleScroll.X = (viewport - title) / 2 - 6;
                if (canScroll)
                {
                    if (!showingLyric)
                    {
                        titleRepeat.Text = compactStatusText.Text;
                        titleRepeat.Visibility = Visibility.Visible;
                    }
                    double edge = Math.Min(0.24, 6 / viewport);
                    var fade = new LinearGradientBrush();
                    fade.StartPoint = new Point(0, 0);
                    fade.MappingMode = BrushMappingMode.Absolute;
                    fade.EndPoint = new Point(viewport, 0);
                    fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
                    fade.GradientStops.Add(new GradientStop(Colors.Black, edge));
                    fade.GradientStops.Add(new GradientStop(Colors.Black, 1 - edge));
                    fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                    fade.Freeze();
                    titleViewport.OpacityMask = fade;
                }
            }
            if (!canScroll) return;
            if (showingLyric)
            {
                // Follow playback through seeks and pauses. Keep the final words visible until the next cue.
                double span = Math.Max(0.01, Math.Min(8, lyricEnd - lyricStart));
                double progress = (media.Current.Position.TotalSeconds - lyricStart) / span;
                double travel = Math.Max(0, Math.Min(1, (progress - 0.10) / 0.74));
                titleScroll.X = -(title - viewport + 12) * SmoothStep(0, 1, travel);
                return;
            }
            if (!media.Current.IsPlaying) return;

            // Ease into a steady reading speed. The second copy lands exactly at the start.
            const double hold = 1.4, ramp = 0.4, speed = 30;
            double distance = title + titleRepeat.Margin.Left;
            double duration = distance / speed + ramp;
            scrollSeconds = (scrollSeconds + dt) % (hold + duration);
            double t = Math.Max(0, scrollSeconds - hold);
            double remaining = duration - t;
            double offset = t < ramp ? speed * t * t / (2 * ramp) :
                remaining < ramp ? distance - speed * remaining * remaining / (2 * ramp) :
                speed * (t - ramp / 2);
            titleScroll.X = -offset;
        }

        private void CrossfadeText(Grid host, StackPanel text, Image previous, bool lineChange)
        {
            // Capture only the text column, including the current marquee offset or an interrupted fade.
            double w = host.ActualWidth, h = host.ActualHeight;
            if (w < 1 || h < 1) return;
            var dpi = VisualTreeHelper.GetDpi(host);
            var frame = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX),
                (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var surface = new DrawingVisual();
            var bounds = new Rect(0, 0, w, h);
            using (var context = surface.RenderOpen())
            {
                var offset = VisualTreeHelper.GetOffset(host);
                var brush = new VisualBrush(host)
                {
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(offset.X, offset.Y, w, h)
                };
                context.DrawRectangle(brush, null, bounds);
            }
            frame.Render(surface);
            frame.Freeze();
            previous.Source = frame;
            previous.Width = frame.Width;
            previous.Height = frame.Height;

            // Lyrics share a baseline. Clear the old words early so two lines never compete at full contrast.
            var duration = TimeSpan.FromMilliseconds((lineChange ? 180 : 280) * GetMotionScale());
            EasingFunctionBase easeIn = new SineEase { EasingMode = EasingMode.EaseInOut };
            EasingFunctionBase easeOut = easeIn;
            if (lineChange)
            {
                easeIn = new QuadraticEase { EasingMode = EasingMode.EaseIn };
                easeOut = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            }
            var fadeOut = new DoubleAnimation(1, 0, duration) { EasingFunction = easeOut, FillBehavior = FillBehavior.Stop };
            fadeOut.Completed += delegate
            {
                if (previous.Source == frame) previous.Source = null;
            };
            previous.BeginAnimation(UIElement.OpacityProperty, fadeOut);
            text.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = easeIn, FillBehavior = FillBehavior.Stop });
        }

        private void UpdatePlayingStrip(MediaSnapshot m, double width, string line)
        {
            double height = CompactBodyHeight();
            bool slim = height < 32;
            double gap = width >= 700 ? 7 : width >= 400 ? 15 : 10;
            nowPlaying.Margin = new Thickness(gap, 0, gap, 0);
            playbackTextHost.Height = height;
            compactArtWrap.Width = compactArtWrap.Height = Math.Min(36, height - 5);
            bool lyric = !string.IsNullOrWhiteSpace(line);
            string key = TrackKey(m);
            string title = lyric ? line : m.Title;
            if (string.IsNullOrWhiteSpace(title)) title = m.IsPlaying ? "Playing" : "Paused";
            title = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
            bool changed = compactStatusText.Text != title || showingLyric != lyric;
            if (changed && (showingLyric || lyric) && displayedTrack == key && !expanded && !autoHidden &&
                nowPlaying.IsVisible && SystemParameters.ClientAreaAnimation)
                CrossfadeText(playbackTextHost, playbackText, previousPlaybackText, showingLyric == lyric);
            // A synced line has the full height to itself. Reserve room for the artist on fallback.
            double titleSize = height < 30 ? 11 : height < 34 ? 12.5 : 14;
            double lyricSize = height < 30 ? 13 : height < 36 ? 15 : 16;
            compactStatusText.FontSize = titleRepeat.FontSize = lyric ? lyricSize : titleSize;
            trackArtist.FontSize = height < 30 ? 9 : height < 34 ? 10 : 11.5;
            trackRemaining.FontSize = height < 30 ? 9 : 10;
            trackRemaining.Margin = new Thickness(0, slim ? 0 : 2, 0, 0);
            string artist = !lyric && width >= 200 && !string.IsNullOrWhiteSpace(m.Artist) &&
                title.IndexOf(m.Artist + " - ", StringComparison.OrdinalIgnoreCase) != 0 ? m.Artist.Trim() : "";
            if (changed)
            {
                showingLyric = lyric;
                compactStatusText.Text = title;
                ResetTitleScroll();
            }
            if (trackArtist.Text != artist) trackArtist.Text = artist;
            trackArtist.Visibility = artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!expanded && nowPlaying.IsVisible) ScrollTrackTitle(0);
            // The circular stroke is 22.5 units across and 1.5 units thick.
            TimeSpan position = m.Position;
            double fraction = m.HasTimeline && m.Duration > TimeSpan.Zero
                ? Math.Max(0, Math.Min(1, position.TotalSeconds / m.Duration.TotalSeconds)) : 0;
            trackProgress.StrokeDashOffset = 47.124 * (1 - fraction);
            bool remaining = settings.ShowRemaining && m.HasTimeline && m.Duration > TimeSpan.Zero;
            trackRemaining.Visibility = remaining ? Visibility.Visible : Visibility.Collapsed;
            if (remaining)
            {
                int seconds = (int)Math.Ceiling(Math.Max(0, (m.Duration - position).TotalSeconds));
                trackRemaining.Text = "−" + FormatTime(TimeSpan.FromSeconds(seconds));
            }

            // Animate once per song, never on timeline refreshes or lyric changes.
            if (displayedTrack == key) return;
            displayedTrack = key;
            if (!SystemParameters.ClientAreaAnimation || expanded || autoHidden) return;
            var duration = TimeSpan.FromMilliseconds(320 * GetMotionScale());
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            trackSlide.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(6, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            nowPlaying.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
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

            if (toastStrip.Visibility == Visibility.Visible) return;
            var mode = (RestingMode)settings.RestingMode;
            bool focus = sessionSeconds > 0 && !focusFinished && (mode == RestingMode.Auto || mode == RestingMode.Clock);
            bool track = !focus && m.HasSession && (mode == RestingMode.Lyrics || m.IsPlaying);
            var t = telemetry.Current;
            double metrics = indicators.Update(settings, t, weather.Current, track);
            double clockExtra = (settings.ClockSeconds ? 19 : 0) + (settings.TwelveHourClock ? 24 : 0);
            SizeCompactDisplay(m, track, metrics + clockExtra);
            indicators.Position(!track && !focus);
            double width = compactWidth;
            double inset = width < 180 ? 11 : width >= 700 ? 14 : 18;
            compactLayer.Margin = new Thickness(inset, 0, inset, 0);
            restRow.Visibility = Visibility.Visible;
            nowPlaying.Visibility = track ? Visibility.Visible : Visibility.Collapsed;
            bool inline = track || (metrics > 0 && !focus);
            if ((playingDate.Visibility == Visibility.Visible) != inline)
            {
                ((FrameworkElement)restTime.Parent).InvalidateMeasure();
                clockArea.InvalidateMeasure();
            }
            restDate.Visibility = inline ? Visibility.Collapsed : Visibility.Visible;
            if (!inline) playingDate.Visibility = Visibility.Collapsed;
            if (track)
            {
                noteSymbol.Visibility = m.Artwork == null ? Visibility.Visible : Visibility.Collapsed;
                bool showLine = m.HasTimeline && (mode == RestingMode.Lyrics || (m.IsPlaying && settings.CompactLyrics));
                string line = showLine && lyrics.Current.TrackKey == TrackKey(m)
                    ? lyrics.GetActiveLine(m, out lyricStart, out lyricEnd) : "";
                if (!m.IsPlaying || !SystemParameters.ClientAreaAnimation) RenderVisualizer(0);
                UpdatePlayingStrip(m, width, line);
            }
            else if (displayedTrack != null)
            {
                displayedTrack = null;
                ResetTitleScroll();
            }

            var now = DateTime.Now;
            bool battery = !focus && t.HasBattery;
            bool day = now.Hour >= 6 && now.Hour < 18;
            bool weatherReady = !settings.PinWeather && mode == RestingMode.Auto && weather.Current.Loaded;
            daySymbol.Visibility = width >= 156 ? Visibility.Visible : Visibility.Collapsed;
            sunSymbol.Visibility = day ? Visibility.Visible : Visibility.Collapsed;
            moonSymbol.Visibility = day ? Visibility.Collapsed : Visibility.Visible;
            double clockHeight = CompactBodyHeight();
            bool smallClock = inline && clockHeight < 32;
            bool roomForDate = track && clockHeight >= 30;
            restTime.FontSize = smallClock ? (roomForDate ? 12 : 11) : 13;
            playingDate.FontSize = smallClock && !roomForDate ? 9 : 10;
            restTime.Text = MenuBar.Clock(now, settings);
            restDate.Text = "";
            if (focus)
            {
                if (width >= 200) restDate.Text = !focusWatch.IsRunning ? "Paused" : (onBreak ? "Break" : "Focus");
                restDetail.Text = focusCountdownText.Text;
            }
            else
            {
                string date = now.ToString(width >= 250 ? "ddd, d MMM" : "d MMM", CultureInfo.InvariantCulture);
                if (inline && !battery)
                {
                    restDate.Text = date;
                    restDetail.Text = weatherReady ? weather.Current.TempC + "°" : "";
                }
                else if (battery)
                {
                    restDetail.Text = width < 156 ? "" : t.BatteryPercent + "%";
                    if (width >= 205) restDate.Text = weatherReady ? weather.Current.TempC + "°" : date;
                }
                else if (weatherReady)
                {
                    restDetail.Text = weather.Current.TempC + "°";
                    if (width >= 205) restDate.Text = date;
                }
                else restDetail.Text = width < 180 ? now.ToString("ddd", CultureInfo.InvariantCulture) : date;
            }
            if (inline)
            {
                playingDate.Text = track ? now.ToString("ddd, d MMM", CultureInfo.InvariantCulture) : restDate.Text;
                playingDate.Visibility = restDate.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
            batteryGlyph.Visibility = battery ? Visibility.Visible : Visibility.Collapsed;
            if (battery)
            {
                batteryLevel.Width = 16 * Math.Max(0, Math.Min(100, t.BatteryPercent)) / 100.0;
                batteryLevel.Background = t.IsCharging ? Brushes.LightGreen : t.BatteryPercent <= 15 ? Brushes.Salmon : (Brush)window.Resources["ThemeText"];
                chargeBolt.SetResourceReference(Shape.FillProperty, t.BatteryPercent >= 65 ? "ThemeAccentText" : "ThemeText");
                chargeBolt.Visibility = t.IsCharging ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdateMediaUI()
        {
            var m = media.Current;
            transport.Visibility = mediaSourceBadge.Visibility = m.HasSession ? Visibility.Visible : Visibility.Collapsed;
            if (scrubTrack != null && !CanFinishSeek(m)) CancelSeek();
            progressCanvas.Cursor = m.CanSeek ? Cursors.Hand : Cursors.Arrow;
            progressCanvas.ToolTip = m.CanSeek ? "Drag to seek" : "Seeking unavailable";
            timeline.Visibility = m.HasTimeline ? Visibility.Visible : Visibility.Collapsed;
            discFallback.Visibility = m.Artwork == null ? Visibility.Visible : Visibility.Collapsed;
            mediaSourceBadge.Text = m.SourceApp;
            UpdateLyricsDisplay();
            progressStyleCycleBtn.ToolTip = "Change progress style · " + (ProgressBarStyle)settings.ProgressStyle;
            mediaTrack.Text = m.HasSession ? (string.IsNullOrWhiteSpace(m.Title) ? "Media session" : m.Title) : "Nothing playing";
            string sub = m.HasSession
                ? (string.IsNullOrWhiteSpace(m.Artist) ? (m.IsPlaying ? "Playing" : "Paused") : m.Artist)
                : "Play music or video to see controls here.";
            if (!string.IsNullOrWhiteSpace(m.AlbumTitle)) sub += " · " + m.AlbumTitle;
            mediaArtist.Text = sub;
            mediaTrack.ToolTip = mediaTrack.Text;
            mediaArtist.ToolTip = sub;

            var artBrush = mediaArt.Background as ImageBrush;
            if (m.Artwork == null) mediaArt.Background = null;
            else if (artBrush == null || artBrush.ImageSource != m.Artwork)
                mediaArt.Background = new ImageBrush(m.Artwork) { Stretch = Stretch.UniformToFill };
            prevBtn.IsEnabled = m.CanPrevious;
            nextBtn.IsEnabled = m.CanNext;
            playBtn.IsEnabled = m.CanTogglePlayPause;
            shuffleBtn.IsEnabled = m.CanShuffle;
            repeatBtn.IsEnabled = m.CanRepeat;
            shuffleIcon.SetResourceReference(Shape.FillProperty, m.IsShuffleActive ? "ThemeAccent" : "ThemeMuted");
            repeatIcon.SetResourceReference(Shape.FillProperty, m.RepeatMode != Windows.Media.MediaPlaybackAutoRepeatMode.None ? "ThemeAccent" : "ThemeMuted");
            bool repeatTrack = m.RepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.Track;
            repeatOne.Visibility = repeatTrack ? Visibility.Visible : Visibility.Collapsed;
            string repeatLabel = repeatTrack ? "Repeat one" : m.RepeatMode == Windows.Media.MediaPlaybackAutoRepeatMode.List ? "Repeat all" : "Repeat off";
            repeatBtn.ToolTip = repeatLabel;
            AutomationProperties.SetName(repeatBtn, repeatLabel);
            shuffleBtn.ToolTip = m.IsShuffleActive ? "Shuffle on" : "Shuffle off";
            playBtn.ToolTip = m.IsPlaying ? "Pause" : "Play";
            playIcon.Data = m.IsPlaying ? pauseGlyph : playGlyph;
            if (scrubTrack == null) mediaElapsed.Text = m.HasTimeline ? FormatTime(m.Position) : "--:--";
            mediaDuration.Text = m.HasTimeline ? FormatTime(m.Duration) : "--:--";
        }

        private void UpdateLyricsDisplay()
        {
            var m = media.Current;
            var res = lyrics.Current;
            string key = TrackKey(m);
            bool available = settings.ShowSyncedLyrics && m.HasSession && res != null && res.TrackKey == key &&
                (res.HasSynced || !string.IsNullOrWhiteSpace(res.PlainText));
            lyricsBar.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
            if (!available) fullLyricsExpanded = false;
            lyricsToggleLabel.Text = fullLyricsExpanded ? "Compact" : "Lyrics";
            if (!available) return;
            if (res != null && res.HasSynced)
            {
                int idx = lyrics.GetActiveIndex(m.Position.TotalSeconds);
                string current = idx < 0 ? "♫" : res.SyncedLines[idx].Text;
                if (lyricCurrentLine.Text != current && expanded && activeTab == PanelTab.Media &&
                    !autoHidden && expandedLyricsHost.IsVisible && SystemParameters.ClientAreaAnimation)
                    CrossfadeText(expandedLyricsHost, expandedLyricsText, previousLyricsText, true);
                lyricCurrentLine.Text = current;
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
                lyricNextLine.Text = lines.Length > 1 ? string.Join("\n", lines, 1, Math.Min(fullLyricsExpanded ? 3 : 1, lines.Length - 1)) : "";
                lyricNextLine.Visibility = lines.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            }
            lyricCurrentLine.ToolTip = lyricCurrentLine.Text;
            toggleFullLyricsBtn.Visibility = (res.HasSynced ? res.SyncedLines.Count > 2 :
                res.PlainText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length > 2)
                ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string TrackKey(MediaSnapshot m)
        {
            return ((m.Title ?? "").Trim() + "|" + (m.Artist ?? "").Trim()).ToLowerInvariant();
        }

        private bool CanFinishSeek(MediaSnapshot m)
        {
            return scrubTrack != null && m.CanSeek && m.SourceApp == scrubTrack.SourceApp && m.AlbumTitle == scrubTrack.AlbumTitle &&
                m.Title == scrubTrack.Title && m.Artist == scrubTrack.Artist && m.Duration == scrubTrack.Duration;
        }

        private void PreviewSeek(double x)
        {
            scrubRatio = Math.Max(0, Math.Min(1, x / Math.Max(1, progressCanvas.ActualWidth)));
            mediaElapsed.Text = FormatTime(TimeSpan.FromSeconds(scrubTrack.Duration.TotalSeconds * scrubRatio));
            RenderMediaProgress();
        }

        private void CancelSeek()
        {
            scrubTrack = null;
            if (progressCanvas.IsMouseCaptured) progressCanvas.ReleaseMouseCapture();
        }

        private void RenderMediaProgress()
        {
            var m = media.Current;
            if (!m.HasTimeline) return;
            double ratio = scrubTrack != null ? scrubRatio : (m.HasTimeline && m.Duration.TotalSeconds > 0.1)
                ? m.Position.TotalSeconds / m.Duration.TotalSeconds
                : 0.0;
            var theme = ThemeSpec.Get((SurfaceTheme)settings.Theme);
            Color accent = (settings.AlbumBackdrop && m.HasAccentColor) ? m.AccentColor : theme.Accent;
            Color track = theme.IsLight ? Color.FromArgb(42, 15, 23, 42) : Color.FromArgb(48, 255, 255, 255);
            NotchRenderer.RenderProgressBar(progressCanvas, (ProgressBarStyle)settings.ProgressStyle, ratio, SystemParameters.ClientAreaAnimation ? wavePhase : 0, accent, track, m.IsPlaying && SystemParameters.ClientAreaAnimation);
        }

        private void ToggleFocus()
        {
            if (focusFinished) ResetFocus();
            if (sessionSeconds == 0) sessionSeconds = Math.Max(1, settings.FocusMinutes) * 60;
            if (focusWatch.IsRunning) focusWatch.Stop(); else focusWatch.Start();
            UpdateFocusUI();
            UpdateCompactTicker();
        }

        private void ResetFocus()
        {
            focusWatch.Reset();
            sessionSeconds = 0;
            focusFinished = onBreak = false;
            UpdateFocusUI();
            UpdateCompactTicker();
        }

        private void CompleteInterval()
        {
            focusWatch.Stop();
            bool startBreak = !onBreak && settings.BreakMinutes > 0;
            string message = onBreak ? "Break complete" : "Focus complete";
            if (startBreak)
            {
                onBreak = true;
                sessionSeconds = settings.BreakMinutes * 60;
                focusWatch.Restart();
                message += " · " + settings.BreakMinutes + " min break";
            }
            else focusFinished = true;
            tray.ShowBalloonTip(4000, "notch UnseenN7", message, Forms.ToolTipIcon.Info);
            if (!expanded) ShowToast(message, -1);
        }

        private void UpdateFocusUI()
        {
            int total = sessionSeconds > 0 ? sessionSeconds : Math.Max(1, settings.FocusMinutes) * 60;
            int remaining = Math.Max(0, total - (int)focusWatch.Elapsed.TotalSeconds);
            if (remaining == 0 && !focusFinished && sessionSeconds > 0)
            {
                CompleteInterval();
                if (!focusFinished) total = remaining = sessionSeconds;
            }
            bool running = focusWatch.IsRunning;
            bool paused = !running && !focusFinished && sessionSeconds > 0;
            focusCountdownText.Text = FormatTime(TimeSpan.FromSeconds(remaining));
            focusStartBtn.Content = running ? "Pause" : focusFinished ? "Restart" : paused ? "Resume" : "Start";
            focusStatusText.Text = focusFinished ? (onBreak ? "BREAK COMPLETE" : "SESSION COMPLETE") :
                paused ? (onBreak ? "BREAK PAUSED" : "FOCUS PAUSED") : onBreak ? "BREAK" : running ? "FOCUSING" : "DEEP FOCUS";
            focusRail.Visibility = sessionSeconds > 0 ? Visibility.Visible : Visibility.Collapsed;
            focusProgress.ScaleX = Math.Min(1, focusWatch.Elapsed.TotalSeconds / total);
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
                ButtonMotion.Attach(toggleBtn, GetMotionScale);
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
                ButtonMotion.Attach(delBtn, GetMotionScale);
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
                    Text = "Drop files here, then drag them into any app.",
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
                ButtonMotion.Attach(openBtn, GetMotionScale);
                openBtn.Click += delegate { try { Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true }); } catch (Exception) { } };
                var convBtn = new Button { Style = (Style)window.FindResource("GhostBtn"), Content = "Convert", Padding = new Thickness(6, 2, 6, 2), FontSize = 10.5 };
                ButtonMotion.Attach(convBtn, GetMotionScale);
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
                ButtonMotion.Attach(delBtn, GetMotionScale);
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
                    clipboardDirty = true;
                    if (expanded && activeTab == PanelTab.Clipboard) RefreshClipboardUI();
                }
            }
            catch (Exception) { }
        }

        private void RefreshClipboardUI()
        {
            clipboardDirty = false;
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
                ButtonMotion.Attach(pinBtn, GetMotionScale);
                pinBtn.Click += delegate { item.Pinned = !item.Pinned; SaveShelfAndState(); RefreshClipboardUI(); };
                var copyBtn = new Button { Style = (Style)window.FindResource("PillBtn"), Content = "Copy", Padding = new Thickness(8, 2, 8, 2), FontSize = 10, Margin = new Thickness(4, 0, 0, 0) };
                ButtonMotion.Attach(copyBtn, GetMotionScale);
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
                ButtonMotion.Attach(delBtn, GetMotionScale);
                delBtn.Click += delegate { clipboardItems.Remove(item); SaveShelfAndState(); RefreshClipboardUI(); };

                btns.Children.Add(pinBtn); btns.Children.Add(copyBtn); btns.Children.Add(delBtn);
                Grid.SetColumn(left, 0); Grid.SetColumn(btns, 1);
                grid.Children.Add(left); grid.Children.Add(btns);
                row.Child = grid;
                clipboardList.Children.Add(row);
            }

            if (shown == 0)
            {
                var empty = new TextBlock { Text = "Copied text, links, images and files appear here.", FontSize = 11.5, Margin = new Thickness(6, 18, 6, 18), HorizontalAlignment = HorizontalAlignment.Center };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
                clipboardList.Children.Add(empty);
            }
        }

        private void UpdateControlsUI()
        {
            // Driver and WMI calls can take several frames. Never wait on them to open a panel.
            int version = ++controlReadVersion;
            if (controlReadPending) return;
            controlReadPending = true;
            ctrlAwakeLabel.Text = settings.KeepAwake ? "Keep Awake: ON" : "Keep Awake: Off";
            Task.Run(delegate
            {
                float vol, bright;
                bool muted;
                bool hasSound = AudioController.GetMasterVolume(out vol, out muted);
                bool hasBrightness = BrightnessController.TryGetBrightness(out bright);
                bool micMuted = AudioController.GetMicMuted();
                window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    controlReadPending = false;
                    if (disposed) return;
                    if (version != controlReadVersion)
                    {
                        if (expanded && activeTab == PanelTab.Controls) UpdateControlsUI();
                        return;
                    }
                    updatingSliders = true;
                    try
                    {
                        if (hasSound && !volumeSlider.IsMouseCaptureWithin)
                        {
                            volumeSlider.Value = vol;
                            volumeValText.Text = muted ? "MUTED" : ((int)Math.Round(vol) + "%");
                        }
                        if (!brightnessSlider.IsMouseCaptureWithin)
                        {
                            brightnessSlider.IsEnabled = hasBrightness;
                            if (hasBrightness) brightnessSlider.Value = bright;
                            brightnessValText.Text = hasBrightness ? (int)Math.Round(bright) + "%" : "External Display";
                        }
                        ctrlMicLabel.Text = micMuted ? "Mic Muted" : "Mic Live";
                    }
                    finally { updatingSliders = false; }
                }));
            });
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
            if (termHistory.Count > 200) termHistory.RemoveAt(0);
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
                        // Read concurrently so a full stderr pipe cannot stall stdout.
                        var output = ReadTerminalOutput(proc.StandardOutput);
                        var errors = ReadTerminalOutput(proc.StandardError);
                        bool exited = proc.WaitForExit(15000);
                        int code = exited ? proc.ExitCode : -1;
                        bool drained = exited && Task.WaitAll(new Task[] { output, errors }, 1000);
                        string stdout = output.Status == TaskStatus.RanToCompletion ? output.Result : "";
                        string stderr = errors.Status == TaskStatus.RanToCompletion ? errors.Result : "";
                        if (disposed) return;
                        window.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (disposed) return;
                            if (!string.IsNullOrWhiteSpace(stdout)) AppendTerminalBlock(stdout, false);
                            if (!string.IsNullOrWhiteSpace(stderr)) AppendTerminalBlock(stderr, true);
                            if (!exited) AppendTerminalLine("Stopped waiting after 15 seconds. The command may still be running.", false, true);
                            else if (!drained) AppendTerminalLine("Output incomplete. A child process still has the stream open.", false, true);
                            else if (string.IsNullOrWhiteSpace(stdout) && string.IsNullOrWhiteSpace(stderr))
                                AppendTerminalLine("(exit " + code + ")", false, code != 0);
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

        private static async Task<string> ReadTerminalOutput(StreamReader reader)
        {
            const int limit = 32768;
            var text = new StringBuilder();
            var buffer = new char[4096];
            int count;
            bool truncated = false;
            try
            {
                while ((count = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
                {
                    int retain = Math.Min(count, limit - text.Length);
                    if (retain < count) truncated = true;
                    if (retain > 0) text.Append(buffer, 0, retain);
                }
            }
            catch (ObjectDisposedException) { truncated = true; }
            catch (IOException) { truncated = true; }
            if (truncated) text.AppendLine().Append("[Output truncated]");
            return text.ToString();
        }

        private void AppendTerminalBlock(string text, bool isError)
        {
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int limit = Math.Min(lines.Length, 40);
            for (int i = 0; i < limit; i++) AddTerminalLine(lines[i], false, isError);
            if (lines.Length > limit) AddTerminalLine("... (" + (lines.Length - limit) + " more lines)", false, false);
            RefreshTerminalUI();
        }

        private void AppendTerminalLine(string text, bool isCmd, bool isErr)
        {
            AddTerminalLine(text, isCmd, isErr);
            RefreshTerminalUI();
        }

        private void AddTerminalLine(string text, bool isCmd, bool isErr)
        {
            termLines.Add(new TerminalLine { Text = text, IsCommand = isCmd, IsError = isErr });
            while (termLines.Count > 140) termLines.RemoveAt(0);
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
                    renderedContributions = null;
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
                    if (!ReferenceEquals(renderedContributions, snap))
                    {
                        NotchRenderer.RenderGitHubHeatmap(gitHubCanvas, snap);
                        renderedContributions = snap;
                    }
                }
            }));
        }

        private void RefreshAiTools()
        {
            if ((DateTime.UtcNow - lastAiScan).TotalSeconds < 5) return;
            lastAiScan = DateTime.UtcNow;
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
            if (!aiAskBtn.IsEnabled) return;
            string prompt = aiPromptInput.Text.Trim();
            if (string.IsNullOrEmpty(prompt)) return;
            aiAskBtn.IsEnabled = false;
            aiResponseText.Text = "Querying local Ollama...";
            try
            {
                string reply = await aiMonitor.RunQuickPromptAsync(prompt);
                if (!disposed) aiResponseText.Text = reply;
            }
            catch (Exception ex) { if (!disposed) aiResponseText.Text = ex.Message; }
            finally { if (!disposed) aiAskBtn.IsEnabled = true; }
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
            bool converter = settings.ConverterHotkeyEnabled ?? settings.GlobalHotkeyEnabled;
            bool toggleOk = settings.GlobalHotkeyEnabled && Native.RegisterHotKey(handle, HotkeyToggleId, Native.MOD_ALT | Native.MOD_NOREPEAT, 0x4E);
            bool convertOk = converter && Native.RegisterHotKey(handle, HotkeyRadialId, Native.MOD_ALT | Native.MOD_NOREPEAT, 0x51);
            hotkeysRegistered = toggleOk || convertOk;
            ctrlConvertBtn.ToolTip = convertOk ? "Convert files (Alt+Q)" : "Convert files";
            compactBtn.ToolTip = toggleOk ? "Click to open notch UnseenN7 (Alt+N)" : "Click to open notch UnseenN7";
            if (settings.GlobalHotkeyEnabled && !toggleOk) ShowToast("Alt+N is unavailable", -1);
            else if (converter && !convertOk) ShowToast("Alt+Q is unavailable", -1);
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
            if (time.TotalHours >= 1) return ((int)time.TotalHours).ToString(CultureInfo.InvariantCulture) + time.ToString(@"\:mm\:ss", CultureInfo.InvariantCulture);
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
            if (settingsWindow != null) settingsWindow.View.Close();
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
