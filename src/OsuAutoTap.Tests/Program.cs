using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OsuAutoTap.Tests
{
    internal static class Program
    {
        private static int passed;
        private static int failed;

        private static int Main()
        {
            // ---- AutoTapEngine tests ----
            run("leniency: waits until 12ms before start time", testLeniency);
            run("hover: requires cursor over the hit receptor", testHoverRequired);
            run("hit window: ignores circle once hit window has closed", testHitWindowClosed);
            run("press: held 50ms after last state change, then released", testHoldAndRelease);
            run("alternation: Right, Left, Right across circles", testAlternation);
            run("re-press: releases and alternates when another hit is required while down", testRepressWhileDown);
            run("slider: head click then continuous hold through follow area", testSliderHeadThenHold);
            run("slider: late hold starts and stops with follow area", testSliderLateHold);
            run("slider: entering follow area before head is hit still clicks head", testSliderHeadWhileHolding);
            run("spinner: holds while SpinsRequired > 0 and releases after end", testSpinnerHold);
            run("spinner: does not press when SpinsRequired == 0", testSpinnerNoHold);
            run("circle: late hover within window still presses (no duration)", testCircleLateWithinWindow);
            run("circle: late hover after window does not press", testCircleLateAfterWindow);
            run("perfect timing: clicks crossing start time without hover", testPerfectTimingCrossing);
            run("perfect timing: does not fire for starts crossed while idle", testPerfectTimingFirstTick);
            run("perfect timing: combo with hold release", testPerfectTimingHoldRelease);
            run("multiple circles: one press cycle per tick", testMultipleCirclesOneCycle);
            run("overlapping circles: re-presses every tick until hit", testUnhitCircleRepresses);
            run("reset: releases held button and restores initial alternation", testReset);
            run("ordering: breaks at first object outside leniency", testSortedBreak);
            run("no objects: nothing happens", testNoObjects);
            run("slider: PerfectTiming forces hold even outside follow area", testSliderPerfectTimingHold);
            run("hit objects beyond end time are skipped", testBeyondEndTime);

            // ---- AutoTapConfig tests ----
            run("config: defaults when file missing", testConfigDefaults);
            run("config: parses values, comments and aliases", testConfigParsing);
            run("config: invalid values fall back and report errors", testConfigInvalid);
            run("config: save roundtrip", testConfigSaveRoundtrip);

            Console.WriteLine();
            Console.WriteLine($"Tests: {passed + failed} total, {passed} passed, {failed} failed.");

            return failed == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ engine helpers

        private static AutoTapObjectSnapshot Circle(double start, bool hit = false, bool hovered = false, bool canHit = false)
            => new AutoTapObjectSnapshot(
                Kind: AutoTapObjectKind.HitCircle,
                StartTime: start,
                HasDuration: false,
                EndTime: start,
                IsHit: hit,
                HeadHit: hit,
                HeadHovered: hovered,
                HeadCanBeHit: canHit,
                HoldActive: false);

        private static AutoTapObjectSnapshot Slider(double start, double end, bool isHit = false, bool headHit = false, bool headHovered = false, bool headCanBeHit = false, bool hold = false)
            => new AutoTapObjectSnapshot(
                Kind: AutoTapObjectKind.Slider,
                StartTime: start,
                HasDuration: true,
                EndTime: end,
                IsHit: isHit,
                HeadHit: headHit,
                HeadHovered: headHovered,
                HeadCanBeHit: headCanBeHit,
                HoldActive: hold);

        private static AutoTapObjectSnapshot Spinner(double start, double end, bool isHit = false, bool hold = true)
            => new AutoTapObjectSnapshot(
                Kind: AutoTapObjectKind.Spinner,
                StartTime: start,
                HasDuration: true,
                EndTime: end,
                IsHit: isHit,
                HeadHit: false,
                HeadHovered: false,
                HeadCanBeHit: false,
                HoldActive: hold);

        private static string fmt(List<AutoTapTransition> list)
            => "[" + string.Join(", ", list.Select(t => $"{(t.Pressed ? "press" : "release")}:{t.Button}")) + "]";

        private static void expectTransitions(List<AutoTapTransition> actual, params (bool Pressed, AutoTapButton Button)[] expected)
        {
            if (actual.Count != expected.Length)
                throw new Exception($"expected {expected.Length} transition(s) but got {actual.Count}: {fmt(actual)}");

            for (int i = 0; i < expected.Length; i++)
            {
                if (actual[i].Pressed != expected[i].Pressed || actual[i].Button != expected[i].Button)
                    throw new Exception($"transition {i} mismatch: expected {(expected[i].Pressed ? "press" : "release")}:{expected[i].Button}, got {fmt(actual)}");
            }
        }

        private static void expectEmpty(List<AutoTapTransition> actual)
        {
            if (actual.Count != 0)
                throw new Exception($"expected no transitions but got {fmt(actual)}");
        }

        private static void check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }

        private static void checkEqual<T>(T actual, T expected, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
                throw new Exception($"{what}: expected {expected}, got {actual}");
        }

        // ------------------------------------------------------------------ engine tests

        private static void testLeniency()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();
            var objects = new[] { Circle(1000, hovered: true, canHit: true) };

            engine.Update(900, objects, list);
            expectEmpty(list);
            check(!engine.IsDown, "must not press 100ms early");

            engine.Update(987.9, objects, list);
            expectEmpty(list);
            check(!engine.IsDown, "must not press 12.1ms early");

            engine.Update(988.0, objects, list);
            expectTransitions(list, (true, AutoTapButton.Right));
            check(engine.IsDown, "should be down at start-12ms");
            checkEqual(engine.DownButton, AutoTapButton.Right, "first button");
            checkEqual(engine.LastPressedButton, AutoTapButton.Right, "last pressed");
        }

        private static void testHoverRequired()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Circle(1000, hovered: false, canHit: true) }, list);
            expectEmpty(list);

            engine.Update(995, new[] { Circle(1000, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testHitWindowClosed()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Circle(1000, hovered: true, canHit: false) }, list);
            expectEmpty(list);

            engine.Update(1500, new[] { Circle(1000, hovered: true, canHit: false) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "should not press");
        }

        private static void testHoldAndRelease()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Circle(1000, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            // Object becomes hit on the next frame; release must wait until >50ms after press.
            engine.Update(1000, new[] { Circle(1000, hit: true, hovered: true, canHit: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "still held 12ms after press");

            engine.Update(1038, new[] { Circle(1000, hit: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "still held at exactly 50ms");

            engine.Update(1038.1, new[] { Circle(1000, hit: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
            check(!engine.IsDown, "released after 50ms");
            checkEqual(engine.DownButton, (AutoTapButton?)null, "down button cleared");
        }

        private static void testAlternation()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();
            AutoTapButton[] expectedPress = { AutoTapButton.Right, AutoTapButton.Left, AutoTapButton.Right };

            for (int i = 0; i < 3; i++)
            {
                double start = 1000 + i * 200;

                engine.Update(start - 12, new[] { Circle(start, hovered: true, canHit: true) }, list);
                expectTransitions(list, (true, expectedPress[i]));

                engine.Update(start + 1, new[] { Circle(start, hit: true) }, list);
                expectEmpty(list);

                engine.Update(start + 60, new[] { Circle(start, hit: true) }, list);
                expectTransitions(list, (false, expectedPress[i]));
            }
        }

        private static void testRepressWhileDown()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Circle(1000, hovered: true, canHit: true), Circle(1010, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            // First is now hit, second still needs a hit while button is held: release + alternate press.
            engine.Update(1000, new[] { Circle(1000, hit: true), Circle(1010, hovered: true, canHit: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right), (true, AutoTapButton.Left));
            check(engine.IsDown, "should be down on new button");
            checkEqual(engine.DownButton, AutoTapButton.Left, "down button after re-press");

            engine.Update(1010, new[] { Circle(1000, hit: true), Circle(1010, hit: true) }, list);
            expectEmpty(list);

            engine.Update(1050, new[] { Circle(1010, hit: true) }, list);
            expectEmpty(list);

            engine.Update(1050.1, new[] { Circle(1010, hit: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Left));
        }

        private static void testSliderHeadThenHold()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Slider(1000, 3000, headHovered: true, headCanBeHit: true, hold: false) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(1000, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "holding slider");

            engine.Update(2000, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "still holding slider");

            engine.Update(3000, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "still alive at exact EndTime");

            engine.Update(3001, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
            check(!engine.IsDown, "released after slider end");
        }

        private static void testSliderLateHold()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectEmpty(list);

            engine.Update(1200, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(1300, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));

            engine.Update(1400, new[] { Slider(1000, 3000, headHit: true, hold: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Left));
        }

        private static void testSliderHeadWhileHolding()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            // Already in follow area, but head not hovered yet -> hold presses the button.
            engine.Update(988, new[] { Slider(1000, 3000, headHit: false, headHovered: false, headCanBeHit: true, hold: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            // Cursor arrives over head while held -> re-press with alternate button so the head gets clicked.
            engine.Update(1000, new[] { Slider(1000, 3000, headHit: false, headHovered: true, headCanBeHit: true, hold: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right), (true, AutoTapButton.Left));
            check(engine.IsDown, "still down after re-press");
        }

        private static void testSpinnerHold()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(900, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectEmpty(list);

            engine.Update(987, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectEmpty(list);

            engine.Update(988, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(1500, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectEmpty(list);
            check(engine.IsDown, "holding spinner");

            engine.Update(1999, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectEmpty(list);

            engine.Update(2001, new[] { Spinner(1000, 2000, hold: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
        }

        private static void testSpinnerNoHold()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Spinner(1000, 2000, hold: false) }, list);
            expectEmpty(list);
            engine.Update(1500, new[] { Spinner(1000, 2000, hold: false) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "spinner without required spins must not press");
        }

        private static void testCircleLateWithinWindow()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            // Circle has no duration: even well after StartTime it must still be clickable while the hit window is open.
            engine.Update(1100, new[] { Circle(1000, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testCircleLateAfterWindow()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(1200, new[] { Circle(1000, hovered: true, canHit: false) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "must not press after hit window closed");
        }

        private static void testPerfectTimingCrossing()
        {
            var engine = new AutoTapEngine(perfectTiming: true);
            var list = new List<AutoTapTransition>();

            engine.Update(0, new[] { Circle(1000) }, list);
            expectEmpty(list);

            engine.Update(999, new[] { Circle(1000) }, list);
            expectEmpty(list);

            engine.Update(1000, new[] { Circle(1000) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(1001, new[] { Circle(1000, hit: true) }, list);
            expectEmpty(list);

            engine.Update(1050.5, new[] { Circle(1000, hit: true) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
        }

        private static void testPerfectTimingFirstTick()
        {
            var engine = new AutoTapEngine(perfectTiming: true);
            var list = new List<AutoTapTransition>();

            // First processed time is already past the circle's start: must not fire retroactively.
            engine.Update(5000, new[] { Circle(1000) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "must not press for a start time already in the past on the first tick");

            engine.Update(5100, new[] { Circle(1000) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "still must not fire while the same past object stays alive");

            // A start time crossed between two processed ticks fires normally.
            engine.Update(5200, new[] { Circle(5150) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            // A second engine starting mid-game must ignore objects whose start already passed.
            var lateEngine = new AutoTapEngine(perfectTiming: true);
            lateEngine.Update(5000, new[] { Circle(4000) }, list);
            expectEmpty(list);
            lateEngine.Update(6000, new[] { Circle(4500) }, list);
            expectEmpty(list);
            check(!lateEngine.IsDown, "no retroactive fire for old objects on later ticks");

            lateEngine.Update(7000, new[] { Circle(6500) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testPerfectTimingHoldRelease()
        {
            var engine = new AutoTapEngine(perfectTiming: true);
            var list = new List<AutoTapTransition>();
            var slider = Slider(2000, 4000, headHit: false, headHovered: false, headCanBeHit: false, hold: false);

            engine.Update(1000, new[] { slider }, list);
            expectEmpty(list);

            // PerfectTiming ignores hover and hold area, clicking exactly on StartTime.
            engine.Update(2000, new[] { Slider(2000, 4000, headHit: false, headHovered: false, headCanBeHit: false, hold: false) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(2500, new[] { Slider(2000, 4000, headHit: true, headHovered: false, headCanBeHit: false, hold: false) }, list);
            expectEmpty(list);
            check(engine.IsDown, "PerfectTiming holds sliders");

            engine.Update(4001, new[] { Slider(2000, 4000, headHit: true, hold: false) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
        }

        private static void testMultipleCirclesOneCycle()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();
            var objects = new[] { Circle(1000, hovered: true, canHit: true), Circle(1000, hovered: true, canHit: true) };

            engine.Update(988, objects, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testUnhitCircleRepresses()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();
            var objects = new[] { Circle(1000, hovered: true, canHit: true) };

            engine.Update(988, objects, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Update(1000, objects, list);
            expectTransitions(list, (false, AutoTapButton.Right), (true, AutoTapButton.Left));

            engine.Update(1016, objects, list);
            expectTransitions(list, (false, AutoTapButton.Left), (true, AutoTapButton.Right));
        }

        private static void testReset()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(988, new[] { Circle(1000, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));

            engine.Reset(list);
            expectTransitions(list, (false, AutoTapButton.Right));
            check(!engine.IsDown, "reset must clear IsDown");
            checkEqual(engine.DownButton, (AutoTapButton?)null, "reset must clear DownButton");

            list.Add(new AutoTapTransition(true, AutoTapButton.Left)); // stale content must be cleared by Reset/Update
            engine.Reset(list);
            expectEmpty(list);

            engine.Update(1988, new[] { Circle(2000, hovered: true, canHit: true) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testSortedBreak()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();
            var objects = new[]
            {
                Circle(1000, hit: true, hovered: true, canHit: true),
                Circle(1100, hovered: true, canHit: true),
            };

            engine.Update(995, objects, list);
            expectEmpty(list);

            engine.Update(1088, objects, list);
            expectTransitions(list, (true, AutoTapButton.Right));
        }

        private static void testNoObjects()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(0, Array.Empty<AutoTapObjectSnapshot>(), list);
            expectEmpty(list);
            engine.Update(123456, Array.Empty<AutoTapObjectSnapshot>(), list);
            expectEmpty(list);
            check(!engine.IsDown, "no objects means never down");
        }

        private static void testSliderPerfectTimingHold()
        {
            var engine = new AutoTapEngine(perfectTiming: true);
            var list = new List<AutoTapTransition>();

            engine.Update(500, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "nothing happens before the 12ms leniency window");

            engine.Update(988, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectTransitions(list, (true, AutoTapButton.Right));
            check(engine.IsDown, "PerfectTiming should hold sliders even outside follow area");

            engine.Update(1000, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectEmpty(list);

            engine.Update(3001, new[] { Slider(1000, 3000, headHit: true, hold: false) }, list);
            expectTransitions(list, (false, AutoTapButton.Right));
        }

        private static void testBeyondEndTime()
        {
            var engine = new AutoTapEngine();
            var list = new List<AutoTapTransition>();

            engine.Update(3500, new[] { Slider(1000, 3000, headHovered: true, headCanBeHit: true, headHit: false, hold: true) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "slider past end time must be ignored");

            engine.Update(3500, new[] { Spinner(1000, 3000, hold: true) }, list);
            expectEmpty(list);
            check(!engine.IsDown, "spinner past end time must be ignored");
        }

        // ------------------------------------------------------------------ config tests

        private static void testConfigDefaults()
        {
            string path = Path.Combine(Path.GetTempPath(), $"osuautotap-missing-{Guid.NewGuid():N}.ini");
            AutoTapConfig config = AutoTapConfig.Load(path, out string? error);

            checkEqual(config.Enabled, true, "Enabled default");
            checkEqual(config.ToggleKey, "F8", "ToggleKey default");
            checkEqual(config.PerfectTiming, false, "PerfectTiming default");
            checkEqual(config.AutoSpin, true, "AutoSpin default");
            checkEqual(config.ShowNotifications, true, "ShowNotifications default");
            check(error == null, $"expected no error for missing config, got: {error}");
        }

        private static void testConfigParsing()
        {
            string path = Path.Combine(Path.GetTempPath(), $"osuautotap-parse-{Guid.NewGuid():N}.ini");

            try
            {
                File.WriteAllText(path, string.Join("\n", new[]
                {
                    "# comment",
                    "; other comment",
                    "",
                    "ENABLED = false",
                    "toggle_key = F9",
                    "perfect_timing=true",
                    "auto_spin = 0",
                    "show_notifications = 1",
                    "unknown_key = whatever",
                    "malformed line without separator",
                }));

                AutoTapConfig config = AutoTapConfig.Load(path, out string? error);

                checkEqual(config.Enabled, false, "Enabled");
                checkEqual(config.ToggleKey, "F9", "ToggleKey");
                checkEqual(config.PerfectTiming, true, "PerfectTiming");
                checkEqual(config.AutoSpin, false, "AutoSpin");
                checkEqual(config.ShowNotifications, true, "ShowNotifications");
                check(error == null, $"expected no error, got: {error}");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void testConfigInvalid()
        {
            string path = Path.Combine(Path.GetTempPath(), $"osuautotap-invalid-{Guid.NewGuid():N}.ini");

            try
            {
                File.WriteAllText(path, string.Join("\n", new[]
                {
                    "enabled = definitely",
                    "auto_spin = maybe",
                    "toggle_key =",
                    "perfect_timing = TRUE",
                }));

                AutoTapConfig config = AutoTapConfig.Load(path, out string? error);

                checkEqual(config.Enabled, true, "invalid Enabled falls back to default true");
                checkEqual(config.AutoSpin, true, "invalid AutoSpin falls back to default true");
                checkEqual(config.ToggleKey, "F8", "empty toggle_key keeps default");
                checkEqual(config.PerfectTiming, true, "valid bool still parsed");
                check(error != null && error!.Contains("enabled") && error.Contains("auto_spin") && error.Contains("toggle_key"),
                    $"expected errors mentioning all bad keys, got: {error}");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void testConfigSaveRoundtrip()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"osuautotap-save-{Guid.NewGuid():N}");
            string path = Path.Combine(dir, AutoTapConfig.FileName);

            try
            {
                var config = new AutoTapConfig
                {
                    Enabled = false,
                    ToggleKey = "Insert",
                    PerfectTiming = true,
                    AutoSpin = false,
                    ShowNotifications = false,
                };

                bool saved = config.TrySave(path, out string? saveError);
                check(saved, $"save failed: {saveError}");
                check(File.Exists(path), "config file not written");
                check(!File.Exists(path + ".tmp"), "temp file left behind");

                AutoTapConfig loaded = AutoTapConfig.Load(path, out string? loadError);
                check(loadError == null, $"load error: {loadError}");
                checkEqual(loaded.Enabled, false, "Enabled roundtrip");
                checkEqual(loaded.ToggleKey, "Insert", "ToggleKey roundtrip");
                checkEqual(loaded.PerfectTiming, true, "PerfectTiming roundtrip");
                checkEqual(loaded.AutoSpin, false, "AutoSpin roundtrip");
                checkEqual(loaded.ShowNotifications, false, "ShowNotifications roundtrip");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, true);
            }
        }

        // ------------------------------------------------------------------ runner

        private static void run(string name, Action test)
        {
            try
            {
                test();
                passed++;
                Console.WriteLine($"PASS  {name}");
            }
            catch (Exception e)
            {
                failed++;
                Console.WriteLine($"FAIL  {name}");
                Console.WriteLine($"      {e.Message}");
            }
        }
    }
}
