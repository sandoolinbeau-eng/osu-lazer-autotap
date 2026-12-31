using System;
using System.Collections.Generic;

namespace OsuAutoTap
{
    public enum AutoTapObjectKind
    {
        HitCircle,
        Slider,
        Spinner,
    }

    public enum AutoTapButton
    {
        Left,
        Right,
    }

    /// <summary>
    /// A per-frame snapshot of one alive osu!standard hit object, reduced to the pieces of state the
    /// auto-tap state machine needs. Built by <see cref="AutoTapComponent"/> from live drawables and by
    /// unit tests from plain values.
    /// </summary>
    public readonly record struct AutoTapObjectSnapshot(
        AutoTapObjectKind Kind,
        double StartTime,
        bool HasDuration,
        double EndTime,
        bool IsHit,
        bool HeadHit,
        bool HeadHovered,
        bool HeadCanBeHit,
        bool HoldActive);

    public readonly record struct AutoTapTransition(bool Pressed, AutoTapButton Button);

    /// <summary>
    /// Pure auto-tap state machine. Mirrors the click logic of osu!lazer's built-in Relax mod
    /// (OsuModRelax.Update) so timing matches what lazer itself considers a perfect auto-click, but
    /// without requiring the Relax mod to be selected.
    ///
    /// Behaviour:
    ///  - Objects are visited in StartTime order; processing stops until time reaches StartTime - 12ms.
    ///  - Circles and slider heads are clicked when the cursor hovers them and the hit window is open
    ///    (or, with PerfectTiming, exactly when crossing StartTime).
    ///  - Sliders and spinners are held while the caller reports HoldActive.
    ///  - Buttons alternate between Right and Left on each new press (first press is Right), matching
    ///    Relax's wasLeft toggle.
    ///  - A press is always released before another press is issued, and is held at least until
    ///    50ms after the last state change unless a new hit forces an early release/re-press.
    /// </summary>
    public sealed class AutoTapEngine
    {
        /// <summary>How early before an object's start time it becomes eligible (Relax's RELAX_LENIENCY).</summary>
        public const double RelaxLeniency = 12d;

        /// <summary>Minimum hold duration after a state change (AutoGenerator.KEY_UP_DELAY).</summary>
        public const double KeyUpDelay = 50d;

        public bool PerfectTiming { get; set; }

        public bool IsDown { get; private set; }

        public AutoTapButton? DownButton { get; private set; }

        public AutoTapButton? LastPressedButton { get; private set; }

        private bool wasLeft;
        private double lastStateChangeTime;
        private double lastProcessTime;
        private bool hasProcessed;

        public AutoTapEngine(bool perfectTiming = false)
        {
            PerfectTiming = perfectTiming;
        }

        /// <summary>
        /// Releases any held button (emitting the release transition) and clears all state.
        /// </summary>
        public void Reset(List<AutoTapTransition> transitions)
        {
            ArgumentNullException.ThrowIfNull(transitions);

            transitions.Clear();

            if (IsDown && DownButton is AutoTapButton button)
                transitions.Add(new AutoTapTransition(false, button));

            IsDown = false;
            DownButton = null;
            wasLeft = false;
            lastStateChangeTime = 0;
            lastProcessTime = 0;
            hasProcessed = false;
        }

        /// <summary>
        /// Advances the state machine to <paramref name="time"/> given the alive objects in StartTime order.
        /// Fills <paramref name="transitions"/> with the press/release operations to apply (in order).
        /// </summary>
        public void Update(double time, IReadOnlyList<AutoTapObjectSnapshot> objects, List<AutoTapTransition> transitions)
        {
            ArgumentNullException.ThrowIfNull(objects);
            ArgumentNullException.ThrowIfNull(transitions);

            transitions.Clear();

            bool requiresHold = false;
            bool requiresHit = false;

            // On the very first tick after creation/reset, treat the previous time as "now" so PerfectTiming
            // cannot fire for objects whose start time was crossed while auto-tap was not running.
            double previousTime = hasProcessed ? lastProcessTime : time;

            for (int i = 0; i < objects.Count; i++)
            {
                AutoTapObjectSnapshot h = objects[i];

                // Not yet close enough to the object.
                if (time < h.StartTime - RelaxLeniency)
                    break;

                // Already hit or beyond the hittable end time.
                if (h.IsHit || (h.HasDuration && time > h.EndTime))
                    continue;

                switch (h.Kind)
                {
                    case AutoTapObjectKind.HitCircle:
                        handleHitCircle(h);
                        break;

                    case AutoTapObjectKind.Slider:
                        // Handles cases like "2B" beatmaps, where sliders may be overlapping and holding is not enough.
                        if (!h.HeadHit)
                            handleHitCircle(h);

                        requiresHold |= PerfectTiming || h.HoldActive;
                        break;

                    case AutoTapObjectKind.Spinner:
                        requiresHold |= h.HoldActive;
                        break;
                }
            }

            if (requiresHit)
            {
                changeState(false, time, transitions);
                changeState(true, time, transitions);
            }

            if (requiresHold)
                changeState(true, time, transitions);
            else if (IsDown && time - lastStateChangeTime > KeyUpDelay)
                changeState(false, time, transitions);

            lastProcessTime = time;
            hasProcessed = true;

            void handleHitCircle(AutoTapObjectSnapshot circle)
            {
                if (PerfectTiming)
                {
                    // Trigger a click only when crossing the start time.
                    requiresHit |= previousTime < circle.StartTime && time >= circle.StartTime;
                }
                else
                {
                    // Wait until the cursor is hovering over the circle before clicking.
                    if (!circle.HeadHovered)
                        return;

                    requiresHit |= circle.HeadCanBeHit;
                }
            }

            void changeState(bool down, double now, List<AutoTapTransition> output)
            {
                if (IsDown == down)
                    return;

                IsDown = down;
                lastStateChangeTime = now;

                if (down)
                {
                    // Relax parity: wasLeft starts false, so the first press is RightButton and then alternates.
                    AutoTapButton button = wasLeft ? AutoTapButton.Left : AutoTapButton.Right;
                    DownButton = button;
                    LastPressedButton = button;
                    wasLeft = !wasLeft;
                    output.Add(new AutoTapTransition(true, button));
                }
                else
                {
                    if (DownButton is AutoTapButton released)
                        output.Add(new AutoTapTransition(false, released));

                    DownButton = null;
                }
            }
        }
    }
}
