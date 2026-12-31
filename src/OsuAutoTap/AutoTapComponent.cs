using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Objects.Drawables;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Screens.Play;
using osuTK.Input;

namespace OsuAutoTap
{
    /// <summary>
    /// Thin adapter between the live osu! standard gameplay hierarchy and <see cref="AutoTapEngine"/>.
    ///
    /// It is attached to DrawableOsuRuleset.Overlays for every DrawableOsuRuleset created through
    /// OsuRuleset.CreateDrawableRulesetWith. It only activates when it is loaded inside a live Player
    /// session (never inside the editor, replay playback or spectator playback), and only while the
    /// user has not disabled it via the toggle key.
    /// </summary>
    public partial class AutoTapComponent : Component
    {
        private readonly DrawableOsuRuleset ruleset;
        private readonly OsuPlayfield playfield;
        private readonly OsuInputManager inputManager;
        private readonly AutoTapConfig config;
        private readonly AutoTapEngine engine;
        private readonly string hookDirectory;

        private readonly List<AutoTapObjectSnapshot> snapshots = new List<AutoTapObjectSnapshot>();
        private readonly List<AutoTapTransition> transitions = new List<AutoTapTransition>();

        [Resolved(canBeNull: true)]
        private INotificationOverlay? notificationOverlay { get; set; }

        private bool loaded;
        private bool disposed;
        private bool faulted;
        private bool isGameplaySession;

        private Key toggleKey = Key.F8;
        private bool wasToggleKeyDown;
        private bool toggleKeyParsed;

        private bool originalAllowGameplayInputs = true;
        private bool appliedAllowGameplayInputs = true;

        private bool engineWasActive;
        private bool loggedReplayStandDown;
        private bool initialNotificationShown;

        public AutoTapComponent(DrawableOsuRuleset ruleset, AutoTapConfig config, AutoTapEngine engine, string hookDirectory)
        {
            this.ruleset = ruleset;
            this.playfield = ruleset.Playfield;
            this.inputManager = ruleset.KeyBindingInputManager;
            this.config = config;
            this.engine = engine;
            this.hookDirectory = hookDirectory;

            RelativeSizeAxes = Axes.Both;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            loaded = true;
            originalAllowGameplayInputs = inputManager.AllowGameplayInputs;
            appliedAllowGameplayInputs = originalAllowGameplayInputs;

            parseToggleKey();

            // Only operate inside a real play session. Editor composers construct their own ruleset type
            // (never reaching our patch), but guard against any other CreateDrawableRulesetWith callers too.
            isGameplaySession = this.FindClosestParent<Player>() != null
                                && this.FindClosestParent<ReplayPlayer>() == null
                                && this.FindClosestParent<SpectatorPlayer>() == null;

            if (!isGameplaySession)
            {
                HookLog.Info("AutoTap component loaded outside a live player session; standing down.");
                return;
            }

            HookLog.Info($"AutoTap session loaded: enabled={config.Enabled}, toggle_key={toggleKey}, perfect_timing={config.PerfectTiming}, auto_spin={config.AutoSpin}.");

            // If the session starts disabled there is nothing to announce at the first active frame;
            // the user will get a single notification when they toggle it on.
            if (!config.Enabled)
                initialNotificationShown = true;
        }

        protected override void Update()
        {
            base.Update();

            if (!loaded || disposed || faulted || !isGameplaySession)
                return;

            try
            {
                updateSession();
            }
            catch (Exception e)
            {
                faulted = true;
                HookLog.Error("AutoTap update failed; disabling AutoTap for this play.", e);
                try
                {
                    safeReleaseEverything();
                }
                catch
                {
                    // ignore
                }
            }
        }

