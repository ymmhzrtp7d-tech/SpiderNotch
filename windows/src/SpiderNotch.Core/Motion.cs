// Motion.cs
// A tiny animation engine that behaves like the parts of Core Animation the
// Mac app uses: springs, keyframes with easing, additive animations, repeats
// and autoreverse. Every animation is a pure function of time, so the
// Windows app just asks "what does everything look like now?" once per frame,
// and the tests can ask the same question at any moment.
//
// Angles are in radians and follow the Mac (math) convention: positive turns
// counter-clockwise on screen. The Windows renderer flips the sign for WPF.

namespace SpiderNotch.Core;

/// <summary>The easing curves Core Animation offers (cubic Bézier, like CSS).</summary>
public readonly record struct TimingFunction(double X1, double Y1, double X2, double Y2)
{
    public static readonly TimingFunction Linear = new(0, 0, 1, 1);
    public static readonly TimingFunction EaseIn = new(0.42, 0, 1, 1);
    public static readonly TimingFunction EaseOut = new(0, 0, 0.58, 1);
    public static readonly TimingFunction EaseInEaseOut = new(0.42, 0, 0.58, 1);

    /// <summary>The eased progress (0…1) for a linear progress (0…1).</summary>
    public double Apply(double progress)
    {
        var x = MathX.Clamp01(progress);
        if (this == Linear) return x;
        // Find t with bezierX(t) = x (Newton, then bisection as a fallback), then return bezierY(t).
        var t = x;
        for (var i = 0; i < 8; i++)
        {
            var error = BezierX(t) - x;
            if (Math.Abs(error) < 1e-6) return BezierY(t);
            var slope = BezierXDerivative(t);
            if (Math.Abs(slope) < 1e-6) break;
            t -= error / slope;
        }
        double low = 0, high = 1;
        t = x;
        for (var i = 0; i < 30; i++)
        {
            var value = BezierX(t);
            if (Math.Abs(value - x) < 1e-6) break;
            if (value < x) low = t; else high = t;
            t = (low + high) / 2;
        }
        return BezierY(t);
    }

    private double BezierX(double t) => Bezier(t, X1, X2);
    private double BezierY(double t) => Bezier(t, Y1, Y2);
    private static double Bezier(double t, double p1, double p2) =>
        3 * (1 - t) * (1 - t) * t * p1 + 3 * (1 - t) * t * t * p2 + t * t * t;
    private double BezierXDerivative(double t) =>
        3 * (1 - t) * (1 - t) * X1 + 6 * (1 - t) * t * (X2 - X1) + 3 * t * t * (1 - X2);
}

/// <summary>A damped spring, solved exactly (like CASpringAnimation).</summary>
public readonly record struct Spring(double Mass, double Stiffness, double Damping, double InitialVelocity = 0)
{
    /// <summary>The damping that gives a damping ratio (1 = no overshoot, smaller = bouncier).</summary>
    public static double DampingFor(double ratio, double stiffness, double mass = 1) =>
        2 * Math.Max(ratio, 0.15) * Math.Sqrt(stiffness * mass);

    public static Spring WithRatio(double stiffness, double ratio, double mass = 1) =>
        new(mass, stiffness, DampingFor(ratio, stiffness, mass));

    /// <summary>How far from the target it still is, as a fraction of the start distance (1 at t = 0, → 0).</summary>
    public double Displacement(double t)
    {
        if (t <= 0) return 1;
        var w0 = Math.Sqrt(Stiffness / Mass);
        var zeta = Damping / (2 * Math.Sqrt(Stiffness * Mass));
        // x(0) = 1, x'(0) = -v (a positive initial velocity heads towards the target).
        var v = -InitialVelocity;
        if (zeta < 1)
        {
            var wd = w0 * Math.Sqrt(1 - zeta * zeta);
            var b = (zeta * w0 + v) / wd;
            return Math.Exp(-zeta * w0 * t) * (Math.Cos(wd * t) + b * Math.Sin(wd * t));
        }
        if (Math.Abs(zeta - 1) < 1e-9)
        {
            return Math.Exp(-w0 * t) * (1 + (w0 + v) * t);
        }
        var root = w0 * Math.Sqrt(zeta * zeta - 1);
        var r1 = -zeta * w0 + root;
        var r2 = -zeta * w0 - root;
        var c2 = (v - r1) / (r2 - r1);
        var c1 = 1 - c2;
        return c1 * Math.Exp(r1 * t) + c2 * Math.Exp(r2 * t);
    }

    /// <summary>How long until it has practically stopped moving (within 0.1 % of the distance).</summary>
    public double SettlingDuration
    {
        get
        {
            const double epsilon = 0.001;
            var w0 = Math.Sqrt(Stiffness / Mass);
            var zeta = Damping / (2 * Math.Sqrt(Stiffness * Mass));
            if (zeta < 1)
            {
                var wd = w0 * Math.Sqrt(1 - zeta * zeta);
                var b = (zeta * w0 - InitialVelocity) / wd;
                var amplitude = Math.Sqrt(1 + b * b);
                return Math.Max(Math.Log(amplitude / epsilon) / (zeta * w0), 0.05);
            }
            // No overshoot: step forward until it's close enough.
            var t = 0.0;
            while (t < 10 && Math.Abs(Displacement(t)) > epsilon) t += 0.005;
            return Math.Max(t, 0.05);
        }
    }
}

