// StageAnimator.cs
// The character's moves: dropping down on its thread (or peeking out, or
// popping up), hanging with a gentle sway, blinking, reacting to a click or a
// bump, and climbing back up. A faithful port of the Mac's SpiderStageView,
// without any drawing: the Windows app reads Snapshot() every frame and moves
// its pictures to match.
//
// The layers are the same as on the Mac:
//   pivot   the hinge at the top edge; turns for swings
//   sway    also turns around the hinge, for the slow idle sway
//   body    hangs below the hinge (depth); scales and fades
//   sticker the picture inside the body; tilts, breathes and changes face
//   notch   the pretend notch's opacity (Windows has no real one)

namespace SpiderNotch.Core;

public enum StagePhase { Hidden, Dropping, Hanging, Climbing }

/// <summary>The faces in a character's picture strip.</summary>
public static class Faces
{
    public const int Open = 0;
    public const int Blink = 1;
    public const int Happy = 2;
}

/// <summary>Everything the renderer needs for one frame.</summary>
public readonly record struct StageSnapshot(
    double PivotRotation,
    double SwayRotation,
    double BodyDepth,
    double BodyScaleX,
    double BodyScaleY,
    double BodyOpacity,
    double StickerRotation,
    double StickerScaleX,
    double StickerScaleY,
    int Face,
    double NotchOpacity)
{
    /// <summary>The whole swing: the hinge plus the idle sway.</summary>
    public double TotalSwing => PivotRotation + SwayRotation;
}

public sealed class StageAnimator
{
    private readonly AnimatedLayer pivot = new();
    private readonly AnimatedLayer sway = new();
    private readonly AnimatedLayer body = new();
    private readonly AnimatedLayer sticker = new();
    private readonly AnimatedLayer notch = new();
    private readonly List<(double Time, int Token, Action Action)> scheduled = new();
    private readonly Random random;
    private int generation;
    private int swingCount;
    private bool hasBlink;
    private bool hasHappy;

    /// <summary>Layer time in seconds. It runs at the character's animation speed.</summary>
    public double Now { get; private set; }

    public StagePhase Phase { get; private set; } = StagePhase.Hidden;
    public StageLayout? Layout { get; private set; }
    public bool IsOut => Phase is StagePhase.Dropping or StagePhase.Hanging;

    /// <summary>True while something is moving (the renderer can rest when nothing is).</summary>
    public bool IsAnimating =>
        pivot.IsAnimating || sway.IsAnimating || body.IsAnimating || sticker.IsAnimating || notch.IsAnimating || scheduled.Count > 0;

    public StageAnimator(Random? random = null)
    {
        this.random = random ?? new Random();
        notch.Model.Opacity = 0;
    }

    /// <summary>Sets up a new layout and character. Anything running stops; the character is tucked away.</summary>
    public void Configure(StageLayout layout, bool hasBlinkFace, bool hasHappyFace)
    {
        Layout = layout;
        hasBlink = hasBlinkFace;
        hasHappy = hasHappyFace;
        StopEverything();
        body.Model.Depth = layout.HiddenDepth;
        body.Model.Opacity = 1;
        notch.Model.Opacity = 0;
    }

    /// <summary>Moves the clock forward by real seconds, runs anything due, and forgets finished animations.</summary>
    public void Advance(double realSeconds)
    {
        var speed = Math.Max(Layout?.Speed ?? 1, 0.1);
        Now += Math.Max(realSeconds, 0) * speed;
        RunDue();
        foreach (var layer in Layers) layer.Prune(Now);
    }

    private IEnumerable<AnimatedLayer> Layers => new[] { pivot, sway, body, sticker, notch };

    public StageSnapshot Snapshot()
    {
        var p = pivot.Presentation(Now);
        var s = sway.Presentation(Now);
        var b = body.Presentation(Now);
        var k = sticker.Presentation(Now);
        var n = notch.Presentation(Now);
        return new StageSnapshot(p.Rotation, s.Rotation, b.Depth, b.ScaleX, b.ScaleY, MathX.Clamp01(b.Opacity),
                                 k.Rotation, k.ScaleX, k.ScaleY, k.Face, MathX.Clamp01(n.Opacity));
    }

    // MARK: - Coming out