        private void updateSession()
        {
            // Runtime toggle hotkey. Polled from the input manager state so it works regardless of bindings.
            bool toggleDown = inputManager.CurrentState.Keyboard.Keys.IsPressed(toggleKey);

            if (toggleDown && !wasToggleKeyDown)
                handleToggle();

            wasToggleKeyDown = toggleDown;

            bool hasReplay = ruleset.HasReplayLoaded.Value;
            bool paused = ruleset.IsPaused.Value;

            // Block the user's own gameplay clicks whenever AutoTap is armed for this play.
            setGameplayInputsAllowed(!(config.Enabled && !hasReplay));

            bool active = config.Enabled && !hasReplay && !paused;

            if (!active)
            {
                if (hasReplay && !loggedReplayStandDown)
                {
                    loggedReplayStandDown = true;
                    HookLog.Info("Replay or autoplay playback detected; AutoTap standing down for this play.");
                }
                else if (!hasReplay)
                {
                    loggedReplayStandDown = false;
                }

                if (engineWasActive || engine.IsDown)
                {
                    transitions.Clear();
                    engine.Reset(transitions);
                    applyTransitions();
                }

                engineWasActive = false;
                return;
            }

            loggedReplayStandDown = false;

            updateEngine();
            engineWasActive = true;

            if (config.AutoSpin)
                performAutoSpin();

            if (!initialNotificationShown)
            {
                initialNotificationShown = true;
                HookLog.Info("AutoTap active.");
                if (config.ShowNotifications)
                    notify($"AutoTap active ({toggleKey} to toggle). Aim as usual; clicks are automatic.");
            }
        }

        private void parseToggleKey()
        {
            if (toggleKeyParsed)
                return;

            toggleKeyParsed = true;

            if (Enum.TryParse(config.ToggleKey, ignoreCase: true, out Key parsed)
                && Enum.IsDefined(typeof(Key), parsed)
                && parsed != Key.Unknown)
            {
                toggleKey = parsed;
            }
            else
            {
                toggleKey = Key.F8;
                HookLog.Warn($"Invalid toggle_key '{config.ToggleKey}' in config.ini; using F8.");
            }
        }

        private void handleToggle()
        {
            config.Enabled = !config.Enabled;
            initialNotificationShown = true;
            HookLog.Info($"AutoTap toggled {(config.Enabled ? "ON" : "OFF")} with {toggleKey}.");

            transitions.Clear();
            engine.Reset(transitions);
            applyTransitions();

            if (!config.TrySave(AutoTapConfig.DefaultPath(hookDirectory), out string? error) && error != null)
                HookLog.Warn("Could not persist config.ini: " + error);

            if (config.ShowNotifications)
                notify($"AutoTap {(config.Enabled ? "ON" : "OFF")}");
        }

        private void setGameplayInputsAllowed(bool allowed)
        {
            bool desired = allowed ? originalAllowGameplayInputs : false;

            if (appliedAllowGameplayInputs == desired)
                return;

            try
            {
                inputManager.AllowGameplayInputs = desired;
                appliedAllowGameplayInputs = desired;
                HookLog.Info(desired
                    ? "User gameplay clicks restored (AllowGameplayInputs=true)."
                    : "User gameplay clicks blocked while AutoTap is active (AllowGameplayInputs=false).");
            }
            catch (Exception e)
            {
                appliedAllowGameplayInputs = desired;
                HookLog.Error($"Failed to set AllowGameplayInputs={desired}.", e);
            }
        }

        private void updateEngine()
        {
            double time = playfield.Clock.CurrentTime;

            snapshots.Clear();

            foreach (DrawableHitObject drawable in playfield.HitObjectContainer.AliveObjects)
            {
                switch (drawable)
                {
                    case DrawableHitCircle circle:
                        snapshots.Add(new AutoTapObjectSnapshot(
                            Kind: AutoTapObjectKind.HitCircle,
                            StartTime: circle.HitObject.StartTime,
                            HasDuration: false,
                            EndTime: circle.HitObject.StartTime,
                            IsHit: circle.IsHit,
                            HeadHit: circle.IsHit,
                            HeadHovered: circle.HitArea.IsHovered,
                            HeadCanBeHit: circle.HitObject.HitWindows.CanBeHit(time - circle.HitObject.StartTime),
                            HoldActive: false));
                        break;

                    case DrawableSlider slider:
                        snapshots.Add(new AutoTapObjectSnapshot(
                            Kind: AutoTapObjectKind.Slider,
                            StartTime: slider.HitObject.StartTime,
                            HasDuration: true,
                            EndTime: slider.HitObject.EndTime,
                            IsHit: slider.IsHit,
                            HeadHit: slider.HeadCircle.IsHit,
                            HeadHovered: slider.HeadCircle.HitArea.IsHovered,
                            HeadCanBeHit: slider.HeadCircle.HitObject.HitWindows.CanBeHit(time - slider.HeadCircle.HitObject.StartTime),
                            HoldActive: slider.SliderInputManager.IsMouseInFollowArea(slider.Tracking.Value)));
                        break;

                    case DrawableSpinner spinner:
                        snapshots.Add(new AutoTapObjectSnapshot(
                            Kind: AutoTapObjectKind.Spinner,
                            StartTime: spinner.HitObject.StartTime,
                            HasDuration: true,
                            EndTime: spinner.HitObject.EndTime,
                            IsHit: spinner.IsHit,
                            HeadHit: false,
                            HeadHovered: false,
                            HeadCanBeHit: false,
                            HoldActive: spinner.HitObject.SpinsRequired > 0));
                        break;
                }
            }

            engine.Update(time, snapshots, transitions);
            applyTransitions();
        }

