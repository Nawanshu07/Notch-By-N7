using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NotchX
{
    internal static class ButtonMotion
    {
        public static void AttachTree(DependencyObject node, Func<double> speed)
        {
            var button = node as Button;
            if (button != null)
            {
                Attach(button, speed);
                return;
            }
            foreach (object child in LogicalTreeHelper.GetChildren(node))
                if (child is DependencyObject) AttachTree((DependencyObject)child, speed);
        }

        public static void Attach(ButtonBase button, Func<double> speed)
        {
            var scale = new ScaleTransform();
            button.RenderTransformOrigin = new Point(0.5, 0.5);
            button.RenderTransform = scale;
            Action<bool> feedback = delegate(bool down)
            {
                if (!SystemParameters.ClientAreaAnimation) { scale.ScaleX = scale.ScaleY = 1; return; }
                double target = down ? 0.96 : button.IsEnabled && button.IsMouseOver ? 1.018 : 1;
                double from = scale.ScaleX;
                scale.ScaleX = scale.ScaleY = target;
                var pulse = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds((down ? 80 : 155) * speed()))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
            };
            button.LostKeyboardFocus += delegate { feedback(false); };
            button.IsEnabledChanged += delegate { feedback(false); };
            button.IsVisibleChanged += delegate
            {
                if (button.IsVisible) return;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = 1;
            };
            button.MouseEnter += delegate { feedback(button.IsPressed); };
            button.MouseLeave += delegate { feedback(false); };
            button.PreviewMouseLeftButtonDown += delegate { feedback(true); };
            button.PreviewMouseLeftButtonUp += delegate { feedback(false); };
            button.LostMouseCapture += delegate { feedback(false); };
            button.PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Space && !e.IsRepeat) feedback(true); };
            button.PreviewKeyUp += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Space) feedback(false); };
        }
    }
}