    /// <summary>Brings the character out (from hidden, or from part-way back up).</summary>
    public void Drop()
    {
        if (Layout is not { } layout || IsOut) return;
        var comingFromHidden = Phase == StagePhase.Hidden;
        var presented = body.Presentation(Now);
        var startDepth = comingFromHidden ? layout.HiddenDepth : presented.Depth;
        var startScale = presented.ScaleX;
        var startOpacity = presented.Opacity;

        generation++;
        var token = generation;
        CancelScheduled();
        body.RemoveAll();
        sticker.RemoveAll();
        body.Model.Depth = layout.HangingDepth;
        body.Model.Opacity = 1;
        body.Model.ScaleX = 1;
        body.Model.ScaleY = 1;

        double settle;
        switch (layout.Entrance)
        {
            case EntranceStyle.Thread:
            {
                var spring = Spring.WithRatio(170, 0.8 - 0.5 * MathX.Clamp01(layout.Bounce));
                var drop = new SpringAnimation
                {
                    Channel = Channel.Depth, From = startDepth, To = layout.HangingDepth,
                    Spring = spring, Duration = spring.SettlingDuration,
                };
                body.Add("drop", drop, Now);
                settle = Math.Min(drop.Duration, 2.5);
                if (comingFromHidden && layout.Swing > 0.01)
                {
                    var direction = random.Next(2) == 0 ? 1.0 : -1.0;
                    AddSwing(6.5 * layout.Swing * direction);
                }
                break;
            }
            case EntranceStyle.Peek:
            {
                var spring = Spring.WithRatio(220, 0.85 - 0.35 * MathX.Clamp01(layout.Bounce));
                var drop = new SpringAnimation
                {
                    Channel = Channel.Depth, From = startDepth, To = layout.HangingDepth,
                    Spring = spring, Duration = spring.SettlingDuration,
                };
                body.Add("drop", drop, Now);
                settle = Math.Min(drop.Duration, 1.6);
                sticker.Add("peek-tilt", new KeyframeAnimation
                {
                    Channel = Channel.Rotation, Additive = true, Duration = 0.9, Mode = KeyframeMode.Cubic,
                    Values = new[] { 0, MathX.Radians(7), MathX.Radians(-4), 0 },
                    KeyTimes = new[] { 0, 0.35, 0.7, 1 },
                }, Now);
                break;
            }
            default:
            {
                var spring = Spring.WithRatio(260, 0.75 - 0.4 * MathX.Clamp01(layout.Bounce));
                var grow = new SpringAnimation
                {
                    Channel = Channel.Scale, From = comingFromHidden ? 0.2 : startScale, To = 1,
                    Spring = spring, Duration = spring.SettlingDuration,
                };
                body.Add("pop", grow, Now);
                body.Add("pop-fade", new BasicAnimation
                {
                    Channel = Channel.Opacity, From = comingFromHidden ? 0 : startOpacity, To = 1, Duration = 0.14,
                }, Now);
                settle = Math.Min(grow.Duration, 1.4);
                break;
            }
        }

        if (layout.DrawsFakeNotch) FadeNotch(1);
        StartIdleMotion();
        Phase = StagePhase.Dropping;
        Schedule(settle, token, () => Phase = StagePhase.Hanging);
    }

    /// <summary>The calm motion while it hangs: sway, float, breathe and blink.</summary>
    private void StartIdleMotion()
    {
        if (Layout is not { } layout || !layout.Animated) return; // Animation off: it stays still
        var floatAmount = layout.FloatAmount;
        switch (layout.Entrance)
        {
            case EntranceStyle.Thread:
                if (layout.Swing > 0.01)
                {
                    sway.Add("sway", Waves.Wave(Channel.Rotation, MathX.Radians(2.4) * layout.Swing, 4.4), Now);
                }
                if (floatAmount > 0.01) body.Add("bob", Waves.Bob(3 * floatAmount, 1.9), Now);
                break;
            case EntranceStyle.Peek:
                if (floatAmount > 0.01)
                {
                    body.Add("bob", Waves.Bob(3.5 * floatAmount, 2.3), Now);
                    sticker.Add("idle-tilt", Waves.Wave(Channel.Rotation, MathX.Radians(2.2) * floatAmount, 5.2, additive: true), Now);
                }
                break;
            default:
                if (floatAmount > 0.01)
                {
                    body.Add("bob", Waves.Bob(6 * floatAmount, 2.6), Now);
                    sticker.Add("idle-tilt", Waves.Wave(Channel.Rotation, MathX.Radians(3) * floatAmount, 3.6, additive: true), Now);
                }
                break;
        }

        if (layout.IsPhoto)
        {
            // A real face only grows and shrinks evenly: never squashed.
            sticker.Add("breathe", new BasicAnimation
            {
                Channel = Channel.Scale, From = 1, To = 1.02, Duration = 1.6, Autoreverses = true,
                RepeatCount = double.PositiveInfinity, Timing = TimingFunction.EaseInEaseOut,
            }, Now);
        }
        else
        {
            sticker.Add("breatheY", new BasicAnimation
            {
                Channel = Channel.ScaleY, From = 1, To = 1.035, Duration = 1.4, Autoreverses = true,
                RepeatCount = double.PositiveInfinity, Timing = TimingFunction.EaseInEaseOut,
            }, Now);
            sticker.Add("breatheX", new BasicAnimation
            {
                Channel = Channel.ScaleX, From = 1, To = 0.985, Duration = 1.4, Autoreverses = true,
                RepeatCount = double.PositiveInfinity, Timing = TimingFunction.EaseInEaseOut,
            }, Now);
        }
        StartFaceLoop();
    }

