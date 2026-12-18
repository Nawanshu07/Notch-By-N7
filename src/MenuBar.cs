using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NotchX
{
    internal sealed class MenuBar
    {
        private readonly StackPanel host;
        private readonly Path link, sound, controls;
        private int pending;
        private volatile int volume = -2;

        private static Geometry Icon(string data)
        {
            Geometry path = Geometry.Parse(data);
            path.Freeze();
            return path;
        }

        private static readonly Geometry Wifi = Icon("M1,5 Q8,0 15,5 M3.6,8 Q8,4.5 12.4,8 M6,11 Q8,9.3 10,11 M8,13.5 v0.1");
        private static readonly Geometry Wired = Icon("M1,5 L4,5 V3 H12 V5 H15 V13 H1 Z M5,10 V13 M8,10 V13 M11,10 V13");
        private static readonly Geometry Offline = Icon("M1,5 Q8,0 15,5 M4,8 Q8,5 12,8 M8,13 v.2 M2,1 L14,15");
        private const string Speaker = "M1,6 H4 L8,3 V13 L4,10 H1 Z ";
        private static readonly Geometry Quiet = Icon(Speaker + "M11,6 Q13,8 11,10");
        private static readonly Geometry Loud = Icon(Speaker + "M10.5,6 Q12.5,8 10.5,10 M13,3.5 Q17,8 13,12.5");
        private static readonly Geometry Muted = Icon(Speaker + "M11,6 L15,10 M15,6 L11,10");
        private static readonly Geometry Switches = Icon("M3.5,2 H12.5 A2.5,2.5 0 0 1 12.5,7 H3.5 A2.5,2.5 0 0 1 3.5,2 Z M4,4.5 h.2 M3.5,10 H12.5 A2.5,2.5 0 0 1 12.5,15 H3.5 A2.5,2.5 0 0 1 3.5,10 Z M12,12.5 h.2");

        public MenuBar(StackPanel panel)
        {
            host = panel;
            link = Add(Offline);
            sound = Add(Quiet);
            controls = Add(Switches);
        }

        private Path Add(Geometry geometry)
        {
            var path = new Path { Data = geometry, Width = 16, Height = 17,
                VerticalAlignment = VerticalAlignment.Center, StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 8, 0) };
            path.SetResourceReference(Shape.StrokeProperty, "ThemeText");
            host.Children.Add(path);
            return path;
        }

        public void SampleSound()
        {
            if (Interlocked.Exchange(ref pending, 1) != 0) return;
            Task.Run(delegate
            {
                try
                {
                    float percent;
                    bool muted;
                    volume = AudioController.GetMasterVolume(out percent, out muted)
                        ? (muted ? -1 : (int)Math.Round(percent)) : -2;
                }
                finally { Interlocked.Exchange(ref pending, 0); }
            });
        }

        public static string Clock(DateTime time, NotchSettings settings)
        {
            string fmt = settings.TwelveHourClock ? "h:mm" : "HH:mm";
            if (settings.ClockSeconds) fmt += ":ss";
            if (settings.TwelveHourClock) fmt += " tt";
            return time.ToString(fmt, CultureInfo.InvariantCulture);
        }

        public double Update(NotchSettings settings, TelemetrySnapshot t, bool hasControls, bool dense = false)
        {
            link.Data = t.WifiConnected ? Wifi : t.WiredConnected ? Wired : Offline;
            int level = volume;
            sound.Data = level <= 0 ? Muted : level < 45 ? Quiet : Loud;
            sound.Opacity = level == -2 ? 0.5 : 1;
            bool shortcut = settings.ShowControlsIcon && hasControls;
            link.Visibility = settings.ShowConnection ? Visibility.Visible : Visibility.Collapsed;
            sound.Visibility = settings.ShowSound ? Visibility.Visible : Visibility.Collapsed;
            controls.Visibility = shortcut ? Visibility.Visible : Visibility.Collapsed;
            int count = (settings.ShowConnection ? 1 : 0) + (settings.ShowSound ? 1 : 0) + (shortcut ? 1 : 0);
            host.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            double step = dense ? 21 : 24;
            link.Margin = sound.Margin = controls.Margin = new Thickness(0, 0, step - 16, 0);
            return count * step;
        }
    }
}
