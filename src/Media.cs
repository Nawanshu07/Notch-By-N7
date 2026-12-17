using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NotchX
{
    internal static class MediaOperations
    {
        internal static async Task<T> CompleteAsync<T>(this IAsyncOperation<T> operation, CancellationToken token)
        {
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed = delegate(IAsyncOperation<T> finished, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Canceled) result.TrySetCanceled();
                    else result.TrySetResult(finished.GetResults());
                }
                catch (Exception ex) { result.TrySetException(ex); }
                finally { try { finished.Close(); } catch (Exception) { } }
            };
            using (token.Register(delegate
            {
                result.TrySetCanceled();
                try { operation.Cancel(); } catch (Exception) { }
            }))
                return await result.Task.ConfigureAwait(false);
        }
    }

    public sealed class MediaSnapshot
    {
        internal static readonly MediaSnapshot Empty = new MediaSnapshot();
        public bool HasSession { get; private set; }
        public bool IsPlaying { get; private set; }
        public bool CanPrevious { get; private set; }
        public bool CanTogglePlayPause { get; private set; }
        public bool CanNext { get; private set; }
        public bool CanSeek { get; private set; }
        public bool CanRepeat { get; private set; }
        public bool CanShuffle { get; private set; }
        public MediaPlaybackAutoRepeatMode RepeatMode { get; private set; }
        public bool IsShuffleActive { get; private set; }
        public string Title { get; private set; }
        public string Artist { get; private set; }
        public string AlbumTitle { get; private set; }
        public string SourceApp { get; private set; }
        public BitmapSource Artwork { get; private set; }
        public Color AccentColor { get; private set; }
        public bool HasAccentColor { get; private set; }
        public bool HasTimeline { get; private set; }
        internal TimeSpan TimelineStart { get; private set; }
        private TimeSpan samplePosition;
        private long sampleTime;
        private double speed;
        public TimeSpan Position
        {
            get
            {
                if (!HasTimeline || !IsPlaying || sampleTime == 0) return samplePosition;
                // Spotify publishes timeline anchors several seconds apart. Interpolate
                // from the latest anchor with a monotonic clock until the next refresh.
                double delta = (Stopwatch.GetTimestamp() - sampleTime) / (double)Stopwatch.Frequency;
                return TimeSpan.FromTicks(Math.Min(Duration.Ticks, samplePosition.Ticks +
                    (long)(Math.Min(5, delta) * speed * TimeSpan.TicksPerSecond)));
            }
            private set { samplePosition = value; }
        }
        public TimeSpan Duration { get; private set; }
        internal GlobalSystemMediaTransportControlsSession Session { get; private set; }

        private MediaSnapshot()
        {
            Title = Artist = AlbumTitle = SourceApp = string.Empty;
            AccentColor = Color.FromRgb(45, 212, 191);
        }

        internal MediaSnapshot(
            GlobalSystemMediaTransportControlsSession session,
            string title,
            string artist,
            string album,
            string sourceApp,
            BitmapSource artwork,
            Color accentColor,
            bool hasAccentColor,
            GlobalSystemMediaTransportControlsSessionPlaybackInfo playback,
            GlobalSystemMediaTransportControlsSessionTimelineProperties timeline)
        {
            HasSession = true;
            Session = session;
            Title = title ?? string.Empty;
            Artist = artist ?? string.Empty;
            AlbumTitle = album ?? string.Empty;
            SourceApp = sourceApp ?? string.Empty;
            Artwork = artwork;
            AccentColor = accentColor;
            HasAccentColor = hasAccentColor;
            if (playback == null) return;
            IsPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (playback.AutoRepeatMode.HasValue) RepeatMode = playback.AutoRepeatMode.Value;
            IsShuffleActive = playback.IsShuffleActive.HasValue && playback.IsShuffleActive.Value;
            if (timeline != null && timeline.EndTime > timeline.StartTime)
            {
                TimelineStart = timeline.StartTime;
                Duration = timeline.EndTime - timeline.StartTime;
                sampleTime = Stopwatch.GetTimestamp();
                speed = playback.PlaybackRate ?? 1.0;
                if (!(speed > 0 && speed <= 16)) speed = 1;
                double elapsed = (timeline.Position - timeline.StartTime).TotalSeconds;
                if (IsPlaying && timeline.LastUpdatedTime.Year >= 1970)
                    elapsed += Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds) *
                        speed;
                Position = elapsed <= 0 || double.IsNaN(elapsed) ? TimeSpan.Zero :
                    elapsed >= Duration.TotalSeconds ? Duration : TimeSpan.FromSeconds(elapsed);
                HasTimeline = true;
            }
            var controls = playback.Controls;
            if (controls == null) return;
            CanPrevious = controls.IsPreviousEnabled;
            CanNext = controls.IsNextEnabled;
            CanSeek = controls.IsPlaybackPositionEnabled && HasTimeline;
            CanRepeat = controls.IsRepeatEnabled;
            CanShuffle = controls.IsShuffleEnabled;
            CanTogglePlayPause = controls.IsPlayPauseToggleEnabled ||
                (IsPlaying ? controls.IsPauseEnabled : controls.IsPlayEnabled);
        }
    }

    public sealed class MediaAdapter : IDisposable
    {
        private volatile MediaSnapshot current = MediaSnapshot.Empty;
        private GlobalSystemMediaTransportControlsSessionManager manager;
        private int refreshing, commanding;
        private volatile bool disposed;
        private string artworkKey;
        private BitmapSource artwork;
        private Color accentColor = Color.FromRgb(45, 212, 191);
        private bool hasAccentColor;
        private DateTime nextArtworkAttempt;

        public MediaSnapshot Current { get { return current; } }

        public void Refresh()
        {
            if (disposed || Interlocked.CompareExchange(ref refreshing, 1, 0) != 0) return;
            Task.Run((Func<Task>)RefreshAsync);
        }

        private async Task RefreshAsync()
        {
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
                {
                    var activeManager = manager;
                    if (activeManager == null)
                    {
                        activeManager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().CompleteAsync(timeout.Token);
                        Interlocked.Exchange(ref manager, activeManager);
                    }
                    var session = activeManager.GetCurrentSession();
                    if (session == null)
                    {
                        artworkKey = null;
                        artwork = null;
                        hasAccentColor = false;
                        current = MediaSnapshot.Empty;
                        return;
                    }
                    var properties = await session.TryGetMediaPropertiesAsync().CompleteAsync(timeout.Token);
                    var playback = session.GetPlaybackInfo();
                    string title = properties == null ? null : properties.Title;
                    string artist = properties == null ? null : properties.Artist;
                    string album = properties == null ? null : properties.AlbumTitle;
                    string sourceApp = FormatSourceApp(session.SourceAppUserModelId);
                    string key = string.Join("\n", session.SourceAppUserModelId, title, artist, album);
                    if (key != artworkKey)
                    {
                        artwork = null;
                        hasAccentColor = false;
                        artworkKey = key;
                        nextArtworkAttempt = DateTime.MinValue;
                    }
                    if (artwork == null && properties != null && DateTime.UtcNow >= nextArtworkAttempt)
                    {
                        nextArtworkAttempt = DateTime.UtcNow.AddSeconds(10);
                        artwork = await LoadArtworkAsync(properties.Thumbnail, timeout.Token);
                        if (artwork != null)
                        {
                            Color extracted;
                            if (TryExtractAccentColor(artwork, out extracted))
                            {
                                accentColor = extracted;
                                hasAccentColor = true;
                            }
                        }
                    }
                    GlobalSystemMediaTransportControlsSessionTimelineProperties timeline = null;
                    try { timeline = session.GetTimelineProperties(); }
                    catch (Exception) { }
                    if (!disposed)
                    {
                        current = new MediaSnapshot(
                            session, title, artist, album, sourceApp,
                            artwork, accentColor, hasAccentColor, playback, timeline);
                    }
                }
            }
            catch (Exception)
            {
                current = MediaSnapshot.Empty;
                Interlocked.Exchange(ref manager, null);
            }
            finally { Interlocked.Exchange(ref refreshing, 0); }
        }

        private static string FormatSourceApp(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return "Media";
            string lower = aumid.ToLowerInvariant();
            if (lower.Contains("spotify")) return "Spotify";
            if (lower.Contains("applemusic") || lower.Contains("apple.music")) return "Apple Music";
            if (lower.Contains("chrome")) return "Chrome";
            if (lower.Contains("msedge") || lower.Contains("edge")) return "Edge";
            if (lower.Contains("firefox")) return "Firefox";
            if (lower.Contains("brave")) return "Brave";
            if (lower.Contains("vlc")) return "VLC";
            if (lower.Contains("zunemusic") || lower.Contains("mediaplayer")) return "Media Player";
            if (lower.Contains("ytmusic") || lower.Contains("youtube")) return "YouTube";
            if (lower.Contains("tidal")) return "TIDAL";
            int bang = aumid.IndexOf('!');
            string raw = bang > 0 ? aumid.Substring(0, bang) : aumid;
            int dot = raw.LastIndexOf('.');
            if (dot >= 0 && dot + 1 < raw.Length) raw = raw.Substring(dot + 1);
            if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                raw = raw.Substring(0, raw.Length - 4);
            return string.IsNullOrEmpty(raw) ? "Media" : raw;
        }

        private static async Task<BitmapSource> LoadArtworkAsync(IRandomAccessStreamReference thumbnail, CancellationToken token)
        {
            if (thumbnail == null) return null;
            try
            {
                using (var random = await thumbnail.OpenReadAsync().CompleteAsync(token))
                {
                    if (random.Size == 0 || random.Size > 4 * 1024 * 1024) return null;
                    using (var input = new DataReader(random.GetInputStreamAt(0)))
                    using (var memory = new MemoryStream())
                    {
                        uint size = (uint)random.Size;
                        uint loaded = await ((IAsyncOperation<uint>)input.LoadAsync(size)).CompleteAsync(token);
                        if (loaded != size) return null;
                        var bytes = new byte[loaded];
                        input.ReadBytes(bytes);
                        memory.Write(bytes, 0, bytes.Length);
                        memory.Position = 0;
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.DecodePixelWidth = 180;
                        image.StreamSource = memory;
                        image.EndInit();
                        image.Freeze();
                        return image;
                    }
                }
            }
            catch (Exception) { return null; }
        }

        private static bool TryExtractAccentColor(BitmapSource source, out Color color)
        {
            color = Color.FromRgb(45, 212, 191);
            try
            {
                int w = source.PixelWidth;
                int h = source.PixelHeight;
                if (w < 4 || h < 4) return false;
                var converted = source.Format == PixelFormats.Bgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int stride = w * 4;
                byte[] pixels = new byte[stride * h];
                converted.CopyPixels(pixels, stride, 0);

                double bestScore = -1;
                byte bestR = 45, bestG = 212, bestB = 191;
                int stepX = Math.Max(1, w / 16);
                int stepY = Math.Max(1, h / 16);
                for (int y = 0; y < h; y += stepY)
                {
                    for (int x = 0; x < w; x += stepX)
                    {
                        int idx = y * stride + x * 4;
                        byte b = pixels[idx];
                        byte g = pixels[idx + 1];
                        byte r = pixels[idx + 2];
                        int max = Math.Max(r, Math.Max(g, b));
                        int min = Math.Min(r, Math.Min(g, b));
                        if (pixels[idx + 3] < 192 || max < 80 || min > 225) continue;
                        double sat = max == 0 ? 0 : (max - min) / (double)max;
                        double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                        double lumPenalty = 1.0 - Math.Abs(lum - 0.56) * 1.1;
                        double score = sat * 0.9 + lumPenalty + (max - min) / 255.0;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestR = r; bestG = g; bestB = b;
                        }
                    }
                }
                if (bestScore < 0) return false;
                // Preserve the cover hue but lift the luminance on black and glass.
                double luma = 0.2126 * bestR + 0.7152 * bestG + 0.0722 * bestB;
                double lift = luma < 172 ? (172 - luma) / (255 - luma) : 0;
                color = Color.FromRgb((byte)Math.Round(bestR + (255 - bestR) * lift),
                    (byte)Math.Round(bestG + (255 - bestG) * lift),
                    (byte)Math.Round(bestB + (255 - bestB) * lift));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private enum Command { Previous, Toggle, Next, Repeat, Shuffle }
        public void Previous() { Send(Command.Previous); }
        public void TogglePlayPause() { Send(Command.Toggle); }
        public void Next() { Send(Command.Next); }
        public void ToggleRepeat() { Send(Command.Repeat); }
        public void ToggleShuffle() { Send(Command.Shuffle); }

        public void SeekTo(MediaSnapshot snapshot, TimeSpan targetPosition)
        {
            var session = snapshot.Session;
            if (disposed || session == null || !snapshot.CanSeek) return;
            long ticks = snapshot.TimelineStart.Ticks + Math.Min(snapshot.Duration.Ticks, Math.Max(0, targetPosition.Ticks));
            Task.Run(async delegate
            {
                try
                {
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
                    {
                        await session.TryChangePlaybackPositionAsync(ticks).CompleteAsync(timeout.Token);
                    }
                }
                catch (Exception) { }
                finally { Refresh(); }
            });
        }

        private void Send(Command command)
        {
            var session = Current.Session;
            if (disposed || session == null || Interlocked.CompareExchange(ref commanding, 1, 0) != 0) return;
            Task.Run(async delegate
            {
                try
                {
                    if (disposed) return;
                    var playback = session.GetPlaybackInfo();
                    if (playback == null || playback.Controls == null) return;
                    var controls = playback.Controls;
                    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
                    {
                        if (command == Command.Previous && controls.IsPreviousEnabled)
                            await session.TrySkipPreviousAsync().CompleteAsync(timeout.Token);
                        else if (command == Command.Next && controls.IsNextEnabled)
                            await session.TrySkipNextAsync().CompleteAsync(timeout.Token);
                        else if (command == Command.Toggle)
                        {
                            if (controls.IsPlayPauseToggleEnabled)
                                await session.TryTogglePlayPauseAsync().CompleteAsync(timeout.Token);
                            else if (playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && controls.IsPauseEnabled)
                                await session.TryPauseAsync().CompleteAsync(timeout.Token);
                            else if (playback.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && controls.IsPlayEnabled)
                                await session.TryPlayAsync().CompleteAsync(timeout.Token);
                        }
                        else if (command == Command.Repeat && controls.IsRepeatEnabled)
                        {
                            MediaPlaybackAutoRepeatMode currentMode = playback.AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None;
                            MediaPlaybackAutoRepeatMode nextMode = currentMode == MediaPlaybackAutoRepeatMode.None
                                ? MediaPlaybackAutoRepeatMode.List
                                : (currentMode == MediaPlaybackAutoRepeatMode.List ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None);
                            await session.TryChangeAutoRepeatModeAsync(nextMode).CompleteAsync(timeout.Token);
                        }
                        else if (command == Command.Shuffle && controls.IsShuffleEnabled)
                        {
                            bool cur = playback.IsShuffleActive ?? false;
                            await session.TryChangeShuffleActiveAsync(!cur).CompleteAsync(timeout.Token);
                        }
                    }
                }
                catch (Exception) { }
                finally { Interlocked.Exchange(ref commanding, 0); Refresh(); }
            });
        }

        public void Dispose()
        {
            disposed = true;
            current = MediaSnapshot.Empty;
            Interlocked.Exchange(ref manager, null);
        }
    }
}
