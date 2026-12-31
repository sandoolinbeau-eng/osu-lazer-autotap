using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace OsuAutoTap.IntegrationHost
{
    /// <summary>
    /// Test host that is launched with DOTNET_STARTUP_HOOKS pointing at the built OsuAutoTap.dll and
    /// OSU_AUTOTAP_OSU_DIR pointing at the official osu!lazer 2026.1223.1 application directory.
    ///
    /// The startup hook runs before Main. Main then verifies, using only reflection:
    ///  1. the hook log shows a successful Harmony patch,
    ///  2. Harmony itself reports the postfix on OsuRuleset.CreateDrawableRulesetWith,
    ///  3. invoking CreateDrawableRulesetWith attaches an AutoTapComponent to the returned ruleset's
    ///     Overlays container, and
    ///  4. passing the built-in Relax mod makes the postfix stand down.
    /// </summary>
    internal static class Program
    {
        private static int failures;

        private static int Main(string[] args)
        {
            string hookDir = Path.GetFullPath(args.Length > 0 ? args[0] : "hook");
            string logPath = Path.Combine(hookDir, "OsuAutoTap.log");

            Console.WriteLine($"hookDir: {hookDir}");
            Console.WriteLine($"DOTNET_STARTUP_HOOKS: {Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS")}");
            Console.WriteLine($"OSU_AUTOTAP_OSU_DIR: {Environment.GetEnvironmentVariable("OSU_AUTOTAP_OSU_DIR")}");

            if (!File.Exists(logPath))
            {
                fail($"hook log not found at {logPath} (did the startup hook run?)");
                return 1;
            }

            string log = File.ReadAllText(logPath);
            Console.WriteLine("---- hook log after startup ----");
            Console.WriteLine(log.Trim());
            Console.WriteLine("--------------------------------");

            expect(log.Contains("Patched osu.Game.Rulesets.Osu.OsuRuleset.CreateDrawableRulesetWith"), "hook log reports a successful patch");
            expect(!log.Contains("[ERROR]"), "hook log contains no ERROR entries after startup");

            Assembly? harmonyAssembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(a => a.GetName().Name == "0Harmony")
                                        ?? tryLoad(hookDir, "0Harmony");

            if (harmonyAssembly == null)
            {
                fail("0Harmony assembly not loaded");
                return 1;
            }

            Type? harmonyType = harmonyAssembly.GetType("HarmonyLib.Harmony");
            MethodInfo? getAllPatched = harmonyType?.GetMethod("GetAllPatchedMethods", BindingFlags.Public | BindingFlags.Static);

            if (harmonyType == null || getAllPatched == null)
            {
                fail("could not reflect HarmonyLib.Harmony.GetAllPatchedMethods");
                return 1;
            }

            var patched = ((IEnumerable)getAllPatched.Invoke(null, null)!).Cast<MethodBase>().ToList();
            foreach (MethodBase m in patched)
                Console.WriteLine($"Harmony patched method: {m.DeclaringType?.FullName}.{m.Name}");

            MethodBase? target = patched.FirstOrDefault(m =>
                m.DeclaringType?.FullName == "osu.Game.Rulesets.Osu.OsuRuleset" && m.Name == "CreateDrawableRulesetWith");

            expect(target != null, "Harmony reports OsuRuleset.CreateDrawableRulesetWith as patched");

            if (target != null)
            {
                MethodInfo? getPatchInfo = harmonyType.GetMethod("GetPatchInfo", new[] { typeof(MethodBase) });
                object? patchInfo = getPatchInfo?.Invoke(null, new object[] { target });

                // Harmony 2.4.x returns a Patches object with a public Postfixes field (older versions:
                // PatchInfo with a postfixes field). Accept both spellings.
                var postfixes = patchInfo == null
                    ? null
                    : (readMember(patchInfo, "Postfixes") ?? readMember(patchInfo, "postfixes")) as ICollection;

                if (postfixes == null)
                {
                    fail("could not read PatchInfo postfixes");
                }
                else
                {
                    expect(postfixes.Count == 1, $"exactly one postfix installed (found {postfixes.Count})");

                    foreach (object patch in postfixes)
                    {
                        object? owner = readMember(patch, "owner") ?? readMember(patch, "Owner");
                        Console.WriteLine($"Postfix owner: {owner}");
                        expect(owner as string == "osuautotap.local", "postfix owner is osuautotap.local");
                    }
                }
            }

            Assembly? rulesetAssembly = getLoaded("osu.Game.Rulesets.Osu") ?? tryLoad(osuDir(), "osu.Game.Rulesets.Osu");
            Assembly? gameAssembly = getLoaded("osu.Game") ?? tryLoad(osuDir(), "osu.Game");

            if (rulesetAssembly == null || gameAssembly == null)
            {
                fail("could not load osu.Game / osu.Game.Rulesets.Osu for the deep check");
                return finish();
            }

            deepChecks(rulesetAssembly, gameAssembly);

            // Re-read the log to verify the attachment path logged what we expect.
            log = File.ReadAllText(logPath);
            Console.WriteLine("---- hook log after deep checks ----");
            Console.WriteLine(log.Trim());
            Console.WriteLine("------------------------------------");
            expect(!log.Contains("[ERROR]"), "hook log contains no ERROR entries after deep checks");
            expect(log.Contains("AutoTap component attached to DrawableOsuRuleset."), "hook log reports component attachment");
            expect(log.Contains("built-in automation mod 'RX' (OsuModRelax)"), "hook log reports standing down for built-in Relax");
            expect(log.Contains("(OsuModAutoplay) is active"), "hook log reports standing down for built-in Autoplay");
            expect(log.Contains("(OsuModAutopilot) is active"), "hook log reports standing down for built-in Autopilot");

            return finish();
        }

        private static void deepChecks(Assembly rulesetAssembly, Assembly gameAssembly)
        {
            try
            {
                Type osuRulesetType = rulesetAssembly.GetType("osu.Game.Rulesets.Osu.OsuRuleset", throwOnError: true)!;
                Type osuHitObjectType = rulesetAssembly.GetType("osu.Game.Rulesets.Osu.Objects.OsuHitObject", throwOnError: true)!;
                Type modType = gameAssembly.GetType("osu.Game.Rulesets.Mods.Mod", throwOnError: true)!;
                Type beatmapInterface = gameAssembly.GetType("osu.Game.Beatmaps.IBeatmap", throwOnError: true)!;
                Type beatmapOpenType = gameAssembly.GetType("osu.Game.Beatmaps.Beatmap`1", throwOnError: true)!;
                Type beatmapType = beatmapOpenType.MakeGenericType(osuHitObjectType);

                object osuRuleset = Activator.CreateInstance(osuRulesetType)!;
                object beatmap = Activator.CreateInstance(beatmapType)!;

                MethodInfo create = osuRulesetType.GetMethod(
                    "CreateDrawableRulesetWith",
                    new[] { beatmapInterface, typeof(IReadOnlyList<>).MakeGenericType(modType) })!;

                // 1) Standard play (no mods): our component must be attached.
                object drawableRuleset = create.Invoke(osuRuleset, new object?[] { beatmap, null })!;
                Console.WriteLine($"CreateDrawableRulesetWith returned: {drawableRuleset.GetType().FullName}");

                List<Type> standardChildren = getOverlayChildTypes(drawableRuleset, gameAssembly);
                Console.WriteLine("Overlays children (no mods): " + string.Join(", ", standardChildren.Select(t => t.FullName)));
                expect(standardChildren.Any(t => t.FullName == "OsuAutoTap.AutoTapComponent"), "AutoTapComponent attached for standard play");

                // 2) Built-in automation mods (Relax / Autoplay / Autopilot): postfix must stand down.
                Type listType = typeof(List<>).MakeGenericType(modType);

                foreach (string modTypeName in new[]
                         {
                             "osu.Game.Rulesets.Osu.Mods.OsuModRelax",
                             "osu.Game.Rulesets.Osu.Mods.OsuModAutoplay",
                             "osu.Game.Rulesets.Osu.Mods.OsuModAutopilot",
                         })
                {
                    Type modTypeToAdd = rulesetAssembly.GetType(modTypeName, throwOnError: true)!;
                    object modInstance = Activator.CreateInstance(modTypeToAdd)!;
                    var mods = (IList)Activator.CreateInstance(listType)!;
                    mods.Add(modInstance);

                    object modRuleset = create.Invoke(osuRuleset, new object?[] { beatmap, mods })!;
                    List<Type> children = getOverlayChildTypes(modRuleset, gameAssembly);
                    string shortName = modTypeName.Substring(modTypeName.LastIndexOf('.') + 1);
                    Console.WriteLine($"Overlays children (built-in {shortName}): " + string.Join(", ", children.Select(t => t.FullName)));
                    expect(children.All(t => t.FullName != "OsuAutoTap.AutoTapComponent"),
                        $"AutoTapComponent NOT attached when built-in {shortName} is selected");
                }
            }
            catch (TargetInvocationException e)
            {
                fail("deep check invocation threw: " + (e.InnerException ?? e));
            }
            catch (Exception e)
            {
                fail("deep check failed: " + e);
            }
        }

        private static List<Type> getOverlayChildTypes(object drawableRuleset, Assembly gameAssembly)
        {
            Type drawableRulesetBase = gameAssembly.GetType("osu.Game.Rulesets.UI.DrawableRuleset", throwOnError: true)!;
            PropertyInfo overlaysProp = drawableRulesetBase.GetProperty("Overlays", BindingFlags.Public | BindingFlags.Instance)
                                        ?? throw new MissingMemberException("DrawableRuleset.Overlays not found");

            object overlays = overlaysProp.GetValue(drawableRuleset)!;
            PropertyInfo? childrenProp = findProperty(overlays.GetType(), "Children");
            var children = childrenProp?.GetValue(overlays) as IEnumerable;
            var result = new List<Type>();

            if (children != null)
            {
                foreach (object child in children)
                    result.Add(child.GetType());
            }

            return result;
        }

        private static object? readMember(object instance, string name)
        {
            Type type = instance.GetType();
            FieldInfo? field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null)
                return field.GetValue(instance);

            PropertyInfo? property = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            return property?.GetValue(instance);
        }

        private static PropertyInfo? findProperty(Type type, string name)
        {
            for (Type? t = type; t != null; t = t.BaseType)
            {
                PropertyInfo? p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (p != null)
                    return p;
            }

            return null;
        }

        private static Assembly? getLoaded(string simpleName)
            => AssemblyLoadContext.Default.Assemblies.FirstOrDefault(a => a.GetName().Name == simpleName);

        private static Assembly? tryLoad(string dir, string simpleName)
        {
            string path = Path.Combine(dir, simpleName + ".dll");
            return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
        }

        private static string osuDir()
        {
            string? env = Environment.GetEnvironmentVariable("OSU_AUTOTAP_OSU_DIR");
            if (!string.IsNullOrWhiteSpace(env))
                return env!;

            return AppContext.BaseDirectory;
        }

        private static void expect(bool condition, string what)
        {
            if (condition)
            {
                Console.WriteLine($"OK    {what}");
            }
            else
            {
                fail(what);
            }
        }

        private static void fail(string what)
        {
            failures++;
            Console.WriteLine($"FAIL  {what}");
        }

        private static int finish()
        {
            Console.WriteLine(failures == 0 ? "INTEGRATION RESULT: PASS" : $"INTEGRATION RESULT: FAIL ({failures})");
            return failures == 0 ? 0 : 1;
        }
    }
}
