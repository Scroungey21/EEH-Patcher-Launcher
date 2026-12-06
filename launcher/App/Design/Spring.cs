// FILE: launcher/App/Design/Spring.cs
// WHAT: Port of the concept's springTo: one interruptible damped spring on one number, advanced on TopLevel.RequestAnimationFrame in real elapsed time; the caller's callback writes RenderTransform or Opacity.
// ROLE: Design
// TALKS TO: nothing
// EDIT HERE: the apple-design values (damping 1.0, response 0.35 s; 0.8 and 0.3 s after a drag release) and the substep are the constants in SETUP.

// ===== 1. SETUP: imports, settings, connections, tools =====
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;

namespace EEH.Launcher.Design;

public sealed class Spring
{
    public const double DefaultResponse = 0.35;
    public const double DefaultDamping = 1.0;
    public const double DropResponse = 0.3;
    public const double DropDamping = 0.8;
    private const double Substep = 1.0 / 240.0;
    private const double MaximumElapsed = 0.25;
    private const double RestDistance = 0.002;
    private const double RestVelocity = 0.01;

    // Set once on the window from the Windows "Animation effects" setting; every spring under it then jumps instead of moving.
    public static readonly AttachedProperty<bool> ReducedMotionProperty =
        AvaloniaProperty.RegisterAttached<Spring, Visual, bool>("ReducedMotion", inherits: true);

    private readonly Visual owner;
    private readonly Action<double> apply;
    private double response = DefaultResponse;
    private double damping = DefaultDamping;
    private long lastTimestamp;
    private int generation;

    // ===== 2. FUNCTIONS: reusable pieces, called by this file or others =====
    public Spring(Visual owner, double initial, Action<double> apply)
    {
        this.owner = owner;
        this.apply = apply;
        Value = initial;
        Target = initial;
    }

    public double Value { get; private set; }

    public double Velocity { get; private set; }

    public double Target { get; private set; }

    public bool IsMoving { get; private set; }

    public static bool GetReducedMotion(Visual visual) => visual.GetValue(ReducedMotionProperty);

    public static void SetReducedMotion(Visual visual, bool value) => visual.SetValue(ReducedMotionProperty, value);

    // Retargets from the live value and velocity, so an interrupted spring continues instead of restarting.
    public void To(double target, double? velocity = null, double newResponse = DefaultResponse, double newDamping = DefaultDamping)
    {
        Target = target;
        response = newResponse;
        damping = newDamping;
        if (velocity is double handed)
        {
            Velocity = handed;
        }
        var topLevel = TopLevel.GetTopLevel(owner);
        if (topLevel is null || GetReducedMotion(owner))
        {
            Jump(target);
            return;
        }
        if (!IsMoving)
        {
            IsMoving = true;
            lastTimestamp = Stopwatch.GetTimestamp();
            RequestFrame(topLevel);
        }
    }

    public void Jump(double value)
    {
        generation++;
        IsMoving = false;
        Value = value;
        Target = value;
        Velocity = 0;
        apply(value);
    }

    // Frame-interval spike (BUILD_PROMPT 9): collects the RequestAnimationFrame timestamps for the given duration, then hands back the intervals in milliseconds.
    public static void MeasureFrames(TopLevel topLevel, TimeSpan duration, Action<IReadOnlyList<double>> done)
    {
        var intervals = new List<double>();
        TimeSpan? first = null;
        TimeSpan? previous = null;
        void Tick(TimeSpan now)
        {
            first ??= now;
            if (previous is TimeSpan before)
            {
                intervals.Add((now - before).TotalMilliseconds);
            }
            previous = now;
            if (now - first.Value < duration)
            {
                topLevel.RequestAnimationFrame(Tick);
                return;
            }
            done(intervals);
        }
        topLevel.RequestAnimationFrame(Tick);
    }

    private void RequestFrame(TopLevel topLevel)
    {
        int requested = generation;
        topLevel.RequestAnimationFrame(_ => Step(requested));
    }

    // Real elapsed time in fixed 1/240 s substeps, capped at 0.25 s: a slow frame catches up instead of playing in slow motion.
    private void Step(int requested)
    {
        if (requested != generation || !IsMoving)
        {
            return;
        }
        long now = Stopwatch.GetTimestamp();
        double left = Math.Min(MaximumElapsed, Stopwatch.GetElapsedTime(lastTimestamp, now).TotalSeconds);
        lastTimestamp = now;
        double angular = 2 * Math.PI / response;
        while (left > 0)
        {
            double step = Math.Min(Substep, left);
            left -= step;
            Velocity += (-angular * angular * (Value - Target) - 2 * damping * angular * Velocity) * step;
            Value += Velocity * step;
        }
        if (Math.Abs(Value - Target) < RestDistance && Math.Abs(Velocity) < RestVelocity)
        {
            Jump(Target);
            return;
        }
        apply(Value);
        if (TopLevel.GetTopLevel(owner) is TopLevel topLevel)
        {
            RequestFrame(topLevel);
            return;
        }
        Jump(Target);
    }

    // ===== 3. RUN: what executes when this file is used =====
    // (none: springs run only when a control calls To)
}