    /// <summary>The 11-second blink-and-smile loop (only for characters that have a blink face).</summary>
    public static readonly (int Face, double Starts)[] FaceScript =
    {
        (Faces.Open, 0.0), (Faces.Blink, 3.0), (Faces.Open, 3.14),
        (Faces.Blink, 6.8), (Faces.Open, 6.92), (Faces.Blink, 7.1), (Faces.Open, 7.22),
        (Faces.Happy, 9.2), (Faces.Open, 10.4),
    };

    public const double FaceLoopLength = 11.0;

    private void StartFaceLoop()
    {
        if (Layout is not { Animated: true } || !hasBlink) return;
        var smile = hasHappy ? Faces.Happy : Faces.Open;
        sticker.Add("faces", new KeyframeAnimation
        {
            Channel = Channel.Face,
            Mode = KeyframeMode.Discrete,
            Duration = FaceLoopLength,
            RepeatCount = double.PositiveInfinity,
            Values = FaceScript.Select(step => (double)(step.Face == Faces.Happy ? smile : step.Face)).ToArray(),
            KeyTimes = FaceScript.Select(step => step.Starts / FaceLoopLength).Append(1.0).ToArray(),
        }, Now);
    }

    // MARK: - Reactions

    /// <summary>A happy hop and a smile (you clicked the character).</summary>
    public void Celebrate()
    {
        if (!IsOut || Layout is not { Animated: true } layout) return;
        const double duration = 0.5;
        if (hasHappy)
        {
            sticker.Add("reaction-face", new KeyframeAnimation
            {
                Channel = Channel.Face, Mode = KeyframeMode.Discrete, Duration = duration,
                Values = new double[] { Faces.Happy, Faces.Open }, KeyTimes = new[] { 0, 0.85, 1 },
            }, Now);
        }
        body.Add("reaction-hop", new KeyframeAnimation
        {
            Channel = Channel.Depth, Additive = true, Duration = duration,
            Values = new double[] { 0, -16, 0, -4, 0 },
            KeyTimes = new[] { 0, 0.3, 0.6, 0.8, 1 },
            SegmentTimings = new[] { TimingFunction.EaseOut, TimingFunction.EaseIn, TimingFunction.EaseOut, TimingFunction.EaseIn },
        }, Now);

        var keyTimes = new[] { 0, 0.15, 0.45, 0.75, 1 };
        sticker.Add("reaction-wiggle", new KeyframeAnimation
        {
            Channel = Channel.Rotation, Duration = duration, Mode = KeyframeMode.Cubic, KeyTimes = keyTimes,
            Values = new[] { 0, -0.14, 0.12, -0.06, 0 },
        }, Now);
        if (layout.IsPhoto)
        {
            sticker.Add("reaction-scale", new KeyframeAnimation
            {
                Channel = Channel.Scale, Duration = duration, Mode = KeyframeMode.Cubic, KeyTimes = keyTimes,
                Values = new[] { 1, 0.9, 1.12, 0.97, 1 },
            }, Now);
        }
        else
        {
            sticker.Add("reaction-y", new KeyframeAnimation
            {
                Channel = Channel.ScaleY, Duration = duration, Mode = KeyframeMode.Cubic, KeyTimes = keyTimes,
                Values = new[] { 1, 0.82, 1.14, 0.95, 1 },
            }, Now);
            sticker.Add("reaction-x", new KeyframeAnimation
            {
                Channel = Channel.ScaleX, Duration = duration, Mode = KeyframeMode.Cubic, KeyTimes = keyTimes,
                Values = new[] { 1, 1.14, 0.9, 1.03, 1 },
            }, Now);
        }
    }

