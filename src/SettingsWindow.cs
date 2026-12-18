using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotchX
{
    internal sealed class SettingsWindow
    {
        public Window View { get; private set; }
        private readonly NotchSettings settings;
        private readonly Action<string> changed;
        private readonly Slider length, height, expanded;
        private readonly TextBlock lengthValue, heightValue, expandedValue;
        private readonly DispatcherTimer save = new DispatcherTimer();

        private readonly Border surface;
        private readonly MenuBar menuSample;
        private TelemetrySnapshot sampleSource = new TelemetrySnapshot { WifiConnected = true };
        private readonly ScaleTransform zoom = new ScaleTransform();
        private int transitionId;
        private bool dismissing;

        public SettingsWindow(NotchSettings preferences, ResourceDictionary resources, Action<string> onChange)
        {
            settings = preferences;
            changed = onChange;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SettingsWindow.xaml"))
                View = (Window)XamlReader.Load(stream);
            View.Resources.MergedDictionaries.Add(resources);
            surface = (Border)View.FindName("SettingsSurface");
            surface.RenderTransform = zoom;
            length = (Slider)View.FindName("BarLength");
            height = (Slider)View.FindName("BarHeight");
            expanded = (Slider)View.FindName("ExpandedSize");
            lengthValue = (TextBlock)View.FindName("BarLengthValue");
            heightValue = (TextBlock)View.FindName("BarHeightValue");
            expandedValue = (TextBlock)View.FindName("ExpandedSizeValue");
            length.Value = settings.CompactWidth;
            height.Value = settings.CompactHeight;
            expanded.Value = settings.ExpandedSizePercent;
            UpdateLabels();

            menuSample = new MenuBar(Get<StackPanel>("MenuSampleIcons"));
            Configure();
            AttachFeedback(surface);
            Preview();

            save.Interval = TimeSpan.FromMilliseconds(300);
            save.Tick += delegate { Save(); };
            length.ValueChanged += OnSizeChanged;
            height.ValueChanged += OnSizeChanged;
            expanded.ValueChanged += OnSizeChanged;
            ((Button)View.FindName("ResetSize")).Click += delegate
            {
                length.Value = 228; height.Value = 34; expanded.Value = 100;
            };
            ((Button)View.FindName("CloseSettings")).Click += delegate { Dismiss(); };
            View.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; }
            };
            View.Closed += delegate
            {
                if (save.IsEnabled) Save();
            };
        }

        private T Get<T>(string name) where T : class { return (T)View.FindName(name); }

        private void Commit(string key)
        {
            Save();
            changed(key);
            Preview();
        }

        private void Options(string key, string[] labels, int selected, Action<int> select)
        {
            var host = Get<Panel>(key);
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var item = new RadioButton
                {
                    Content = labels[i], IsChecked = selected == i,
                    Style = (Style)View.FindResource("Segment")
                };
                item.Click += delegate { select(index); Commit(key); };
                host.Children.Add(item);
            }
        }

        private void Switch(string key, bool value, Action<bool> select, string preference = null)
        {
            var item = Get<CheckBox>(key);
            item.IsChecked = value;
            item.Click += delegate { select(item.IsChecked == true); Commit(preference ?? key); };
        }

        public void SyncShape()
        {
            var buttons = Get<Panel>("Shape").Children;
            ((RadioButton)buttons[settings.Shape == (int)NotchShape.Island ? 1 : 0]).IsChecked = true;
            Preview();
        }

        private void Preview()
        {
            Get<TextBlock>("MenuSampleTime").Text = MenuBar.Clock(DateTime.Now, settings);
            Get<TextBlock>("MenuSampleDate").Text = DateTime.Now.ToString("ddd, d MMM", System.Globalization.CultureInfo.InvariantCulture);
            bool controls = !settings.HiddenTabs.Contains((int)PanelTab.Controls);
            if (settings.ShowSound && activePage != null && activePage.Name == "MenuBar") menuSample.SampleSound();
            menuSample.Update(settings, sampleSource, controls);
            Get<CheckBox>("ShowControlsIcon").IsEnabled = controls;
            Get<CheckBox>("ShowControlsIcon").Content = controls ? "Controls shortcut" : "Enable Controls in Tabs to use this shortcut";
            bool stats = settings.RestingMode == (int)RestingMode.Telemetry;
            foreach (string name in new[] { "PinCpu", "PinMemory" })
            {
                var pin = Get<CheckBox>(name);
                pin.IsEnabled = !stats;
                pin.Opacity = stats ? 0.64 : 1;
                pin.IsChecked = stats || (name == "PinCpu" ? settings.PinCpu : settings.PinMemory);
                pin.ToolTip = stats ? "Included in Stats mode" : null;
                ToolTipService.SetShowOnDisabled(pin, true);
            }
            var pill = Get<Border>("Sample");
            bool island = settings.Shape == (int)NotchShape.Island;
            pill.Width = 74 + settings.CompactWidth * 0.37 * (settings.SlimIdle ? 0.76 : 1);
            pill.Height = settings.SlimIdle ? 23 : 12 + settings.CompactHeight * 0.43;
            pill.Margin = new Thickness(0, island ? 10 : 0, 0, 0);
            pill.CornerRadius = island ? new CornerRadius(pill.Height / 2) : new CornerRadius(0, 0, 12, 12);
            pill.Background = settings.Theme == (int)SurfaceTheme.Glass ?
                new SolidColorBrush(Color.FromArgb(185, 17, 21, 38)) : Brushes.Black;
            bool clock = settings.RestingMode == (int)RestingMode.Clock || settings.RestingMode == (int)RestingMode.Auto;
            Get<StackPanel>("SampleClock").Visibility = Get<StackPanel>("SamplePower").Visibility =
                clock ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("SamplePercent").Visibility = pill.Width < 140 ? Visibility.Collapsed : Visibility.Visible;
            string detail = settings.RestingMode == (int)RestingMode.Auto ? "12°" : DateTime.Now.ToString("ddd, d MMM", System.Globalization.CultureInfo.InvariantCulture);
            Get<TextBlock>("SampleText").Text = clock ? (pill.Width > 190 ? detail : "") :
                (settings.RestingMode == (int)RestingMode.Lyrics ? "Midnight City" : "CPU 8%   RAM 42%");
        }

        private FrameworkElement activePage;

        private double Speed
        {
            get { return settings.MotionPreset == 0 ? 0.78 : settings.MotionPreset == 2 ? 1.24 : 1; }
        }

        private DoubleAnimation Tween(double from, double to, double ms)
        {
            return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms * Speed))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
        }

        private void SelectPage(RadioButton tab)
        {
            var next = Get<FrameworkElement>((string)tab.Tag);
            var previous = activePage;
            if (next == previous) return;
            activePage = next;
            var pages = Get<Grid>("Pages");
            var nav = Get<StackPanel>("Navigation");
            bool animate = previous != null && View.IsVisible && SystemParameters.ClientAreaAnimation;
            var marker = (TranslateTransform)Get<Border>("Selection").RenderTransform;
            double start = marker.Y;
            marker.Y = tab.TranslatePoint(new Point(), nav).Y - ((RadioButton)nav.Children[0]).TranslatePoint(new Point(), nav).Y;
            marker.BeginAnimation(TranslateTransform.YProperty, animate ? Tween(start, marker.Y, 220) : null);
            var title = Get<TextBlock>("Heading");
            title.Text = next.Name == "MenuBar" ? "Menu bar" : next.Name;
            title.BeginAnimation(UIElement.OpacityProperty, animate ? Tween(0.5, 1, 155) : null);
            Get<ScrollViewer>("Scroll").ScrollToTop();

            // Cancel any unfinished exit before reusing a page during rapid navigation.
            foreach (FrameworkElement page in pages.Children)
            {
                if (page == previous && animate) continue;
                page.BeginAnimation(UIElement.OpacityProperty, null);
                page.RenderTransform = Transform.Identity;
                page.Visibility = page == next ? Visibility.Visible : Visibility.Collapsed;
                page.IsHitTestVisible = page == next;
            }
            if (!animate) return;
            if (previous.IsKeyboardFocusWithin) tab.Focus();

            double direction = pages.Children.IndexOf(next) > pages.Children.IndexOf(previous) ? 1 : -1;
            var outgoing = new TranslateTransform();
            var incoming = new TranslateTransform();
            var priorSlide = previous.RenderTransform as TranslateTransform;
            double startY = priorSlide == null ? 0 : priorSlide.Y;
            previous.RenderTransform = outgoing;
            previous.IsHitTestVisible = false;
            next.RenderTransform = incoming;
            var exit = new DoubleAnimation(previous.Opacity, 0, TimeSpan.FromMilliseconds(130 * Speed));
            exit.FillBehavior = FillBehavior.HoldEnd;
            exit.Completed += delegate
            {
                if (previous != activePage && previous.RenderTransform == outgoing)
                    previous.Visibility = Visibility.Collapsed;
            };
            previous.BeginAnimation(UIElement.OpacityProperty, exit);
            outgoing.BeginAnimation(TranslateTransform.YProperty, Tween(startY, -7 * direction, 145));
            incoming.BeginAnimation(TranslateTransform.YProperty, Tween(14 * direction, 0, 245));
            var enter = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180 * Speed))
                { FillBehavior = FillBehavior.Stop, DecelerationRatio = 0.8 };
            next.BeginAnimation(UIElement.OpacityProperty, enter);
        }

        private void AttachFeedback(DependencyObject node)
        {
            var button = node as ButtonBase;
            if (button != null)
            {
                var check = button as CheckBox;
                if (check != null && !(button is RadioButton))
                {
                    check.Click += delegate
                    {
                        if (!SystemParameters.ClientAreaAnimation) return;
                        var knob = (FrameworkElement)check.Template.FindName("Knob", check);
                        if (knob == null) return;
                        var slide = new TranslateTransform();
                        knob.RenderTransform = slide;
                        slide.BeginAnimation(TranslateTransform.XProperty,
                            Tween(check.IsChecked == true ? -15 : 15, 0, 155));
                    };
                    return;
                }
                ButtonMotion.Attach(button, () => Speed);
                return;
            }
            foreach (object child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject) AttachFeedback((DependencyObject)child);
        }

        private void Configure()
        {
            foreach (RadioButton tab in Get<StackPanel>("Navigation").Children)
                tab.Checked += delegate { SelectPage(tab); };
            ((RadioButton)Get<StackPanel>("Navigation").Children[0]).IsChecked = true;
            Options("Shape", new[] { "Notch", "Island" }, settings.Shape, i => settings.Shape = i);
            Options("Theme", new[] { "Black", "Glass" }, settings.Theme == (int)SurfaceTheme.Glass ? 1 : 0,
                i => settings.Theme = (int)(i == 0 ? SurfaceTheme.PureBlack : SurfaceTheme.Glass));
            Options("RestingMode", new[] { "Auto", "Lyrics", "Clock", "Stats" }, settings.RestingMode, i => settings.RestingMode = i);
            Options("MotionPreset", new[] { "Crisp", "Fluid", "Silky" }, settings.MotionPreset, i => settings.MotionPreset = i);
            Options("VisualizerStyle", new[] { "Pixels", "Bars" }, settings.VisualizerStyle, i => settings.VisualizerStyle = i);
            int[] minutes = { 15, 25, 45, 60 };
            Options("FocusMinutes", new[] { "15", "25", "45", "60" }, Array.IndexOf(minutes, settings.FocusMinutes), i => settings.FocusMinutes = minutes[i]);
            int[] breaks = { 0, 5, 10, 15 };
            Options("BreakMinutes", new[] { "Off", "5", "10", "15" }, Array.IndexOf(breaks, settings.BreakMinutes), i => settings.BreakMinutes = breaks[i]);
            Switch("ConverterHotkeyEnabled", settings.ConverterHotkeyEnabled ?? settings.GlobalHotkeyEnabled, v => settings.ConverterHotkeyEnabled = v);
            Switch("ShowSyncedLyrics", settings.ShowSyncedLyrics, v => settings.ShowSyncedLyrics = v);
            foreach (PanelTab tab in Enum.GetValues(typeof(PanelTab)))
            {
                if (tab == PanelTab.Settings || tab == PanelTab.Media) continue;
                int id = (int)tab;
                Switch("Show" + tab, !settings.HiddenTabs.Contains(id), show =>
                {
                    settings.HiddenTabs.RemoveAll(value => value == id);
                    if (!show) settings.HiddenTabs.Add(id);
                }, "Tabs");
            }
            Switch("PinCpu", settings.PinCpu, v => settings.PinCpu = v, "Indicators");
            Switch("PinMemory", settings.PinMemory, v => settings.PinMemory = v, "Indicators");
            Switch("PinGpu", settings.PinGpu, v => settings.PinGpu = v, "Indicators");
            Switch("PinGpuTemp", settings.PinGpuTemp, v => settings.PinGpuTemp = v, "Indicators");
            Switch("PinNetwork", settings.PinNetwork, v => settings.PinNetwork = v, "Indicators");
            Switch("PinWeather", settings.PinWeather, v => settings.PinWeather = v, "Indicators");
            Switch("ShowConnection", settings.ShowConnection, v => settings.ShowConnection = v, "MenuBar");
            Switch("ShowSound", settings.ShowSound, v => settings.ShowSound = v, "MenuBar");
            Switch("ShowControlsIcon", settings.ShowControlsIcon, v => settings.ShowControlsIcon = v, "MenuBar");
            Switch("ClockSeconds", settings.ClockSeconds, v => settings.ClockSeconds = v, "MenuBar");
            Switch("TwelveHourClock", settings.TwelveHourClock, v => settings.TwelveHourClock = v, "MenuBar");
            Switch("ShowRemaining", settings.ShowRemaining, v => settings.ShowRemaining = v);
            Switch("AdaptiveMusic", settings.AdaptiveMusic, v => settings.AdaptiveMusic = v);
            Switch("HideFullscreen", settings.HideFullscreen, v => settings.HideFullscreen = v);
            Switch("SlimIdle", settings.SlimIdle, v => settings.SlimIdle = v);
            Switch("HoverToOpen", settings.HoverToOpen, v => settings.HoverToOpen = v);
            Switch("AlbumBackdrop", settings.AlbumBackdrop, v => settings.AlbumBackdrop = v);
            Switch("CompactLyrics", settings.CompactLyrics, v => settings.CompactLyrics = v);
            Switch("GlobalHotkeyEnabled", settings.GlobalHotkeyEnabled, v => settings.GlobalHotkeyEnabled = v);
            Switch("AllowScreenCapture", settings.AllowScreenCapture, v => settings.AllowScreenCapture = v);
            var city = Get<TextBox>("WeatherCity");
            var apply = Get<Button>("ApplyCity");
            city.Text = settings.WeatherCity ?? "";
            city.TextChanged += delegate { apply.IsEnabled = city.Text.Trim() != (settings.WeatherCity ?? ""); };
            apply.Click += delegate { settings.WeatherCity = city.Text.Trim(); Commit("WeatherCity"); apply.IsEnabled = false; };
            city.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && apply.IsEnabled) { apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); e.Handled = true; }
            };
            Get<Button>("Minimize").Click += delegate { View.WindowState = WindowState.Minimized; };
            Get<Button>("Zoom").Click += delegate
            {
                View.WindowState = View.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            };
        }

        public void UpdateIndicators(TelemetrySnapshot t, WeatherSnapshot weather, GpuReading device)
        {
            Get<TextBlock>("MenuSampleTime").Text = MenuBar.Clock(DateTime.Now, settings);
            sampleSource = t;
            if (settings.ShowSound && activePage != null && activePage.Name == "MenuBar") menuSample.SampleSound();
            menuSample.Update(settings, t, !settings.HiddenTabs.Contains((int)PanelTab.Controls));
            Get<TextBlock>("ValueCpu").Text = t.CpuPercent.ToString("0") + "%";
            Get<TextBlock>("ValueMemory").Text = t.RamPercent.ToString("0") + "%";
            Get<TextBlock>("ValueGpu").Text = !settings.PinGpu ? "NVIDIA" :
                device.Load.HasValue ? device.Load.Value + "%" : "Unavailable";
            Get<TextBlock>("ValueGpuTemp").Text = !settings.PinGpuTemp ? "NVIDIA" :
                device.Temperature.HasValue ? device.Temperature.Value + " °C" : "Unavailable";
            Get<TextBlock>("ValueWeather").Text = weather.Loaded ? weather.TempC + " °C" :
                weather.Loading ? "Updating" : "Unavailable";
            Get<TextBlock>("ValueNetwork").Text = "↓ " + IndicatorStrip.Speed(t.NetDownKbps) +
                "   ↑ " + IndicatorStrip.Speed(t.NetUpKbps);
        }

        public void Activate()
        {
            if (dismissing)
            {
                // Take over the running exit from its current presentation values.
                transitionId++;
                dismissing = false;
                surface.IsHitTestVisible = true;
                var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 230 * Speed : 0);
                var restore = new DoubleAnimation(1, duration)
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, restore);
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty, restore);
                surface.BeginAnimation(UIElement.OpacityProperty, restore);
            }
            if (View.WindowState == WindowState.Minimized) View.WindowState = WindowState.Normal;
            View.Activate();
        }

        public void ShowFrom(Point anchor, Rect workArea)
        {
            // Leave the compact notch accessible above the window.
            double gap = (settings.SlimIdle ? 25 : settings.CompactHeight) + (settings.Shape == (int)NotchShape.Island ? 21 : 12);
            View.MinWidth = Math.Min(View.MinWidth, workArea.Width);
            View.MinHeight = Math.Min(View.MinHeight, workArea.Height);
            View.Width = Math.Max(View.MinWidth, Math.Min(View.Width, workArea.Width - 24));
            View.Height = Math.Max(View.MinHeight, Math.Min(View.Height, workArea.Height - gap - 16));
            View.Left = Math.Round(workArea.Left + (workArea.Width - View.Width) / 2);
            View.Top = Math.Round(workArea.Top + Math.Min(gap, workArea.Height - View.Height));

            if (SystemParameters.ClientAreaAnimation)
            {
                zoom.CenterX = anchor.X - View.Left;
                zoom.CenterY = anchor.Y - View.Top;
                surface.Opacity = 0;
                View.Loaded += delegate
                {
                    if (dismissing) return;
                    surface.Opacity = 1;
                    var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };
                    var open = new DoubleAnimation(0.06, 1, TimeSpan.FromMilliseconds(355 * Speed))
                        { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                    zoom.BeginAnimation(ScaleTransform.ScaleXProperty, open);
                    zoom.BeginAnimation(ScaleTransform.ScaleYProperty, open);
                    surface.BeginAnimation(UIElement.OpacityProperty,
                        new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(145 * Speed)) { FillBehavior = FillBehavior.Stop });
                };
            }
            View.Show();
        }

        private void Dismiss()
        {
            if (dismissing) return;
            dismissing = true;
            if (!SystemParameters.ClientAreaAnimation || View.WindowState != WindowState.Normal)
            {
                View.Close();
                return;
            }
            // The expanded gear has folded away. Return to the top center of the panel.
            surface.IsHitTestVisible = false;
            double duration = 220 * Speed;
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            var close = new DoubleAnimation(0.07, TimeSpan.FromMilliseconds(duration)) { EasingFunction = ease };
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(duration))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            int exitId = ++transitionId;
            fade.Completed += delegate { if (dismissing && exitId == transitionId && View.IsVisible) View.Close(); };
            zoom.BeginAnimation(ScaleTransform.CenterXProperty, new DoubleAnimation(surface.ActualWidth / 2, TimeSpan.FromMilliseconds(duration)));
            zoom.BeginAnimation(ScaleTransform.CenterYProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(duration)));
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, close);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, close);
            surface.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            settings.CompactWidth = (int)length.Value;
            settings.CompactHeight = (int)height.Value;
            settings.ExpandedSizePercent = (int)expanded.Value;
            UpdateLabels();
            Preview();
            changed("Size");
            save.Stop(); save.Start();
        }

        private void UpdateLabels()
        {
            lengthValue.Text = settings.CompactWidth + " px";
            heightValue.Text = settings.CompactHeight + " px";
            expandedValue.Text = settings.ExpandedSizePercent + "%";
        }

        private void Save()
        {
            save.Stop();
            StorageManager.SaveSettings(settings);
        }
    }
}
