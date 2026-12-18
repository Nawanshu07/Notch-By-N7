using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NotchX
{
    // Load only the installed display driver. Never start a console process on a timer.
    internal sealed class GpuReading
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Usage { public uint Core, Memory; }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll")] private static extern int nvmlShutdown();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint value);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Usage value);

        public int? Load { get; private set; }
        public int? Temperature { get; private set; }

        public static GpuReading Read()
        {
            var result = new GpuReading();
            try
            {
                if (nvmlInit_v2() != 0) return result;
                try
                {
                    IntPtr device;
                    if (nvmlDeviceGetHandleByIndex_v2(0, out device) != 0) return result;
                    uint temp;
                    Usage usage;
                    if (nvmlDeviceGetTemperature(device, 0, out temp) == 0 && temp < 200)
                        result.Temperature = (int)temp;
                    if (nvmlDeviceGetUtilizationRates(device, out usage) == 0 && usage.Core <= 100)
                        result.Load = (int)usage.Core;
                }
                finally { nvmlShutdown(); }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (BadImageFormatException) { }
            return result;
        }
    }

    internal sealed class IndicatorStrip
    {
        private readonly StackPanel host;
        private readonly TextBlock cpu, memory, gpu, heat, outdoor, down, up;
        private volatile GpuReading reading = new GpuReading();
        private int sampling;
        public GpuReading Device { get { return reading; } }
        public void Position(bool center)
        {
            Grid.SetColumn(host, center ? 1 : 2);
            host.HorizontalAlignment = HorizontalAlignment.Center;
            host.Margin = new Thickness(0, 0, center ? 0 : 12, 0);
        }

        public IndicatorStrip(StackPanel panel)
        {
            host = panel;
            cpu = Metric("CPU", 43);
            memory = Metric("RAM", 43);
            gpu = Metric("GPU", 43);
            heat = Metric("GPU °C", 46);
            outdoor = Metric("OUT", 43);
            var network = new StackPanel { Width = 83, VerticalAlignment = VerticalAlignment.Center };
            host.Children.Add(network);
            down = Rate(network, "↓", Color.FromRgb(112, 229, 212));
            up = Rate(network, "↑", Color.FromRgb(152, 189, 255));
        }

        private static TextBlock Label(string text, double size, string brush)
        {
            var block = new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center };
            block.SetResourceReference(TextBlock.ForegroundProperty, brush);
            System.Windows.Documents.Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
            return block;
        }

        private TextBlock Metric(string label, double width)
        {
            // Fixed columns prevent the notch from pulsing as counters change.
            var cell = new StackPanel { Width = width, VerticalAlignment = VerticalAlignment.Center };
            cell.Children.Add(Label(label, 9, "ThemeMuted"));
            var value = Label("—", 11.5, "ThemeText");
            cell.Children.Add(value);
            host.Children.Add(cell);
            return value;
        }

        private static TextBlock Rate(StackPanel panel, string arrow, Color color)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 0, 0, 0) };
            var icon = Label(arrow, 11, "ThemeText");
            icon.Foreground = new SolidColorBrush(color);
            icon.Width = 14;
            row.Children.Add(icon);
            var value = Label("", 10.5, "ThemeText");
            row.Children.Add(value);
            panel.Children.Add(row);
            return value;
        }

        public static string Speed(float rate)
        {
            if (rate >= 1024 * 1024) return (rate / (1024 * 1024)).ToString("0.0", CultureInfo.InvariantCulture) + " GB/s";
            if (rate >= 1024) return (rate / 1024).ToString(rate >= 102400 ? "0" : "0.0", CultureInfo.InvariantCulture) + " MB/s";
            return rate.ToString("0", CultureInfo.InvariantCulture) + " KB/s";
        }

        public void SampleGpu(NotchSettings s)
        {
            if ((!s.PinGpu && !s.PinGpuTemp) || Interlocked.Exchange(ref sampling, 1) != 0) return;
            Task.Run(delegate
            {
                try { reading = GpuReading.Read(); }
                finally { Interlocked.Exchange(ref sampling, 0); }
            });
        }

        private static double Show(FrameworkElement cell, bool visible)
        {
            cell.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            return visible ? cell.Width : 0;
        }

        public double Update(NotchSettings s, TelemetrySnapshot t, WeatherSnapshot weather, bool playing)
        {
            bool stats = s.RestingMode == (int)RestingMode.Telemetry;
            // Tighten spacing, not type size, when many indicators share the music row.
            int count = (stats || s.PinCpu ? 1 : 0) + (stats || s.PinMemory ? 1 : 0) +
                (s.PinGpu ? 1 : 0) + (s.PinGpuTemp ? 1 : 0) + (s.PinWeather ? 1 : 0) + (s.PinNetwork ? 2 : 0);
            bool dense = playing && count >= 5;
            ((FrameworkElement)cpu.Parent).Width = ((FrameworkElement)memory.Parent).Width =
                ((FrameworkElement)gpu.Parent).Width = dense ? 37 : 43;
            ((FrameworkElement)outdoor.Parent).Width = dense ? 34 : 43;
            ((FrameworkElement)heat.Parent).Width = dense ? 40 : 46;
            double width = Show((FrameworkElement)cpu.Parent, stats || s.PinCpu)
                + Show((FrameworkElement)memory.Parent, stats || s.PinMemory)
                + Show((FrameworkElement)gpu.Parent, s.PinGpu)
                + Show((FrameworkElement)heat.Parent, s.PinGpuTemp)
                + Show((FrameworkElement)outdoor.Parent, s.PinWeather)
                + Show((FrameworkElement)((FrameworkElement)down.Parent).Parent, s.PinNetwork);
            host.Visibility = width > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (width == 0) return 0;
            var device = reading;
            cpu.Text = t.CpuPercent.ToString("0") + "%";
            memory.Text = t.RamPercent.ToString("0") + "%";
            gpu.Text = device.Load.HasValue ? device.Load.Value + "%" : "—";
            heat.Text = device.Temperature.HasValue ? device.Temperature.Value + "°" : "—";
            outdoor.Text = weather.Loaded ? weather.TempC + "°" : "—";
            down.Text = Speed(t.NetDownKbps);
            up.Text = Speed(t.NetUpKbps);
            return width;
        }
    }
}
