using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Forms = System.Windows.Forms;

namespace NotchX
{
    internal static class HttpShared
    {
        public static readonly HttpClient Client;

        static HttpShared()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            }
            catch (Exception) { }
            var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip };
            Client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("UnseenN7/2.0 (Windows Desktop)");
        }
    }

    public sealed class LyricsResult
    {
        public string TrackKey { get; set; }
        public List<LyricLine> SyncedLines { get; set; }
        public string PlainText { get; set; }
        public bool HasSynced { get { return SyncedLines != null && SyncedLines.Count > 0; } }

        public LyricsResult()
        {
            TrackKey = "";
            PlainText = "";
            SyncedLines = new List<LyricLine>();
        }
    }

    public sealed class LyricsService
    {
        private static readonly Regex LrcTag = new Regex(@"\[(\d{1,3}):(\d{2})(?:\.(\d{1,3}))?\]", RegexOptions.Compiled);
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private volatile string lastKey = "";
        private string requestedKey = "";
        private LyricsResult current = new LyricsResult();
        private int fetching;

        public LyricsResult Current { get { return current; } }

        public void EnsureLoaded(string title, string artist, double durationSec, Action onUpdated)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                if (!string.IsNullOrEmpty(lastKey))
                {
                    requestedKey = lastKey = "";
                    current = new LyricsResult();
                    if (onUpdated != null) onUpdated();
                }
                return;
            }
            string key = (title.Trim() + "|" + (artist ?? "").Trim()).ToLowerInvariant();
            if (key != lastKey)
            {
                lastKey = key;
                current = new LyricsResult { TrackKey = key };
                requestedKey = "";
                if (onUpdated != null) onUpdated();
            }
            if (requestedKey == key) return;

            if (Interlocked.CompareExchange(ref fetching, 1, 0) != 0) return;
            requestedKey = key;
            Task.Run(async delegate
            {
                try
                {
                    var loaded = await FetchLyricsAsync(title.Trim(), (artist ?? "").Trim(), durationSec, key);
                    if (lastKey == key && loaded != null)
                    {
                        current = loaded;
                        if (onUpdated != null) onUpdated();
                    }
                }
                catch (Exception) { }
                finally { Interlocked.Exchange(ref fetching, 0); }
            });
        }

        public string GetActiveLine(double positionSec)
        {
            var r = current;
            if (r == null || !r.HasSynced) return "";
            string best = "";
            for (int i = 0; i < r.SyncedLines.Count; i++)
            {
                if (r.SyncedLines[i].TimestampSec <= positionSec + 0.25)
                    best = r.SyncedLines[i].Text;
                else
                    break;
            }
            return best;
        }

        public int GetActiveIndex(double positionSec)
        {
            var r = current;
            if (r == null || !r.HasSynced) return -1;
            int idx = -1;
            for (int i = 0; i < r.SyncedLines.Count; i++)
            {
                if (r.SyncedLines[i].TimestampSec <= positionSec + 0.25) idx = i;
                else break;
            }
            return idx;
        }

        private async Task<LyricsResult> FetchLyricsAsync(string title, string artist, double durationSec, string key)
        {
            string cachePath = Path.Combine(StorageManager.LyricsDir, HashKey(key) + ".json");
            try
            {
                if (File.Exists(cachePath))
                {
                    string raw = File.ReadAllText(cachePath, Encoding.UTF8);
                    var cached = json.Deserialize<LyricsResult>(raw);
                    if (cached != null) return cached;
                }
            }
            catch (Exception) { }

            string cleanTitle = Regex.Replace(title, @"\s*\((?:feat\.|ft\.|official|video|audio|lyrics).*?\)", "", RegexOptions.IgnoreCase).Trim();
            string url = "https://lrclib.net/api/get?track_name=" + Uri.EscapeDataString(cleanTitle);
            if (!string.IsNullOrEmpty(artist)) url += "&artist_name=" + Uri.EscapeDataString(artist);
            if (durationSec > 10) url += "&duration=" + ((int)Math.Round(durationSec)).ToString(CultureInfo.InvariantCulture);

            string body = null;
            try
            {
                var resp = await HttpShared.Client.GetAsync(url);
                if (resp.IsSuccessStatusCode)
                {
                    body = await resp.Content.ReadAsStringAsync();
                }
                else
                {
                    string q = string.IsNullOrEmpty(artist) ? cleanTitle : (artist + " " + cleanTitle);
                    var sresp = await HttpShared.Client.GetAsync("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(q));
                    if (sresp.IsSuccessStatusCode)
                    {
                        string arrJson = await sresp.Content.ReadAsStringAsync();
                        var arr = json.Deserialize<List<Dictionary<string, object>>>(arrJson);
                        if (arr != null && arr.Count > 0)
                            body = json.Serialize(arr[0]);
                    }
                }
            }
            catch (Exception) { return null; }

            if (string.IsNullOrEmpty(body)) return null;
            var obj = json.Deserialize<Dictionary<string, object>>(body);
            if (obj == null) return null;

            string synced = obj.ContainsKey("syncedLyrics") && obj["syncedLyrics"] != null ? obj["syncedLyrics"].ToString() : "";
            string plain = obj.ContainsKey("plainLyrics") && obj["plainLyrics"] != null ? obj["plainLyrics"].ToString() : "";
            var res = new LyricsResult
            {
                TrackKey = key,
                PlainText = plain,
                SyncedLines = ParseLrc(synced)
            };
            try { File.WriteAllText(cachePath, json.Serialize(res), Encoding.UTF8); } catch (Exception) { }
            return res;
        }

        private static List<LyricLine> ParseLrc(string lrc)
        {
            var lines = new List<LyricLine>();
            if (string.IsNullOrEmpty(lrc)) return lines;
            string[] split = lrc.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string rawLine in split)
            {
                var matches = LrcTag.Matches(rawLine);
                if (matches.Count == 0) continue;
                string text = LrcTag.Replace(rawLine, "").Trim();
                if (string.IsNullOrEmpty(text)) continue;
                foreach (Match m in matches)
                {
                    int min = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    int sec = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    string fracStr = m.Groups[3].Success ? m.Groups[3].Value : "0";
                    double frac = int.Parse(fracStr, CultureInfo.InvariantCulture) / Math.Pow(10, fracStr.Length);
                    lines.Add(new LyricLine { TimestampSec = min * 60.0 + sec + frac, Text = text });
                }
            }
            lines.Sort(delegate(LyricLine a, LyricLine b) { return a.TimestampSec.CompareTo(b.TimestampSec); });
            return lines;
        }

        private static string HashKey(string text)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public sealed class WeatherService
    {
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private WeatherSnapshot snapshot = new WeatherSnapshot();
        private int loading;

        public WeatherSnapshot Current { get { return snapshot; } }

        public void Refresh(string city, bool force, Action onUpdated)
        {
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!force && snapshot.Loaded && (nowMs - snapshot.FetchedMs) < 15 * 60 * 1000) return;
            if (Interlocked.CompareExchange(ref loading, 1, 0) != 0) return;

            snapshot.Loading = true;
            if (onUpdated != null) onUpdated();

            Task.Run(async delegate
            {
                try
                {
                    double lat = 0, lon = 0;
                    string resolvedCity = city;
                    bool hasCoords = false;

                    if (string.IsNullOrWhiteSpace(resolvedCity))
                    {
                        try
                        {
                            string ipRaw = await HttpShared.Client.GetStringAsync("https://ipwho.is/");
                            var ipObj = json.Deserialize<Dictionary<string, object>>(ipRaw);
                            if (ipObj != null && ipObj.ContainsKey("latitude") && ipObj.ContainsKey("longitude"))
                            {
                                lat = Convert.ToDouble(ipObj["latitude"], CultureInfo.InvariantCulture);
                                lon = Convert.ToDouble(ipObj["longitude"], CultureInfo.InvariantCulture);
                                if (ipObj.ContainsKey("city") && ipObj["city"] != null)
                                    resolvedCity = ipObj["city"].ToString();
                                hasCoords = true;
                            }
                        }
                        catch (Exception) { }
                    }

                    if (!hasCoords)
                    {
                        string queryCity = string.IsNullOrWhiteSpace(resolvedCity) ? "New York" : resolvedCity.Trim();
                        string geoUrl = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&format=json&name=" + Uri.EscapeDataString(queryCity);
                        string geoRaw = await HttpShared.Client.GetStringAsync(geoUrl);
                        var geoObj = json.Deserialize<Dictionary<string, object>>(geoRaw);
                        if (geoObj != null && geoObj.ContainsKey("results"))
                        {
                            var list = geoObj["results"] as System.Collections.ArrayList;
                            if (list != null && list.Count > 0)
                            {
                                var first = list[0] as Dictionary<string, object>;
                                if (first != null)
                                {
                                    lat = Convert.ToDouble(first["latitude"], CultureInfo.InvariantCulture);
                                    lon = Convert.ToDouble(first["longitude"], CultureInfo.InvariantCulture);
                                    resolvedCity = first["name"] != null ? first["name"].ToString() : queryCity;
                                    hasCoords = true;
                                }
                            }
                        }
                    }

                    if (!hasCoords)
                    {
                        snapshot = new WeatherSnapshot { Loaded = false, Loading = false, City = string.IsNullOrWhiteSpace(city) ? "Offline" : city, Condition = "Unavailable", Error = "City not found" };
                        return;
                    }

                    string wxUrl = string.Format(
                        CultureInfo.InvariantCulture,
                        "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto",
                        lat, lon);
                    string wxRaw = await HttpShared.Client.GetStringAsync(wxUrl);
                    var wxObj = json.Deserialize<Dictionary<string, object>>(wxRaw);
                    var cur = wxObj != null && wxObj.ContainsKey("current") ? wxObj["current"] as Dictionary<string, object> : null;
                    var daily = wxObj != null && wxObj.ContainsKey("daily") ? wxObj["daily"] as Dictionary<string, object> : null;
                    if (cur != null)
                    {
                        int temp = (int)Math.Round(Convert.ToDouble(cur["temperature_2m"], CultureInfo.InvariantCulture));
                        int code = cur.ContainsKey("weather_code") ? Convert.ToInt32(cur["weather_code"], CultureInfo.InvariantCulture) : 0;
                        int hi = temp, lo = temp;
                        if (daily != null && daily.ContainsKey("temperature_2m_max") && daily.ContainsKey("temperature_2m_min"))
                        {
                            var maxArr = daily["temperature_2m_max"] as System.Collections.ArrayList;
                            var minArr = daily["temperature_2m_min"] as System.Collections.ArrayList;
                            if (maxArr != null && maxArr.Count > 0) hi = (int)Math.Round(Convert.ToDouble(maxArr[0], CultureInfo.InvariantCulture));
                            if (minArr != null && minArr.Count > 0) lo = (int)Math.Round(Convert.ToDouble(minArr[0], CultureInfo.InvariantCulture));
                        }
                        snapshot = new WeatherSnapshot
                        {
                            Loaded = true,
                            Loading = false,
                            City = string.IsNullOrEmpty(resolvedCity) ? "Local" : resolvedCity,
                            TempC = temp,
                            HighC = hi,
                            LowC = lo,
                            WeatherCode = code,
                            Condition = DescribeWmoCode(code),
                            FetchedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                        };
                    }
                }
                catch (Exception)
                {
                    snapshot.Loading = false;
                    snapshot.Error = "Network unavailable";
                }
                finally
                {
                    Interlocked.Exchange(ref loading, 0);
                    if (onUpdated != null) onUpdated();
                }
            });
        }

        private static string DescribeWmoCode(int code)
        {
            if (code == 0) return "Clear";
            if (code <= 2) return "Partly Cloudy";
            if (code == 3) return "Overcast";
            if (code == 45 || code == 48) return "Fog";
            if (code >= 51 && code <= 57) return "Drizzle";
            if (code >= 61 && code <= 67) return "Rain";
            if (code >= 71 && code <= 77) return "Snow";
            if (code >= 80 && code <= 82) return "Showers";
            if (code >= 95) return "Thunderstorm";
            return "Fair";
        }
    }

    public sealed class GitHubService
    {
        private static readonly Regex DayTagRegex = new Regex(@"<td\b([^>]*)>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex DateAttrRegex = new Regex(@"data-date=""(\d{4}-\d{2}-\d{2})""", RegexOptions.Compiled);
        private static readonly Regex LevelAttrRegex = new Regex(@"data-level=""(\d)""", RegexOptions.Compiled);
        private static readonly Regex IdAttrRegex = new Regex(@"id=""([^""]+)""", RegexOptions.Compiled);
        private static readonly Regex TooltipCountRegex = new Regex(@"for=""([^""]+)""[^>]*>\s*(\d+|No)\s+contribution", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex TotalHeaderRegex = new Regex(@"([\d,]+)\s+contributions?\s+in", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private GitHubSnapshot snapshot = new GitHubSnapshot();
        private int loading;

        public GitHubSnapshot Current { get { return snapshot; } }

        public void Fetch(string username, int year, bool force, Action onUpdated)
        {
            string clean = (username ?? "").Trim();
            if (string.IsNullOrEmpty(clean))
            {
                snapshot = new GitHubSnapshot { Username = "", SelectedYear = year, Error = "Enter a GitHub username" };
                if (onUpdated != null) onUpdated();
                return;
            }
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (!force && snapshot.HasData &&
                string.Equals(snapshot.Username, clean, StringComparison.OrdinalIgnoreCase) &&
                snapshot.SelectedYear == year &&
                (nowMs - snapshot.FetchedMs) < 10 * 60 * 1000)
                return;

            if (Interlocked.CompareExchange(ref loading, 1, 0) != 0) return;

            snapshot = new GitHubSnapshot
            {
                Username = clean,
                SelectedYear = year,
                Loading = true
            };
            if (onUpdated != null) onUpdated();

            Task.Run(async delegate
            {
                try
                {
                    string url = string.Format(
                        CultureInfo.InvariantCulture,
                        "https://github.com/users/{0}/contributions?from={1}-01-01&to={1}-12-31",
                        Uri.EscapeDataString(clean), year);
                    var resp = await HttpShared.Client.GetAsync(url);
                    if (!resp.IsSuccessStatusCode)
                    {
                        snapshot = new GitHubSnapshot
                        {
                            Username = clean,
                            SelectedYear = year,
                            Error = resp.StatusCode == HttpStatusCode.NotFound ? "User not found" : "GitHub HTTP " + (int)resp.StatusCode
                        };
                        return;
                    }
                    string html = await resp.Content.ReadAsStringAsync();
                    var countsById = new Dictionary<string, int>();
                    foreach (Match tm in TooltipCountRegex.Matches(html))
                    {
                        string id = tm.Groups[1].Value;
                        string rawCount = tm.Groups[2].Value;
                        int val = string.Equals(rawCount, "No", StringComparison.OrdinalIgnoreCase) ? 0 : int.Parse(rawCount, CultureInfo.InvariantCulture);
                        countsById[id] = val;
                    }

                    var days = new List<GitHubDay>();
                    foreach (Match m in DayTagRegex.Matches(html))
                    {
                        string attrs = m.Groups[1].Value;
                        var dm = DateAttrRegex.Match(attrs);
                        if (!dm.Success) continue;
                        DateTime dt;
                        if (!DateTime.TryParseExact(dm.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            continue;
                        var lm = LevelAttrRegex.Match(attrs);
                        int lvl = lm.Success ? int.Parse(lm.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                        int cnt = 0;
                        var im = IdAttrRegex.Match(attrs);
                        if (im.Success && countsById.ContainsKey(im.Groups[1].Value))
                            cnt = countsById[im.Groups[1].Value];
                        else if (lvl > 0)
                            cnt = lvl;
                        days.Add(new GitHubDay { Date = dt, Level = lvl, Count = cnt });
                    }

                    days.Sort(delegate(GitHubDay a, GitHubDay b) { return a.Date.CompareTo(b.Date); });
                    int parsedTotal = 0;
                    var totalMatch = TotalHeaderRegex.Match(html);
                    if (totalMatch.Success)
                        int.TryParse(totalMatch.Groups[1].Value.Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedTotal);

                    int sumCounts = 0;
                    int todayCount = 0;
                    int curStreak = 0, maxStreak = 0, runStreak = 0;
                    DateTime today = DateTime.Today;
                    for (int i = 0; i < days.Count; i++)
                    {
                        var d = days[i];
                        sumCounts += d.Count;
                        if (d.Date.Date == today) todayCount = d.Count;
                        if (d.Level > 0 || d.Count > 0)
                        {
                            runStreak++;
                            if (runStreak > maxStreak) maxStreak = runStreak;
                        }
                        else if (d.Date.Date < today)
                        {
                            runStreak = 0;
                        }
                    }
                    // Current streak counting backwards from latest day <= today
                    for (int i = days.Count - 1; i >= 0; i--)
                    {
                        if (days[i].Date.Date > today) continue;
                        if (days[i].Level > 0 || days[i].Count > 0) curStreak++;
                        else if (days[i].Date.Date == today) continue;
                        else break;
                    }

                    snapshot = new GitHubSnapshot
                    {
                        Username = clean,
                        SelectedYear = year,
                        Loading = false,
                        HasData = days.Count > 0,
                        Days = days,
                        Total = parsedTotal > 0 ? parsedTotal : sumCounts,
                        Today = todayCount,
                        CurrentStreak = curStreak,
                        LongestStreak = maxStreak,
                        Error = days.Count == 0 ? "No contribution data parsed" : "",
                        FetchedMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
                    };
                }
                catch (Exception)
                {
                    snapshot = new GitHubSnapshot { Username = clean, SelectedYear = year, Error = "Failed to fetch GitHub" };
                }
                finally
                {
                    Interlocked.Exchange(ref loading, 0);
                    if (onUpdated != null) onUpdated();
                }
            });
        }
    }

    public sealed class TelemetryService
    {
        private ulong prevIdle, prevKernel, prevUser;
        private bool hasPrevCpu;
        private long prevBytesRecv, prevBytesSent;
        private DateTime prevNetTime = DateTime.MinValue;
        private readonly TelemetrySnapshot snapshot = new TelemetrySnapshot();

        public TelemetrySnapshot Current { get { return snapshot; } }

        public TelemetrySnapshot Sample()
        {
            // CPU
            Native.FILETIME idleFt, kernelFt, userFt;
            if (Native.GetSystemTimes(out idleFt, out kernelFt, out userFt))
            {
                ulong idle = Native.FileTimeToUInt64(idleFt);
                ulong kernel = Native.FileTimeToUInt64(kernelFt);
                ulong user = Native.FileTimeToUInt64(userFt);
                if (hasPrevCpu)
                {
                    ulong dIdle = idle - prevIdle;
                    ulong dTotal = (kernel - prevKernel) + (user - prevUser);
                    if (dTotal > 0)
                    {
                        float cpu = (float)(100.0 * (dTotal - dIdle) / dTotal);
                        snapshot.CpuPercent = Math.Max(0f, Math.Min(100f, cpu));
                    }
                }
                prevIdle = idle; prevKernel = kernel; prevUser = user;
                hasPrevCpu = true;
            }

            // RAM
            var mem = new Native.MEMORYSTATUSEX();
            mem.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (Native.GlobalMemoryStatusEx(ref mem))
            {
                snapshot.RamPercent = mem.dwMemoryLoad;
                snapshot.RamTotalGb = (float)(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0));
                snapshot.RamUsedGb = (float)((mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0));
            }

            // Network
            try
            {
                long recv = 0, sent = 0;
                snapshot.WifiConnected = snapshot.WiredConnected = false;
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                        snapshot.WifiConnected = true;
                    else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                             ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                        snapshot.WiredConnected = true;
                    var stats = ni.GetIPStatistics();
                    recv += stats.BytesReceived;
                    sent += stats.BytesSent;
                }
                DateTime now = DateTime.UtcNow;
                if (prevNetTime != DateTime.MinValue)
                {
                    double dt = Math.Max(0.25, (now - prevNetTime).TotalSeconds);
                    snapshot.NetDownKbps = Math.Max(0f, (float)((recv - prevBytesRecv) / 1024.0 / dt));
                    snapshot.NetUpKbps = Math.Max(0f, (float)((sent - prevBytesSent) / 1024.0 / dt));
                }
                prevBytesRecv = recv;
                prevBytesSent = sent;
                prevNetTime = now;
            }
            catch (Exception) { }

            // Battery
            try
            {
                var p = Forms.SystemInformation.PowerStatus;
                snapshot.HasBattery = (p.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0;
                snapshot.BatteryPercent = snapshot.HasBattery ? (int)Math.Round(p.BatteryLifePercent * 100f) : 100;
                snapshot.IsCharging = p.PowerLineStatus == Forms.PowerLineStatus.Online;
            }
            catch (Exception) { }

            AppendHistory(snapshot.CpuHistory, snapshot.CpuPercent, 28);
            AppendHistory(snapshot.RamHistory, snapshot.RamPercent, 28);
            AppendHistory(snapshot.NetHistory, Math.Min(100f, snapshot.NetDownKbps / 50f), 28);
            return snapshot;
        }

        private static void AppendHistory(List<float> list, float val, int max)
        {
            list.Add(val);
            while (list.Count > max) list.RemoveAt(0);
        }
    }

    public sealed class AiMonitorService
    {
        public List<AiToolInfo> ScanLocalTools()
        {
            var list = new List<AiToolInfo>();
            string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            list.Add(ProbeTool("Claude Code", "claude", Path.Combine(userHome, ".claude")));
            list.Add(ProbeTool("Codex CLI", "codex", Path.Combine(userHome, ".codex")));
            list.Add(ProbeTool("Gemini CLI", "gemini", Path.Combine(userHome, ".gemini")));
            list.Add(ProbeTool("Ollama", "ollama", Path.Combine(userHome, ".ollama")));
            return list;
        }

        private static AiToolInfo ProbeTool(string displayName, string exeName, string dataDir)
        {
            string exePath = FindInPath(exeName + ".exe") ?? FindInPath(exeName + ".cmd") ?? FindInPath(exeName);
            int files = 0;
            long bytes = 0;
            try
            {
                if (Directory.Exists(dataDir))
                {
                    foreach (string f in Directory.EnumerateFiles(dataDir, "*.*", SearchOption.TopDirectoryOnly))
                    {
                        files++;
                        try { bytes += new FileInfo(f).Length; } catch (Exception) { }
                        if (files >= 120) break;
                    }
                    string sessionsDir = Path.Combine(dataDir, "sessions");
                    if (Directory.Exists(sessionsDir))
                    {
                        foreach (string f in Directory.EnumerateFiles(sessionsDir, "*.*", SearchOption.AllDirectories))
                        {
                            files++;
                            try { bytes += new FileInfo(f).Length; } catch (Exception) { }
                            if (files >= 250) break;
                        }
                    }
                }
            }
            catch (Exception) { }

            bool installed = !string.IsNullOrEmpty(exePath) || Directory.Exists(dataDir);
            string status = !string.IsNullOrEmpty(exePath)
                ? "CLI ready"
                : (Directory.Exists(dataDir) ? "Config present" : "Not detected");

            return new AiToolInfo
            {
                Name = displayName,
                ExecutablePath = exePath ?? "",
                Installed = installed,
                StatusNote = status,
                SessionFiles = files,
                EstimatedTokens = bytes / 4
            };
        }

        private static string FindInPath(string fileName)
        {
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(';');
            foreach (string dir in dirs)
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    string candidate = Path.Combine(dir.Trim(), fileName);
                    if (File.Exists(candidate)) return candidate;
                }
                catch (Exception) { }
            }
            return null;
        }

        public async Task<string> RunQuickPromptAsync(string prompt)
        {
            if (string.IsNullOrWhiteSpace(prompt)) return "Type a prompt first.";
            // Try local Ollama first if running
            try
            {
                var json = new JavaScriptSerializer();
                string tagsRaw = await HttpShared.Client.GetStringAsync("http://localhost:11434/api/tags");
                var tags = json.Deserialize<Dictionary<string, object>>(tagsRaw);
                string model = "llama3.2";
                if (tags != null && tags.ContainsKey("models"))
                {
                    var models = tags["models"] as System.Collections.ArrayList;
                    if (models != null && models.Count > 0)
                    {
                        var m0 = models[0] as Dictionary<string, object>;
                        if (m0 != null && m0.ContainsKey("name") && m0["name"] != null)
                            model = m0["name"].ToString();
                    }
                }
                string payload = json.Serialize(new Dictionary<string, object>
                {
                    { "model", model },
                    { "prompt", prompt },
                    { "stream", false }
                });
                var content = new StringContent(payload, Encoding.UTF8, "application/json");
                var resp = await HttpShared.Client.PostAsync("http://localhost:11434/api/generate", content);
                if (resp.IsSuccessStatusCode)
                {
                    string resRaw = await resp.Content.ReadAsStringAsync();
                    var resObj = json.Deserialize<Dictionary<string, object>>(resRaw);
                    if (resObj != null && resObj.ContainsKey("response") && resObj["response"] != null)
                        return "[" + model + "] " + resObj["response"].ToString().Trim();
                }
            }
            catch (Exception) { }

            return "Ollama (localhost:11434) not running. Start Ollama to chat locally from the notch.";
        }
    }

    public static class FileConverterService
    {
        public static List<string> GetSupportedTargets(string filePath)
        {
            var targets = new List<string>();
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return targets;
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".tiff" || ext == ".ico")
            {
                if (ext != ".png") targets.Add(".png");
                if (ext != ".jpg" && ext != ".jpeg") targets.Add(".jpg");
                if (ext != ".bmp") targets.Add(".bmp");
                if (ext != ".ico") targets.Add(".ico");
                if (ext != ".gif") targets.Add(".gif");
                return targets;
            }
            if (ext == ".json") { targets.Add(".txt"); targets.Add(".zip"); return targets; }
            if (ext == ".csv") { targets.Add(".tsv"); targets.Add(".json"); targets.Add(".zip"); return targets; }
            if (ext == ".tsv") { targets.Add(".csv"); targets.Add(".json"); targets.Add(".zip"); return targets; }
            if (ext == ".md" || ext == ".txt") { targets.Add(".html"); targets.Add(".zip"); return targets; }
            if (ext == ".zip") { targets.Add("Extract Folder"); return targets; }
            targets.Add(".zip");
            return targets;
        }

        public static string ConvertFile(string sourcePath, string targetExt)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("Source file missing.", sourcePath);

            string dir = Path.GetDirectoryName(sourcePath);
            string stem = Path.GetFileNameWithoutExtension(sourcePath);
            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();

            if (targetExt == "Extract Folder" && ext == ".zip")
            {
                string outDir = Path.Combine(dir, stem + "_extracted");
                int n = 1;
                while (Directory.Exists(outDir)) outDir = Path.Combine(dir, stem + "_extracted_" + (++n));
                ZipFile.ExtractToDirectory(sourcePath, outDir);
                return outDir;
            }

            if (targetExt == ".zip")
            {
                string zipPath = UniqueOutputPath(dir, stem, ".zip");
                using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    archive.CreateEntryFromFile(sourcePath, Path.GetFileName(sourcePath), CompressionLevel.Optimal);
                }
                return zipPath;
            }

            if (targetExt == ".png" || targetExt == ".jpg" || targetExt == ".bmp" || targetExt == ".gif" || targetExt == ".ico")
            {
                string outImg = UniqueOutputPath(dir, stem, targetExt);
                using (var img = Image.FromFile(sourcePath))
                {
                    if (targetExt == ".ico")
                    {
                        using (var scaled = new Bitmap(img, new Size(64, 64)))
                        {
                            IntPtr hIcon = scaled.GetHicon();
                            try
                            {
                                using (var icon = Icon.FromHandle(hIcon))
                                using (var fs = new FileStream(outImg, FileMode.Create))
                                {
                                    icon.Save(fs);
                                }
                            }
                            finally { Native.DestroyIcon(hIcon); }
                        }
                    }
                    else
                    {
                        ImageFormat fmt = ImageFormat.Png;
                        if (targetExt == ".jpg") fmt = ImageFormat.Jpeg;
                        else if (targetExt == ".bmp") fmt = ImageFormat.Bmp;
                        else if (targetExt == ".gif") fmt = ImageFormat.Gif;
                        img.Save(outImg, fmt);
                    }
                }
                return outImg;
            }

            string text = File.ReadAllText(sourcePath, Encoding.UTF8);
            string outTextPath = UniqueOutputPath(dir, stem, targetExt);
            if ((ext == ".csv" && targetExt == ".tsv") || (ext == ".tsv" && targetExt == ".csv"))
            {
                char fromSep = ext == ".csv" ? ',' : '\t';
                char toSep = targetExt == ".tsv" ? '\t' : ',';
                File.WriteAllText(outTextPath, text.Replace(fromSep, toSep), Encoding.UTF8);
                return outTextPath;
            }
            if ((ext == ".csv" || ext == ".tsv") && targetExt == ".json")
            {
                char sep = ext == ".csv" ? ',' : '\t';
                string[] rows = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var list = new List<Dictionary<string, string>>();
                if (rows.Length > 1)
                {
                    string[] headers = rows[0].Split(sep);
                    for (int r = 1; r < rows.Length; r++)
                    {
                        string[] cols = rows[r].Split(sep);
                        var rowObj = new Dictionary<string, string>();
                        for (int c = 0; c < headers.Length; c++)
                            rowObj[headers[c].Trim()] = c < cols.Length ? cols[c].Trim() : "";
                        list.Add(rowObj);
                    }
                }
                File.WriteAllText(outTextPath, new JavaScriptSerializer().Serialize(list), Encoding.UTF8);
                return outTextPath;
            }
            if (targetExt == ".html")
            {
                string escaped = WebUtility.HtmlEncode(text).Replace("\n", "<br/>\n");
                string html = "<!doctype html><html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(stem) +
                    "</title><style>body{font-family:Segoe UI,sans-serif;max-width:760px;margin:40px auto;line-height:1.6;color:#111}</style></head><body>" +
                    escaped + "</body></html>";
                File.WriteAllText(outTextPath, html, Encoding.UTF8);
                return outTextPath;
            }

            File.WriteAllText(outTextPath, text, Encoding.UTF8);
            return outTextPath;
        }

        private static string UniqueOutputPath(string dir, string stem, string ext)
        {
            string candidate = Path.Combine(dir, stem + ext);
            int i = 1;
            while (File.Exists(candidate))
                candidate = Path.Combine(dir, stem + "_" + (++i) + ext);
            return candidate;
        }
    }
}