        private void applyTransitions()
        {
            for (int i = 0; i < transitions.Count; i++)
            {
                AutoTapTransition transition = transitions[i];
                OsuAction action = transition.Button == AutoTapButton.Left ? OsuAction.LeftButton : OsuAction.RightButton;

                try
                {
                    if (transition.Pressed)
                        inputManager.KeyBindingContainer.TriggerPressed(action);
                    else
                        inputManager.KeyBindingContainer.TriggerReleased(action);
                }
                catch (Exception e)
                {
                    HookLog.Error($"Failed to {(transition.Pressed ? "trigger press" : "trigger release")} for {action}.", e);
                }
            }
        }

        private void performAutoSpin()
        {
            if (!engine.IsDown)
                return;

            // Mirrors the built-in Spun Out mod's rotation maths: complete exactly SpinsRequired rotations
            // (plus 1% margin) evenly across the spinner's duration, using wall-clock elapsed time so
            // playback rate adjustments (DT/HT) do not under- or over-spin.
            foreach (DrawableHitObject drawable in playfield.HitObjectContainer.AliveObjects)
            {
                if (drawable is not DrawableSpinner spinner)
                    continue;

                if (spinner.Result.HasResult || !spinner.RotationTracker.IsSpinnableTime)
                    continue;

                if (Math.Abs(spinner.Clock.Rate) < 0.01)
                    continue;

                double duration = spinner.HitObject.Duration;
                if (duration <= 0)
                    continue;

                double rateIndependentElapsedTime = spinner.Clock.ElapsedFrameTime / spinner.Clock.Rate;
                if (rateIndependentElapsedTime <= 0)
                    continue;

                float rotationSpeed = (float)(1.01 * spinner.HitObject.SpinsRequired / duration);
                float delta = float.RadiansToDegrees((float)(rateIndependentElapsedTime * rotationSpeed * Math.PI * 2.0));

                if (float.IsNaN(delta) || float.IsInfinity(delta) || delta <= 0f)
                    continue;

                // SpinnerRotationTracker.AddRotation guards |delta| <= 180 degrees. Split large frame
                // hitches into safe chunks instead of dropping rotation.
                while (delta > 170f)
                {
                    spinner.RotationTracker.AddRotation(170f);
                    delta -= 170f;
                }

                if (delta > 0f)
                    spinner.RotationTracker.AddRotation(delta);
            }
        }

        private void notify(string message)
        {
            if (notificationOverlay == null)
                return;

            try
            {
                Schedule(() =>
                {
                    try
                    {
                        notificationOverlay?.Post(new SimpleNotification { Text = message });
                    }
                    catch
                    {
                        // notifications are cosmetic
                    }
                });
            }
            catch
            {
                // notifications are cosmetic
            }
        }

        private void safeReleaseEverything()
        {
            transitions.Clear();
            engine.Reset(transitions);
            applyTransitions();

            if (isGameplaySession && appliedAllowGameplayInputs != originalAllowGameplayInputs)
            {
                inputManager.AllowGameplayInputs = originalAllowGameplayInputs;
                appliedAllowGameplayInputs = originalAllowGameplayInputs;
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (!disposed)
            {
                disposed = true;

                if (isGameplaySession)
                {
                    try
                    {
                        safeReleaseEverything();
                    }
                    catch (Exception e)
                    {
                        HookLog.Error("AutoTap cleanup on dispose failed.", e);
                    }

                    HookLog.Info("AutoTap component disposed.");
                }
            }

            base.Dispose(isDisposing);
        }
    }
}
