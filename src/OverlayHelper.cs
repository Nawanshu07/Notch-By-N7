using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace NotchX
{
    internal static class OverlayTools
    {
        private static Window activeOverlay;

        private static Window CreateOverlayWindow(Forms.Screen screen, out Canvas root)
        {
            if (activeOverlay != null)
            {
                try { activeOverlay.Close(); } catch (Exception) { }
                activeOverlay = null;
            }
            Window win;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OverlayWindow.xaml"))
            {
                win = (Window)XamlReader.Load(stream);
            }
            var bounds = screen != null ? screen.Bounds : Forms.Screen.PrimaryScreen.Bounds;
            // Temporarily position before source initialized; adjust DIP bounds on SourceInitialized
            win.Left = 0;
            win.Top = 0;
            win.Width = 100;
            win.Height = 100;
            win.SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(win).Handle;
                Native.ApplyToolWindowStyle(hwnd);
                var src = PresentationSource.FromVisual(win);
                double sx = 1.0, sy = 1.0;
                if (src != null && src.CompositionTarget != null)
                {
                    sx = src.CompositionTarget.TransformFromDevice.M11;
                    sy = src.CompositionTarget.TransformFromDevice.M22;
                }
                win.Left = bounds.Left * sx;
                win.Top = bounds.Top * sy;
                win.Width = bounds.Width * sx;
                win.Height = bounds.Height * sy;
            };
            root = (Canvas)win.FindName("RootCanvas");
            activeOverlay = win;
            win.Closed += delegate { if (ReferenceEquals(activeOverlay, win)) activeOverlay = null; };
            return win;
        }

        public static void LaunchRegionSnip(Forms.Screen screen, Action<string, bool> onCaptured)
        {
            Canvas root;
            var win = CreateOverlayWindow(screen, out root);
            win.Cursor = Cursors.Cross;

            var dimTop = (Rectangle)win.FindName("DimTop");
            var dimLeft = (Rectangle)win.FindName("DimLeft");
            var dimRight = (Rectangle)win.FindName("DimRight");
            var dimBottom = (Rectangle)win.FindName("DimBottom");
            var frame = (Border)win.FindName("SnipFrame");
            var hint = (Border)win.FindName("HintPill");
            var hintText = (TextBlock)win.FindName("HintText");

            dimTop.Visibility = Visibility.Visible;
            hint.Visibility = Visibility.Visible;
            hintText.Text = "Drag to capture region · Esc to cancel";

            bool dragging = false;
            Point startDip = new Point();

            Action<Rect> updateDim = delegate(Rect sel)
            {
                double W = win.ActualWidth;
                double H = win.ActualHeight;
                if (sel.IsEmpty || sel.Width < 2 || sel.Height < 2)
                {
                    Canvas.SetLeft(dimTop, 0); Canvas.SetTop(dimTop, 0); dimTop.Width = W; dimTop.Height = H;
                    dimLeft.Visibility = dimRight.Visibility = dimBottom.Visibility = frame.Visibility = Visibility.Collapsed;
                    return;
                }
                dimLeft.Visibility = dimRight.Visibility = dimBottom.Visibility = frame.Visibility = Visibility.Visible;
                Canvas.SetLeft(dimTop, 0); Canvas.SetTop(dimTop, 0); dimTop.Width = W; dimTop.Height = Math.Max(0, sel.Top);
                Canvas.SetLeft(dimBottom, 0); Canvas.SetTop(dimBottom, sel.Bottom); dimBottom.Width = W; dimBottom.Height = Math.Max(0, H - sel.Bottom);
                Canvas.SetLeft(dimLeft, 0); Canvas.SetTop(dimLeft, sel.Top); dimLeft.Width = Math.Max(0, sel.Left); dimLeft.Height = sel.Height;
                Canvas.SetLeft(dimRight, sel.Right); Canvas.SetTop(dimRight, sel.Top); dimRight.Width = Math.Max(0, W - sel.Right); dimRight.Height = sel.Height;

                Canvas.SetLeft(frame, sel.Left); Canvas.SetTop(frame, sel.Top);
                frame.Width = sel.Width; frame.Height = sel.Height;

                hintText.Text = string.Format("{0} × {1} px", (int)Math.Round(sel.Width), (int)Math.Round(sel.Height));
                Canvas.SetLeft(hint, Math.Min(W - 140, sel.Left));
                Canvas.SetTop(hint, sel.Top > 38 ? sel.Top - 34 : sel.Bottom + 8);
            };

            win.Loaded += delegate
            {
                Canvas.SetLeft(hint, Math.Max(20, (win.ActualWidth - 260) * 0.5));
                Canvas.SetTop(hint, 56);
                updateDim(Rect.Empty);
                win.Activate();
                win.Focus();
            };

            win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { win.Close(); e.Handled = true; }
            };

            win.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                dragging = true;
                startDip = e.GetPosition(root);
                root.CaptureMouse();
                updateDim(new Rect(startDip, startDip));
            };

            win.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point cur = e.GetPosition(root);
                Rect sel = new Rect(Math.Min(startDip.X, cur.X), Math.Min(startDip.Y, cur.Y),
                    Math.Abs(cur.X - startDip.X), Math.Abs(cur.Y - startDip.Y));
                updateDim(sel);
            };

            win.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (!dragging) return;
                dragging = false;
                root.ReleaseMouseCapture();
                Point cur = e.GetPosition(root);
                Point p1 = win.PointToScreen(new Point(Math.Min(startDip.X, cur.X), Math.Min(startDip.Y, cur.Y)));
                Point p2 = win.PointToScreen(new Point(Math.Max(startDip.X, cur.X), Math.Max(startDip.Y, cur.Y)));
                int x = (int)Math.Round(p1.X);
                int y = (int)Math.Round(p1.Y);
                int w = (int)Math.Round(p2.X - p1.X);
                int h = (int)Math.Round(p2.Y - p1.Y);
                win.Close();

                if (w < 8 || h < 8) return;
                SaveRegion(x, y, w, h, onCaptured);
            };

            win.Show();
        }

        private static async void SaveRegion(int x, int y, int width, int height, Action<string, bool> finished)
        {
            // Give the compositor time to remove the selection overlay without blocking WPF.
            await Task.Delay(60);
            string file = null;
            bool copied = false;
            try
            {
                string path = System.IO.Path.Combine(StorageManager.CapturesDir,
                    "UnseenN7_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fffffff") + ".png");
                await Task.Run(delegate
                {
                    using (var bmp = Native.CaptureDesktopRegion(x, y, width, height))
                    {
                        if (bmp == null) throw new IOException("Capture unavailable");
                        bmp.Save(path, ImageFormat.Png);
                    }
                });
                file = path;
                // Decode the saved PNG off-thread instead of encoding it a second time.
                var image = await Task.Run(delegate
                {
                    var source = new BitmapImage();
                    using (var input = File.OpenRead(path))
                    {
                        source.BeginInit();
                        source.CacheOption = BitmapCacheOption.OnLoad;
                        source.StreamSource = input;
                        source.EndInit();
                    }
                    source.Freeze();
                    return source;
                });
                Clipboard.SetImage(image);
                copied = true;
            }
            catch (Exception) { /* The caller distinguishes save and clipboard failures. */ }
            if (finished != null) finished(file, copied);
        }

        public static void LaunchColorPicker(Forms.Screen screen, Action<string> onPicked)
        {
            Canvas root;
            var win = CreateOverlayWindow(screen, out root);
            win.Cursor = Cursors.Cross;

            var card = (Border)win.FindName("PickerCard");
            var swatch = (Border)win.FindName("PickerSwatch");
            var hexText = (TextBlock)win.FindName("PickerHex");
            var rgbText = (TextBlock)win.FindName("PickerRgb");
            card.Visibility = Visibility.Visible;

            string currentHex = "#000000";

            Action updateUnderCursor = delegate
            {
                Native.WinPoint pt;
                if (!Native.GetCursorPos(out pt)) return;
                currentHex = Native.PickPixelHex(pt.X, pt.Y);
                try
                {
                    var c = (Color)System.Windows.Media.ColorConverter.ConvertFromString(currentHex);
                    swatch.Background = new SolidColorBrush(c);
                    hexText.Text = currentHex;
                    rgbText.Text = string.Format("RGB({0}, {1}, {2}) · Click copy", c.R, c.G, c.B);
                }
                catch (Exception) { }
                Point dip = win.PointFromScreen(new Point(pt.X, pt.Y));
                // Flip away from the pointer near the edges so we never sample the loupe.
                double left = dip.X + 18, top = dip.Y + 18;
                if (left + card.ActualWidth > win.ActualWidth) left = dip.X - card.ActualWidth - 18;
                if (top + card.ActualHeight > win.ActualHeight) top = dip.Y - card.ActualHeight - 18;
                Canvas.SetLeft(card, Math.Max(0, left));
                Canvas.SetTop(card, Math.Max(0, top));
            };

            win.Loaded += delegate
            {
                win.Activate();
                win.Focus();
                updateUnderCursor();
            };

            win.MouseMove += delegate { updateUnderCursor(); };
            win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { win.Close(); e.Handled = true; }
            };
            win.MouseLeftButtonDown += delegate
            {
                updateUnderCursor();
                try { Clipboard.SetText(currentHex); } catch (Exception) { }
                win.Close();
                if (onPicked != null) onPicked(currentHex);
            };
            win.MouseRightButtonDown += delegate { win.Close(); };

            win.Show();
        }

        public static void LaunchRadialConverter(Forms.Screen screen, string sourceFile, ThemeSpec theme, Action<string> onConverted)
        {
            var targets = FileConverterService.GetSupportedTargets(sourceFile);
            if (targets.Count == 0) return;

            Canvas root;
            var win = CreateOverlayWindow(screen, out root);
            root.Background = new SolidColorBrush(Color.FromArgb(65, 0, 0, 0));

            var wheel = (Canvas)win.FindName("RadialWheel");
            wheel.Visibility = Visibility.Visible;

            Native.WinPoint cursorPt;
            Native.GetCursorPos(out cursorPt);

            win.Loaded += delegate
            {
                Point centerDip = win.PointFromScreen(new Point(cursorPt.X, cursorPt.Y));
                double left = Math.Max(20, Math.Min(win.ActualWidth - 320, centerDip.X - 150));
                double top = Math.Max(46, Math.Min(win.ActualHeight - 320, centerDip.Y - 150));
                Canvas.SetLeft(wheel, left);
                Canvas.SetTop(wheel, top);

                // Outer frosted ring
                var ringBg = new Ellipse
                {
                    Width = 264,
                    Height = 264,
                    Fill = new SolidColorBrush(Color.FromArgb(228, theme.GlassTint.R, theme.GlassTint.G, theme.GlassTint.B)),
                    Stroke = new SolidColorBrush(theme.RimTop),
                    StrokeThickness = 1.4
                };
                Canvas.SetLeft(ringBg, 18); Canvas.SetTop(ringBg, 18);
                wheel.Children.Add(ringBg);

                // Center hub showing source file
                var hub = new Border
                {
                    Width = 104,
                    Height = 104,
                    CornerRadius = new CornerRadius(52),
                    Background = new SolidColorBrush(theme.CardFill),
                    BorderBrush = new SolidColorBrush(theme.Accent),
                    BorderThickness = new Thickness(1.5),
                    Padding = new Thickness(8)
                };
                var hubStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                hubStack.Children.Add(new TextBlock
                {
                    Text = "CONVERT",
                    Foreground = new SolidColorBrush(theme.Accent),
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                hubStack.Children.Add(new TextBlock
                {
                    Text = System.IO.Path.GetFileName(sourceFile),
                    Foreground = new SolidColorBrush(theme.TextPrimary),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 86,
                    Margin = new Thickness(0, 3, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                hub.Child = hubStack;
                Canvas.SetLeft(hub, 98); Canvas.SetTop(hub, 98);
                wheel.Children.Add(hub);

                int n = targets.Count;
                double radius = 94.0;
                for (int i = 0; i < n; i++)
                {
                    string targetExt = targets[i];
                    double angle = (-Math.PI / 2.0) + (2.0 * Math.PI * i / n);
                    double cx = 150.0 + radius * Math.Cos(angle);
                    double cy = 150.0 + radius * Math.Sin(angle);

                    var chip = new Button
                    {
                        Width = 76,
                        Height = 36,
                        Content = targetExt.ToUpperInvariant(),
                        Cursor = Cursors.Hand,
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(theme.TextPrimary),
                        Background = new SolidColorBrush(theme.ControlFill),
                        BorderBrush = new SolidColorBrush(theme.CardBorder),
                        BorderThickness = new Thickness(1)
                    };
                    var tmpl = new ControlTemplate(typeof(Button));
                    var bdFactory = new FrameworkElementFactory(typeof(Border));
                    bdFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(18));
                    bdFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
                    bdFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
                    bdFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
                    var cp = new FrameworkElementFactory(typeof(ContentPresenter));
                    cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                    cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                    bdFactory.AppendChild(cp);
                    tmpl.VisualTree = bdFactory;
                    chip.Template = tmpl;

                    chip.MouseEnter += delegate
                    {
                        chip.Background = new SolidColorBrush(theme.Accent);
                        chip.Foreground = new SolidColorBrush(theme.AccentText);
                    };
                    chip.MouseLeave += delegate
                    {
                        chip.Background = new SolidColorBrush(theme.ControlFill);
                        chip.Foreground = new SolidColorBrush(theme.TextPrimary);
                    };
                    string chosen = targetExt;
                    chip.Click += delegate
                    {
                        win.Close();
                        try
                        {
                            string converted = FileConverterService.ConvertFile(sourceFile, chosen);
                            if (onConverted != null) onConverted(converted);
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show("Conversion failed: " + ex.Message, "notch UnseenN7", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    };
                    Canvas.SetLeft(chip, cx - 38);
                    Canvas.SetTop(chip, cy - 18);
                    wheel.Children.Add(chip);
                }
                win.Activate();
                win.Focus();
            };

            win.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { win.Close(); e.Handled = true; }
            };
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (ReferenceEquals(e.OriginalSource, root)) win.Close();
            };

            win.Show();
        }
    }
}
