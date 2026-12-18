using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace NotchX
{
    public enum NotchShape
    {
        Notch = 0,
        Island = 1
    }

    public enum SurfaceTheme
    {
        Glass = 0,
        CandyGlass = 1,
        Acrylic = 2,
        Obsidian = 3,
        PureBlack = 4,
        Graphite = 5,
        PureWhite = 6,
        Rose = 7,
        Lavender = 8,
        Sakura = 9
    }

    public enum ProgressBarStyle
    {
        Wave = 0,
        Pixels = 1,
        Comet = 2,
        Simple = 3
    }

    public enum VisualizerStyle
    {
        Pixels = 0,
        Bars = 1
    }

    public enum RestingMode
    {
        Auto = 0,
        Lyrics = 1,
        Clock = 2,
        Telemetry = 3
    }

    public enum PanelTab
    {
        Media = 0,
        Widgets = 1,
        Shelf = 2,
        Clipboard = 3,
        Controls = 4,
        Terminal = 5,
        GitHub = 6,
        AI = 7,
        Settings = 8
    }

    public enum ClipboardCategory
    {
        All = 0,
        Text = 1,
        Links = 2,
        Images = 3,
        Files = 4,
        Pinned = 5
    }

    public sealed class ThemeSpec
    {
        public SurfaceTheme Id { get; set; }
        public string Name { get; set; }
        public Color FillStart { get; set; }
        public Color FillEnd { get; set; }
        public Color RimTop { get; set; }
        public Color RimBottom { get; set; }
        public Color Accent { get; set; }
        public Color AccentText { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextMuted { get; set; }
        public Color CardFill { get; set; }
        public Color CardBorder { get; set; }
        public Color ControlFill { get; set; }
        public Color GlassTint { get; set; }
        public Color SwatchColor { get; set; }
        public bool IsGlass { get; set; }
        public bool IsLight { get; set; }
        public bool HasAmbience { get; set; }
        public Color AmbienceColor { get; set; }

        private static readonly ThemeSpec[] Themes = new ThemeSpec[]
        {
            new ThemeSpec
            {
                Id = SurfaceTheme.PureBlack,
                Name = "Pure Black",
                FillStart = Color.FromRgb(0, 0, 0),
                FillEnd = Color.FromRgb(5, 5, 7),
                RimTop = Color.FromArgb(62, 255, 255, 255),
                RimBottom = Color.FromArgb(24, 255, 255, 255),
                Accent = Color.FromRgb(244, 244, 248),
                AccentText = Color.FromRgb(8, 8, 10),
                TextPrimary = Color.FromRgb(250, 250, 252),
                TextMuted = Color.FromRgb(165, 168, 176),
                CardFill = Color.FromRgb(14, 14, 18),
                CardBorder = Color.FromRgb(36, 36, 44),
                ControlFill = Color.FromRgb(24, 24, 30),
                GlassTint = Color.FromRgb(0, 0, 0),
                SwatchColor = Color.FromRgb(26, 26, 30),
                IsGlass = false,
                IsLight = false,
                HasAmbience = false,
                AmbienceColor = Colors.White
            },
            new ThemeSpec
            {
                Id = SurfaceTheme.Glass,
                Name = "Glass",
                FillStart = Color.FromArgb(88, 30, 34, 42),
                FillEnd = Color.FromArgb(126, 18, 22, 30),
                RimTop = Color.FromArgb(198, 255, 255, 255),
                RimBottom = Color.FromArgb(90, 215, 230, 244),
                Accent = Color.FromRgb(198, 224, 255),
                AccentText = Color.FromRgb(18, 29, 43),
                TextPrimary = Color.FromRgb(248, 250, 252),
                TextMuted = Color.FromRgb(217, 223, 233),
                CardFill = Color.FromArgb(20, 255, 255, 255),
                CardBorder = Color.FromArgb(44, 255, 255, 255),
                ControlFill = Color.FromArgb(34, 255, 255, 255),
                GlassTint = Color.FromRgb(12, 16, 26),
                SwatchColor = Color.FromRgb(192, 214, 233),
                IsGlass = true,
                IsLight = false,
                HasAmbience = false,
                AmbienceColor = Color.FromRgb(192, 214, 233)
            }
        };

        public static ThemeSpec Get(SurfaceTheme theme)
        {
            foreach (var spec in Themes)
                if (spec.Id == theme) return spec;
            // Migrate saved glass variants to Glass and other retired themes to Pure Black.
            return theme == SurfaceTheme.CandyGlass || theme == SurfaceTheme.Acrylic || theme == SurfaceTheme.PureWhite
                ? Themes[1] : Themes[0];
        }

        public static ThemeSpec[] All()
        {
            return Themes;
        }
    }

    public sealed class NotchSettings
    {
        public int Shape { get; set; }
        public int Theme { get; set; }
        public int ProgressStyle { get; set; }
        public int VisualizerStyle { get; set; }
        public int RestingMode { get; set; }
        public bool AlbumBackdrop { get; set; }
        public bool ShowSyncedLyrics { get; set; }
        public bool CompactLyrics { get; set; }
        public bool ShowConnection { get; set; }
        public bool ShowSound { get; set; }
        public bool ShowControlsIcon { get; set; }
        public bool ClockSeconds { get; set; }
        public bool TwelveHourClock { get; set; }
        public bool ShowRemaining { get; set; }
        public bool AdaptiveMusic { get; set; }
        public bool PinCpu { get; set; }
        public bool PinMemory { get; set; }
        public bool PinGpu { get; set; }
        public bool PinGpuTemp { get; set; }
        public bool PinWeather { get; set; }
        public bool PinNetwork { get; set; }
        public bool SlimIdle { get; set; }
        public bool HideFullscreen { get; set; }
        public bool HoverToOpen { get; set; }
        public bool? ConverterHotkeyEnabled { get; set; }
        public int BreakMinutes { get; set; }
        public bool GlobalHotkeyEnabled { get; set; }
        public bool KeepAwake { get; set; }
        public bool AllowScreenCapture { get; set; }
        public string WeatherCity { get; set; }
        public string GitHubUsername { get; set; }
        public string TerminalShell { get; set; }
        public string TerminalCwd { get; set; }
        public int FocusMinutes { get; set; }
        public string FocusLabel { get; set; }
        public List<int> HiddenTabs { get; set; }
        public int MonitorIndex { get; set; }
        public int MotionPreset { get; set; } // 0=Crisp, 1=Fluid (default), 2=Silky
        public int CompactWidth { get; set; }
        public int CompactHeight { get; set; }
        public int ExpandedSizePercent { get; set; }

        public NotchSettings()
        {
            Shape = (int)NotchShape.Notch;
            Theme = (int)SurfaceTheme.Glass;
            ProgressStyle = (int)ProgressBarStyle.Wave;
            VisualizerStyle = (int)NotchX.VisualizerStyle.Pixels;
            RestingMode = (int)NotchX.RestingMode.Auto;
            AlbumBackdrop = true;
            ShowSyncedLyrics = true;
            CompactLyrics = true;
            ShowConnection = ShowSound = ShowControlsIcon = true;
            ShowRemaining = true;
            AdaptiveMusic = true;
            SlimIdle = false;
            HideFullscreen = true;
            HoverToOpen = false;
            GlobalHotkeyEnabled = true;
            KeepAwake = false;
            WeatherCity = "";
            GitHubUsername = "";
            TerminalShell = "PowerShell";
            TerminalCwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            FocusMinutes = 25;
            FocusLabel = "Deep focus";
            HiddenTabs = new List<int>();
            MonitorIndex = 0;
            MotionPreset = 1; // Fluid default tailored for high-refresh displays
            CompactWidth = 228;
            CompactHeight = 34;
            ExpandedSizePercent = 100;
        }
    }

    public sealed class LyricLine
    {
        public double TimestampSec { get; set; }
        public string Text { get; set; }
    }

    public sealed class ShelfFileItem
    {
        public string FullPath { get; set; }
        public string Name { get; set; }
        public long SizeBytes { get; set; }
        public bool IsImage { get; set; }
        public bool Selected { get; set; }

        public ShelfFileItem()
        {
            FullPath = "";
            Name = "";
        }
    }

    public sealed class ClipboardItem
    {
        public long Id { get; set; }
        public int Category { get; set; }
        public string Text { get; set; }
        public string Preview { get; set; }
        public string ImagePath { get; set; }
        public List<string> Files { get; set; }
        public string Info { get; set; }
        public bool Pinned { get; set; }
        public long TimestampMs { get; set; }

        public ClipboardItem()
        {
            Text = "";
            Preview = "";
            ImagePath = "";
            Info = "";
            Files = new List<string>();
        }
    }

    public sealed class ReminderItem
    {
        public long Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }

        public ReminderItem()
        {
            Text = "";
        }
    }

    public sealed class GitHubDay
    {
        public DateTime Date { get; set; }
        public int Count { get; set; }
        public int Level { get; set; }
    }

    public sealed class GitHubSnapshot
    {
        public bool Loading { get; set; }
        public bool HasData { get; set; }
        public string Username { get; set; }
        public int SelectedYear { get; set; }
        public int Total { get; set; }
        public int Today { get; set; }
        public int CurrentStreak { get; set; }
        public int LongestStreak { get; set; }
        public string Error { get; set; }
        public long FetchedMs { get; set; }
        public List<GitHubDay> Days { get; set; }

        public GitHubSnapshot()
        {
            Username = "";
            SelectedYear = DateTime.Today.Year;
            Error = "";
            Days = new List<GitHubDay>();
        }
    }

    public sealed class WeatherSnapshot
    {
        public bool Loaded { get; set; }
        public bool Loading { get; set; }
        public string City { get; set; }
        public int TempC { get; set; }
        public int HighC { get; set; }
        public int LowC { get; set; }
        public string Condition { get; set; }
        public int WeatherCode { get; set; }
        public string Error { get; set; }
        public long FetchedMs { get; set; }

        public WeatherSnapshot()
        {
            City = "Local";
            Condition = "Clear";
            Error = "";
        }
    }

    public sealed class TelemetrySnapshot
    {
        public bool WifiConnected { get; set; }
        public bool WiredConnected { get; set; }
        public float CpuPercent { get; set; }
        public float RamPercent { get; set; }
        public float RamUsedGb { get; set; }
        public float RamTotalGb { get; set; }
        public float NetDownKbps { get; set; }
        public float NetUpKbps { get; set; }
        public int BatteryPercent { get; set; }
        public bool HasBattery { get; set; }
        public bool IsCharging { get; set; }
        public List<float> CpuHistory { get; set; }
        public List<float> RamHistory { get; set; }
        public List<float> NetHistory { get; set; }

        public TelemetrySnapshot()
        {
            BatteryPercent = 100;
            CpuHistory = new List<float>();
            RamHistory = new List<float>();
            NetHistory = new List<float>();
        }
    }

    public sealed class TerminalLine
    {
        public string Text { get; set; }
        public bool IsCommand { get; set; }
        public bool IsError { get; set; }

        public TerminalLine()
        {
            Text = "";
        }
    }

    public sealed class AiToolInfo
    {
        public string Name { get; set; }
        public string ExecutablePath { get; set; }
        public bool Installed { get; set; }
        public string StatusNote { get; set; }
        public int SessionFiles { get; set; }
        public long EstimatedTokens { get; set; }

        public AiToolInfo()
        {
            Name = "";
            ExecutablePath = "";
            StatusNote = "";
        }
    }

    public sealed class PersistentData
    {
        public List<string> ShelfPaths { get; set; }
        public List<ClipboardItem> PinnedClips { get; set; }
        public List<ReminderItem> Reminders { get; set; }

        public PersistentData()
        {
            ShelfPaths = new List<string>();
            PinnedClips = new List<ClipboardItem>();
            Reminders = new List<ReminderItem>();
        }
    }

    public static class StorageManager
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };

        public static string BaseDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NotchX");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string ClipsDir
        {
            get
            {
                string dir = Path.Combine(BaseDir, "clips");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string LyricsDir
        {
            get
            {
                string dir = Path.Combine(BaseDir, "lyrics");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string CapturesDir
        {
            get
            {
                string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                string dir = Path.Combine(string.IsNullOrEmpty(pics) ? BaseDir : pics, "UnseenN7");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        private static string SettingsPath
        {
            get { return Path.Combine(BaseDir, "settings.json"); }
        }

        private static string StatePath
        {
            get { return Path.Combine(BaseDir, "state.json"); }
        }

        public static NotchSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string raw = File.ReadAllText(SettingsPath);
                    var loaded = Json.Deserialize<NotchSettings>(raw);
                    if (loaded != null)
                    {
                        loaded.Theme = (int)ThemeSpec.Get((SurfaceTheme)loaded.Theme).Id;
                        loaded.CompactWidth = Math.Max(160, Math.Min(480, loaded.CompactWidth > 0 ? loaded.CompactWidth : 228));
                        loaded.CompactHeight = Math.Max(28, Math.Min(60, loaded.CompactHeight > 0 ? loaded.CompactHeight : 34));
                        loaded.ExpandedSizePercent = Math.Max(80, Math.Min(135, loaded.ExpandedSizePercent > 0 ? loaded.ExpandedSizePercent : 100));
                        if (!loaded.ConverterHotkeyEnabled.HasValue) loaded.ConverterHotkeyEnabled = loaded.GlobalHotkeyEnabled;
                        if (loaded.BreakMinutes < 0 || loaded.BreakMinutes > 60) loaded.BreakMinutes = 0;
                        if (loaded.HiddenTabs == null) loaded.HiddenTabs = new List<int>();
                        if (string.IsNullOrEmpty(loaded.TerminalCwd))
                            loaded.TerminalCwd = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                        if (loaded.FocusMinutes <= 0) loaded.FocusMinutes = 25;
                        return loaded;
                    }
                }
            }
            catch (Exception) { }
            return new NotchSettings { ConverterHotkeyEnabled = true };
        }

        public static void SaveSettings(NotchSettings settings)
        {
            if (settings == null) return;
            WriteAtomic(SettingsPath, Json.Serialize(settings));
        }

        public static PersistentData LoadState()
        {
            try
            {
                if (File.Exists(StatePath))
                {
                    string raw = File.ReadAllText(StatePath);
                    var loaded = Json.Deserialize<PersistentData>(raw);
                    if (loaded != null)
                    {
                        if (loaded.ShelfPaths == null) loaded.ShelfPaths = new List<string>();
                        if (loaded.PinnedClips == null) loaded.PinnedClips = new List<ClipboardItem>();
                        if (loaded.Reminders == null) loaded.Reminders = new List<ReminderItem>();
                        return loaded;
                    }
                }
            }
            catch (Exception) { }
            return new PersistentData();
        }

        public static void SaveState(PersistentData data)
        {
            if (data == null) return;
            WriteAtomic(StatePath, Json.Serialize(data));
        }

        private static void WriteAtomic(string path, string content)
        {
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, content);
                if (File.Exists(path)) File.Replace(tmp, path, null, true);
                else File.Move(tmp, path);
            }
            catch (Exception)
            {
                try { File.WriteAllText(path, content); } catch (Exception) { }
            }
        }
    }
}
