using System;
using System.Collections.Generic;
using HarmonyLib;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu.Mods;
using osu.Game.Rulesets.Osu.UI;
using osu.Game.Rulesets.UI;

namespace OsuAutoTap
{
    /// <summary>
    /// Postfix for OsuRuleset.CreateDrawableRulesetWith. Attaches an <see cref="AutoTapComponent"/> to
    /// the gameplay ruleset's public Overlays container (the same place built-in mods add overlays).
    /// </summary>
    internal static class CreateDrawableRulesetPatch
    {
        [HarmonyPostfix]
        internal static void Postfix(DrawableRuleset __result, IReadOnlyList<Mod>? mods)
        {
            try
            {
                if (__result is not DrawableOsuRuleset osuRuleset)
                    return;

                if (mods != null)
                {
                    for (int i = 0; i < mods.Count; i++)
                    {
                        Mod mod = mods[i];

                        // Stand down when lazer itself is already automating inputs, to avoid double
                        // clicking or interfering with replay/autoplay playback and cursor automation.
                        if (mod is ModRelax || mod is ModAutoplay || mod is OsuModAutopilot)
                        {
                            HookLog.Info($"AutoTap not attached: built-in automation mod '{mod.Acronym}' ({mod.GetType().Name}) is active.");
                            return;
                        }
                    }
                }

                string hookDirectory = StartupHookLocation();
                AutoTapConfig config = AutoTapConfig.Load(AutoTapConfig.DefaultPath(hookDirectory), out string? configError);

                if (configError != null)
                    HookLog.Warn("Config loaded with issues: " + configError);

                var engine = new AutoTapEngine(config.PerfectTiming);
                var component = new AutoTapComponent(osuRuleset, config, engine, hookDirectory);
                osuRuleset.Overlays.Add(component);

                HookLog.Info("AutoTap component attached to DrawableOsuRuleset.");
            }
            catch (Exception e)
            {
                HookLog.Error("Failed to attach AutoTap component; continuing without it.", e);
            }
        }

        private static string StartupHookLocation()
        {
            try
            {
                string? location = typeof(CreateDrawableRulesetPatch).Assembly.Location;
                if (!string.IsNullOrEmpty(location))
                    return System.IO.Path.GetDirectoryName(location) ?? AppContext.BaseDirectory;
            }
            catch
            {
                // ignore
            }

            return AppContext.BaseDirectory;
        }
    }
}