    /// <summary>The cursor bumped into the character: a push in the direction it moved.</summary>
    public void Poke(double deltaX)
    {
        if (!IsOut || Layout is not { Animated: true } layout) return;
        var direction = deltaX >= 0 ? 1.0 : -1.0;
        var strength = MathX.Clamp(Math.Abs(deltaX) / 10, 0.4, 1);
        if (layout.Entrance == EntranceStyle.Thread)
        {
            var currentDegrees = Math.Abs(pivot.Presentation(Now).Rotation) * 180 / Math.PI;
            var limitDegrees = layout.MaxSwingAngle * 180 / Math.PI - 4;
            var room = Math.Max(0, limitDegrees - currentDegrees);
            var push = Math.Min(5 * strength * Math.Max(layout.Swing, 0.4), room);
            AddSwing(push * direction);
        }
        else
        {
            var angle = MathX.Radians(9 * strength) * direction;
            sticker.Add("poke-wobble", new KeyframeAnimation
            {
                Channel = Channel.Rotation, Additive = true, Duration = 0.6, Mode = KeyframeMode.Cubic,
                Values = new[] { 0, -angle, angle * 0.6, -angle * 0.25, 0 },
                KeyTimes = new[] { 0, 0.2, 0.5, 0.8, 1 },
            }, Now);
        }
        body.Add("boing", new KeyframeAnimation
        {
            Channel = Channel.Scale, Duration = 0.55,
            Values = new[] { 1, 1.15, 0.93, 1.04, 1 },
            KeyTimes = new[] { 0, 0.2, 0.45, 0.72, 1 },
            SegmentTimings = Enumerable.Repeat(TimingFunction.EaseInEaseOut, 4).ToArray(),
        }, Now);
    }

    private void AddSwing(double degrees)
    {
        if (Math.Abs(degrees) <= 0.2) return;
        swingCount++;
        pivot.Add($"swing-{swingCount}", Waves.Swing(MathX.Radians(degrees)), Now);
    }

    /// <summary>The current swing angle (radians), for tests and hit-testing.</summary>
    public double CurrentSwing => pivot.Presentation(Now).Rotation;

    // MARK: - Going back in

