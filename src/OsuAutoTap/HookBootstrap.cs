using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Osu;

namespace OsuAutoTap
{
    internal static class Bootstrap
    {
        public const string HarmonyId = "osuautotap.local";
        public const string TargetOsuVersion = "2026.1223.1";

        /// <summary>
        /// Loads osu! assemblies, installs the Harmony patch and logs the outcome. Any failure is
        /// swallowed (and logged) so osu! always starts normally even if a game update breaks the hook.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Run(string hookDirectory)
        {
            HookLog.Initialize(hookDirectory);
            HookLog.Info($"OsuAutoTap hook initializing. hookDir='{hookDirectory}', osuDir='{StartupHook.OsuDirectory}'.");

            try
            {
                Assembly rulesetAssembly = typeof(OsuRuleset).Assembly;
                string version = rulesetAssembly.GetName().Version?.ToString() ?? "unknown";

                if (!version.StartsWith(TargetOsuVersion, StringComparison.Ordinal))
                {
                    HookLog.Warn($"Hook was built for osu!lazer {TargetOsuVersion} but found osu.Game.Rulesets.Osu {version}. Attempting to patch anyway.");
                }

                MethodInfo? target = AccessTools.Method(
                    typeof(OsuRuleset),
                    nameof(OsuRuleset.CreateDrawableRulesetWith),
                    new[] { typeof(IBeatmap), typeof(IReadOnlyList<Mod>) });

                if (target == null)
                    throw new MissingMethodException("OsuRuleset.CreateDrawableRulesetWith(IBeatmap, IReadOnlyList<Mod>) was not found.");

                var harmony = new Harmony(HarmonyId);
                harmony.Patch(
                    target,
                    postfix: new HarmonyMethod(typeof(CreateDrawableRulesetPatch), nameof(CreateDrawableRulesetPatch.Postfix)));

                HookLog.Info($"Patched {target.DeclaringType?.FullName}.{target.Name} (osu.Game.Rulesets.Osu {version}); waiting for gameplay.");
            }
            catch (Exception e)
            {
                HookLog.Error("Failed to install AutoTap patch; osu! will keep running unmodified.", e);
            }
        }
    }
}