/// <summary>What an animation changes.</summary>
public enum Channel
{
    /// <summary>The layer's position along y, as a depth below its parent's origin (positive = down).</summary>
    Depth,
    /// <summary>Uniform scale (both axes).</summary>
    Scale,
    ScaleX,
    ScaleY,
    /// <summary>Rotation in radians (counter-clockwise positive).</summary>
    Rotation,
    Opacity,
    /// <summary>Which picture is shown (a face index).</summary>
    Face,
}

/// <summary>One animation: a value over time, like a CAAnimation.</summary>
public abstract class Animation
{
    public Channel Channel { get; init; }
    /// <summary>Added to the layer's value instead of replacing it.</summary>
    public bool Additive { get; init; }
    /// <summary>One cycle's length in seconds (layer time).</summary>
    public double Duration { get; init; } = 0.25;
    /// <summary>How many cycles (double.PositiveInfinity = forever).</summary>
    public double RepeatCount { get; init; } = 1;
    public bool Autoreverses { get; init; }
    /// <summary>Easing over each whole cycle.</summary>
    public TimingFunction? Timing { get; init; }
    /// <summary>Keep the last value after it ends (instead of going back to the layer's own value).</summary>
    public bool FillForwards { get; init; }
    /// <summary>Show the first value before a delayed start.</summary>
    public bool FillBackwards { get; init; }
    /// <summary>A delay after being added, in seconds (layer time).</summary>
    public double Delay { get; init; }

    /// <summary>Set when added to a layer.</summary>
    internal double BeginTime { get; set; }

    internal double ActiveDuration =>
        double.IsPositiveInfinity(RepeatCount) ? double.PositiveInfinity : Duration * RepeatCount * (Autoreverses ? 2 : 1);

    internal bool IsFinished(double now) => !FillForwards && now - BeginTime > ActiveDuration;

    /// <summary>The value at a time, or null when the animation doesn't apply at that moment.</summary>
    internal double? ValueAt(double now)
    {
        var local = now - BeginTime;
        if (local < 0)
        {
            return FillBackwards ? ValueAtCycleTime(0) : null;
        }
        if (local > ActiveDuration)
        {
            if (!FillForwards) return null;
            local = ActiveDuration;
        }
        var cycleLength = Duration * (Autoreverses ? 2 : 1);
        double cycleTime;
        if (local >= ActiveDuration && !double.IsPositiveInfinity(ActiveDuration))
        {
            // The very end of the last cycle.
            cycleTime = Autoreverses ? 0 : Duration;
        }
        else
        {
            cycleTime = cycleLength > 0 ? local % cycleLength : 0;
            if (Autoreverses && cycleTime > Duration) cycleTime = cycleLength - cycleTime;
        }
        return ValueAtCycleTime(cycleTime);
    }

