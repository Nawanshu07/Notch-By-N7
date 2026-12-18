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

        private double easeStart, easeTangent, easeTime, easeDuration;

        public bool IsSettled
        {
            get
            {
                return easeDuration == 0 && Math.Abs(Target - Value) <= Epsilon && Math.Abs(Velocity) <= Epsilon * 6.0;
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
            easeDuration = 0;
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
            easeDuration = 0;
            Value = Target = value;
            Velocity = 0.0;
        }

        public void ResizeLength(double target, double scale)
        {
            double travel = Math.Min(1, Math.Abs(target - Value) / 290.0);
            EaseTo(target, (0.235 + 0.22 * Math.Sqrt(travel)) * scale);
        }

        // Use the same time curve for the panel, its outline and the content reveal.
        public void EaseTo(double target, double seconds)
        {
            if (!SystemParameters.ClientAreaAnimation || seconds <= 0) { Snap(target); return; }
            if (target == Target && (easeDuration > 0 || IsSettled)) return;
            double distance = Math.Abs(target - Value);
            if (distance <= Epsilon) { Snap(target); return; }
            easeStart = Value;
            easeTime = 0;
            easeDuration = seconds;
            // Carry velocity through a reversal, limiting travel beyond the turning point.
            double limit = Math.Min(58, distance * 1.5);
            easeTangent = Math.Max(-limit, Math.Min(limit, Velocity * seconds));
            Target = target;
        }

        private bool StepEase(double dt)
        {
            easeTime += dt;
            if (easeTime >= easeDuration) { Snap(Target); return true; }
            double t = easeTime / easeDuration;
            double u = 1 - t;
            double delta = Target - easeStart;
            // Integrated 60 t² (1-t)³ has zero velocity and acceleration at both ends.
            double ease = 1 - u*u*u*u * (1 + 4*t + 10*t*t);
            Value = easeStart + delta * ease + easeTangent * t*u*u*u * (1 + 3*t);
            Velocity = (delta * 60*t*t*u*u*u + easeTangent * u*u * (1 + 2*t - 15*t*t)) / easeDuration;
            return true;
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
                Snap(Target);
                return changed;
            }

            if (easeDuration > 0) return StepEase(dt);
            if (IsSettled)
            {
                bool snapDiff = Math.Abs(Value - Target) > 1e-6;
                Value = Target;
                Velocity = 0.0;
                return snapDiff;
            }

            double omega = (2.0 * Math.PI) / Math.Max(0.08, ResponseSec);
            // Exact damped-spring solution. Retain velocity across reversals, regardless
            // of how many display frames elapsed since the previous callback.
            double zeta = Math.Max(0.30, DampingRatio);
            double decay = zeta * omega;
            double x = Value - Target;
            double v = Velocity;
            double c, s;
            if (Math.Abs(zeta - 1) < 1e-6)
            {
                c = Math.Exp(-omega * dt);
                s = c * dt;
            }
            else if (zeta < 1)
            {
                double frequency = omega * Math.Sqrt(1 - zeta * zeta);
                double envelope = Math.Exp(-decay * dt);
                c = envelope * Math.Cos(frequency * dt);
                s = envelope * Math.Sin(frequency * dt) / frequency;
            }
            else
            {
                double rate = omega * Math.Sqrt(zeta * zeta - 1);
                double slow = Math.Exp((-decay + rate) * dt);
                double fast = Math.Exp((-decay - rate) * dt);
                c = (slow + fast) / 2;
                s = (slow - fast) / (2 * rate);
            }
            Value = Target + x * c + (v + decay * x) * s;
            Velocity = v * c - (omega * omega * x + decay * v) * s;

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
        public readonly SpringValue ContentScale;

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
            ContentScale = new SpringValue(1.0, 0.30, 0.94, 0.001);
            wallClock.Start();
        }

        public void MorphPanel(bool opening, double width, double height, double top, double radius, double scale)
        {
            double goal = opening ? 1 : 0;
            double remaining = Math.Min(1, Math.Abs(goal - ExpandProgress.Value));
            // A reversal close to the endpoint needs less time than a complete opening.
            double duration = (opening ? 0.405 : 0.335) * scale * (0.42 + 0.58 * Math.Sqrt(remaining));
            Width.EaseTo(width, duration * (opening ? 0.93 : 1));
            Height.EaseTo(height, duration * (opening ? 1 : 0.95));
            TopY.EaseTo(top, duration);
            CornerRadius.EaseTo(radius, duration);
            ExpandProgress.EaseTo(goal, duration);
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
            double dt = Math.Min(1.0, rawDt);
            if (dt <= 1.0 / 30) lastFrameInterval = dt;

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
            anyActive |= ContentScale.Step(dt);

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
