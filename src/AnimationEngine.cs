using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace NotchX
{
    public sealed class SpringValue
    {
        public double Value { get; private set; }
        public double Velocity { get; private set; }
        public double Target { get; private set; }
        public double ResponseSec { get; set; }
        public double DampingRatio { get; set; }
        public double Epsilon { get; set; }

        public bool IsSettled
        {
            get
            {
                return Math.Abs(Target - Value) <= Epsilon && Math.Abs(Velocity) <= Epsilon * 6.0;
            }
        }

        public SpringValue(double initial, double responseSec, double dampingRatio, double epsilon)
        {
            Value = Target = initial;
            ResponseSec = responseSec;
            DampingRatio = dampingRatio;
            Epsilon = epsilon;
        }

        public void SetTarget(double target)
        {
            Target = target;
            if (!SystemParameters.ClientAreaAnimation)
            {
                Snap(target);
            }
        }

        public void SetTarget(double target, double responseSec, double dampingRatio)
        {
            ResponseSec = responseSec;
            DampingRatio = dampingRatio;
            SetTarget(target);
        }

        public void Snap(double value)
        {
            Value = Target = value;
            Velocity = 0.0;
        }

        public void Impulse(double velocityDelta)
        {
            if (SystemParameters.ClientAreaAnimation)
                Velocity += velocityDelta;
        }

        public bool Step(double dt)
        {
            if (!SystemParameters.ClientAreaAnimation)
            {
                bool changed = Math.Abs(Value - Target) > 1e-6;
                Value = Target;
                Velocity = 0.0;
                return changed;
            }

            if (IsSettled)
            {
                bool snapDiff = Math.Abs(Value - Target) > 1e-6;
                Value = Target;
                Velocity = 0.0;
                return snapDiff;
            }

            double omega = (2.0 * Math.PI) / Math.Max(0.08, ResponseSec);
            double stiffness = omega * omega;
            double damping = 2.0 * Math.Max(0.30, DampingRatio) * omega;

            // Sub-step at <= 2ms for ultra-clean integration at 144Hz+
            double remaining = Math.Min(0.1, Math.Max(0.001, dt));
            while (remaining > 0.0)
            {
                double h = Math.Min(0.002, remaining);
                double accel = stiffness * (Target - Value) - damping * Velocity;
                Velocity += accel * h;
                Value += Velocity * h;
                remaining -= h;
            }

            if (IsSettled)
            {
                Value = Target;
                Velocity = 0.0;
            }
            return true;
        }
    }

    public sealed class SpringAnimator : IDisposable
    {
        private readonly Stopwatch wallClock = new Stopwatch();
        private readonly Action<double, double, bool> onFrame;
        private TimeSpan lastRenderTime = TimeSpan.MinValue;
        private double lastFrameInterval = 1.0 / 60.0;
        private bool hooked;
        private bool continuousMode;

        public readonly SpringValue Width;
        public readonly SpringValue Height;
        public readonly SpringValue TopY;
        public readonly SpringValue CornerRadius;
        public readonly SpringValue EarFlare;
        public readonly SpringValue ExpandProgress;
        public readonly SpringValue HoverProgress;
        public readonly SpringValue HideProgress;
        public readonly SpringValue ToastProgress;
        public readonly SpringValue TabFade;

        public bool IsShapeSettled
        {
            get { return Width.IsSettled && Height.IsSettled && TopY.IsSettled && CornerRadius.IsSettled && EarFlare.IsSettled; }
        }

        public SpringAnimator(double compactW, double compactH, bool isIsland, Action<double, double, bool> frameCallback)
        {
            onFrame = frameCallback;
            Width = new SpringValue(compactW, 0.52, 0.83, 0.035);
            Height = new SpringValue(compactH, 0.52, 0.83, 0.035);
            TopY = new SpringValue(isIsland ? 10.0 : 0.0, 0.56, 0.84, 0.02);
            CornerRadius = new SpringValue(isIsland ? compactH * 0.5 : 16.0, 0.54, 0.85, 0.03);
            EarFlare = new SpringValue(isIsland ? 0.0 : 1.0, 0.58, 0.84, 0.0008);
            ExpandProgress = new SpringValue(0.0, 0.46, 0.90, 0.0008);
            HoverProgress = new SpringValue(0.0, 0.36, 0.86, 0.001);
            HideProgress = new SpringValue(0.0, 0.38, 0.92, 0.0008);
            ToastProgress = new SpringValue(0.0, 0.40, 0.84, 0.001);
            TabFade = new SpringValue(1.0, 0.28, 0.94, 0.002);
            wallClock.Start();
        }

        public void SetContinuous(bool active)
        {
            continuousMode = active;
            if (active) EnsureRunning();
        }

        public void Wake()
        {
            EnsureRunning();
        }

        private void EnsureRunning()
        {
            if (hooked) return;
            lastRenderTime = TimeSpan.MinValue;
            CompositionTarget.Rendering += OnRender;
            hooked = true;
        }

        private void OnRender(object sender, EventArgs e)
        {
            var re = e as RenderingEventArgs;
            TimeSpan rt = re != null ? re.RenderingTime : wallClock.Elapsed;

            double rawDt;
            if (lastRenderTime == TimeSpan.MinValue)
            {
                rawDt = Math.Min(lastFrameInterval, 1.0 / 30.0);
            }
            else
            {
                rawDt = (rt - lastRenderTime).TotalSeconds;
                // WPF occasionally fires two Rendering callbacks for the same frame timestamp; ignore 0-delta duplicates cleanly
                if (rawDt <= 0.0002) return;
            }
            lastRenderTime = rt;

            // Integrate elapsed time directly so a delayed frame does not slow the transition.
            double dt = Math.Max(0.001, Math.Min(0.1, rawDt));
            lastFrameInterval = dt;

            bool shapeChanged = false;
            shapeChanged |= Width.Step(dt);
            shapeChanged |= Height.Step(dt);
            shapeChanged |= TopY.Step(dt);
            shapeChanged |= CornerRadius.Step(dt);
            shapeChanged |= EarFlare.Step(dt);

            bool anyActive = shapeChanged;
            anyActive |= ExpandProgress.Step(dt);
            anyActive |= HoverProgress.Step(dt);
            anyActive |= HideProgress.Step(dt);
            anyActive |= ToastProgress.Step(dt);
            anyActive |= TabFade.Step(dt);

            double nowSec = wallClock.Elapsed.TotalSeconds;
            if (onFrame != null) onFrame(nowSec, dt, shapeChanged);

            if (!anyActive && !continuousMode && hooked)
            {
                CompositionTarget.Rendering -= OnRender;
                hooked = false;
            }
        }

        public void Dispose()
        {
            if (hooked)
            {
                CompositionTarget.Rendering -= OnRender;
                hooked = false;
            }
            wallClock.Stop();
        }
    }
}
