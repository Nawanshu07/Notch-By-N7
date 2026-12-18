using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace NotchX
{
    internal static class Native
    {
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_DPICHANGED = 0x02E0;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_MAXIMIZE = 0x01000000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;

        public const uint WDA_NONE = 0x00000000;
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint MONITOR_DEFAULTTONEAREST = 2;

        private enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WinPoint
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public Rect rcMonitor;
            public Rect rcWork;
            public uint dwFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;

        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr window, StringBuilder name, int length);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int index, int newLong);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint dwAffinity);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out WinPoint pt);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
        [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Rect rect, int cbSize);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int cbSize);
        [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint esFlags);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        public static ulong FileTimeToUInt64(FILETIME ft)
        {
            return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }

        public static void ApplyToolWindowStyle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
                SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            }
            catch (Exception) { }
        }

        public static void SetKeepAwake(bool enabled)
        {
            try
            {
                if (enabled) SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED);
                else SetThreadExecutionState(ES_CONTINUOUS);
            }
            catch (Exception) { }
        }

        public static Forms.Screen GetTargetScreen(int monitorIndex)
        {
            try
            {
                var screens = Forms.Screen.AllScreens;
                if (screens != null && screens.Length > 0)
                {
                    if (monitorIndex >= 0 && monitorIndex < screens.Length)
                        return screens[monitorIndex];
                    foreach (var s in screens)
                    {
                        if (s.Primary) return s;
                    }
                    return screens[0];
                }
            }
            catch (Exception) { }
            return Forms.Screen.PrimaryScreen;
        }

        private static IntPtr lastForegroundApp;

        public static bool IsMaximizedOrFullscreenForeground(IntPtr ownWindow, Forms.Screen targetScreen)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == ownWindow) return false;
            var name = new StringBuilder(128);
            if (foreground != IntPtr.Zero) GetClassName(foreground, name, name.Capacity);
            string cls = name.ToString();
            if (cls == "Progman" || cls == "WorkerW")
            {
                lastForegroundApp = IntPtr.Zero;
                return false;
            }
            // Taskbar and context menus can take focus without revealing the desktop.
            if (foreground == IntPtr.Zero || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                cls == "NotifyIconOverflowWindow" || cls == "TopLevelWindowForOverflowXamlIsland" || cls == "#32768")
                return IsMaximizedOrFullscreenWindow(lastForegroundApp, targetScreen);

            bool active = IsMaximizedOrFullscreenWindow(foreground, targetScreen);
            lastForegroundApp = active ? foreground : IntPtr.Zero;
            return active;
        }

        private static bool IsMaximizedOrFullscreenWindow(IntPtr hwnd, Forms.Screen targetScreen)
        {
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return false;
            int cloaked;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
            Rect rect;
            if (!GetWindowRect(hwnd, out rect)) return false;
            var bounds = new Rectangle(rect.Left, rect.Top, Math.Max(0, rect.Right - rect.Left), Math.Max(0, rect.Bottom - rect.Top));
            Rectangle monitor = (targetScreen ?? Forms.Screen.PrimaryScreen).Bounds;
            if (!bounds.IntersectsWith(monitor)) return false;
            if ((GetWindowLong(hwnd, GWL_STYLE) & WS_MAXIMIZE) != 0) return true;
            return bounds.Left <= monitor.Left + 2 && bounds.Top <= monitor.Top + 2 &&
                   bounds.Right >= monitor.Right - 2 && bounds.Bottom >= monitor.Bottom - 2;
        }

        public static bool IsForegroundFullscreen(IntPtr ownWindow, Forms.Screen targetScreen)
        {
            try
            {
                QUERY_USER_NOTIFICATION_STATE quns;
                if (SHQueryUserNotificationState(out quns) == 0)
                {
                    if (quns == QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN ||
                        quns == QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                        return true;
                }
            }
            catch (Exception) { }

            var foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || foreground == ownWindow) return false;
            if (!IsWindowVisible(foreground) || IsIconic(foreground)) return false;

            int cloaked = 0;
            try
            {
                if (DwmGetWindowAttribute(foreground, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return false;
            }
            catch (Exception) { }

            var name = new StringBuilder(128);
            GetClassName(foreground, name, name.Capacity);
            string cls = name.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                cls == "Shell_SecondaryTrayWnd" || cls == "NotifyIconOverflowWindow" ||
                cls == "Windows.UI.Core.CoreWindow")
                return false;

            Rect rect;
            if (DwmGetWindowAttribute(foreground, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf(typeof(Rect))) != 0)
            {
                if (!GetWindowRect(foreground, out rect)) return false;
            }

            Rectangle monBounds = targetScreen != null ? targetScreen.Bounds : Forms.Screen.PrimaryScreen.Bounds;
            try
            {
                IntPtr hMon = MonitorFromWindow(foreground, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    var mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (GetMonitorInfo(hMon, ref mi))
                    {
                        // Only hide if the fullscreen app is on the same monitor as UnseenN7
                        Rectangle fgMon = new Rectangle(mi.rcMonitor.Left, mi.rcMonitor.Top,
                            mi.rcMonitor.Right - mi.rcMonitor.Left, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
                        if (!fgMon.IntersectsWith(monBounds))
                            return false;
                        monBounds = fgMon;
                    }
                }
            }
            catch (Exception) { }

            bool coversEntireMonitor =
                rect.Left <= monBounds.Left + 2 &&
                rect.Top <= monBounds.Top + 2 &&
                rect.Right >= monBounds.Right - 2 &&
                rect.Bottom >= monBounds.Bottom - 2;

            if (!coversEntireMonitor) return false;

            // Distinguish normal maximized desktop apps with taskbar visible vs true fullscreen apps.
            // Note: even if taskbar is auto-hidden, a window without WS_CAPTION or covering the full screen is fullscreen.
            int style = GetWindowLong(foreground, GWL_STYLE);
            bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;
            if (!hasCaption) return true;

            // If it has caption, check whether it covers the taskbar region (e.g. borderless/F11 Chrome/Edge still sometimes keeps WS_CAPTION)
            Rectangle work = targetScreen != null ? targetScreen.WorkingArea : Forms.Screen.PrimaryScreen.WorkingArea;
            if (work.Height < monBounds.Height)
            {
                return rect.Bottom >= monBounds.Bottom - 2 && rect.Top <= monBounds.Top + 2;
            }

            // Taskbar auto-hidden: only treat as fullscreen when not a standard maximized window
            return (style & WS_MAXIMIZE) == 0;
        }

        // Layered WPF windows otherwise intercept clicks until the last animation frame.
        public static void SetClickThrough(IntPtr hwnd, bool enabled)
        {
            const int WS_EX_TRANSPARENT = 0x20;
            int style = GetWindowLong(hwnd, GWL_EXSTYLE);
            int next = enabled ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
            if (style != next) SetWindowLong(hwnd, GWL_EXSTYLE, next);
        }

        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr state);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowVisitor visitor, IntPtr state);

        // Include inactive windows so their caption can be grabbed on the first click.
        public static bool TitleBarUnderPill(IntPtr ownWindow, Rectangle pill, int captionHeight)
        {
            bool overlap = false;
            EnumWindows(delegate(IntPtr hwnd, IntPtr state)
            {
                if (hwnd == ownWindow || !IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                Rect r;
                if (!GetWindowRect(hwnd, out r) || r.Right <= pill.Left || r.Left >= pill.Right ||
                    r.Top >= pill.Bottom || r.Bottom <= pill.Top) return true;
                int style = GetWindowLong(hwnd, GWL_STYLE);
                const int WS_THICKFRAME = 0x00040000;
                if ((style & WS_CAPTION) != WS_CAPTION && (style & WS_THICKFRAME) == 0) return true;
                int cloaked;
                if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;
                Rect frame;
                if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out frame, Marshal.SizeOf(typeof(Rect))) == 0)
                    r = frame;
                Rectangle bounds = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                if (!bounds.IntersectsWith(pill)) return true;
                // A maximized window follows the separate fullscreen preference.
                if ((style & WS_MAXIMIZE) == 0 && r.Top + captionHeight > pill.Top)
                {
                    overlap = true;
                    return false;
                }
                return !bounds.Contains(pill);
            }, IntPtr.Zero);
            return overlap;
        }

        public static BitmapSource GetShellFileIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                var shinfo = new SHFILEINFO();
                uint flags = SHGFI_ICON | SHGFI_LARGEICON;
                if (!File.Exists(path) && !Directory.Exists(path))
                    flags |= SHGFI_USEFILEATTRIBUTES;
                IntPtr res = SHGetFileInfo(path, 0, ref shinfo, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
                if (res == IntPtr.Zero || shinfo.hIcon == IntPtr.Zero) return null;
                try
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        shinfo.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(48, 48));
                    src.Freeze();
                    return src;
                }
                finally
                {
                    DestroyIcon(shinfo.hIcon);
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static BitmapSource CaptureScreenCrop(int xPx, int yPx, int wPx, int hPx, int blurPasses, out float avgLuminance)
        {
            avgLuminance = 0.18f;
            if (wPx < 8 || hPx < 8) return null;
            try
            {
                int vLeft = GetSystemMetrics(76);   // SM_XVIRTUALSCREEN
                int vTop = GetSystemMetrics(77);    // SM_YVIRTUALSCREEN
                int vWidth = GetSystemMetrics(78);  // SM_CXVIRTUALSCREEN
                int vHeight = GetSystemMetrics(79); // SM_CYVIRTUALSCREEN
                if (vWidth <= 0) vWidth = GetSystemMetrics(0);
                if (vHeight <= 0) vHeight = GetSystemMetrics(1);

                if (xPx < vLeft) { wPx -= (vLeft - xPx); xPx = vLeft; }
                if (yPx < vTop) { hPx -= (vTop - yPx); yPx = vTop; }
                if (xPx + wPx > vLeft + vWidth) wPx = (vLeft + vWidth) - xPx;
                if (yPx + hPx > vTop + vHeight) hPx = (vTop + vHeight) - yPx;
                if (wPx < 8 || hPx < 8) return null;

                using (var raw = new Bitmap(wPx, hPx, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(raw))
                    {
                        g.CopyFromScreen(xPx, yPx, 0, 0, new System.Drawing.Size(wPx, hPx), CopyPixelOperation.SourceCopy);
                    }

                    int dw = Math.Min(wPx, 110);
                    int dh = Math.Max(8, (int)Math.Round(hPx * (dw / (double)wPx)));
                    using (var small = new Bitmap(dw, dh, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
                    {
                        using (var sg = Graphics.FromImage(small))
                        {
                            sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                            sg.DrawImage(raw, 0, 0, dw, dh);
                        }

                        var bd = small.LockBits(new Rectangle(0, 0, dw, dh), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        try
                        {
                            int stride = bd.Stride;
                            byte[] pixels = new byte[stride * dh];
                            Marshal.Copy(bd.Scan0, pixels, 0, pixels.Length);

                            double lumSum = 0;
                            int samples = 0;
                            int stepX = Math.Max(1, dw / 12);
                            int stepY = Math.Max(1, dh / 6);
                            for (int py = 0; py < dh; py += stepY)
                            {
                                int rowOff = py * stride;
                                for (int px = 0; px < dw; px += stepX)
                                {
                                    int idx = rowOff + px * 4;
                                    double b = pixels[idx] / 255.0;
                                    double gg = pixels[idx + 1] / 255.0;
                                    double r = pixels[idx + 2] / 255.0;
                                    lumSum += 0.2126 * r + 0.7152 * gg + 0.0722 * b;
                                    samples++;
                                }
                            }
                            if (samples > 0) avgLuminance = (float)(lumSum / samples);

                            if (blurPasses > 0)
                            {
                                ApplyFastBoxBlur(pixels, dw, dh, stride, Math.Min(4, blurPasses));
                            }

                            var bmpSrc = BitmapSource.Create(dw, dh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
                            bmpSrc.Freeze();
                            return bmpSrc;
                        }
                        finally
                        {
                            small.UnlockBits(bd);
                        }
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void ApplyFastBoxBlur(byte[] src, int w, int h, int stride, int passes)
        {
            byte[] tmp = new byte[src.Length];
            for (int pass = 0; pass < passes; pass++)
            {
                // Horizontal 5-tap pass
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int b = 0, g = 0, r = 0, cnt = 0;
                        for (int k = -2; k <= 2; k++)
                        {
                            int sx = x + k;
                            if (sx < 0) sx = 0;
                            else if (sx >= w) sx = w - 1;
                            int idx = row + sx * 4;
                            b += src[idx]; g += src[idx + 1]; r += src[idx + 2];
                            cnt++;
                        }
                        int outIdx = row + x * 4;
                        tmp[outIdx] = (byte)(b / cnt);
                        tmp[outIdx + 1] = (byte)(g / cnt);
                        tmp[outIdx + 2] = (byte)(r / cnt);
                        tmp[outIdx + 3] = 255;
                    }
                }
                // Vertical 5-tap pass back to src
                for (int y = 0; y < h; y++)
                {
                    int outRow = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        int b = 0, g = 0, r = 0, cnt = 0;
                        for (int k = -2; k <= 2; k++)
                        {
                            int sy = y + k;
                            if (sy < 0) sy = 0;
                            else if (sy >= h) sy = h - 1;
                            int idx = sy * stride + x * 4;
                            b += tmp[idx]; g += tmp[idx + 1]; r += tmp[idx + 2];
                            cnt++;
                        }
                        int outIdx = outRow + x * 4;
                        src[outIdx] = (byte)(b / cnt);
                        src[outIdx + 1] = (byte)(g / cnt);
                        src[outIdx + 2] = (byte)(r / cnt);
                        src[outIdx + 3] = 255;
                    }
                }
            }
        }

        public static string PickPixelHex(int screenX, int screenY)
        {
            try
            {
                using (var bmp = new Bitmap(1, 1, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(screenX, screenY, 0, 0, new System.Drawing.Size(1, 1));
                    var c = bmp.GetPixel(0, 0);
                    return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                }
            }
            catch (Exception)
            {
                return "#000000";
            }
        }

        public static Bitmap CaptureDesktopRegion(int x, int y, int w, int h)
        {
            if (w <= 0 || h <= 0) return null;
            Bitmap bmp = null;
            try
            {
                bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(w, h), CopyPixelOperation.SourceCopy);
                }
                return bmp;
            }
            catch (Exception)
            {
                if (bmp != null) bmp.Dispose();
                return null;
            }
        }
    }

    internal static class ExplorerSelectionHelper
    {
        public static List<string> GetSelectedFiles()
        {
            var results = new List<string>();
            try
            {
                IntPtr fg = Native.GetForegroundWindow();
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return results;
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic windows = shell.Windows();
                int count = windows.Count;
                for (int i = 0; i < count; i++)
                {
                    try
                    {
                        dynamic win = windows.Item(i);
                        if (win == null) continue;
                        long hwnd = (long)win.HWND;
                        if (fg != IntPtr.Zero && (IntPtr)hwnd != fg) continue;
                        dynamic doc = win.Document;
                        if (doc == null) continue;
                        dynamic selected = doc.SelectedItems();
                        if (selected == null) continue;
                        foreach (dynamic item in selected)
                        {
                            string path = item.Path;
                            if (!string.IsNullOrEmpty(path)) results.Add(path);
                        }
                        if (results.Count > 0) break;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return results;
        }
    }

    internal static class AudioController
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int GetChannelCount(out uint pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioMeterInformation
        {
            [PreserveSig] int GetPeakValue(out float pfPeak);
        }

        private static Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        private static Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        private static Guid EventContext = new Guid("B277F13A-E83B-45F0-9D09-A9A9A9A9A9A9");

        private static object GetEndpointObject(int dataFlow, Guid iid)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                int hr = enumerator.GetDefaultAudioEndpoint(dataFlow, 1, out device);
                if (hr != 0 || device == null)
                    hr = enumerator.GetDefaultAudioEndpoint(dataFlow, 0, out device);
                if (hr != 0 || device == null) return null;
                object iface;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out iface);
                if (hr != 0) return null;
                return iface;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                if (device != null) try { Marshal.ReleaseComObject(device); } catch (Exception) { }
                if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch (Exception) { }
            }
        }

        public static bool GetMasterVolume(out float percent, out bool muted)
        {
            percent = 50f;
            muted = false;
            object obj = GetEndpointObject(0, IID_IAudioEndpointVolume);
            if (obj == null) return false;
            try
            {
                var vol = (IAudioEndpointVolume)obj;
                float scalar;
                bool m;
                if (vol.GetMasterVolumeLevelScalar(out scalar) == 0)
                    percent = Math.Max(0f, Math.Min(100f, scalar * 100f));
                if (vol.GetMute(out m) == 0)
                    muted = m;
                return true;
            }
            catch (Exception) { return false; }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }

        public static void SetMasterVolume(float percent)
        {
            object obj = GetEndpointObject(0, IID_IAudioEndpointVolume);
            if (obj == null) return;
            try
            {
                var vol = (IAudioEndpointVolume)obj;
                float scalar = Math.Max(0f, Math.Min(1f, percent / 100f));
                Guid ctx = EventContext;
                vol.SetMasterVolumeLevelScalar(scalar, ref ctx);
                if (scalar > 0.01f) vol.SetMute(false, ref ctx);
            }
            catch (Exception) { }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }

        public static bool ToggleMasterMute()
        {
            object obj = GetEndpointObject(0, IID_IAudioEndpointVolume);
            if (obj == null) return false;
            try
            {
                var vol = (IAudioEndpointVolume)obj;
                bool m;
                if (vol.GetMute(out m) != 0) m = false;
                Guid ctx = EventContext;
                vol.SetMute(!m, ref ctx);
                return !m;
            }
            catch (Exception) { return false; }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }

        public static bool GetMicMuted()
        {
            object obj = GetEndpointObject(1, IID_IAudioEndpointVolume);
            if (obj == null) return false;
            try
            {
                var vol = (IAudioEndpointVolume)obj;
                bool m;
                return vol.GetMute(out m) == 0 && m;
            }
            catch (Exception) { return false; }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }

        public static bool ToggleMicMute()
        {
            object obj = GetEndpointObject(1, IID_IAudioEndpointVolume);
            if (obj == null) return false;
            try
            {
                var vol = (IAudioEndpointVolume)obj;
                bool m;
                if (vol.GetMute(out m) != 0) m = false;
                Guid ctx = EventContext;
                vol.SetMute(!m, ref ctx);
                return !m;
            }
            catch (Exception) { return false; }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }

        public static float GetOutputPeak()
        {
            object obj = GetEndpointObject(0, IID_IAudioMeterInformation);
            if (obj == null) return 0f;
            try
            {
                var meter = (IAudioMeterInformation)obj;
                float peak;
                if (meter.GetPeakValue(out peak) == 0)
                    return Math.Max(0f, Math.Min(1f, peak));
                return 0f;
            }
            catch (Exception) { return 0f; }
            finally { try { Marshal.ReleaseComObject(obj); } catch (Exception) { } }
        }
    }

    internal static class BrightnessController
    {
        private static bool checkedAvailability;
        private static bool available;

        public static bool IsAvailable
        {
            get
            {
                if (!checkedAvailability)
                {
                    float dummy;
                    TryGetBrightness(out dummy);
                }
                return available;
            }
        }

        public static bool TryGetBrightness(out float percent)
        {
            percent = 80f;
            checkedAvailability = true;
            try
            {
                var scope = new ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness")))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            percent = Convert.ToSingle(obj["CurrentBrightness"]);
                            available = true;
                            return true;
                        }
                    }
                }
            }
            catch (Exception) { }
            available = false;
            return false;
        }

        public static void SetBrightness(float percent)
        {
            byte val = (byte)Math.Max(0, Math.Min(100, (int)Math.Round(percent)));
            try
            {
                var scope = new ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT InstanceName FROM WmiMonitorBrightnessMethods")))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, val });
                            available = true;
                        }
                    }
                }
            }
            catch (Exception) { }
        }
    }
}