    private double ValueAtCycleTime(double time)
    {
        var progress = Duration > 0 ? MathX.Clamp01(time / Duration) : 1;
        if (Timing is { } timing) progress = timing.Apply(progress);
        return Evaluate(progress, time);
    }

    /// <param name="progress">0…1 through one cycle (after easing).</param>
    /// <param name="seconds">Seconds into the cycle (springs use real time).</param>
    protected abstract double Evaluate(double progress, double seconds);
}

/// <summary>From one value to another (CABasicAnimation).</summary>
public sealed class BasicAnimation : Animation
{
    public double From { get; init; }
    public double To { get; init; }
    protected override double Evaluate(double progress, double seconds) => From + (To - From) * progress;
}

/// <summary>Springs from one value to another (CASpringAnimation). Its duration is set to the settling time.</summary>
public sealed class SpringAnimation : Animation
{
    public double From { get; init; }
    public double To { get; init; }
    public Spring Spring { get; init; }
    protected override double Evaluate(double progress, double seconds) =>
        To + (From - To) * Spring.Displacement(seconds);
}

public enum KeyframeMode { Linear, Cubic, Discrete }

/// <summary>Through a list of values at given moments (CAKeyframeAnimation).</summary>
public sealed class KeyframeAnimation : Animation
{
    public double[] Values { get; init; } = Array.Empty<double>();
    /// <summary>0…1 for each value (evenly spread if empty). Discrete mode may have one more key time than values.</summary>
    public double[] KeyTimes { get; init; } = Array.Empty<double>();
    public KeyframeMode Mode { get; init; } = KeyframeMode.Linear;
    /// <summary>Easing for each segment between two values (Linear and Cubic modes).</summary>
    public TimingFunction[]? SegmentTimings { get; init; }

    protected override double Evaluate(double progress, double seconds)
    {
        var values = Values;
        if (values.Length == 0) return 0;
        if (values.Length == 1) return values[0];
        var times = KeyTimes.Length >= values.Length ? KeyTimes : EvenTimes(values.Length);
        if (Mode == KeyframeMode.Discrete)
        {
            var index = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (progress >= times[i]) index = i;
            }
            return values[index];
        }
        if (progress <= times[0]) return values[0];
        if (progress >= times[values.Length - 1]) return values[^1];
        var segment = 0;
        while (segment < values.Length - 2 && progress > times[segment + 1]) segment++;
        var span = times[segment + 1] - times[segment];
        var local = span > 0 ? (progress - times[segment]) / span : 1;
        if (SegmentTimings is { Length: > 0 } timings)
        {
            local = timings[Math.Min(segment, timings.Length - 1)].Apply(local);
        }
        var a = values[segment];
        var b = values[segment + 1];
        if (Mode == KeyframeMode.Linear) return a + (b - a) * local;
        // Cubic: a Catmull-Rom curve through the values, like Core Animation's "cubic" mode.
        var before = segment > 0 ? values[segment - 1] : a;
        var after = segment + 2 < values.Length ? values[segment + 2] : b;
        var t = local;
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5 * (2 * a + (-before + b) * t + (2 * before - 5 * a + 4 * b - after) * t2 + (-before + 3 * a - 3 * b + after) * t3);
    }

    private static double[] EvenTimes(int count)
    {
        var times = new double[count];
        for (var i = 0; i < count; i++) times[i] = count == 1 ? 0 : (double)i / (count - 1);
        return times;
    }
}

/// <summary>Any value worked out from the seconds since it started (waves and swings).</summary>
public sealed class FunctionAnimation : Animation
{
    public Func<double, double> Function { get; init; } = _ => 0;
    protected override double Evaluate(double progress, double seconds) => Function(seconds);
}

/// <summary>What a layer looks like at one moment.</summary>
public struct LayerValues
{
    public double Depth;
    public double ScaleX;
    public double ScaleY;
    public double Rotation;
    public double Opacity;
    public int Face;

    public static LayerValues Identity => new() { ScaleX = 1, ScaleY = 1, Opacity = 1 };
}

