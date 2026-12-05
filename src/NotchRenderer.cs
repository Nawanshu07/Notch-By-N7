using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NotchX
{
    public static class NotchRenderer
    {
        private const double MaxEarWidth = 12.0;

        public static StreamGeometry BuildShellGeometry(double width, double height, double cornerRadius, double earFlare)
        {
            return BuildShellGeometry(0.0, 0.0, width, height, cornerRadius, earFlare);
        }

        /// <summary>
        /// Builds a continuous C1-smooth geometry interpolating between:
        /// - earFlare = 1.0: macOS Boring Notch (top-attached concave ears + rounded bottom corners)
        /// - earFlare = 0.0: Apple Dynamic Island (floating pill / squircle with 4 rounded corners)
        /// </summary>
        public static StreamGeometry BuildShellGeometry(double offsetX, double offsetY, double width, double height, double cornerRadius, double earFlare)
        {
            double w = Math.Max(40.0, width);
            double h = Math.Max(18.0, height);
            double flare = Math.Max(0.0, Math.Min(1.0, earFlare));
            double s = Math.Min(MaxEarWidth, h * 0.36) * flare;
            double innerWidth = Math.Max(20.0, w - 2.0 * s);
            double bottomR = Math.Max(4.0, Math.Min(cornerRadius, Math.Min(h * 0.49, innerWidth * 0.45)));
            double topR = Math.Max(0.0, Math.Min(cornerRadius, Math.Min(h * 0.49, innerWidth * 0.45))) * (1.0 - flare);

            double tlStartX = (1.0 - flare) * topR;
            double tlEndY = s + (1.0 - flare) * topR;
            if (tlEndY > h - bottomR) tlEndY = Math.Max(0.0, h - bottomR);

            double c1x = (1.0 - flare) * (topR * 0.4477) + flare * (s * 0.64);
            double c2x = flare * s;
            double c2y = (1.0 - flare) * (topR * 0.4477) + flare * (s * 0.35);

            double trStartX = w - tlStartX;
            double trC1x = w - c1x;
            double trC2x = w - c2x;

            double k = 0.55228;
            double brKappa = bottomR * k;

            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(offsetX + s, offsetY + tlEndY), true, true);
                ctx.BezierTo(new Point(offsetX + c2x, offsetY + c2y), new Point(offsetX + c1x, offsetY), new Point(offsetX + tlStartX, offsetY), true, false);
                ctx.LineTo(new Point(offsetX + trStartX, offsetY), true, false);
                ctx.BezierTo(new Point(offsetX + trC1x, offsetY), new Point(offsetX + trC2x, offsetY + c2y), new Point(offsetX + w - s, offsetY + tlEndY), true, false);
                ctx.LineTo(new Point(offsetX + w - s, offsetY + h - bottomR - 0.5), true, false);
                ctx.BezierTo(
                    new Point(offsetX + w - s, offsetY + h - bottomR - 0.5 + brKappa),
                    new Point(offsetX + w - s - bottomR + brKappa, offsetY + h - 0.5),
                    new Point(offsetX + w - s - bottomR, offsetY + h - 0.5),
                    true, false);
                ctx.LineTo(new Point(offsetX + s + bottomR, offsetY + h - 0.5), true, false);
                ctx.BezierTo(
                    new Point(offsetX + s + bottomR - brKappa, offsetY + h - 0.5),
                    new Point(offsetX + s, offsetY + h - bottomR - 0.5 + brKappa),
                    new Point(offsetX + s, offsetY + h - bottomR - 0.5),
                    true, false);
            }
            geom.Freeze();
            return geom;
        }

        public static StreamGeometry BuildRimGeometry(double width, double height, double cornerRadius, double earFlare)
        {
            return BuildRimGeometry(0.0, 0.0, width, height, cornerRadius, earFlare);
        }

        /// <summary>
        /// Builds the visible rim stroke contour:
        /// - In Notch mode (flare > 0.65), omits the flat top y=0 edge so it blends seamlessly with the monitor bezel.
        /// - In Island mode, traces the full closed floating capsule rim.
        /// </summary>
        public static StreamGeometry BuildRimGeometry(double offsetX, double offsetY, double width, double height, double cornerRadius, double earFlare)
        {
            double flare = Math.Max(0.0, Math.Min(1.0, earFlare));
            if (flare <= 0.65)
                return BuildShellGeometry(offsetX, offsetY, width, height, cornerRadius, flare);

            double w = Math.Max(40.0, width);
            double h = Math.Max(18.0, height);
            double s = Math.Min(MaxEarWidth, h * 0.36) * flare;
            double innerWidth = Math.Max(20.0, w - 2.0 * s);
            double bottomR = Math.Max(4.0, Math.Min(cornerRadius, Math.Min(h * 0.49, innerWidth * 0.45)));
            double topR = Math.Max(0.0, Math.Min(cornerRadius, Math.Min(h * 0.49, innerWidth * 0.45))) * (1.0 - flare);

            double tlStartX = (1.0 - flare) * topR;
            double tlEndY = s + (1.0 - flare) * topR;
            if (tlEndY > h - bottomR) tlEndY = Math.Max(0.0, h - bottomR);

            double c1x = (1.0 - flare) * (topR * 0.4477) + flare * (s * 0.64);
            double c2x = flare * s;
            double c2y = (1.0 - flare) * (topR * 0.4477) + flare * (s * 0.35);

            double trStartX = w - tlStartX;
            double trC1x = w - c1x;
            double trC2x = w - c2x;

            double brKappa = bottomR * 0.55228;
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(offsetX + tlStartX, offsetY), false, false);
                ctx.BezierTo(new Point(offsetX + c1x, offsetY), new Point(offsetX + c2x, offsetY + c2y), new Point(offsetX + s, offsetY + tlEndY), true, false);
                ctx.LineTo(new Point(offsetX + s, offsetY + h - bottomR - 0.5), true, false);
                ctx.BezierTo(
                    new Point(offsetX + s, offsetY + h - bottomR - 0.5 + brKappa),
                    new Point(offsetX + s + bottomR - brKappa, offsetY + h - 0.5),
                    new Point(offsetX + s + bottomR, offsetY + h - 0.5),
                    true, false);
                ctx.LineTo(new Point(offsetX + w - s - bottomR, offsetY + h - 0.5), true, false);
                ctx.BezierTo(
                    new Point(offsetX + w - s - bottomR + brKappa, offsetY + h - 0.5),
                    new Point(offsetX + w - s, offsetY + h - bottomR - 0.5 + brKappa),
                    new Point(offsetX + w - s, offsetY + h - bottomR - 0.5),
                    true, false);
                ctx.LineTo(new Point(offsetX + w - s, offsetY + tlEndY), true, false);
                ctx.BezierTo(new Point(offsetX + trC2x, offsetY + c2y), new Point(offsetX + trC1x, offsetY), new Point(offsetX + trStartX, offsetY), true, false);
            }
            geom.Freeze();
            return geom;
        }

        private sealed class ProgressVisuals
        {
            public ProgressBarStyle Style;
            public readonly SolidColorBrush Accent = new SolidColorBrush();
            public readonly SolidColorBrush Track = new SolidColorBrush();
            public Border Background, Fill;
            public Line Rail, Trail;
            public Ellipse Head;
            public Path Wave;
            public Rectangle[] Dots;
            public LinearGradientBrush Gradient;
        }

        public static void RenderProgressBar(
            Canvas canvas, ProgressBarStyle style, double ratio, double phase,
            Color accentColor, Color trackColor, bool isPlaying)
        {
            if (canvas == null) return;
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            if (w < 16 || h < 6) return;
            int dotCount = Math.Max(12, (int)(w / 6.0));
            var visual = canvas.Tag as ProgressVisuals;
            if (visual == null || visual.Style != style ||
                (style == ProgressBarStyle.Pixels && visual.Dots.Length != dotCount))
            {
                // Retain the visual tree until the selected style or dot count changes.
                canvas.Children.Clear();
                visual = new ProgressVisuals { Style = style };
                canvas.Tag = visual;
                if (style == ProgressBarStyle.Simple)
                {
                    visual.Background = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = visual.Track };
                    visual.Fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = visual.Accent };
                    canvas.Children.Add(visual.Background);
                    canvas.Children.Add(visual.Fill);
                }
                else if (style == ProgressBarStyle.Pixels)
                {
                    visual.Dots = new Rectangle[dotCount];
                    for (int i = 0; i < dotCount; i++)
                    {
                        var dot = new Rectangle { RadiusX = 1.2, RadiusY = 1.2 };
                        visual.Dots[i] = dot;
                        canvas.Children.Add(dot);
                    }
                }
                else
                {
                    visual.Rail = new Line { Stroke = visual.Track, StrokeThickness = style == ProgressBarStyle.Comet ? 2.5 : 2.2,
                        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                    canvas.Children.Add(visual.Rail);
                    if (style == ProgressBarStyle.Comet)
                    {
                        visual.Gradient = new LinearGradientBrush(Colors.Transparent, Colors.Transparent, new Point(0, 0.5), new Point(1, 0.5));
                        visual.Trail = new Line { Stroke = visual.Gradient, StrokeThickness = 3.5,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                        canvas.Children.Add(visual.Trail);
                        visual.Head = new Ellipse { Fill = Brushes.White, Stroke = visual.Accent, StrokeThickness = 2 };
                    }
                    else
                    {
                        visual.Wave = new Path { Stroke = visual.Accent, StrokeThickness = 2.6,
                            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
                        canvas.Children.Add(visual.Wave);
                        visual.Head = new Ellipse { Width = 6.5, Height = 6.5, Fill = visual.Accent };
                    }
                    canvas.Children.Add(visual.Head);
                }
            }
            visual.Accent.Color = accentColor;
            visual.Track.Color = trackColor;
            double midY = h * 0.5;
            double fillW = w * Math.Max(0, Math.Min(1, ratio));
            if (style == ProgressBarStyle.Simple)
            {
                visual.Background.Width = w;
                visual.Fill.Width = Math.Max(fillW > 1 ? 4 : 0, fillW);
                Canvas.SetTop(visual.Background, midY - 2);
                Canvas.SetTop(visual.Fill, midY - 2);
            }
            else if (style == ProgressBarStyle.Pixels)
            {
                double step = w / dotCount;
                int activeDots = (int)Math.Round(dotCount * fillW / w);
                for (int i = 0; i < dotCount; i++)
                {
                    double size = 3.2 + (isPlaying && i == activeDots - 1 ? 1.5 : 0);
                    var dot = visual.Dots[i];
                    dot.Width = dot.Height = size;
                    dot.Fill = i < activeDots ? visual.Accent : visual.Track;
                    Canvas.SetLeft(dot, i * step + (step - size) * 0.5);
                    Canvas.SetTop(dot, midY - size * 0.5);
                }
            }
            else
            {
                bool showHead = fillW > 2;
                visual.Rail.X1 = style == ProgressBarStyle.Comet ? 0 : fillW;
                visual.Rail.X2 = w;
                visual.Rail.Y1 = visual.Rail.Y2 = midY;
                visual.Head.Visibility = showHead ? Visibility.Visible : Visibility.Collapsed;
                if (style == ProgressBarStyle.Comet)
                {
                    visual.Gradient.GradientStops[0].Color = Color.FromArgb(80, accentColor.R, accentColor.G, accentColor.B);
                    visual.Gradient.GradientStops[1].Color = accentColor;
                    visual.Trail.Visibility = showHead ? Visibility.Visible : Visibility.Collapsed;
                    visual.Trail.X1 = 0; visual.Trail.X2 = fillW;
                    visual.Trail.Y1 = visual.Trail.Y2 = midY;
                    double size = isPlaying ? 8.5 + 1.4 * Math.Sin(phase * 3) : 7.5;
                    visual.Head.Width = visual.Head.Height = size;
                }
                else
                {
                    visual.Wave.Visibility = showHead ? Visibility.Visible : Visibility.Collapsed;
                    if (showHead)
                    {
                        var geometry = new StreamGeometry();
                        using (var context = geometry.Open())
                        {
                            int segments = Math.Max(10, (int)(fillW / 3));
                            for (int i = 0; i <= segments; i++)
                            {
                                double x = fillW * i / segments;
                                double envelope = Math.Min(1, x / 8) * Math.Min(1, (fillW - x) / 6);
                                double y = midY + (isPlaying ? 2.4 : 0.7) * envelope * Math.Sin(x * 0.24 - phase * 3);
                                if (i == 0) context.BeginFigure(new Point(x, y), false, false);
                                else context.LineTo(new Point(x, y), true, false);
                            }
                        }
                        geometry.Freeze();
                        visual.Wave.Data = geometry;
                    }
                }
                Canvas.SetLeft(visual.Head, Math.Max(0, fillW - visual.Head.Width * 0.5));
                Canvas.SetTop(visual.Head, midY - visual.Head.Height * 0.5);
            }
        }

        public static void RenderSparkline(Canvas canvas, List<float> values, Color strokeColor, double maxScale)
        {
            if (canvas == null) return;
            double w = canvas.ActualWidth;
            double h = canvas.ActualHeight;
            if (w < 16 || h < 8) return;

            canvas.Children.Clear();
            if (values == null || values.Count < 2) return;

            double scale = maxScale <= 0 ? 100.0 : maxScale;
            var lineGeom = new StreamGeometry();
            var fillGeom = new StreamGeometry();

            using (var lc = lineGeom.Open())
            using (var fc = fillGeom.Open())
            {
                for (int i = 0; i < values.Count; i++)
                {
                    double x = w * i / Math.Max(1, values.Count - 1);
                    double norm = Math.Max(0.0, Math.Min(1.0, values[i] / scale));
                    double y = h - 2.0 - norm * (h - 4.0);
                    if (i == 0)
                    {
                        lc.BeginFigure(new Point(x, y), false, false);
                        fc.BeginFigure(new Point(x, h), true, true);
                        fc.LineTo(new Point(x, y), true, false);
                    }
                    else
                    {
                        lc.LineTo(new Point(x, y), true, false);
                        fc.LineTo(new Point(x, y), true, false);
                    }
                }
                fc.LineTo(new Point(w, h), true, false);
            }
            lineGeom.Freeze();
            fillGeom.Freeze();

            var fillBrush = new LinearGradientBrush(
                Color.FromArgb(88, strokeColor.R, strokeColor.G, strokeColor.B),
                Color.FromArgb(4, strokeColor.R, strokeColor.G, strokeColor.B),
                new Point(0.5, 0),
                new Point(0.5, 1));
            fillBrush.Freeze();

            canvas.Children.Add(new Path { Data = fillGeom, Fill = fillBrush });
            canvas.Children.Add(new Path
            {
                Data = lineGeom,
                Stroke = new SolidColorBrush(strokeColor),
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round
            });
        }

        public static void RenderGitHubHeatmap(Canvas canvas, GitHubSnapshot snapshot, Color accentColor, bool isLightTheme)
        {
            if (canvas == null) return;
            canvas.Children.Clear();
            double w = canvas.ActualWidth > 40 ? canvas.ActualWidth : 540;
            double h = canvas.ActualHeight > 30 ? canvas.ActualHeight : 88;
            if (snapshot == null || !snapshot.HasData || snapshot.Days == null || snapshot.Days.Count == 0) return;

            var days = snapshot.Days;
            DateTime first = days[0].Date;
            int offset = (int)first.DayOfWeek;
            int totalCells = offset + days.Count;
            int cols = Math.Max(1, (int)Math.Ceiling(totalCells / 7.0));
            double gap = 2.0;
            double cellW = Math.Floor((w - gap * (cols - 1)) / cols);
            double cellH = Math.Floor((h - gap * 6.0) / 7.0);
            double size = Math.Max(4.0, Math.Min(11.0, Math.Min(cellW, cellH)));
            double pitch = size + gap;
            double leftMargin = Math.Max(0.0, (w - (cols * pitch - gap)) * 0.5);

            Color emptyColor = isLightTheme ? Color.FromArgb(42, 15, 23, 42) : Color.FromArgb(30, 255, 255, 255);
            Brush[] brushes = new Brush[5];
            brushes[0] = new SolidColorBrush(emptyColor);
            brushes[1] = new SolidColorBrush(Color.FromArgb(85, accentColor.R, accentColor.G, accentColor.B));
            brushes[2] = new SolidColorBrush(Color.FromArgb(145, accentColor.R, accentColor.G, accentColor.B));
            brushes[3] = new SolidColorBrush(Color.FromArgb(205, accentColor.R, accentColor.G, accentColor.B));
            brushes[4] = new SolidColorBrush(accentColor);
            for (int b = 0; b < 5; b++) brushes[b].Freeze();

            for (int i = 0; i < days.Count; i++)
            {
                int slot = offset + i;
                int col = slot / 7;
                int row = slot % 7;
                var d = days[i];
                int lvl = Math.Max(0, Math.Min(4, d.Level));
                var rect = new Rectangle
                {
                    Width = size,
                    Height = size,
                    RadiusX = Math.Max(1.5, size * 0.24),
                    RadiusY = Math.Max(1.5, size * 0.24),
                    Fill = brushes[lvl],
                    ToolTip = string.Format("{0:MMM d, yyyy}: {1} contribution{2}", d.Date, d.Count, d.Count == 1 ? "" : "s")
                };
                Canvas.SetLeft(rect, leftMargin + col * pitch);
                Canvas.SetTop(rect, row * pitch);
                canvas.Children.Add(rect);
            }
        }
    }
}