    /// <summary>Climbs back into the notch; <paramref name="completion"/> runs once it's gone.</summary>
    public void Climb(Action completion)
    {
        if (Layout is not { } layout || Phase == StagePhase.Hidden)
        {
            completion();
            return;
        }
        if (Phase == StagePhase.Climbing) return; // already on its way

        var presented = body.Presentation(Now);
        var startDepth = presented.Depth;
        var swingAngle = pivot.Presentation(Now).Rotation;
        var swayAngle = sway.Presentation(Now).Rotation;
        var startScale = presented.ScaleX;
        var startOpacity = presented.Opacity;

        generation++;
        var token = generation;
        CancelScheduled();
        pivot.RemoveAll();
        sway.RemoveAll();
        body.RemoveAll();
        sticker.RemoveAll();
        pivot.Model.Rotation = 0;
        sway.Model.Rotation = 0;
        body.Model.ScaleX = 1;
        body.Model.ScaleY = 1;
        body.Model.Rotation = 0;
        body.Model.Depth = layout.HiddenDepth;

        pivot.Add("straighten", Straighten(swingAngle), Now);
        sway.Add("straighten", Straighten(swayAngle), Now);

        double duration;
        switch (layout.Entrance)
        {
            case EntranceStyle.Thread:
            {
                var distance = Math.Max(startDepth - layout.HiddenDepth, 1);
                duration = Math.Min(Math.Max(0.45 + distance / 420, 0.55), 0.95);
                body.Add("climb", new KeyframeAnimation
                {
                    Channel = Channel.Depth, Duration = duration,
                    Values = new[] { startDepth, startDepth + 6, layout.HiddenDepth },
                    KeyTimes = new[] { 0, 0.18, 1 },
                    SegmentTimings = new[] { TimingFunction.EaseOut, new TimingFunction(0.45, 0, 0.6, 1) },
                }, Now);
                sticker.Add("wiggle", new KeyframeAnimation
                {
                    Channel = Channel.Rotation, Duration = duration, Mode = KeyframeMode.Cubic,
                    Values = new[] { 0, 0.07, -0.07, 0.06, -0.05, 0 },
                    KeyTimes = new[] { 0, 0.2, 0.4, 0.6, 0.8, 1 },
                }, Now);
                if (!layout.IsPhoto)
                {
                    body.Add("stretch", new KeyframeAnimation
                    {
                        Channel = Channel.ScaleY, Duration = duration,
                        Values = new[] { 1, 0.92, 1.1, 1 },
                        KeyTimes = new[] { 0, 0.18, 0.6, 1 },
                    }, Now);
                }
                break;
            }
            case EntranceStyle.Peek:
                duration = 0.38;
                body.Add("climb", new KeyframeAnimation
                {
                    Channel = Channel.Depth, Duration = duration,
                    Values = new[] { startDepth, startDepth + 4, layout.HiddenDepth },
                    KeyTimes = new[] { 0, 0.25, 1 },
                    SegmentTimings = new[] { TimingFunction.EaseOut, TimingFunction.EaseIn },
                }, Now);
                break;
            default:
                duration = 0.26;
                body.Add("pop-shrink", new BasicAnimation
                {
                    Channel = Channel.Scale, From = startScale, To = 0.2, Duration = duration,
                    Timing = TimingFunction.EaseIn, FillForwards = true,
                }, Now);
                body.Add("pop-fade", new BasicAnimation
                {
                    Channel = Channel.Opacity, From = startOpacity, To = 0, Duration = duration,
                    Timing = TimingFunction.EaseIn, FillForwards = true,
                }, Now);
                body.Add("climb", new BasicAnimation
                {
                    Channel = Channel.Depth, From = startDepth, To = startDepth - 10, Duration = duration,
                    Timing = TimingFunction.EaseIn, FillForwards = true,
                }, Now);
                break;
        }

        if (layout.DrawsFakeNotch) FadeNotch(0, delay: duration);
        Phase = StagePhase.Climbing;
        Schedule(duration + 0.05, token, () =>
        {
            body.RemoveAll();
            Phase = StagePhase.Hidden;
            completion();
        });
    }

    private static BasicAnimation Straighten(double angle) => new()
    {
        Channel = Channel.Rotation, From = angle, To = 0, Duration = 0.35, Timing = TimingFunction.EaseOut,
    };

    /// <summary>Tucks the character away at once (no animation).</summary>
    public void HideNow()
    {
        StopEverything();
        if (Layout is not { } layout) return;
        body.Model.Depth = layout.HiddenDepth;
        body.Model.Opacity = 1;
        notch.Model.Opacity = 0;
    }

    /// <summary>Shows the character hanging at once (after the layout changed while it was out).</summary>
    public void ShowHanging()
    {
        if (Layout is not { } layout) return;
        StopEverything();
        body.Model.Depth = layout.HangingDepth;
        body.Model.Opacity = 1;
        if (layout.DrawsFakeNotch) notch.Model.Opacity = 1;
        StartIdleMotion();
        Phase = StagePhase.Hanging;
    }

    private void StopEverything()
    {
        generation++;
        CancelScheduled();
        foreach (var layer in Layers) layer.RemoveAll();
        pivot.Model.Rotation = 0;
        sway.Model.Rotation = 0;
        body.Model.ScaleX = 1;
        body.Model.ScaleY = 1;
        body.Model.Rotation = 0;
        sticker.Model = LayerValues.Identity;
        Phase = StagePhase.Hidden;
    }

    private void FadeNotch(double opacity, double delay = 0)
    {
        var current = notch.Presentation(Now).Opacity;
        notch.Remove("fade");
        notch.Model.Opacity = opacity;
        notch.Add("fade", new BasicAnimation
        {
            Channel = Channel.Opacity, From = current, To = opacity, Duration = 0.25,
            Delay = delay, FillBackwards = delay > 0,
        }, Now);
    }

    // MARK: - Timers on the animation clock

    private void Schedule(double after, int token, Action action) => scheduled.Add((Now + after, token, action));

    private void CancelScheduled() => scheduled.Clear();

    private void RunDue()
    {
        while (true)
        {
            var index = scheduled.FindIndex(entry => entry.Time <= Now);
            if (index < 0) return;
            var (_, token, action) = scheduled[index];
            scheduled.RemoveAt(index);
            if (token == generation) action();
        }
    }
}