/// <summary>A layer's own (model) values plus the animations running on it.</summary>
public sealed class AnimatedLayer
{
    private readonly List<(string Key, Animation Animation)> animations = new();

    /// <summary>The values when nothing is animating.</summary>
    public LayerValues Model = LayerValues.Identity;

    public bool IsAnimating => animations.Count > 0;

    /// <summary>Adds an animation at layer time <paramref name="now"/>, replacing one with the same key.</summary>
    public void Add(string key, Animation animation, double now)
    {
        Remove(key);
        animation.BeginTime = now + animation.Delay;
        animations.Add((key, animation));
    }

    public void Remove(string key) => animations.RemoveAll(entry => entry.Key == key);

    public void RemoveAll() => animations.Clear();

    public bool Has(string key) => animations.Any(entry => entry.Key == key);

    /// <summary>Forgets animations that have finished.</summary>
    public void Prune(double now) => animations.RemoveAll(entry => entry.Animation.IsFinished(now));

    /// <summary>What the layer looks like at layer time <paramref name="now"/>.</summary>
    public LayerValues Presentation(double now)
    {
        var values = Model;
        foreach (var (_, animation) in animations)
        {
            if (animation.ValueAt(now) is not double value) continue;
            switch (animation.Channel)
            {
                case Channel.Depth:
                    values.Depth = animation.Additive ? values.Depth + value : value;
                    break;
                case Channel.Scale:
                    if (animation.Additive)
                    {
                        values.ScaleX *= value;
                        values.ScaleY *= value;
                    }
                    else
                    {
                        values.ScaleX = value;
                        values.ScaleY = value;
                    }
                    break;
                case Channel.ScaleX:
                    values.ScaleX = animation.Additive ? values.ScaleX * value : value;
                    break;
                case Channel.ScaleY:
                    values.ScaleY = animation.Additive ? values.ScaleY * value : value;
                    break;
                case Channel.Rotation:
                    values.Rotation = animation.Additive ? values.Rotation + value : value;
                    break;
                case Channel.Opacity:
                    values.Opacity = animation.Additive ? values.Opacity + value : value;
                    break;
                case Channel.Face:
                    values.Face = (int)Math.Round(value);
                    break;
            }
        }
        return values;
    }
}

/// <summary>Ready-made motions shared by the character and the island.</summary>
public static class Waves
{
    /// <summary>A smooth back-and-forth: amplitude · sin(2π · t / period), forever.</summary>
    public static FunctionAnimation Wave(Channel channel, double amplitude, double period, bool additive = false) => new()
    {
        Channel = channel,
        Additive = additive,
        Duration = period,
        RepeatCount = double.PositiveInfinity,
        Function = t => amplitude * Math.Sin(2 * Math.PI * t / period),
    };

    /// <summary>
    /// A swing that dies down naturally, like a pendulum (the Mac's addSwing):
    /// 7 seconds long, a 1.7-second period, fading with a 2-second time constant.
    /// </summary>
    public static FunctionAnimation Swing(double amplitude) => new()
    {
        Channel = Channel.Rotation,
        Additive = true,
        Duration = SwingDuration,
        Function = t => SwingValue(amplitude, t),
    };

    public const double SwingDuration = 7.0;

    public static double SwingValue(double amplitude, double t)
    {
        const double period = 1.7;
        const double fadeTime = 2.0;
        var progress = MathX.Clamp01(t / SwingDuration);
        var envelope = Math.Exp(-t / fadeTime) * (1 - Math.Pow(progress, 6));
        return amplitude * envelope * Math.Sin(2 * Math.PI * t / period);
    }

    /// <summary>Gentle floating up and down (positive distance = down), forever.</summary>
    public static BasicAnimation Bob(double distance, double period) => new()
    {
        Channel = Channel.Depth,
        Additive = true,
        From = 0,
        To = distance,
        Duration = period / 2,
        Autoreverses = true,
        RepeatCount = double.PositiveInfinity,
        Timing = TimingFunction.EaseInEaseOut,
    };
}
