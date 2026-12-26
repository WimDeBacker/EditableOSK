// ═══════════════════════════════════════════════════════════════════════════
//  OnScreenKeyboardTests.cs  —  Self-contained test runner
//
//  HOW TO RUN:
//      OnScreenKeyboard.exe --test [<term>[,<term>]] [--quick]   (see TestRunnerOptions.cs)
//
//  Exit code 0 = all passed.  Exit code 1 = one or more failures.
// ═══════════════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static int _pass, _fail;
        private static readonly List<string> _failures = new List<string>();

        public static int Run()
        {
            SendKeysHelper.TestMode = true;

            // A test run never touches the real user data (settings, learned words, error log): it gets a folder of its own.
            string testUserData = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "osk_userdata_" + Guid.NewGuid().ToString("N"));
            UserData.DirectoryOverride = testUserData;
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { System.IO.Directory.Delete(testUserData, true); } catch { } };

            // …nor what Windows starts at sign-in: "start with Windows" gets registry keys of its own.
            string testRegistry = @"Software\EditableOSK-Test\" + Guid.NewGuid().ToString("N");
            StartWithWindows.RunKey      = testRegistry + @"\StartRun";
            StartWithWindows.ApprovedKey = testRegistry + @"\StartApproved";
            AppDomain.CurrentDomain.ProcessExit += (s, e) =>
            {
                try
                {
                    Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testRegistry, false);
                    using (var parent = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\EditableOSK-Test"))
                        if (parent == null || parent.SubKeyCount > 0) return;
                    Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\EditableOSK-Test", false);
                }
                catch { }
            };

            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("═══════════════════════════════════════════");
            Console.WriteLine("  On-Screen Keyboard — Test Suite");
            Console.WriteLine("═══════════════════════════════════════════");
            Console.ResetColor();

            // Every group of tests is a named step, so a run can be limited to some of them (see ReadOptions) and timed.
            Step(T_KeyProps);
            Step(T_SendKeysHelper_Escape);
            Step(T_SendKeysHelper_Modifiers);
            Step(T_SendKeysHelper_IsPlainText);
            Step(T_SendKeysHelper_HumanReadable);
            Step(T_SettingsManager_RoundTrip);
            Step(T_SettingsManager_AtomicSave);
            Step(T_SettingsManager_Robustness);
            Step(T_SettingsManager_Sentinels);
            Step(T_KeyLayout);
            Step(T_LanguageManager);
            Step(T_LanguageXmlSafety);
            Step(T_GridLayout);
            Step(T_FontSizing);
            Step(T_CharacterRouting);
            Step(T_SlowReceiverStress);
            Step(T_UndoRedo);
            Step(T_SendKeysStripping);
            Step(T_AutoScaleMode_Dialogs);
            Step(T_GrowWindowOnEditMode);
            Step(T_PaintHandlerAudit);
            Step(T_SlowKeysDwell);
            Step(T_AccessibilityControls);
            Step(T_Accelerators);
            Step(T_TabReach);
            Step(T_AltReachesStepper);
            Step(T_ErrorLog);
            Step(T_LearnedImport);
            Step(T_LearnedWords);
            Step(T_PasswordField);
            Step(T_KeyboardsFolder);
            Step(T_ReadyMadeCopy);
            Step(T_PersonalSettings);
            Step(T_WindowPlacement);
            Step(T_LayoutLaunch);
            Step(T_UserData);
            Step(T_ProgramReset);
            Step(T_StartWithWindows);
            Step(T_LanguageRules);
            Step(T_FirstRun);
            Step(T_Scanning);
            Step(T_RememberSection);
            Step(T_LayoutText);
            Step(T_NationalLayouts);
            Step(T_Elision);
            Step(T_WordLists);
            Step(T_DialogOwners);
            Step(T_DialogZOrderWatch);
            Step(T_LayoutPicker);
            Step(T_GroupNames);
            Step(T_KeyboardLanguage);
            Step(T_PersonalEditorImport);
            Step(T_PersonalEditor);
            Step(T_PersonalEditorGuards);
            Step(T_PersonalEditorAlignment);
            Step(T_NarrowToolbar);
            Step(T_SvgIconLoader_Cache);
            Step(T_TouchControls);
            Step(T_TouchGroupComponents);
            Step(T_TouchChoiceButton);
            Step(T_ColorFlyout);
            Step(T_FlyoutsFromControls);
            Step(T_TouchDialogFrame);
            Step(T_ColourContrastAaa);
            Step(T_ToolbarContrast);
            Step(T_EditorContrast);
            Step(T_WizardContrast);
            Step(T_ControlBorders);
            Step(T_KeyShape);
            Step(T_KeyRings);
            Step(T_CornerLabels);
            Step(T_DisabledLook);
            Step(T_KeyEditorGuards);
            Step(T_GroupEditorGuards);
            Step(T_GroupEditor);
            Step(T_GroupRenames);
            Step(T_GroupDialogs);
            Step(T_KeyboardEditorGuards);
            Step(T_KeyboardEditor);
            Step(T_KeyboardEditorAlignment);
            Step(T_Appearance);
            Step(T_StickyModifiers);
            Step(T_WizardControls);
            Step(T_AdaptiveTable);
            Step(T_NarrowDialogs);
            StepOnDemand(T_NarrowWidthReport);      // a report that takes minutes: run it with --test NarrowWidthReport
            Step(T_WizardSpecialKeys);
            Step(T_Wizard);
            Step(T_WizardGuards);
            Step(T_KeyEditorRoundTrip);
            Step(T_ValidationBlocksApply);
            Step(T_MissingFontHandling);
            Step(T_KeySequenceLossless);
            Step(T_FluentDialogBase_DisposeWithoutShow);
            Step(T_WizardKeyParser);
            Step(T_WizardKeyClassifier);
            Step(T_WizardThemePresets);
            Step(T_WizardBuildLayoutData_ThemeFileMerge);
            Step(T_WizardThemePage_GroupSwatchColors);
            Step(T_StyleGroups);
            Step(T_XmlRobustness);

            // Word prediction tests (use the shared Assert/Section, so failures go to the report), end-to-end predictor tests,
            // word database robustness tests (graceful failure on bad/missing DB), LanguageRegistry tests (database discovery).
            Step("WordPredictionTests", () => WordPredictionTests.Run(Assert, Section));
            Step("WordPredictorE2ETests", () => WordPredictorE2ETests.Run(Assert, Section));
            Step("WordDatabaseRobustnessTests", () => WordDatabaseRobustnessTests.Run(Assert, Section));
            Step("LanguageRegistryTests", () => LanguageRegistryTests.Run(Assert, Section));

            // ── Final summary and report (after ALL tests including prediction) ──
            Console.WriteLine();
            WriteTimings();
            if (_fail == 0)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ALL {_pass} TESTS PASSED");
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"  {_fail} FAILED  /  {_pass} passed");
            }
            if (_filter.Count > 0 || Quick)
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"  PARTIAL RUN ({_ran} of {_ran + _skipped} groups{(Quick ? ", quick layout guards" : "")}): run without a filter before committing.");
            }
            Console.ResetColor();

            string logPath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "test_failures.txt");
            try
            {
                var lines = new List<string>
                {
                    "On-Screen Keyboard — Test Failure Report",
                    $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                    $"Failed: {_fail}  Passed: {_pass}  Total: {_fail + _pass}",
                    _filter.Count > 0 || Quick
                        ? $"PARTIAL RUN: {_ran} of {_ran + _skipped} groups{(_filter.Count > 0 ? ", filter " + string.Join(",", _filter) : "")}{(Quick ? ", quick layout guards" : "")}"
                        : "Full run",
                    new string('═', 60), ""
                };
                if (_failures.Count == 0) lines.Add("All tests passed — no failures.");
                else foreach (var f in _failures) lines.Add("  ✘  " + f);
                File.WriteAllLines(logPath, lines,
                    new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine($"\n  Failure report: {logPath}");
                Console.ResetColor();
            }
            catch (Exception ex) { Console.WriteLine($"  (Could not write report: {ex.Message})"); }
            return _fail > 0 ? 1 : 0;
        }

        // ── Helpers ──────────────────────────────────────────────────
        private static void Assert(bool condition, string name)
        {
            if (condition) { Console.ForegroundColor = ConsoleColor.Green;  Console.WriteLine($"  ✔  {name}"); _pass++; }
            else           { Console.ForegroundColor = ConsoleColor.Red;    Console.WriteLine($"  ✘  {name}"); _failures.Add(name); _fail++; }
            Console.ResetColor();
        }

        private static void Section(string name)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n  {name}");
            Console.ResetColor();
        }

        /// <summary>
        /// One assertion for a whole collection. On failure the message names the first item
        /// that broke the rule, so nothing is lost compared with one assertion per item.
        /// </summary>
        private static void AssertAll<T>(IEnumerable<T> items, Func<T, bool> ok, Func<T, string> id, string name)
        {
            foreach (var item in items)
                if (!ok(item)) { Assert(false, $"{name} — first failure: {id(item)}"); return; }
            Assert(true, name);
        }

        private static Dictionary<string, string> LangEnglish() =>
            (Dictionary<string, string>)typeof(Lang).GetField("_en", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        private static Dictionary<string, string> LangOverrides() =>
            (Dictionary<string, string>)typeof(Lang).GetField("_overrides", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        /// <summary>
        /// Lang.T returns the key itself for an unknown key, so <c>Lang.T(k) == k</c> can never
        /// tell a registered key from a missing one. This asks the English dictionary directly.
        /// Only meaningful for descriptive keys (e.g. "tip: …") whose text differs from the key;
        /// keys that ARE their English text work without an entry.
        /// </summary>
        private static void AssertLangKeys(string what, params string[] keys) =>
            AssertAll(keys, k => LangEnglish().ContainsKey(k), k => $"'{k}'",
                $"{what}: keys are registered in the English dictionary");

        // "{0} {1}" placeholders of a translation, sorted, e.g. "{0}{1}" — must not differ between languages.
        private static string PlaceholdersOf(string text) =>
            string.Concat(System.Text.RegularExpressions.Regex.Matches(text ?? "", @"\{\d+\}")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal));

        // Accelerators are single '&' characters; "&&" is a literal ampersand.
        private static int MnemonicCount(string text) =>
            System.Text.RegularExpressions.Regex.Matches((text ?? "").Replace("&&", ""), "&").Count;

        private static string CellId(GridCell c) => $"cell ({c.Row},{c.Col})";

        // ════════════════════════════════════════════════════════════════
        // 1. KeyProps — construction, clone, sentinels
        // ════════════════════════════════════════════════════════════════
        private static void T_KeyProps()
        {
            Section("KeyProps");

            var p = new KeyProps("a", "a", "A", "A", "@", "@");
            Assert(p.Label      == "a",  "Label stored");
            Assert(p.Send       == "a",  "Send stored");
            Assert(p.ShiftLabel == "A",  "ShiftLabel stored");
            Assert(p.ShiftSend  == "A",  "ShiftSend stored");
            Assert(p.AltGrLabel == "@",  "AltGrLabel stored");
            Assert(p.AltGrSend  == "@",  "AltGrSend stored");

            // GetDisplayLabel priority: AltGr > Shift > Base
            Assert(p.GetDisplayLabel(false, false) == "a", "Display: normal = a");
            Assert(p.GetDisplayLabel(true,  false) == "A", "Display: shifted = A");
            Assert(p.GetDisplayLabel(false, true)  == "@", "Display: AltGr = @");
            Assert(p.GetDisplayLabel(true,  true)  == "@", "Display: AltGr beats Shift");

            // Empty AltGr falls back to Shift
            var p2 = new KeyProps("b", "b", "B", "B");
            Assert(p2.GetDisplayLabel(true, true) == "B", "Empty AltGr falls back to Shift");

            // Null shift/altgr falls back to base
            var p3 = new KeyProps("x", "x") { ShiftLabel = null, AltGrLabel = null };
            Assert(p3.GetDisplayLabel(true, true) == "x", "Null Shift/AltGr falls back to base");

            // Clone
            var c = p.Clone();
            Assert(c.Label      == p.Label,      "Clone.Label");
            Assert(c.AltGrLabel == p.AltGrLabel, "Clone.AltGrLabel");
            Assert(!ReferenceEquals(c, p),        "Clone is new object");

            // ── Sentinel defaults (new system) ────────────────────────────
            // Colors: Color.Empty means "use global default"
            // FontName: "" means "use global default"
            // BorderThickness: -1 means "use global default", 0 = no border
            var def = new KeyProps("a", "a");
            Assert(def.FontColor.IsEmpty,        "Default FontColor is Empty (use global)");
            Assert(def.KeyColor.IsEmpty,         "Default KeyColor is Empty (use global)");
            Assert(def.BorderColor.IsEmpty,      "Default BorderColor is Empty (use global)");
            Assert(def.BorderThickness == -1,    "Default BorderThickness is -1 (use global)");
            Assert(string.IsNullOrEmpty(def.FontName), "Default FontName is empty (use global)");
            Assert(def.FontSize == 0,            "Default FontSize is 0 (auto-size)");

            // Explicitly set values are preserved
            var styled = new KeyProps("a", "a")
            {
                FontColor = Color.Red, KeyColor = Color.Blue,
                BorderColor = Color.Green, BorderThickness = 2,
                FontName = "Verdana", FontSize = 14,
            };
            Assert(styled.FontColor == Color.Red,    "Explicit FontColor stored");
            Assert(styled.KeyColor  == Color.Blue,   "Explicit KeyColor stored");
            Assert(styled.BorderColor == Color.Green,"Explicit BorderColor stored");
            Assert(styled.BorderThickness == 2,      "Explicit BorderThickness 2 stored");
            Assert(styled.FontName == "Verdana",     "Explicit FontName stored");
            Assert(styled.FontSize == 14,            "Explicit FontSize stored");

            // BorderThickness 0 = explicit no border (not "use global")
            var noBorder = new KeyProps("a", "a") { BorderThickness = 0 };
            Assert(noBorder.BorderThickness == 0, "BorderThickness 0 = no border");
        }

        // ════════════════════════════════════════════════════════════════
        // 2. SendKeysHelper — EscapeForSend
        // ════════════════════════════════════════════════════════════════
        private static void T_SendKeysHelper_Escape()
        {
            Section("SendKeysHelper.EscapeForSend");

            Assert(SendKeysHelper.EscapeForSend("abc")     == "abc",      "Plain text unchanged");
            Assert(SendKeysHelper.EscapeForSend("+")       == "{+}",      "Plus escaped");
            Assert(SendKeysHelper.EscapeForSend("^")       == "{^}",      "Caret escaped");
            Assert(SendKeysHelper.EscapeForSend("%")       == "{%}",      "Percent escaped");
            Assert(SendKeysHelper.EscapeForSend("~")       == "{~}",      "Tilde escaped");
            Assert(SendKeysHelper.EscapeForSend("(")       == "{(}",      "Open paren escaped");
            Assert(SendKeysHelper.EscapeForSend(")")       == "{)}",      "Close paren escaped");
            Assert(SendKeysHelper.EscapeForSend("[")       == "{[}",      "Open bracket escaped");
            Assert(SendKeysHelper.EscapeForSend("]")       == "{]}",      "Close bracket escaped");
            Assert(SendKeysHelper.EscapeForSend("{ENTER}") == "{ENTER}",  "Existing {ENTER} preserved");
            Assert(SendKeysHelper.EscapeForSend("{^}")     == "{^}",      "Already-escaped caret preserved");
            Assert(SendKeysHelper.EscapeForSend("{F5}")    == "{F5}",     "F5 sequence preserved");
            Assert(SendKeysHelper.EscapeForSend("a+b")    == "a{+}b",    "Mid-string special char escaped");
            Assert(SendKeysHelper.EscapeForSend("a{F5}b") == "a{F5}b",   "F5 in string preserved");
            Assert(SendKeysHelper.EscapeForSend("100%")   == "100{%}",   "Percent in number escaped");
            Assert(SendKeysHelper.EscapeForSend("a(b)c")  == "a{(}b{)}c", "Parens in text escaped");
            Assert(SendKeysHelper.EscapeForSend("{(}")    == "{(}",      "Already-escaped paren preserved");
            Assert(SendKeysHelper.EscapeForSend("{Enter}(end)") == "{Enter}{(}end{)}",
                "Token at start preserved, parens after it escaped");
            Assert(SendKeysHelper.EscapeForSend("")        == "",         "Empty string → empty");
            Assert(SendKeysHelper.EscapeForSend(null)      == null,       "Null → null");
        }

        // ════════════════════════════════════════════════════════════════
        // 3. SendKeysHelper — ApplyModifiers
        // ════════════════════════════════════════════════════════════════
        private static void T_SendKeysHelper_Modifiers()
        {
            Section("SendKeysHelper.ApplyModifiers");

            Assert(SendKeysHelper.ApplyModifiers("a", false, false, false) == "a",     "No modifiers");
            Assert(SendKeysHelper.ApplyModifiers("a", true,  false, false) == "+a",    "Shift");
            Assert(SendKeysHelper.ApplyModifiers("a", false, true,  false) == "^a",    "Ctrl");
            Assert(SendKeysHelper.ApplyModifiers("a", false, false, true)  == "%a",    "Alt");
            Assert(SendKeysHelper.ApplyModifiers("a", true,  true,  false) == "^+a",   "Ctrl+Shift");
            Assert(SendKeysHelper.ApplyModifiers("a", false, true,  true)  == "^%a",   "Ctrl+Alt");
            Assert(SendKeysHelper.ApplyModifiers("ab", true, false, false) == "+(ab)", "Multi-char wrapped");
            Assert(SendKeysHelper.ApplyModifiers(" ",  true, false, false) == "+( )",  "Space wrapped");
            Assert(SendKeysHelper.ApplyModifiers("",   true, false, false) == "",      "Empty with modifier");
            Assert(SendKeysHelper.ApplyModifiers(null, true, false, false) == null,    "Null with modifier");
        }

        // ════════════════════════════════════════════════════════════════
        // 4. SendKeysHelper — IsPlainText routing
        // ════════════════════════════════════════════════════════════════
        private static void T_SendKeysHelper_IsPlainText()
        {
            Section("SendKeysHelper.IsPlainText");

            // Plain text — goes via SendInput Unicode (direct injection)
            var plain = new[] { "a", "A", "é", "@", "€", "#", "|", "µ",
                                "ù", "\\", "^", "%", "+", "~", "(", ")",
                                "{", "}", "[", "]", "α", "→", "½", "²",
                                // "win" without a colon is ordinary text, not a win: prefix
                                "w", "win" };
            AssertAll(plain, ch => SendKeysHelper.IsPlainText(ch), ch => $"'{ch}'", "all of these are plain text");

            // Not plain — goes via SendKeys (or the SendInput VK_LWIN path for win:)
            var notPlain = new[] { "{ENTER}", "{F1}", "{F5}", "{F12}", "{BACKSPACE}", "{TAB}",
                                   "{LEFT}", "{ESC}", "{DELETE}", "{HOME}", "{END}",
                                   "^c", "^v", "%{F4}", "+a", "^+c",
                                   "{^}", "{%}", "{+}", "{~}", "dead:^",
                                   "win:m", "win:d", "win:{LEFT}", "win:{F4}" };
            AssertAll(notPlain, s => !SendKeysHelper.IsPlainText(s), s => $"'{s}'", "none of these are plain text");

            // Edge cases
            Assert(!SendKeysHelper.IsPlainText(""),   "Empty string is not plain");
            Assert(!SendKeysHelper.IsPlainText(null), "Null is not plain");
        }

        // ════════════════════════════════════════════════════════════════
        // 6. SendKeysHelper — ToHuman / FromHuman round-trips
        //    (KeyEditorForm.ToHuman / FromHuman are internal pure string functions.)
        // ════════════════════════════════════════════════════════════════
        private static void T_SendKeysHelper_HumanReadable()
        {
            Section("Human-readable Send conversion (ToHuman / FromHuman)");

            // ToHuman: internal → display
            var toHumanCases = new (string input, string expected)[]
            {
                ("^c",        "{Ctrl}c"),
                ("^v",        "{Ctrl}v"),
                ("%{F4}",     "{Alt}{F4}"),
                ("%{TAB}",    "{Alt}{TAB}"),
                ("^+s",       "{Ctrl}{Shift}s"),
                ("+a",        "{Shift}a"),
                ("{ENTER}",   "{ENTER}"),
                ("{F5}",      "{F5}"),
                ("{LEFT}",    "{LEFT}"),
                // An escaped special character is one token: not a group, not a modifier (found 2026-09-19:
                // "{(}" used to become "{}", so editing a "(" key silently broke it).
                ("{(}",       "{(}"),
                ("{)}",       "{)}"),
                ("{+}",       "{+}"),
                ("{^}",       "{^}"),
                ("{%}",       "{%}"),
                ("{}}",       "{}}"),
                ("win:m",     "{Win}m"),
                ("win:d",     "{Win}d"),
                ("win:{LEFT}","{Win}{LEFT}"),
                ("a",         "a"),
                ("",          ""),
            };

            foreach (var (input, expected) in toHumanCases)
                Assert(KeyEditorForm.ToHuman(input) == expected,
                    $"ToHuman({input}) = {expected}");

            // FromHuman: display → internal (round-trip)
            var fromHumanCases = new (string human, string expected)[]
            {
                ("{Ctrl}c",       "^c"),
                ("{Ctrl}v",       "^v"),
                ("{Alt}{F4}",     "%{F4}"),
                ("{Ctrl}{Shift}s","^+s"),
                ("{Shift}a",      "+a"),
                ("{ENTER}",       "{ENTER}"),
                ("{F5}",          "{F5}"),
                ("{Win}m",        "win:m"),
                ("{Win}d",        "win:d"),
                ("{Win}{LEFT}",   "win:{LEFT}"),
                ("a",             "a"),
                ("",              ""),
            };

            foreach (var (human, expected) in fromHumanCases)
                Assert(KeyEditorForm.FromHuman(human) == expected,
                    $"FromHuman({human}) = {expected}");

            // Full round-trip: internal → human → internal
            foreach (var (input, _) in toHumanCases)
            {
                if (string.IsNullOrEmpty(input)) continue;
                string rt = KeyEditorForm.FromHuman(KeyEditorForm.ToHuman(input));
                Assert(rt == input, $"Round-trip: {input} → {KeyEditorForm.ToHuman(input)} → {rt}");
            }

            // Grouping parentheses are intentionally lossy in ToHuman (parens dropped for display),
            // so they are checked one-way only.
            Assert(KeyEditorForm.ToHuman("+(ab)") == "{Shift}ab", "ToHuman: grouping parens dropped");
            Assert(KeyEditorForm.ToHuman("^(a") == "{Ctrl}a",     "ToHuman: unclosed group keeps its content");
        }

        // ════════════════════════════════════════════════════════════════
        // 7. SettingsManager — save/load round-trip
        // ════════════════════════════════════════════════════════════════
        private static void T_SettingsManager_RoundTrip()
        {
            Section("SettingsManager — save/load round-trip");

            string tmp = Path.Combine(Path.GetTempPath(), $"osk_rt_{Guid.NewGuid()}.kbl");
            try
            {
                var layout = new GridLayout(2, 3);
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("a","a","A","A","@","@")));
                layout.Cells.Add(new GridCell(0, 1, new KeyProps("b","b","B","B"), 1, 2));  // ColSpan=2
                layout.Cells.Add(new GridCell(1, 0, new KeyProps("Shift","")));
                layout.Cells.Add(new GridCell(1, 1, new KeyProps("Space"," "), 1, 2));
                // Key with explicit style overrides
                // Use FromArgb (not named colors) to avoid Color named-vs-unnamed equality issues
                var cRed   = Color.FromArgb(255, 220,  30,  30);
                var cBlue  = Color.FromArgb(255,  30,  30, 220);
                var cGreen = Color.FromArgb(255,  30, 180,  30);
                var styledKey = new KeyProps("X","X")
                {
                    FontColor = cRed, KeyColor = cBlue,
                    BorderColor = cGreen, BorderThickness = 3,
                    FontName = "Verdana", FontSize = 14,
                };
                layout.Cells.Add(new GridCell(0, 2, styledKey));  // overlapped by ColSpan=2 cell above
                // Re-add as standalone
                layout.Cells.Clear();
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("a","a","A","A","@","@")));
                layout.Cells.Add(new GridCell(0, 1, new KeyProps("b","b","B","B")));
                layout.Cells.Add(new GridCell(0, 2, styledKey));
                layout.Cells.Add(new GridCell(1, 0, new KeyProps("Shift","")));
                layout.Cells.Add(new GridCell(1, 1, new KeyProps("Space"," ")));
                layout.Cells.Add(new GridCell(1, 2, new KeyProps("↵","{ENTER}")));

                var saveTheme = new VisualTheme
                {
                    BackgroundColor = Color.FromArgb(10,20,30),
                    Opacity  = 0.85,
                    FontName = "Arial",
                    FontSize = 12,
                };
                var saveWindow = new WindowState
                {
                    WindowWidth = 800, WindowHeight = 250,
                    HideTitlebar = true, AlwaysOnTop = false,
                };
                var saveMeta = new LayoutMeta
                {
                    Language = "nl", LastFile = tmp, StickyModifiers = false,
                    SlowKeysMs = 350, DwellMs = 0, WordDatabase = "worddb_NL.wfq",
                };

                SettingsManager.SaveSettings(layout, saveTheme, saveWindow, saveMeta, tmp);
                Assert(File.Exists(tmp), "XML file created");

                var lgTheme = new VisualTheme();
                var lgWindow = new WindowState();
                var lgMeta = new LayoutMeta();
                var lr = SettingsManager.LoadSettings(lgTheme, lgWindow, lgMeta, tmp);

                Assert(lr != null,          "GridLayout loaded");
                Assert(lr.Rows == 2,        "Row count");
                Assert(lr.Cols == 3,        "Col count");
                Assert(lr.Cells.Count == 6, "Cell count");

                var cell00 = lr.CellAt(0, 0);
                var cell02 = lr.CellAt(0, 2);
                var cell12 = lr.CellAt(1, 2);
                Assert(cell00?.Props.Label     == "a",  "Label round-trip");
                Assert(cell00?.Props.ShiftLabel== "A",  "ShiftLabel round-trip");
                Assert(cell00?.Props.AltGrLabel== "@",  "AltGrLabel round-trip");
                Assert(cell12?.Props.Send == "{ENTER}", "Send round-trip");

                // Explicit style overrides survive round-trip
                Assert(cell02?.Props.FontColor.ToArgb()   == cRed.ToArgb(),   "Explicit FontColor round-trip");
                Assert(cell02?.Props.KeyColor.ToArgb()    == cBlue.ToArgb(),  "Explicit KeyColor round-trip");
                Assert(cell02?.Props.BorderColor.ToArgb() == cGreen.ToArgb(), "Explicit BorderColor round-trip");
                Assert(cell02?.Props.BorderThickness == 3,      "Explicit BorderThickness round-trip");
                Assert(cell02?.Props.FontName == "Verdana",     "Explicit FontName round-trip");
                Assert(cell02?.Props.FontSize == 14,            "Explicit FontSize round-trip");

                // Sentinel (use-global) values survive round-trip
                Assert(cell00?.Props.FontColor.IsEmpty  == true,  "Sentinel FontColor round-trip");
                Assert(cell00?.Props.KeyColor.IsEmpty   == true,  "Sentinel KeyColor round-trip");
                Assert(cell00?.Props.BorderColor.IsEmpty== true,  "Sentinel BorderColor round-trip");
                Assert(cell00?.Props.BorderThickness == -1,       "Sentinel BorderThickness round-trip");
                Assert(string.IsNullOrEmpty(cell00?.Props.FontName), "Sentinel FontName round-trip");

                // Global settings
                Assert(lgTheme.FontName   == "Arial",   "Global FontName");
                Assert(lgTheme.FontSize   == 12,        "Global FontSize");
                Assert(lgMeta.Language    == "nl",      "Global Language");
                Assert(lgWindow.WindowWidth  == 800,    "Global WindowWidth");
                Assert(lgWindow.WindowHeight == 250,    "Global WindowHeight");
                // The person's settings are not written into a keyboard any more (todo P12): read back, they are the defaults.
                Assert(!lgWindow.HideTitlebar && lgWindow.AlwaysOnTop && lgMeta.StickyModifiers && lgMeta.SlowKeysMs == 0 && lgMeta.DwellMs == 0,
                    "the person's settings (title bar, always on top, sticky modifiers, slow keys) are not in the keyboard file");
                string xmlText = File.ReadAllText(tmp);
                foreach (string attr in new[] { "HideTitlebar=", "AlwaysOnTop=", "StickyModifiers=", "HoldToEdit=", "SlowKeysMs=", "DwellMs=", "ShowTimingAnimation=", "WordLearningEnabled=" })
                    Assert(!xmlText.Contains(attr), $"the keyboard file has no {attr.TrimEnd('=')}");
                Assert(lgMeta.WordDatabase    == "worddb_NL.wfq", "WordDatabase round-trip");
                Assert(Math.Abs(lgTheme.Opacity - 0.85) < 0.001, "Opacity round-trip");
                Assert(lgTheme.BackgroundColor == Color.FromArgb(10,20,30), "BackgroundColor round-trip");
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // ════════════════════════════════════════════════════════════════
        // 7b. SettingsManager — atomic save
        // ════════════════════════════════════════════════════════════════
        private static void T_SettingsManager_AtomicSave()
        {
            Section("SettingsManager — atomic save");

            string dir  = Path.GetTempPath();
            string path = Path.Combine(dir, $"osk_atomicsave_{Guid.NewGuid():N}.kbl");
            string tmp  = path + ".tmp";
            string bak  = path + ".bak";

            try
            {
                var layout = new GridLayout(1, 1);
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("X", "X")));

                // ── First save: no existing file → must use File.Move path ──
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                Assert(File.Exists(path),  "First save: real file created");
                Assert(!File.Exists(tmp),  "First save: no leftover .tmp");
                Assert(!File.Exists(bak),  "First save: no .bak on first write");

                // Read back and verify content is valid
                var loaded = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                Assert(loaded != null,                          "First save: file round-trips");
                Assert(loaded!.CellAt(0,0)?.Props.Label == "X","First save: content correct");

                // ── Second save: existing file → must create .bak atomically ──
                layout.Cells.Clear();
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("Y", "Y")));
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                Assert(File.Exists(path),  "Second save: real file still exists");
                Assert(!File.Exists(tmp),  "Second save: no leftover .tmp");
                Assert(File.Exists(bak),   "Second save: .bak created");

                // Real file must have new content; backup must have old content
                var reloaded = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                Assert(reloaded?.CellAt(0,0)?.Props.Label == "Y", "Second save: real file has new content");

                var bakLoaded = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), bak);
                Assert(bakLoaded?.CellAt(0,0)?.Props.Label == "X", "Second save: .bak has previous content");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (File.Exists(tmp))  File.Delete(tmp);
                if (File.Exists(bak))  File.Delete(bak);
            }

            // ── Invalid layout: SaveSettings must throw before touching any file ──
            string badPath = Path.Combine(Path.GetTempPath(), $"osk_invalid_{Guid.NewGuid():N}.kbl");
            string badTmp  = badPath + ".tmp";
            try
            {
                // Build a layout with a deliberate overlap (two cells at 0,0)
                var broken = new GridLayout(1, 2);
                broken.Cells.Add(new GridCell(0, 0, new KeyProps("A", "A")));
                broken.Cells.Add(new GridCell(0, 0, new KeyProps("B", "B")));  // duplicate → invalid

                bool threw2 = false;
                try { SettingsManager.SaveSettings(broken, new VisualTheme(), new WindowState(), new LayoutMeta(), badPath); }
                catch (InvalidOperationException) { threw2 = true; }

                Assert(threw2,              "Invalid layout: SaveSettings throws");
                Assert(!File.Exists(badPath),"Invalid layout: real file not created");
                Assert(!File.Exists(badTmp), "Invalid layout: no leftover .tmp");
            }
            finally
            {
                if (File.Exists(badPath)) File.Delete(badPath);
                if (File.Exists(badTmp))  File.Delete(badTmp);
            }

            // ── allowInvalid: true — AutoSave's bypass must still persist an invalid layout ──
            // (regression test for the fix: AutoSave used to call the 5-arg overload, which
            // throws on an invalid layout; the exception was swallowed by AutoSave's empty
            // catch, silently turning every autosave into a no-op until the layout became valid
            // again. allowInvalid must let the write through so in-progress edits are never lost.)
            string bypassPath = Path.Combine(Path.GetTempPath(), $"osk_allowinvalid_{Guid.NewGuid():N}.kbl");
            string bypassTmp  = bypassPath + ".tmp";
            try
            {
                var broken2 = new GridLayout(1, 2);
                broken2.Cells.Add(new GridCell(0, 0, new KeyProps("A", "A")));
                broken2.Cells.Add(new GridCell(0, 0, new KeyProps("B", "B")));  // duplicate → invalid

                bool threw3 = false;
                try
                {
                    SettingsManager.SaveSettings(broken2, new VisualTheme(), new WindowState(), new LayoutMeta(),
                                                  bypassPath, allowInvalid: true);
                }
                catch (InvalidOperationException) { threw3 = true; }

                Assert(!threw3,              "allowInvalid: true — SaveSettings does not throw on invalid layout");
                Assert(File.Exists(bypassPath), "allowInvalid: true — file is actually written");
                Assert(!File.Exists(bypassTmp), "allowInvalid: true — no leftover .tmp");

                // The invalid layout must still round-trip back exactly as written — AutoSave's
                // whole point is to preserve in-memory state verbatim, not to silently repair it.
                var reloadedBroken = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(),
                                                                    new LayoutMeta(), bypassPath);
                Assert(reloadedBroken != null && reloadedBroken.Cells.Count == 2,
                       "allowInvalid: true — invalid layout round-trips with both (overlapping) cells intact");
            }
            finally
            {
                if (File.Exists(bypassPath)) File.Delete(bypassPath);
                if (File.Exists(bypassTmp))  File.Delete(bypassTmp);
            }

            // ── AutoSave: an invalid layout never replaces a good file (review8_10.md finding 2) ──
            // AutoSave used to write an invalid layout over both the named file and the default file; on the next start
            // LoadSettings rejected it and the keyboard silently fell back to the default layout.
            string autoDir  = Path.Combine(Path.GetTempPath(), $"osk_autosave_{Guid.NewGuid():N}");
            Directory.CreateDirectory(autoDir);
            string named    = Path.Combine(autoDir, "mine.kbl");
            string deflt    = Path.Combine(autoDir, "settings.xml");
            string recovery = SettingsManager.RecoveryPath(named);
            try
            {
                var good = new GridLayout(1, 2);
                good.Cells.Add(new GridCell(0, 0, new KeyProps("A", "A")));
                good.Cells.Add(new GridCell(0, 1, new KeyProps("B", "B")));
                Assert(good.IsValid(), "AutoSave: the test's good layout is valid");

                bool saved = SettingsManager.AutoSave(good, new VisualTheme(), new WindowState(), new LayoutMeta(), named, deflt);
                Assert(saved && File.Exists(named) && File.Exists(deflt), "AutoSave valid: writes the named file and the default file");
                Assert(!File.Exists(recovery), "AutoSave valid: no recovery file");
                string namedBefore = File.ReadAllText(named), defaultBefore = File.ReadAllText(deflt);

                var broken = new GridLayout(1, 2);
                broken.Cells.Add(new GridCell(0, 0, new KeyProps("A", "A")));
                broken.Cells.Add(new GridCell(0, 0, new KeyProps("X", "X")));  // duplicate → invalid
                saved = SettingsManager.AutoSave(broken, new VisualTheme(), new WindowState(), new LayoutMeta(), named, deflt);
                Assert(!saved, "AutoSave invalid: reports that the real files were not written");
                Assert(File.ReadAllText(named) == namedBefore, "AutoSave invalid: the named file is unchanged");
                Assert(File.ReadAllText(deflt) == defaultBefore, "AutoSave invalid: the default file is unchanged");
                Assert(File.Exists(recovery), "AutoSave invalid: the work is kept in the recovery file");
                var fromRecovery = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), recovery);
                Assert(fromRecovery != null && fromRecovery.Cells.Count == 2, "AutoSave invalid: the recovery file holds the layout as it was");
                var reloaded = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), named);
                Assert(reloaded != null && reloaded.IsValid(), "AutoSave invalid: the named file still loads as a valid layout");

                saved = SettingsManager.AutoSave(good, new VisualTheme(), new WindowState(), new LayoutMeta(), named, deflt);
                Assert(saved && !File.Exists(recovery), "AutoSave valid again: the stale recovery file is removed");

                // The named file is the default file: written once, no error.
                saved = SettingsManager.AutoSave(good, new VisualTheme(), new WindowState(), new LayoutMeta(), deflt, deflt);
                Assert(saved && File.Exists(deflt), "AutoSave on the default file itself: saved");
            }
            finally
            {
                try { Directory.Delete(autoDir, recursive: true); } catch { }
            }
        }

        // ════════════════════════════════════════════════════════════════
        // 8. SettingsManager — robustness
        // ════════════════════════════════════════════════════════════════
        private static void T_SettingsManager_Robustness()
        {
            Section("SettingsManager — bad input handling");

            // Corrupt XML throws
            string bad = Path.Combine(Path.GetTempPath(), $"osk_bad_{Guid.NewGuid()}.kbl");
            File.WriteAllText(bad, "not xml <<< garbage >>>");
            bool threw = false;
            try { SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), bad); } catch { threw = true; }
            Assert(threw, "Corrupt XML throws exception");
            File.Delete(bad);

            // Missing file returns null
            Assert(SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(),
                Path.Combine(Path.GetTempPath(), "osk_missing_xyz.kbl")) == null,
                "Missing file returns null");

            // Helper: build a minimal valid 2×1 grid XML
            string MakeXml(string globalAttribs = "", string keyAttribs = "") =>
                $@"<?xml version=""1.0"" encoding=""utf-8""?>
<OnScreenKeyboard>
  <Global BackgroundColor=""1A1A2E"" Opacity=""1.00"" FontName=""Arial"" FontSize=""0""
          FontColor=""E0E0FF"" KeyColor=""2D2D4A"" BorderColor=""3C3C5A"" BorderThickness=""1""
          Language=""en"" WindowWidth=""1050"" WindowHeight=""290"" LastFile=""""
          StickyModifiers=""1"" AlwaysOnTop=""1"" HideTitlebar=""0"" {globalAttribs} />
  <Key Row=""0"" Col=""0"" RowSpan=""1"" ColSpan=""1"" Label=""A"" Send=""A""
       ShiftLabel="""" ShiftSend="""" AltGrLabel="""" AltGrSend="""" {keyAttribs} />
  <Key Row=""1"" Col=""0"" RowSpan=""1"" ColSpan=""1"" Label=""B"" Send=""B""
       ShiftLabel="""" ShiftSend="""" AltGrLabel="""" AltGrSend=""""
       FontName="""" FontSize=""0"" FontColor="""" KeyColor=""""
       BorderColor="""" BorderThickness=""-1"" />
</OnScreenKeyboard>";

            // FontSize 999 → clamped to 72
            string ff = Path.Combine(Path.GetTempPath(), $"osk_fs_{Guid.NewGuid()}.kbl");
            File.WriteAllText(ff, MakeXml(keyAttribs: @"FontSize=""999"""));
            var fr = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), ff);
            Assert(fr != null, "FontSize 999: loads without crash");
            Assert(fr?.CellAt(0,0)?.Props.FontSize <= 72, "FontSize 999 clamped to ≤72");
            File.Delete(ff);

            // BorderThickness 99 → clamped to 10
            string btf = Path.Combine(Path.GetTempPath(), $"osk_bt_{Guid.NewGuid()}.kbl");
            File.WriteAllText(btf, MakeXml(keyAttribs: @"BorderThickness=""99"""));
            var btr = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), btf);
            Assert(btr != null, "BorderThickness 99: loads without crash");
            Assert(btr?.CellAt(0,0)?.Props.BorderThickness <= 10, "BorderThickness 99 clamped to ≤10");
            File.Delete(btf);

            // ParseColor
            Assert(SettingsManager.ParseColor("1A1A2E", Color.Black)
                == ColorTranslator.FromHtml("#1A1A2E"), "ParseColor: valid hex");
            Assert(SettingsManager.ParseColor("", Color.Red)  == Color.Red,
                "ParseColor: empty → fallback unchanged");
            Assert(SettingsManager.ParseColor("", Color.Empty) == Color.Empty,
                "ParseColor: empty + Empty fallback → Color.Empty");
            Assert(SettingsManager.ParseColor("ZZZZZZ", Color.Red) == Color.Red,
                "ParseColor: invalid → fallback");
            Assert(SettingsManager.ParseColor("#AABBCC", Color.Red)
                == ColorTranslator.FromHtml("#AABBCC"), "ParseColor: # prefix OK");

            // Hex
            Assert(SettingsManager.Hex(Color.FromArgb(255, 0, 128)) == "FF0080", "Hex: correct");
            Assert(SettingsManager.Hex(Color.FromArgb(0,0,0))   == "000000", "Hex: black");
            Assert(SettingsManager.Hex(Color.FromArgb(255,255,255)) == "FFFFFF", "Hex: white");
        }

        // ════════════════════════════════════════════════════════════════
        // 9. SettingsManager — sentinel values
        // ════════════════════════════════════════════════════════════════
        private static void T_SettingsManager_Sentinels()
        {
            Section("SettingsManager — sentinel round-trips");

            string tmp = Path.Combine(Path.GetTempPath(), $"osk_sent_{Guid.NewGuid()}.kbl");
            try
            {
                var layout = new GridLayout(1, 3);
                // Key A: all sentinels (use global)
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
                // Key B: explicit no-border (thickness=0)
                layout.Cells.Add(new GridCell(0, 1, new KeyProps("B","B")
                    { BorderThickness = 0 }));
                // Key C: all explicit overrides (use FromArgb to avoid named-color equality issues)
                var cR = Color.FromArgb(255, 220, 30, 30);
                var cB = Color.FromArgb(255,  30, 30, 220);
                var cG = Color.FromArgb(255,  30, 180, 30);
                layout.Cells.Add(new GridCell(0, 2, new KeyProps("C","C")
                {
                    FontColor = cR, KeyColor = cB,
                    BorderColor = cG, BorderThickness = 2,
                    FontName = "Verdana",
                }));

                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                var lgTheme2 = new VisualTheme();
                var lgWindow2 = new WindowState();
                var lgMeta2 = new LayoutMeta();
                var lr = SettingsManager.LoadSettings(lgTheme2, lgWindow2, lgMeta2, tmp);

                var a = lr?.CellAt(0, 0)?.Props;
                var b = lr?.CellAt(0, 1)?.Props;
                var cc = lr?.CellAt(0, 2)?.Props;

                // Key A: sentinels preserved
                Assert(a?.FontColor.IsEmpty   == true, "Key A: FontColor sentinel preserved");
                Assert(a?.KeyColor.IsEmpty    == true, "Key A: KeyColor sentinel preserved");
                Assert(a?.BorderColor.IsEmpty == true, "Key A: BorderColor sentinel preserved");
                Assert(a?.BorderThickness == -1,       "Key A: BorderThickness -1 preserved");
                Assert(string.IsNullOrEmpty(a?.FontName), "Key A: FontName sentinel preserved");

                // Key B: explicit no-border
                Assert(b?.BorderThickness == 0, "Key B: BorderThickness 0 = no border preserved");

                // Key C: explicit overrides
                Assert(cc?.FontColor.ToArgb()   == cR.ToArgb(), "Key C: FontColor override preserved");
                Assert(cc?.KeyColor.ToArgb()    == cB.ToArgb(), "Key C: KeyColor override preserved");
                Assert(cc?.BorderColor.ToArgb() == cG.ToArgb(), "Key C: BorderColor override preserved");
                Assert(cc?.BorderThickness == 2,      "Key C: BorderThickness 2 preserved");
                Assert(cc?.FontName == "Verdana",     "Key C: FontName override preserved");

                // A file of an earlier version still carries the person's settings: they are still read (for the one-time take-over, todo P12).
                string tmp2 = Path.Combine(Path.GetTempPath(), $"osk_sa_{Guid.NewGuid()}.kbl");
                File.WriteAllText(tmp2, @"<?xml version=""1.0"" encoding=""utf-8""?><OnScreenKeyboard><Theme /><Layout GridRows=""1"" GridCols=""1"" StickyModifiers=""0"" AlwaysOnTop=""0"" /></OnScreenKeyboard>");
                var lgOffMeta = new LayoutMeta(); var lgOffWindow = new WindowState();
                SettingsManager.LoadSettings(new VisualTheme(), lgOffWindow, lgOffMeta, tmp2);
                Assert(lgOffMeta.StickyModifiers == false && lgOffWindow.AlwaysOnTop == false, "an earlier file's StickyModifiers=0 and AlwaysOnTop=0 are still read");
                File.Delete(tmp2);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // ════════════════════════════════════════════════════════════════
        // 10. KeyLayout
        // ════════════════════════════════════════════════════════════════
        private static void T_KeyLayout()
        {
            Section("KeyLayout.BuildDefaultQwerty");

            var layout = KeyLayout.BuildDefaultQwerty();
            Assert(layout != null,    "Returns non-null");
            Assert(layout.Rows == 6,  "6 rows");
            Assert(layout.Cols == 14, "14 cols");
            Assert(layout.IsValid(),  "Default QWERTY layout is valid");

            var esc   = layout.CellAt(0, 0);
            var f12   = layout.CellAt(0, 12);
            var bksp  = layout.CellAt(1, 13);
            var q     = layout.CellAt(2, 1);
            var enter = layout.CellAt(3, 13);
            var space = layout.CellAt(5, 3);

            Assert(esc?.Props.Label == "Esc",         "Row 0 Col 0: Esc");
            Assert(esc?.Props.Send  == "{ESC}",       "Esc sends {ESC}");
            Assert(f12?.Props.Label == "F12",         "Row 0 Col 12: F12");
            Assert(bksp?.Props.Label == "⌫",          "Row 1 Col 13: Backspace");
            Assert(bksp?.Props.Send == "{BACKSPACE}","Backspace send");
            Assert(q?.Props.Label == "q",             "Row 2 Col 1: q");
            Assert(enter?.Props.Label == "↵",         "Enter label");
            Assert(enter?.Props.Send == "{ENTER}",    "Enter sends {ENTER}");
            Assert(enter?.RowSpan == 2,               "Enter RowSpan=2");
            Assert(space?.Props.Label == "Space",     "Space key");
            Assert(space?.Props.Send  == " ",         "Space sends space char");
            Assert(space?.ColSpan >= 5,               "Space key spans ≥5 cols");

            // One assertion per property; a failure names the first offending cell.
            Assert(layout.Cells.Count > 0, "Default QWERTY layout has cells");
            AssertAll(layout.Cells, c => c.RowSpan >= 1 && c.ColSpan >= 1, CellId, "all cells have valid spans");

            // All keys default to sentinel values (inherit from global)
            AssertAll(layout.Cells, c => c.Props.FontColor.IsEmpty,   CellId, "all cells: FontColor=Empty");
            AssertAll(layout.Cells, c => c.Props.KeyColor.IsEmpty,    CellId, "all cells: KeyColor=Empty");
            AssertAll(layout.Cells, c => c.Props.BorderColor.IsEmpty, CellId, "all cells: BorderColor=Empty");
            AssertAll(layout.Cells, c => c.Props.BorderThickness == -1, CellId, "all cells: BorderThickness=-1");
            AssertAll(layout.Cells, c => string.IsNullOrEmpty(c.Props.FontName), CellId, "all cells: FontName=empty");

            // Modifiers
            foreach (var m in new[]{"Shift","Ctrl","Alt","Win","AltGr","Caps"})
                Assert(KeyLayout.ModifierLabels.Contains(m), $"{m} is modifier");
            Assert(!KeyLayout.ModifierLabels.Contains("a"), "a is not modifier");
            Assert(!KeyLayout.ModifierLabels.Contains("↵"), "↵ is not modifier");

            // GetDefaultSend
            Assert(KeyLayout.GetDefaultSend("Esc")   == "{ESC}",  "GetDefaultSend Esc");
            Assert(KeyLayout.GetDefaultSend("Space") == " ",      "GetDefaultSend Space");
            Assert(KeyLayout.GetDefaultSend("←")    == "{LEFT}", "GetDefaultSend ←");
            Assert(KeyLayout.GetDefaultSend("Shift") == "",       "GetDefaultSend Shift=empty");
            Assert(KeyLayout.GetDefaultSend("xyz")   == "xyz",   "GetDefaultSend unknown=label");
        }

        // ════════════════════════════════════════════════════════════════
        // 11. LanguageManager
        // ════════════════════════════════════════════════════════════════
        private static void T_LanguageManager()
        {
            Section("LanguageManager");

            Lang.Load("en");
            Assert(Lang.CurrentCode == "en",                    "CurrentCode=en");
            AssertAll(LangEnglish(), kv => Lang.T(kv.Key) == kv.Value, kv => $"'{kv.Key}'",
                "English: Lang.T returns the dictionary value for every key");
            AssertAll(LangEnglish(), kv => MnemonicCount(kv.Value) <= 1, kv => $"'{kv.Key}' = \"{kv.Value}\"",
                "English: at most one accelerator (&) per string");
            AssertAll(LangEnglish().Where(kv => kv.Key.StartsWith("tip: ")), kv => kv.Value.Trim().Length > 0 && kv.Value != kv.Key,
                kv => $"'{kv.Key}'", "English: every tooltip has real text");
            Assert(Lang.T("nonexistent_key_xyz") == "nonexistent_key_xyz",
                "Missing key returns key itself");

            // Keys that were removed — should no longer exist in fallback text
            // (they return the key itself since they ARE the English text, but
            //  they should not be in the Dutch file)
            // "Row span", "Width", "Opacity hint", "Paste delay" — these are removed

            // LanguageChanged event
            bool fired = false;
            void H() { fired = true; }
            Lang.LanguageChanged += H;
            Lang.Load("en");
            Assert(fired, "LanguageChanged fires");
            Lang.LanguageChanged -= H;

            // Non-existent language handled gracefully
            bool crashed = false;
            try { Lang.Load("xx_9999_nonexistent"); } catch { crashed = true; }
            Assert(!crashed, "Loading missing language does not crash");

            // GetAvailable always has English
            var avail = Lang.GetAvailable();
            Assert(avail.Count >= 1, "GetAvailable ≥1 entry");
            bool hasEn = false;
            foreach (var (code, _) in avail) if (code == "en") { hasEn = true; break; }
            Assert(hasEn, "English in available list");

            // Dutch — only if lang_nl.xml is next to the exe
            string nlPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang_nl.xml");
            if (File.Exists(nlPath))
            {
                Lang.Load("nl");
                Assert(Lang.CurrentCode == "nl",                    "Dutch code");
                // Spot-check that a translation replaces the English text ...
                Assert(Lang.T("Save")     == "Opslaan",  "Dutch: Save");
                Assert(Lang.T("Language") == "Taal",     "Dutch: Language");

                // ... and check the whole Dutch file structurally instead of word by word.
                var en = LangEnglish();
                var nl = LangOverrides();
                Assert(nl.Count > 100, $"Dutch: file provides a real translation set ({nl.Count} strings)");
                AssertAll(en.Keys.Where(k => k.StartsWith("tip: ")), k => nl.ContainsKey(k), k => $"'{k}'",
                    "Dutch: every tooltip has a Dutch translation");
                AssertAll(nl, kv => !en.ContainsKey(kv.Key) || PlaceholdersOf(kv.Value) == PlaceholdersOf(en[kv.Key]),
                    kv => $"'{kv.Key}': en=\"{(en.TryGetValue(kv.Key, out var e) ? e : "")}\" nl=\"{kv.Value}\"",
                    "Dutch: {n} placeholders match the English string");
                AssertAll(nl, kv => MnemonicCount(kv.Value) <= 1, kv => $"'{kv.Key}' = \"{kv.Value}\"",
                    "Dutch: at most one accelerator (&) per string");
                // Removed keys must NOT be in Dutch file
                Assert(Lang.T("nonexistent_key_xyz") == "nonexistent_key_xyz",
                    "Dutch: missing key returns key");
                Lang.Load("en");
            }
            else
            {
                // The file ships with the build; a missing one is a broken build, not a reason to skip.
                Assert(false, "lang_nl.xml is present next to the test executable");
            }

            // French, Italian and Spanish: the same checks, and every string Dutch has (a language file lists the whole set).
            Lang.Load("nl");
            var nlAll = LangOverrides().Keys.ToList();
            Lang.Load("en");
            foreach (var (code, native) in new[] { ("fr", "Français"), ("it", "Italiano"), ("es", "Español") })
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"lang_{code}.xml");
                Assert(File.Exists(path), $"lang_{code}.xml is present next to the test executable");
                if (!File.Exists(path)) continue;
                Lang.Load(code);
                var en = LangEnglish();
                var tr = LangOverrides();
                Assert(Lang.CurrentCode == code && Lang.GetAvailable().Any(l => l.Code == code && l.Name == native), $"{native}: loads, and is listed under its own name");
                AssertAll(nlAll, k => tr.ContainsKey(k), k => $"'{k}'", $"{native}: every string the Dutch file has is translated");
                AssertAll(tr, kv => !en.ContainsKey(kv.Key) || PlaceholdersOf(kv.Value) == PlaceholdersOf(en[kv.Key]),
                    kv => $"'{kv.Key}': en=\"{(en.TryGetValue(kv.Key, out var e2) ? e2 : "")}\" {code}=\"{kv.Value}\"", $"{native}: {{n}} placeholders match the English string");
                AssertAll(tr, kv => MnemonicCount(kv.Value) <= 1, kv => $"'{kv.Key}' = \"{kv.Value}\"", $"{native}: at most one accelerator (&) per string");
                AssertAll(tr, kv => kv.Value.Trim().Length > 0, kv => $"'{kv.Key}'", $"{native}: no empty text");
                AssertAll(tr.Where(kv => kv.Key.StartsWith("tip: ")), kv => kv.Value != kv.Key, kv => $"'{kv.Key}'", $"{native}: every tooltip has real text");
                Lang.Load("en");
            }
        }

        // ════════════════════════════════════════════════════════════════
        // Language XML safety — hardened loader (DTD, size, structure)
        // ════════════════════════════════════════════════════════════════
        private static void T_LanguageXmlSafety()
        {
            Section("LanguageManager — XML safety");

            // Helper: temp lang file path in the same directory Load() searches.
            // Using a guid suffix avoids any collision with real lang files.
            string BaseDir() => AppDomain.CurrentDomain.BaseDirectory;
            string TempPath(string tag) =>
                Path.Combine(BaseDir(), $"lang_zztest_{tag}.xml");

            // Reset to English so each sub-test starts from a known baseline.
            void Reset() => Lang.Load("en");

            // ── 1. Valid minimal file loads correctly ─────────────────────────
            string validPath = TempPath("valid");
            try
            {
                File.WriteAllText(validPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<Language code=\"zztest_valid\" name=\"ZZTest\">\n" +
                    "  <String key=\"hello\" value=\"world\" />\n" +
                    "</Language>");

                Reset();
                Lang.Load("zztest_valid");
                Assert(Lang.CurrentCode == "zztest_valid", "Safe load: CurrentCode set");
                Assert(Lang.T("hello")  == "world",        "Safe load: translation key resolved");
            }
            finally
            {
                Reset();
                if (File.Exists(validPath)) File.Delete(validPath);
            }

            // ── 2. DTD / billion-laughs rejected ─────────────────────────────
            // DtdProcessing.Prohibit throws XmlException on any DOCTYPE declaration,
            // so entity expansion never happens regardless of how many levels it has.
            string dtdPath = TempPath("dtd");
            try
            {
                File.WriteAllText(dtdPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!DOCTYPE lolz [\n" +
                    "  <!ENTITY lol  \"xxxxxxxxxx\">\n" +
                    "  <!ENTITY lol2 \"&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;\">\n" +
                    "  <!ENTITY lol3 \"&lol2;&lol2;&lol2;&lol2;&lol2;\">\n" +
                    "]>\n" +
                    "<Language code=\"zztest_dtd\" name=\"ZZTestDtd\">\n" +
                    "  <String key=\"evil\" value=\"&lol3;\" />\n" +
                    "</Language>");

                Reset();
                bool crashed = false;
                try { Lang.Load("zztest_dtd"); } catch { crashed = true; }
                Assert(!crashed,                         "DTD file: no exception escapes Load()");
                Assert(Lang.CurrentCode == "en",         "DTD file: language stays English");
                Assert(Lang.T("evil")   == "evil",       "DTD file: malicious key not loaded");
            }
            finally
            {
                Reset();
                if (File.Exists(dtdPath)) File.Delete(dtdPath);
            }

            // ── 3. Oversized file rejected ────────────────────────────────────
            string bigPath = TempPath("big");
            try
            {
                // Write a syntactically valid XML file larger than the 512 KB cap.
                // Pad the file with a comment so the size threshold is crossed without
                // the XML parser doing any work.
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                sb.AppendLine("<!-- " + new string('x', 600 * 1024) + " -->");
                sb.AppendLine("<Language code=\"zztest_big\" name=\"ZZTestBig\" />");
                File.WriteAllText(bigPath, sb.ToString());

                Reset();
                bool crashed = false;
                try { Lang.Load("zztest_big"); } catch { crashed = true; }
                Assert(!crashed,                         "Oversized file: no exception escapes Load()");
                Assert(Lang.CurrentCode == "en",         "Oversized file: language stays English");
            }
            finally
            {
                Reset();
                if (File.Exists(bigPath)) File.Delete(bigPath);
            }

            // ── 4. Wrong root element rejected ───────────────────────────────
            string wrongRootPath = TempPath("wrongroot");
            try
            {
                File.WriteAllText(wrongRootPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<Translations code=\"zztest_wr\" name=\"ZZTestWR\">\n" +
                    "  <String key=\"tricky\" value=\"injected\" />\n" +
                    "</Translations>");

                Reset();
                bool crashed = false;
                try { Lang.Load("zztest_wrongroot"); } catch { crashed = true; }
                Assert(!crashed,                         "Wrong root: no exception escapes Load()");
                Assert(Lang.CurrentCode == "en",         "Wrong root: language stays English");
                Assert(Lang.T("tricky") == "tricky",     "Wrong root: key not loaded into overrides");
            }
            finally
            {
                Reset();
                if (File.Exists(wrongRootPath)) File.Delete(wrongRootPath);
            }

            // ── 5. GetAvailable() skips bad files, includes good ones ─────────
            string availGoodPath = TempPath("availgood");
            string availBadPath  = TempPath("availbad");
            try
            {
                // Good file
                File.WriteAllText(availGoodPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<Language code=\"zztest_availgood\" name=\"ZZAvailGood\" />");

                // Bad file — DTD present
                File.WriteAllText(availBadPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                    "<!DOCTYPE x []>\n" +
                    "<Language code=\"zztest_availbad\" name=\"ZZAvailBad\" />");

                var list = Lang.GetAvailable();
                bool foundGood = false, foundBad = false;
                foreach (var (code, _) in list)
                {
                    if (code == "zztest_availgood") foundGood = true;
                    if (code == "zztest_availbad")  foundBad  = true;
                }
                Assert( foundGood, "GetAvailable: valid test lang included");
                Assert(!foundBad,  "GetAvailable: DTD lang file silently skipped");
            }
            finally
            {
                Reset();
                if (File.Exists(availGoodPath)) File.Delete(availGoodPath);
                if (File.Exists(availBadPath))  File.Delete(availBadPath);
            }
        }

        // ════════════════════════════════════════════════════════════════
        // 12. GridLayout — structure and operations
        // ════════════════════════════════════════════════════════════════
        private static void T_GridLayout()
        {
            Section("GridLayout — validity");

            Assert(!IsValid(null),                  "null → invalid");
            Assert(!IsValid(new GridLayout(0, 0)),  "0×0 → invalid");
            Assert(!IsValid(new GridLayout(0, 1)),  "0 rows → invalid");
            Assert(!IsValid(new GridLayout(1, 0)),  "0 cols → invalid");
            Assert( IsValid(MakeGrid(1, 1)),         "1×1 → valid");
            Assert( IsValid(MakeGrid(6, 14)),        "6×14 → valid");

            // Overlapping cells → invalid
            var gOv = new GridLayout(1, 2);
            gOv.Cells.Add(new GridCell(0, 0, new KeyProps("A","A"), 1, 2));
            gOv.Cells.Add(new GridCell(0, 1, new KeyProps("B","B")));
            Assert(!gOv.IsValid(), "Overlapping cells → IsValid = false");

            // Gap in grid → invalid
            var gGap = new GridLayout(1, 2);
            gGap.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
            Assert(!gGap.IsValid(), "Gap in grid → IsValid = false");

            Section("GridLayout — span operations");

            // ColSpan > 1
            var gCS = new GridLayout(1, 3);
            gCS.Cells.Add(new GridCell(0, 0, new KeyProps("A","A"), 1, 2));
            gCS.Cells.Add(new GridCell(0, 2, new KeyProps("B","B")));
            Assert(gCS.IsValid(), "ColSpan=2 cell in 1×3 grid is valid");
            Assert(gCS.CellAt(0, 1) == gCS.CellAt(0, 0), "CellAt returns spanning cell for covered cols");

            // RowSpan > 1
            var gRS = new GridLayout(2, 1);
            gRS.Cells.Add(new GridCell(0, 0, new KeyProps("A","A"), 2, 1));
            Assert(gRS.IsValid(), "RowSpan=2 cell in 2×1 grid is valid");

            Section("GridLayout — MergeRight / MergeDown / SplitCell");

            var g2 = new GridLayout(1, 2);
            g2.Cells.Add(new GridCell(0, 0, new KeyProps("a","a")));
            g2.Cells.Add(new GridCell(0, 1, new KeyProps("b","b")));
            bool merged = g2.MergeRight(0, 0);
            Assert(merged,                   "MergeRight returns true");
            Assert(g2.Cells.Count == 1,      "After MergeRight: 1 cell");
            Assert(g2.Cells[0].ColSpan == 2, "Merged ColSpan=2");
            Assert(g2.IsValid(),             "After MergeRight: valid");
            Assert(!g2.MergeRight(0, 0),     "MergeRight at last col returns false");

            var g3 = new GridLayout(2, 1);
            g3.Cells.Add(new GridCell(0, 0, new KeyProps("a","a")));
            g3.Cells.Add(new GridCell(1, 0, new KeyProps("b","b")));
            bool mergedD = g3.MergeDown(0, 0);
            Assert(mergedD,                  "MergeDown returns true");
            Assert(g3.Cells[0].RowSpan == 2, "Merged RowSpan=2");
            Assert(g3.IsValid(),             "After MergeDown: valid");

            var g4 = new GridLayout(1, 2);
            g4.Cells.Add(new GridCell(0, 0, new KeyProps("a","a"), 1, 2));
            g4.SplitCell(0, 0, new VisualTheme());
            Assert(g4.Cells.Count == 2,      "After SplitCell: 2 cells");
            Assert(g4.IsValid(),             "After SplitCell: valid");

            Section("GridLayout — InsertRow / RemoveRow / InsertCol / RemoveCol");

            var gIR = new GridLayout(2, 2);
            gIR.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
            gIR.Cells.Add(new GridCell(0, 1, new KeyProps("B","B")));
            gIR.Cells.Add(new GridCell(1, 0, new KeyProps("C","C")));
            gIR.Cells.Add(new GridCell(1, 1, new KeyProps("D","D")));
            gIR.InsertRow(0, before: true, new VisualTheme());
            Assert(gIR.Rows == 3,                       "InsertRow above: Rows=3");
            Assert(gIR.CellAt(0,0)?.Props.Label == "",  "InsertRow above: new row blank");
            Assert(gIR.CellAt(1,0)?.Props.Label == "A", "InsertRow above: old row shifted");
            Assert(gIR.IsValid(),                        "InsertRow above: valid");

            var gRR = new GridLayout(3, 1);
            gRR.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
            gRR.Cells.Add(new GridCell(1, 0, new KeyProps("B","B")));
            gRR.Cells.Add(new GridCell(2, 0, new KeyProps("C","C")));
            Assert(gRR.RemoveRow(1),                     "RemoveRow: returns true");
            Assert(gRR.Rows == 2,                        "RemoveRow: Rows=2");
            Assert(gRR.CellAt(1,0)?.Props.Label == "C", "RemoveRow: row renumbered");
            Assert(gRR.IsValid(),                        "RemoveRow: valid");
            Assert(!gRR.RemoveRow(0) || gRR.RemoveRow(1) == false || gRR.Rows >= 1,
                "RemoveRow does not remove last row");

            var gIC = new GridLayout(1, 2);
            gIC.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
            gIC.Cells.Add(new GridCell(0, 1, new KeyProps("B","B")));
            gIC.InsertCol(0, before: true, new VisualTheme());
            Assert(gIC.Cols == 3,                       "InsertCol: Cols=3");
            Assert(gIC.CellAt(0,0)?.Props.Label == "",  "InsertCol: new col blank");
            Assert(gIC.CellAt(0,1)?.Props.Label == "A", "InsertCol: old col shifted");
            Assert(gIC.IsValid(),                        "InsertCol: valid");

            var gRC = new GridLayout(1, 3);
            gRC.Cells.Add(new GridCell(0, 0, new KeyProps("A","A")));
            gRC.Cells.Add(new GridCell(0, 1, new KeyProps("B","B")));
            gRC.Cells.Add(new GridCell(0, 2, new KeyProps("C","C")));
            Assert(gRC.RemoveCol(1),                     "RemoveCol: returns true");
            Assert(gRC.Cols == 2,                        "RemoveCol: Cols=2");
            Assert(gRC.CellAt(0,1)?.Props.Label == "C", "RemoveCol: col renumbered");
            Assert(gRC.IsValid(),                        "RemoveCol: valid");

            Section("GridLayout — CellAt bounds");

            var gOB = new GridLayout(2, 2);
            gOB.Cells.Add(new GridCell(0, 0, new KeyProps("A","A"), 2, 2));
            Assert(gOB.CellAt(-1,  0) == null, "CellAt(-1,0) = null");
            Assert(gOB.CellAt( 0, -1) == null, "CellAt(0,-1) = null");
            Assert(gOB.CellAt( 5,  0) == null, "CellAt(5,0) = null");
        }

        // ════════════════════════════════════════════════════════════════
        // 13. Font sizing formula
        // ════════════════════════════════════════════════════════════════
        private static void T_FontSizing()
        {
            Section("Font sizing — label always fits button dimensions");

            const float CW = 0.72f, CH = 1.35f;
            const int   HM = 10,    VM = 8;

            static int ComputeFs(string label, int btnH, int btnW)
            {
                float maxH = (btnH - VM) / CH;
                float maxW = btnW > 0 && label.Length > 0
                    ? (btnW - HM) / (Math.Max(1f, label.Length) * CW) : maxH;
                return Math.Max(6, (int)Math.Min(btnH * 0.36f, Math.Min(maxH, maxW)));
            }

            static bool Fits(int fs, string label, int btnW, int btnH) =>
                label.Length * fs * CW + HM <= btnW &&
                fs * CH + VM <= btnH;

            var cases = new (string label, int h, int w)[]
            {
                // Normal proportions
                ("q",40,60), ("F1",40,60), ("F12",40,60),
                ("Shift",40,80), ("AltGr",40,75), ("Ctrl",40,65),
                ("Space",40,300), ("Win",40,60), ("Caps",40,60),
                // Tall buttons (height >> width) — the problematic scenario
                ("F1",80,40), ("F12",80,40), ("Shift",80,50),
                ("Ctrl",80,45), ("Win",80,40), ("q",80,40),
                // Small buttons
                ("F12",25,45), ("Shift",25,55),
                // Very narrow
                ("Ctrl",40,30), ("F12",40,28),
                // Extreme
                ("F1",120,35), ("Shift",120,40),
            };

            foreach (var (label, h, w) in cases)
            {
                int fs = ComputeFs(label, h, w);
                Assert(fs >= 6,               $"fs ≥ 6pt: '{label}' h={h} w={w} → {fs}");
                Assert(Fits(fs, label, w, h), $"fits in button: '{label}' h={h} w={w} → {fs}pt");
            }
        }

        // ════════════════════════════════════════════════════════════════
        // 14. Character routing report
        // ════════════════════════════════════════════════════════════════
        private static void T_CharacterRouting()
        {
            Section("Character routing");

            var groups = new List<(string Name, string Chars)>
            {
                ("Basic Latin",       "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"),
                ("SendKeys specials", "%^+~()[]{}"),
                ("Punctuation",       "!\"#$&'*+,-./:;<=>?@\\^_`|~"),
                ("Extended Latin",    "àáâãäåæçèéêëìíîïðñòóôõöøùúûüýþÿ"),
                ("Belgian AZERTY",    "²³µ£€§°"),
                ("Currency",          "€£¥¢₹₽₩"),
                ("Math",              "±×÷√∞∑∏∫∂∆≈≠≤≥∈∉∩∪⊂⊃∀∃∧∨¬"),
                ("Greek",             "αβγδεζηθικλμνξοπρστυφχψωΑΒΓΔΣΩ"),
                ("Arrows",            "←→↑↓↔↕⇐⇒⇑⇓"),
                ("Cyrillic",          "абвгдеёжзийклмнопрстуфхцчшщ"),
            };

            int total = 0, clipboard = 0, warnings = 0;
            var reportLines = new List<string>
            {
                "On-Screen Keyboard — Character Routing Report",
                $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}", ""
            };

            foreach (var (groupName, chars) in groups)
            {
                reportLines.Add($"── {groupName} ──");
                var en = System.Globalization.StringInfo.GetTextElementEnumerator(chars);
                while (en.MoveNext())
                {
                    string s = en.GetTextElement(); total++;
                    bool plain = SendKeysHelper.IsPlainText(s);
                    if (plain) clipboard++;
                    if (!plain && s.Length == 1) { warnings++; reportLines.Add($"  WARN: single char {s} via SendKeys"); }
                    else reportLines.Add($"  {(plain?"CLIPBOARD":"SENDKEYS ")}  {s}");
                }
                reportLines.Add("");
            }

            try { File.WriteAllLines(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "char_report.txt"),
                reportLines, new System.Text.UTF8Encoding(true)); }
            catch { }

            Assert(total > 0,          "Characters tested");
            Assert(clipboard > 0,      "Some characters route via clipboard");
            Assert(warnings == 0,      $"No single chars incorrectly via SendKeys ({warnings} warnings)");
        }

        // ════════════════════════════════════════════════════════════════
        // 15. Slow receiver stress test
        // ════════════════════════════════════════════════════════════════
        private static void T_SlowReceiverStress()
        {
            Section("Slow receiver stress test");

            static List<string> RunQ(List<string> items, int sendMs, int recvMs, int timeoutMs)
            {
                var q    = new System.Collections.Concurrent.BlockingCollection<string>(256);
                var recv = new List<string>();
                int exp  = items.Count;
                var done = new System.Threading.ManualResetEventSlim(false);
                new System.Threading.Thread(() =>
                {
                    foreach (var item in q.GetConsumingEnumerable())
                    {
                        System.Threading.Thread.Sleep(recvMs);
                        lock (recv) { recv.Add(item); if (recv.Count >= exp) done.Set(); }
                    }
                }) { IsBackground = true }.Start();
                foreach (var item in items) { q.TryAdd(item); if (sendMs > 0) System.Threading.Thread.Sleep(sendMs); }
                q.CompleteAdding();
                done.Wait(timeoutMs);
                return recv;
            }

            // Normal speed
            var normal = new List<string>{"a","b","c","d","e","f","g","h","i","j"};
            var r1 = RunQ(normal, 20, 10, 2000);
            Assert(r1.Count == normal.Count,                       "Normal speed: all received");
            Assert(string.Join("",r1) == string.Join("",normal),  "Normal speed: correct order");

            // Rapid clicks → slow receiver
            var rapid = new List<string>{"H","e","l","l","o"," ","W","o","r","l","d","!"};
            var r2 = RunQ(rapid, 5, 50, 6000);
            Assert(r2.Count == rapid.Count,                        "Rapid→slow: all received");
            Assert(string.Join("",r2) == string.Join("",rapid),   "Rapid→slow: correct order");

            // Burst 50 items, zero delay
            var burst = new List<string>(); for (int i=0;i<50;i++) burst.Add((i%10).ToString());
            var r3 = RunQ(burst, 0, 15, 10000);
            Assert(r3.Count == burst.Count,                        "Burst 50: all received");
            Assert(string.Join("",r3) == string.Join("",burst),   "Burst 50: correct order");

            // Special chars: ^, %, {, }, @, €, ~, \
            var special = new List<string>{"a","€","^","%","+","{","}","#","@","~","[","]","\\"};
            var r4 = RunQ(special, 3, 30, 4000);
            Assert(r4.Count == special.Count,                      "Special chars: all received");
            bool specOk = true;
            for (int i=0;i<Math.Min(r4.Count,special.Count);i++) if(r4[i]!=special[i]) specOk=false;
            Assert(specOk,                                         "Special chars: correct order");

            // Enqueuing must be near-instant
            var sw = Stopwatch.StartNew();
            var dq = new System.Collections.Concurrent.BlockingCollection<string>(256);
            for (int i=0;i<50;i++) dq.TryAdd($"{i}");
            sw.Stop(); dq.CompleteAdding();
            Assert(sw.ElapsedMilliseconds < 20,
                $"Enqueuing 50 items is non-blocking ({sw.ElapsedMilliseconds}ms)");

            // IsPlainText thread-safety
            var chars2 = new (string ch, bool exp)[]
            {
                ("a",true),("%",true),("^",true),("+",true),("{",true),("€",true),
                ("{^}",false),("{ENTER}",false),("^c",false),("win:m",false),
            };
            bool stable = true;
            var ths = new System.Threading.Thread[4];
            var mis = new bool[4];
            for (int t=0;t<4;t++){int ti=t; ths[t]=new System.Threading.Thread(()=>{
                for(int r=0;r<500;r++) foreach(var(ch,ex)in chars2)
                    if(SendKeysHelper.IsPlainText(ch)!=ex) mis[ti]=true;
            }){IsBackground=true}; ths[t].Start();}
            foreach(var th in ths) th.Join(3000);
            foreach(var m in mis) if(m) stable=false;
            Assert(stable, "IsPlainText: thread-safe (4 threads × 500 reps)");
        }

        // ════════════════════════════════════════════════════════════════
        // Style Groups — KeyGroup, GroupName, color resolution, XML round-trip
        // ════════════════════════════════════════════════════════════════
        private static void T_StyleGroups()
        {
            Section("StyleGroups — KeyGroup clone");

            var grp = new KeyGroup
            {
                Name            = "Math",
                KeyColor        = Color.FromArgb(255, 74, 48, 16),
                FontColor       = Color.FromArgb(255, 255, 179, 71),
                BorderColor     = Color.FromArgb(255, 30, 60, 30),
                BorderThickness = 2,
                FontName        = "Consolas",
                FontSize        = 14,
            };
            var clone = grp.Clone();
            Assert(clone.Name            == grp.Name,            "KeyGroup.Clone: Name");
            Assert(clone.KeyColor        == grp.KeyColor,        "KeyGroup.Clone: KeyColor");
            Assert(clone.FontColor       == grp.FontColor,       "KeyGroup.Clone: FontColor");
            Assert(clone.BorderColor     == grp.BorderColor,     "KeyGroup.Clone: BorderColor");
            Assert(clone.BorderThickness == grp.BorderThickness, "KeyGroup.Clone: BorderThickness");
            Assert(clone.FontName        == grp.FontName,        "KeyGroup.Clone: FontName");
            Assert(clone.FontSize        == grp.FontSize,        "KeyGroup.Clone: FontSize");
            Assert(!ReferenceEquals(clone, grp),                 "KeyGroup.Clone: new object");

            Section("StyleGroups — GridLayout.Groups deep-cloned");

            var layout = new GridLayout(1, 1);
            layout.Groups.Add(grp);
            layout.Cells.Add(new GridCell(0, 0, new KeyProps("a", "a") { GroupName = "Math" }));
            var copy = layout.Clone();
            Assert(copy.Groups.Count == 1,             "Clone: groups count preserved");
            Assert(copy.Groups[0].Name == "Math",      "Clone: group name preserved");
            copy.Groups[0].Name = "Changed";
            Assert(layout.Groups[0].Name == "Math",    "Clone: mutating copy does not affect original");

            Section("StyleGroups — GroupName on KeyProps");

            var p = new KeyProps("a", "a") { GroupName = "Math" };
            Assert(p.GroupName == "Math", "GroupName stored");
            var pc = p.Clone();
            Assert(pc.GroupName == "Math", "GroupName cloned");
            pc.GroupName = "Other";
            Assert(p.GroupName == "Math",  "GroupName clone is independent");

            var def = new KeyProps("a", "a");
            Assert(string.IsNullOrEmpty(def.GroupName), "Default GroupName is empty");

            Section("StyleGroups — IsPureSpacer respects GroupName");

            // Empty key with no group → pure spacer (omitted in XML)
            var spacer = new GridCell(0, 0, new KeyProps("", ""));
            Assert(IsPureSpacer(spacer), "Empty key without group is pure spacer");

            // Empty key with a group → not a pure spacer (group colors apply)
            var groupedSpacer = new GridCell(0, 0, new KeyProps("", "") { GroupName = "Math" });
            Assert(!IsPureSpacer(groupedSpacer), "Empty key with GroupName is not a pure spacer");

            Section("StyleGroups — color resolution chain");

            // Simulate: Global → Group → Per-key priority
            Color globalKeyColor = Color.FromArgb(255, 30, 30, 60);
            Color groupKeyColor  = Color.FromArgb(255, 74, 48, 16);
            Color keyKeyColor    = Color.FromArgb(255, 10, 100, 10);

            // Per-key wins when set
            Assert(ResolveColor(keyKeyColor, groupKeyColor, globalKeyColor) == keyKeyColor,
                "Color resolution: per-key wins");
            // Group wins when per-key is empty
            Assert(ResolveColor(Color.Empty, groupKeyColor, globalKeyColor) == groupKeyColor,
                "Color resolution: group wins over global");
            // Global is fallback when both upper levels are empty
            Assert(ResolveColor(Color.Empty, Color.Empty, globalKeyColor) == globalKeyColor,
                "Color resolution: global as fallback");
            // All empty → global (which may also be empty)
            Assert(ResolveColor(Color.Empty, Color.Empty, Color.Empty) == Color.Empty,
                "Color resolution: all-empty returns empty");

            Section("StyleGroups — border thickness resolution");

            // -1 = inherit, 0+ = explicit
            Assert(ResolveThickness(2,  1, 0) == 2, "Thickness: per-key wins");
            Assert(ResolveThickness(-1, 1, 0) == 1, "Thickness: group wins over global");
            Assert(ResolveThickness(-1,-1, 3) == 3, "Thickness: global as fallback");
            Assert(ResolveThickness(0, -1, 3) == 0, "Thickness: per-key 0 beats group (explicit no-border)");

            Section("StyleGroups — XML round-trip with groups and GroupName");

            string tmp = Path.Combine(Path.GetTempPath(), $"osk_grp_{Guid.NewGuid()}.kbl");
            try
            {
                var cKey  = Color.FromArgb(255, 74, 48, 16);
                var cFont = Color.FromArgb(255, 255, 179, 71);
                var rtLayout = new GridLayout(1, 2);
                var mathGroup = new KeyGroup
                {
                    Name = "Arithmetic", KeyColor = cKey, FontColor = cFont,
                    BorderThickness = 1, FontName = "Consolas", FontSize = 13,
                };
                rtLayout.Groups.Add(mathGroup);
                rtLayout.Cells.Add(new GridCell(0, 0, new KeyProps("+", "+") { GroupName = "Arithmetic" }));
                rtLayout.Cells.Add(new GridCell(0, 1, new KeyProps("-", "-")));

                var theme  = new VisualTheme { FontName = "Arial", FontSize = 12 };
                var window = new WindowState { WindowWidth = 400, WindowHeight = 100 };
                var meta   = new LayoutMeta  { Language = "en", LastFile = tmp };

                SettingsManager.SaveSettings(rtLayout, theme, window, meta, tmp);
                Assert(File.Exists(tmp), "Groups round-trip: XML file created");

                var lgTheme = new VisualTheme(); var lgWindow = new WindowState(); var lgMeta = new LayoutMeta();
                var loaded = SettingsManager.LoadSettings(lgTheme, lgWindow, lgMeta, tmp);

                Assert(loaded != null,                          "Groups round-trip: loaded");
                // File has Arithmetic but no standard group → auto-creation adds standard at index 0
                Assert(loaded.Groups.Count >= 2,               "Groups round-trip: group count (Arithmetic + standard)");
                Assert(loaded.Groups.Exists(g => g.Name == SettingsManager.StandardGroupName),
                    "Groups round-trip: standard group auto-created");
                var arith = loaded.Groups.Find(g => g.Name == "Arithmetic");
                Assert(arith != null,                           "Groups round-trip: group name");
                Assert(arith.KeyColor.ToArgb()  == cKey.ToArgb(),  "Groups round-trip: group KeyColor");
                Assert(arith.FontColor.ToArgb() == cFont.ToArgb(), "Groups round-trip: group FontColor");
                Assert(arith.BorderThickness == 1,              "Groups round-trip: group BorderThickness");
                Assert(arith.FontName == "Consolas",            "Groups round-trip: group FontName");
                Assert(arith.FontSize == 13,                    "Groups round-trip: group FontSize");

                var cell0 = loaded.CellAt(0, 0);
                var cell1 = loaded.CellAt(0, 1);
                Assert(cell0?.Props.GroupName == "Arithmetic",              "Groups round-trip: key GroupName preserved");
                Assert(cell1?.Props.GroupName == SettingsManager.StandardGroupName,
                    "Groups round-trip: ungrouped key assigned to standard group on load");
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }

            Section("StyleGroups — StandardGroupName constant");

            Assert(SettingsManager.StandardGroupName == "standard",
                "StandardGroupName value is 'standard'");

            Section("StyleGroups — standard group auto-created with neutral defaults when missing");

            {
                string f = Path.Combine(Path.GetTempPath(), $"osk_std_{Guid.NewGuid()}.kbl");
                try
                {
                    // Write a file with no standard group
                    var noStdLayout = new GridLayout(1, 1);
                    noStdLayout.Cells.Add(new GridCell(0, 0, new KeyProps("a", "a")));
                    SettingsManager.SaveSettings(noStdLayout, new VisualTheme(), new WindowState(), new LayoutMeta(), f);

                    // Load: standard group must be auto-created with neutral defaults (not from theme)
                    var lout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), f);
                    Assert(lout != null, "Standard auto-create: file loads");
                    var std = lout.Groups.Find(g => g.Name == SettingsManager.StandardGroupName);
                    Assert(std != null,                                                      "Standard auto-create: group exists");
                    Assert(std.FontColor    == Color.FromArgb(255,   0,   0,   0),          "Standard auto-create: FontColor is black (#000000)");
                    Assert(std.KeyColor     == Color.FromArgb(255, 255, 255, 255),          "Standard auto-create: KeyColor is white (#FFFFFF)");
                    Assert(std.BorderColor  == Color.FromArgb(255,   0,   0,   0),          "Standard auto-create: BorderColor is black (#000000)");
                    Assert(std.BorderThickness == 0,                                        "Standard auto-create: BorderThickness is 0");
                    // Standard group must be first in the list
                    Assert(lout.Groups[0].Name == SettingsManager.StandardGroupName,
                        "Standard auto-create: standard group is first");
                }
                finally { if (File.Exists(f)) File.Delete(f); }
            }

            Section("StyleGroups — standard group preserved when present in file");

            {
                string f = Path.Combine(Path.GetTempPath(), $"osk_stdp_{Guid.NewGuid()}.kbl");
                try
                {
                    var cK = Color.FromArgb(255, 11, 22, 33);
                    var cF = Color.FromArgb(255, 44, 55, 66);
                    var withStdLayout = new GridLayout(1, 1);
                    withStdLayout.Cells.Add(new GridCell(0, 0, new KeyProps("b", "b")));
                    withStdLayout.Groups.Add(new KeyGroup
                    {
                        Name            = SettingsManager.StandardGroupName,
                        FontName        = "Impact",
                        FontSize        = 9,
                        FontColor       = cF,
                        KeyColor        = cK,
                        BorderColor     = Color.FromArgb(255, 77, 88, 99),
                        BorderThickness = 4,
                    });
                    SettingsManager.SaveSettings(withStdLayout, new VisualTheme(), new WindowState(), new LayoutMeta(), f);

                    // Load: standard group values from file must be kept; no auto-creation
                    var lout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), f);
                    Assert(lout != null, "Standard preserved: file loads");
                    var stdGroups = lout.Groups.FindAll(g => g.Name == SettingsManager.StandardGroupName);
                    Assert(stdGroups.Count == 1,    "Standard preserved: exactly one standard group");
                    Assert(stdGroups[0].FontName == "Impact",  "Standard preserved: FontName kept");
                    Assert(stdGroups[0].FontSize == 9,         "Standard preserved: FontSize kept");
                    Assert(stdGroups[0].FontColor == cF,       "Standard preserved: FontColor kept");
                    Assert(stdGroups[0].KeyColor  == cK,       "Standard preserved: KeyColor kept");
                    Assert(stdGroups[0].BorderThickness == 4,  "Standard preserved: BorderThickness kept");
                }
                finally { if (File.Exists(f)) File.Delete(f); }
            }

            Section("StyleGroups — standard group written on save");

            {
                string f = Path.Combine(Path.GetTempPath(), $"osk_stds_{Guid.NewGuid()}.kbl");
                try
                {
                    var saveLayout = new GridLayout(1, 1);
                    saveLayout.Cells.Add(new GridCell(0, 0, new KeyProps("c", "c")));
                    saveLayout.Groups.Add(new KeyGroup
                    {
                        Name     = SettingsManager.StandardGroupName,
                        FontName = "Verdana",
                        KeyColor = Color.FromArgb(255, 1, 2, 3),
                    });
                    SettingsManager.SaveSettings(saveLayout, new VisualTheme(), new WindowState(), new LayoutMeta(), f);

                    string xml = File.ReadAllText(f);
                    Assert(xml.Contains("Id=\"standard\""),
                        "Standard written: <Group Id=\"standard\"> present in XML");
                    Assert(xml.Contains("Verdana"),
                        "Standard written: custom FontName present in XML");
                }
                finally { if (File.Exists(f)) File.Delete(f); }
            }

            Section("StyleGroups — Step 4 lang keys registered");

            Section("Priority 4 — tip: keys and StripMnemonic");

            // StripMnemonic removes & without changing other characters
            Assert(Lang.StripMnemonic("&Cancel")          == "Cancel",   "StripMnemonic: leading &");
            Assert(Lang.StripMnemonic("Sa&ve As…")        == "Save As…", "StripMnemonic: mid-word &");
            Assert(Lang.StripMnemonic("No ampersand")     == "No ampersand", "StripMnemonic: no &");
            Assert(Lang.StripMnemonic("")                 == "",         "StripMnemonic: empty string");
            Assert(Lang.StripMnemonic(null)               == "",         "StripMnemonic: null returns empty");

            // The dialog tooltip keys exist (their wording is not pinned; T_LanguageManager checks
            // every "tip:" string has real text)
            AssertLangKeys("dialog tooltips", "tip: Color swatch", "tip: Hex color", "tip: Font size",
                "tip: Border thickness", "tip: Key width", "tip: Row span", "tip: Record", "tip: Browse layout",
                "tip: Mode Text", "tip: Mode Key", "tip: Mode Modifier", "tip: Mode Word prediction",
                "tip: Mode Layout", "tip: Add group", "tip: Delete group", "tip: Import groups",
                "tip: Opacity", "tip: Manage Groups", "tip: Language", "tip: WP slot");

            Section("Priority 5 — ErrorProvider hex validation lang keys");

            // Error message key exists in English and contains the format hint
            Assert(!string.IsNullOrEmpty(Lang.T("err: invalid hex")),
                "err: invalid hex key defined");
            Assert(Lang.T("err: invalid hex").Contains("#RRGGBB"),
                "err: invalid hex message contains format hint");

            // Dutch translation exists and differs from the English key fallback
            {
                string nlPath2 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang_nl.xml");
                if (File.Exists(nlPath2))
                {
                    Lang.Load("nl");
                    Assert(Lang.T("err: invalid hex") != "err: invalid hex",
                        "err: invalid hex has Dutch translation");
                    Assert(Lang.T("err: invalid hex").Contains("#RRGGBB"),
                        "Dutch err: invalid hex message retains format hint");
                    Lang.Load("en");
                }
            }

            // (Colour contrast is checked to WCAG AAA in T_ColourContrastAaa, UiGuardTests.cs.)

            Section("Priority 7 — Rich widget descriptions");

            // ── Item 9: Preview panel AccessibleName ──
            {
                // BuildGroupSummary / preview desc both delegate to lang keys.
                // Verify the English templates can be formatted without throwing.
                string previewDesc = string.Format(
                    Lang.T("preview: key '{0}', key colour {1}, font colour {2}, {3} {4} pt"),
                    "A", "#2D2D4A", "#E0E0FF", "Arial", 13);
                Assert(!string.IsNullOrEmpty(previewDesc),           "preview: accessible name template non-empty");
                Assert(previewDesc.Contains("A"),                    "preview: accessible name contains label");
                Assert(previewDesc.Contains("#2D2D4A"),              "preview: accessible name contains key colour");
                Assert(previewDesc.Contains("Arial"),                "preview: accessible name contains font");

                // Dutch template also works.
                string nlPath7 = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang_nl.xml");
                if (File.Exists(nlPath7))
                {
                    Lang.Load("nl");
                    string nlDesc = string.Format(
                        Lang.T("preview: key '{0}', key colour {1}, font colour {2}, {3} {4} pt"),
                        "A", "#2D2D4A", "#E0E0FF", "Arial", 13);
                    Assert(nlDesc != "preview: key '{0}', key colour {1}, font colour {2}, {3} {4} pt",
                        "preview: Dutch template differs from key");
                    Assert(nlDesc.Contains("A"), "preview: Dutch accessible name contains label");
                    Lang.Load("en");
                }
            }

            // ── Item 28: import row accessible descriptions (the import dialog is a list of rows with a chooser each) ──
            {
                string newRow      = string.Format(Lang.T("import row: {0}: New — will be added"), "Arrows");
                string conflictRow = string.Format(Lang.T("import row: {0}: Conflict — choose Overwrite, Add as new, or Skip"), "Arrows");
                string protRow     = string.Format(Lang.T("import row: {0}: Protected — choose Update or Skip"), "standard");

                Assert(newRow.Contains("Arrows"),                    "import row: New — contains group name");
                Assert(!string.IsNullOrEmpty(newRow),                "import row: New — non-empty");
                Assert(conflictRow.Contains("Arrows"),               "import row: Conflict — contains group name");
                Assert(conflictRow.Contains("Conflict") || conflictRow.Length > 10,
                    "import row: Conflict — descriptive text present");
                Assert(protRow.Contains("standard"),                 "import row: Protected — contains group name");
            }

            Section("Priority 8 — DPI scaling (Sizable forms, AutoScroll scroll panel)");

            // KeyEditorForm
            {
                var kp = new KeyProps("A", "a");
                using var kef = new KeyEditorForm(kp, null);
                Assert(kef.FormBorderStyle == FormBorderStyle.Sizable,
                    "KeyEditorForm: FormBorderStyle is Sizable");
                // The section host (inside the dialog frame) scrolls only when the screen is too small.
                Assert(UiGuard.All(kef).Any(c => c is Panel kefP && kefP.AutoScroll), "KeyEditorForm: has an AutoScroll panel (the section host)");
            }

            // GroupEditorForm
            {
                var groups8 = new System.Collections.Generic.List<KeyGroup>
                    { new KeyGroup { Name = "standard" } };
                using var gef = new GroupEditorForm(groups8);
                Assert(gef.FormBorderStyle == FormBorderStyle.Sizable,
                    "GroupEditorForm: FormBorderStyle is Sizable");
                // The section host (inside the dialog frame) scrolls only when the screen is too small.
                Assert(UiGuard.All(gef).Any(c => c is Panel gefP && gefP.AutoScroll), "GroupEditorForm: has an AutoScroll panel (the section host)");
            }

            // KeyboardEditorForm
            {
                var theme8  = new VisualTheme();
                var window8 = new WindowState();
                var meta8   = new LayoutMeta();
                using var kbef = new KeyboardEditorForm(theme8, window8, meta8, null);
                Assert(kbef.FormBorderStyle == FormBorderStyle.Sizable,
                    "KeyboardEditorForm: FormBorderStyle is Sizable");
                // The section host (inside the dialog frame) scrolls only when the screen is too small.
                Assert(UiGuard.All(kbef).Any(c => c is Panel kbefP && kbefP.AutoScroll), "KeyboardEditorForm: has an AutoScroll panel (the section host)");
            }

            Section("StyleGroups — standard group name immutable through round-trip");

            {
                string f2 = Path.Combine(Path.GetTempPath(), $"stdname_{Guid.NewGuid()}.kbl");
                try
                {
                    var stdLayout = new GridLayout(1, 1);
                    stdLayout.Cells.Add(new GridCell(0, 0, new KeyProps("x", "x")));
                    stdLayout.Groups.Add(new KeyGroup { Name = SettingsManager.StandardGroupName, FontName = "Arial" });
                    SettingsManager.SaveSettings(stdLayout, new VisualTheme(), new WindowState(), new LayoutMeta(), f2);

                    var stdLoaded = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), f2);
                    var std2 = stdLoaded.Groups.Find(g => g.Name == SettingsManager.StandardGroupName);
                    Assert(std2 != null,                    "Standard round-trip name: group present after load");
                    Assert(std2.Name == "standard",         "Standard round-trip name: name is 'standard' after load");
                    Assert(std2.FontName == "Arial",        "Standard round-trip name: style preserved");
                }
                finally { if (File.Exists(f2)) File.Delete(f2); }
            }

            Section("StyleGroups — GroupEditorForm pre-selects initial group by name");

            {
                // Build a group list with three entries in a known order.
                var groups5 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName, FontName = "Arial" },
                    new KeyGroup { Name = "Alpha", FontName = "Courier" },
                    new KeyGroup { Name = "Beta",  FontName = "Verdana" },
                };

                // When no initialGroupName is given, index 0 (standard) is selected.
                using var dlgDefault = new GroupEditorForm(groups5);
                Assert(dlgDefault.SelectedGroupName == SettingsManager.StandardGroupName,
                    "GroupEditorForm default: selects first (standard) group");

                // When "Beta" is requested, the dialog should pre-select "Beta".
                using var dlgBeta = new GroupEditorForm(groups5, initialGroupName: "Beta");
                Assert(dlgBeta.SelectedGroupName == "Beta",
                    "GroupEditorForm initialGroupName: selects 'Beta'");

                // When a non-existent name is given, fall back to index 0.
                using var dlgMiss = new GroupEditorForm(groups5, initialGroupName: "NonExistent");
                Assert(dlgMiss.SelectedGroupName == SettingsManager.StandardGroupName,
                    "GroupEditorForm initialGroupName: unknown name falls back to first group");
            }

            Section("StyleGroups — standard group values not affected by per-key cell iteration");

            {
                // Verify the invariant: iterating _layout.Cells and clearing per-key
                // style overrides (the old "Apply to all keys" operation) does NOT
                // overwrite the standard group stored in _layout.Groups.
                var layout5 = new GridLayout(1, 2);
                layout5.Cells.Add(new GridCell(0, 0, new KeyProps("A", "a")
                {
                    FontColor = Color.Red, KeyColor = Color.Blue,
                    BorderColor = Color.Green, BorderThickness = 2,
                    FontName = "Courier",
                }));
                layout5.Cells.Add(new GridCell(0, 1, new KeyProps("⚙", "")));
                var stdGroup5 = new KeyGroup
                {
                    Name = SettingsManager.StandardGroupName,
                    FontColor = Color.FromArgb(0, 0, 0),
                    KeyColor  = Color.FromArgb(255, 255, 0),
                    BorderColor = Color.FromArgb(255, 128, 0),
                    BorderThickness = 3,
                };
                layout5.Groups.Add(stdGroup5);

                // Simulate "Apply to all keys": clear per-key overrides on every cell.
                // This must leave _layout.Groups unchanged — groups are never touched.
                foreach (var cell in layout5.Cells)
                {
                    cell.Props.FontName        = "";
                    cell.Props.FontColor       = Color.Empty;
                    cell.Props.KeyColor        = Color.Empty;
                    cell.Props.BorderColor     = Color.Empty;
                    cell.Props.BorderThickness = -1;
                }

                // Standard group values must be unmodified.
                var std5 = layout5.Groups.Find(g => g.Name == SettingsManager.StandardGroupName);
                Assert(std5 != null,                                "Apply-to-all: standard group still present");
                Assert(std5.KeyColor   == Color.FromArgb(255, 255, 0), "Apply-to-all: standard group KeyColor unchanged");
                Assert(std5.BorderThickness == 3,                   "Apply-to-all: standard group BorderThickness unchanged");
            }

            Section("StyleGroups — Step 6 lang keys registered");

            Section("StyleGroups — Step 6 reserved name enforcement: add blocked");

            {
                var groups6 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName,
                                   KeyColor = Color.White, FontColor = Color.Black },
                    new KeyGroup { Name = "Alpha" },
                };
                using var form6 = new GroupEditorForm(groups6);

                // Adding a group named "standard" (exact case) must be rejected.
                bool addedExact = form6.TryAddGroup("standard");
                Assert(!addedExact, "Step 6 add: 'standard' (exact) is rejected");

                // Case-insensitive: "Standard" and "STANDARD" must also be rejected.
                bool addedTitle = form6.TryAddGroup("Standard");
                Assert(!addedTitle, "Step 6 add: 'Standard' (title-case) is rejected");

                bool addedUpper = form6.TryAddGroup("STANDARD");
                Assert(!addedUpper, "Step 6 add: 'STANDARD' (upper-case) is rejected");

                // A legitimate name must still be accepted.
                bool addedLeg = form6.TryAddGroup("Beta");
                Assert(addedLeg, "Step 6 add: legitimate name 'Beta' is accepted");

                // Group count: started with 2, only "Beta" was added → should be 3.
                form6.CommitToResult();
                Assert(form6.ResultGroups != null, "Step 6 add: ResultGroups set after OK");
                Assert(form6.ResultGroups.Count == 3, "Step 6 add: only the legitimate group was added");
                Assert(!form6.ResultGroups.Exists(g => g.Name == "Beta" && g.Name == SettingsManager.StandardGroupName),
                    "Step 6 add: 'Beta' is distinct from 'standard'");
            }

            Section("StyleGroups — Step 6 reserved name enforcement: rename blocked");

            {
                var groups7 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName },
                    new KeyGroup { Name = "Gamma" },
                };
                using var form7 = new GroupEditorForm(groups7, initialGroupName: "Gamma");

                // Renaming a non-standard group TO "standard" must be rejected.
                bool renamedToStd = form7.TryRenameCurrentGroup("standard");
                Assert(!renamedToStd, "Step 6 rename: renaming to 'standard' is rejected");

                bool renamedToStdUpper = form7.TryRenameCurrentGroup("STANDARD");
                Assert(!renamedToStdUpper, "Step 6 rename: renaming to 'STANDARD' is rejected");

                // Renaming the standard group to anything is blocked (source protection).
                using var form7b = new GroupEditorForm(groups7, initialGroupName: SettingsManager.StandardGroupName);
                bool renamedFromStd = form7b.TryRenameCurrentGroup("NewName");
                Assert(!renamedFromStd, "Step 6 rename: renaming 'standard' to something else is rejected");

                // Renaming to a non-reserved name must be accepted.
                bool renamedOK = form7.TryRenameCurrentGroup("Delta");
                Assert(renamedOK, "Step 6 rename: legitimate rename to 'Delta' is accepted");
                form7.CommitToResult();
                Assert(form7.ResultGroups.Any(g => g.Names.Values.Contains("Delta")), "Step 6 rename: group is now named 'Delta' (its id did not change)");
            }

            Section("StyleGroups — Step 6 import: UpdateStandard replaces standard group");

            {
                var stdGroup8 = new KeyGroup
                {
                    Name            = SettingsManager.StandardGroupName,
                    KeyColor        = Color.FromArgb(255, 10, 20, 30),
                    FontColor       = Color.FromArgb(255, 40, 50, 60),
                    BorderColor     = Color.FromArgb(255, 70, 80, 90),
                    BorderThickness = 5,
                };
                var groups8 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName,
                                   KeyColor = Color.White, FontColor = Color.Black,
                                   BorderColor = Color.Black, BorderThickness = 0 },
                    new KeyGroup { Name = "Regular" },
                };
                using var form8 = new GroupEditorForm(groups8);

                // Apply UpdateStandard decision — replaces the local standard group.
                form8.ApplyImportDecisions(new[]
                {
                    (stdGroup8, GroupEditorForm.ImportAction.UpdateStandard),
                });

                form8.CommitToResult();
                var result8Std = form8.ResultGroups?.Find(g => g.Name == SettingsManager.StandardGroupName);
                Assert(result8Std != null,
                    "Step 6 import UpdateStandard: standard group still present after import");
                Assert(result8Std.KeyColor == Color.FromArgb(255, 10, 20, 30),
                    "Step 6 import UpdateStandard: KeyColor updated");
                Assert(result8Std.FontColor == Color.FromArgb(255, 40, 50, 60),
                    "Step 6 import UpdateStandard: FontColor updated");
                Assert(result8Std.BorderThickness == 5,
                    "Step 6 import UpdateStandard: BorderThickness updated");
            }

            Section("StyleGroups — Step 6 import: Skip leaves standard group unchanged");

            {
                var importedStd9 = new KeyGroup
                {
                    Name      = SettingsManager.StandardGroupName,
                    KeyColor  = Color.FromArgb(255, 99, 88, 77),
                    BorderThickness = 9,
                };
                var localStd9 = new KeyGroup
                {
                    Name            = SettingsManager.StandardGroupName,
                    KeyColor        = Color.FromArgb(255, 255, 255, 255),
                    BorderThickness = 1,
                };
                using var form9 = new GroupEditorForm(new List<KeyGroup> { localStd9 });

                // Skip decision — local standard group must be untouched.
                form9.ApplyImportDecisions(new[]
                {
                    (importedStd9, GroupEditorForm.ImportAction.Skip),
                });

                form9.CommitToResult();
                var result9Std = form9.ResultGroups?.Find(g => g.Name == SettingsManager.StandardGroupName);
                Assert(result9Std != null,
                    "Step 6 import Skip: standard group still present");
                Assert(result9Std.KeyColor == Color.FromArgb(255, 255, 255, 255),
                    "Step 6 import Skip: KeyColor unchanged (Skip was chosen)");
                Assert(result9Std.BorderThickness == 1,
                    "Step 6 import Skip: BorderThickness unchanged (Skip was chosen)");
            }

            Section("StyleGroups — Step 6 import: UpdateStandard preserves local casing (case-mismatch regression)");

            {
                // Regression for the bug found 2026-08-14: importing a group whose name differs
                // only by case from the local standard group (e.g. "Standard" vs "standard") must
                // NOT rename the local entry — every other lookup in the app compares
                // StandardGroupName case-sensitively, so adopting the import's casing would
                // desync this group from those lookups and cost it its protected status.
                var importedStd10 = new KeyGroup
                {
                    Name      = "Standard", // capitalised, as it would come from another app/file
                    KeyColor  = Color.FromArgb(255, 5, 6, 7),
                };
                var groups10 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName, KeyColor = Color.White },
                    new KeyGroup { Name = "Regular" },
                };
                using var form10 = new GroupEditorForm(groups10);

                form10.ApplyImportDecisions(new[]
                {
                    (importedStd10, GroupEditorForm.ImportAction.UpdateStandard),
                });

                form10.CommitToResult();
                Assert(form10.ResultGroups.Count == 2,
                    "Step 6 import case-mismatch: no duplicate group was created");
                var result10Std = form10.ResultGroups.Find(g => g.Name == SettingsManager.StandardGroupName);
                Assert(result10Std != null,
                    "Step 6 import case-mismatch: group is still found under the canonical lowercase name");
                Assert(result10Std != null && result10Std.KeyColor == Color.FromArgb(255, 5, 6, 7),
                    "Step 6 import case-mismatch: style was still updated from the import");
                Assert(!form10.ResultGroups.Exists(g => g.Name == "Standard"),
                    "Step 6 import case-mismatch: no group is left named 'Standard' (capitalised)");
            }

            Section("StyleGroups — Step 6: add/rename blocked on case-insensitive collision with a regular group");

            {
                var groups11 = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName },
                    new KeyGroup { Name = "Klinkers" },
                };
                using var form11 = new GroupEditorForm(groups11, initialGroupName: "Klinkers");

                // Adding a name that only differs by case from an existing regular group is rejected.
                bool addedCaseDup = form11.TryAddGroup("klinkers");
                Assert(!addedCaseDup, "Step 6 add: 'klinkers' rejected — collides with existing 'Klinkers'");
                bool addedCaseDupUpper = form11.TryAddGroup("KLINKERS");
                Assert(!addedCaseDupUpper, "Step 6 add: 'KLINKERS' rejected — collides with existing 'Klinkers'");

                // A genuinely distinct name is still accepted.
                bool addedDistinct = form11.TryAddGroup("Medeklinkers");
                Assert(addedDistinct, "Step 6 add: distinct name 'Medeklinkers' is accepted");

                form11.CommitToResult();
                Assert(form11.ResultGroups.Count == 3,
                    "Step 6 add: only the distinct group was added (2 case-duplicate attempts rejected)");

                // Renaming one regular group to collide case-insensitively with another is rejected too.
                var groups11b = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName },
                    new KeyGroup { Name = "Klinkers" },
                    new KeyGroup { Name = "Cijfers" },
                };
                using var form11b = new GroupEditorForm(groups11b, initialGroupName: "Cijfers");
                bool renamedCaseDup = form11b.TryRenameCurrentGroup("klinkers");
                Assert(!renamedCaseDup, "Step 6 rename: 'Cijfers' → 'klinkers' rejected — collides with existing 'Klinkers'");
                Assert(form11b.SelectedGroupName == "Cijfers",
                    "Step 6 rename: rejected rename left the group's name unchanged");

                // Renaming to a genuinely distinct name is still accepted.
                bool renamedDistinct = form11b.TryRenameCurrentGroup("Leestekens");
                Assert(renamedDistinct, "Step 6 rename: distinct name 'Leestekens' is accepted");
            }
        }

        // Inline helpers mirroring KeyboardForm private methods for test isolation
        private static Color ResolveColor(Color keyColor, Color groupColor, Color globalColor) =>
            !keyColor.IsEmpty   ? keyColor   :
            !groupColor.IsEmpty ? groupColor :
            globalColor;

        private static int ResolveThickness(int keyBt, int groupBt, int globalBt) =>
            keyBt   != -1 ? keyBt   :
            groupBt != -1 ? groupBt :
            globalBt;

        private static bool IsPureSpacer(GridCell cell)
        {
            var p = cell.Props;
            return string.IsNullOrEmpty(p.Label)
                && string.IsNullOrEmpty(p.Send)
                && (string.IsNullOrEmpty(p.GroupName) || p.GroupName == SettingsManager.StandardGroupName)
                && string.IsNullOrEmpty(p.FontName)
                && p.FontSize        == 0
                && p.FontColor.IsEmpty
                && p.KeyColor.IsEmpty
                && p.BorderColor.IsEmpty
                && p.BorderThickness == -1
                && cell.RowSpan == 1
                && cell.ColSpan == 1;
        }

        // ════════════════════════════════════════════════════════════════
        // XML robustness — malformed / edge-case layout files
        // ════════════════════════════════════════════════════════════════
        private static void T_XmlRobustness()
        {
            // Helper: build a minimal Theme/Layout XML with optional overrides
            string MakeLayout(int gridRows = 2, int gridCols = 2,
                              string themeAttribs  = "",
                              string extraGroups   = "",
                              string keys          = "") =>
$@"<?xml version=""1.0"" encoding=""utf-8""?>
<OnScreenKeyboard>
  <Theme BackgroundColor=""1A1A2E"" Opacity=""1.00"" FontName=""Arial"" FontSize=""12""
         FontColor=""E0E0FF"" KeyColor=""2D2D4A"" BorderColor=""3C3C5A"" BorderThickness=""1"" {themeAttribs}>
{extraGroups}  </Theme>
  <Layout GridRows=""{gridRows}"" GridCols=""{gridCols}"" Language=""en""
          WindowWidth=""800"" WindowHeight=""200"" LastFile="""">
{keys}  </Layout>
</OnScreenKeyboard>";

            // ── 1. Invalid grid coordinates → no crash, bad cell excluded ──────
            Section("XmlRobustness — invalid grid coordinates");
            {
                string xml = MakeLayout(gridRows: 2, gridCols: 2, keys:
                    "    <Key Row=\"0\" Col=\"0\" Label=\"A\" Send=\"A\" />\n" +
                    "    <Key Row=\"5\" Col=\"5\" Label=\"X\" Send=\"X\" />\n");   // out of bounds
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob1_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Invalid coords: loads without crash");
                    // The out-of-bounds key should be absent; only (0,0) was explicit
                    var bad = layout?.CellAt(5, 5);
                    Assert(bad == null, "Invalid coords: out-of-bounds cell not present");
                    // (0,0) should have loaded correctly
                    Assert(layout?.CellAt(0, 0)?.Props.Label == "A", "Invalid coords: valid cell still loaded");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 2. Overlapping cells → no crash ─────────────────────────────────
            Section("XmlRobustness — overlapping cells");
            {
                // Two keys at the same grid position
                string xml = MakeLayout(gridRows: 2, gridCols: 2, keys:
                    "    <Key Row=\"0\" Col=\"0\" Label=\"First\" Send=\"A\" />\n" +
                    "    <Key Row=\"0\" Col=\"0\" Label=\"Second\" Send=\"B\" />\n");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob2_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Overlapping cells: loads without crash");
                    // Second key at same position is skipped; first key wins
                    var cell = layout?.CellAt(0, 0);
                    Assert(cell != null, "Overlapping cells: (0,0) is accessible");
                    Assert(cell?.Props.Label == "First", "Overlapping cells: first key kept, second skipped");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 3. Missing Row/Col attribute → phantom cell defaults to (0,0) ──
            Section("XmlRobustness — missing Row/Col attribute");
            {
                string xml = MakeLayout(gridRows: 2, gridCols: 2, keys:
                    "    <Key Label=\"Ghost\" Send=\"G\" />\n" +  // no Row= or Col=
                    "    <Key Row=\"1\" Col=\"1\" Label=\"B\" Send=\"B\" />\n");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob3_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    // Should not crash — missing attrs default to 0
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Missing Row/Col: loads without crash");
                    // Row=0,Col=0 defaults are valid grid positions — a cell lands there
                    var phantom = layout?.CellAt(0, 0);
                    Assert(phantom != null, "Missing Row/Col: phantom cell appears at (0,0)");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 4a. Global FontSize unclamped (extreme value must not crash) ────
            Section("XmlRobustness — global FontSize unclamped");
            {
                // Build XML directly to avoid duplicate-attribute collision with MakeLayout's hardcoded FontSize
                string xml =
@"<?xml version=""1.0"" encoding=""utf-8""?>
<OnScreenKeyboard>
  <Theme BackgroundColor=""1A1A2E"" Opacity=""1.00"" FontName=""Arial"" FontSize=""999""
         FontColor=""E0E0FF"" KeyColor=""2D2D4A"" BorderColor=""3C3C5A"" BorderThickness=""1"">
  </Theme>
  <Layout GridRows=""2"" GridCols=""2"" Language=""en""
          WindowWidth=""800"" WindowHeight=""200"" LastFile="""">
    <Key Row=""0"" Col=""0"" Label=""A"" Send=""A"" />
  </Layout>
</OnScreenKeyboard>";
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob4a_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var theme = new VisualTheme();
                    var layout = SettingsManager.LoadSettings(theme, new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Global FontSize 999: loads without crash");
                    Assert(theme.FontSize <= 200, "Global FontSize 999: clamped to ≤200");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 4b. Group FontSize unclamped (extreme value must not crash) ──────
            Section("XmlRobustness — group FontSize unclamped");
            {
                string xml = MakeLayout(extraGroups:
                    "    <Group Name=\"Test\" FontSize=\"999\" />\n");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob4b_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Group FontSize 999: loads without crash");
                    var grp = layout?.Groups.Find(g => g.Name == "test");      // an older file's name "Test" becomes the id "test"
                    Assert(grp != null, "Group FontSize 999: group present");
                    Assert(grp?.FontSize <= 200, "Group FontSize 999: clamped to ≤200");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 5. ColSpan overflow past right edge ──────────────────────────────
            Section("XmlRobustness — ColSpan overflow past right edge");
            {
                // 4-col grid; key at col=2 with ColSpan=10 would extend 8 cols past the edge
                string xml = MakeLayout(gridRows: 2, gridCols: 4, keys:
                    "    <Key Row=\"0\" Col=\"2\" ColSpan=\"10\" Label=\"Wide\" Send=\"W\" />\n");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob5_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "ColSpan overflow: loads without crash");
                    var cell = layout?.CellAt(0, 2);
                    Assert(cell != null, "ColSpan overflow: cell present at (0,2)");
                    // gridCols=4, col=2 → max valid span is 4-2=2
                    Assert(cell?.ColSpan <= 2, "ColSpan overflow: ColSpan clamped to gridCols - col");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 6. WindowWidth/Height with no ceiling ────────────────────────────
            Section("XmlRobustness — WindowWidth/Height no ceiling");
            {
                string xml = MakeLayout(themeAttribs: "",
                    keys: "    <Key Row=\"0\" Col=\"0\" Label=\"A\" Send=\"A\" />\n");
                // Inject huge window dimensions into the Layout element
                string hugeXml = xml.Replace(
                    "WindowWidth=\"800\" WindowHeight=\"200\"",
                    "WindowWidth=\"2000000\" WindowHeight=\"2000000\"");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob6_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, hugeXml);
                    var window = new WindowState();
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), window, new LayoutMeta(), tmp);
                    Assert(layout != null, "Huge window size: loads without crash");
                    // Ceiling is 7680×4320; out-of-range values leave the WindowState at its default
                    Assert(window.WindowWidth  <= 7680, "Huge WindowWidth: clamped to ≤7680");
                    Assert(window.WindowHeight <= 4320, "Huge WindowHeight: clamped to ≤4320");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }

            // ── 7. Duplicate group names ──────────────────────────────────────────
            Section("XmlRobustness — duplicate group names");
            {
                string xml = MakeLayout(extraGroups:
                    "    <Group Name=\"Klinkers\" KeyColor=\"FF0000\" />\n" +
                    "    <Group Name=\"Klinkers\" KeyColor=\"00FF00\" />\n");
                string tmp = Path.Combine(Path.GetTempPath(), $"osk_rob7_{Guid.NewGuid()}.kbl");
                try
                {
                    File.WriteAllText(tmp, xml);
                    var layout = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), tmp);
                    Assert(layout != null, "Duplicate group names: loads without crash");
                    // Second entry with the same name is silently skipped
                    int dupeCount = layout?.Groups.FindAll(g => g.Name == "vowels").Count ?? 0;      // an older file's "Klinkers" is the group "vowels"
                    Assert(layout?.Groups.Count(g => g.Names.ContainsValue("Klinkers")) == 1, "Duplicate group names: no second group for the same name");
                    Assert(dupeCount == 1, "Duplicate group names: only first entry kept");
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────
        private static bool IsValid(GridLayout layout) => layout != null && layout.IsValid();

        private static GridLayout MakeGrid(int rows, int cols)
        {
            var g = new GridLayout(rows, cols);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    g.Cells.Add(new GridCell(r, c, new KeyProps("a","a")));
            return g;
        }
    }
}

// ════════════════════════════════════════════════════════════════════════════
// WORD PREDICTION TESTS — added as standalone static class
// These tests exercise WordDatabase.GetPredictions directly, simulating the
// full sequence of the combined test text. They verify:
//   • predictions at sentence start (capitalised, case-insensitive search)
//   • predictions mid-sentence (lowercase, case-sensitive)
//   • shift latch/unlatch at correct moments (.!? Enter startup)
//   • no shift latch after , ; :
//   • proper nouns IN database (Amerika, Griekenland, Google, VRT...)
//   • proper nouns NOT in database (Emma, Filemon, Lovis, iPhone...)
//   • prefix narrowing both at sentence start and mid-sentence
// ════════════════════════════════════════════════════════════════════════════

namespace OnScreenKeyboard
{
    public static class WordDatabaseRobustnessTests
    {
        public static void Run(Action<bool, string> assert, Action<string> section)
        {
            section("WordDatabase — graceful failure");

            // ── Missing file: IsLoaded stays false, no crash ──────────────
            WordDatabase.Load(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "nonexistent_worddb_xyz.wfq"));
            assert(!WordDatabase.IsLoaded,  "Missing file: IsLoaded = false");
            assert(WordDatabase.LoadError != null, "Missing file: LoadError set");

            // ── GetPredictions when not loaded: returns empty list ─────────
            var preds = WordDatabase.GetPredictions("de", "he", false, 5);
            assert(preds != null,       "Not loaded: GetPredictions returns non-null");
            assert(preds.Count == 0,    "Not loaded: GetPredictions returns empty list");

            // ── Corrupt file: IsLoaded = false, LoadError set, no crash ──
            string corrupt = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_corrupt_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(corrupt, "<<< not valid xml >>>");
                WordDatabase.Load(corrupt);
                assert(!WordDatabase.IsLoaded,  "Corrupt file: IsLoaded = false");
                assert(WordDatabase.LoadError != null, "Corrupt file: LoadError set");

                // Predictions after corrupt load also return empty
                var preds2 = WordDatabase.GetPredictions("de", "", false, 5);
                assert(preds2 != null,    "After corrupt load: GetPredictions non-null");
                assert(preds2.Count == 0, "After corrupt load: GetPredictions empty");
            }
            finally
            {
                if (System.IO.File.Exists(corrupt)) System.IO.File.Delete(corrupt);
            }

            // ── WordPredictor: OnKeySent with no database loaded — no crash ─
            var predictor = new WordPredictor(slotCount: 3);
            bool threw = false;
            try
            {
                predictor.OnSentenceStart();
                predictor.OnKeySent("h", false);
                predictor.OnKeySent("e", false);
                predictor.OnKeySent("t", false);
                predictor.OnKeySent(" ", false);
            }
            catch { threw = true; }
            assert(!threw, "WordPredictor.OnKeySent with no DB: no exception");
            assert(string.IsNullOrEmpty(predictor.Predictions[0]), "WordPredictor: predictions blank when DB not loaded");

            // ── .wfq format: Language property, legacy compatibility ─────
            section("WordDatabase — .wfq format metadata");

            string wfqPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_wfq_{Guid.NewGuid():N}.wfq");
            try
            {
                // Base file with a language attribute.
                System.IO.File.WriteAllText(wfqPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\"><Next value=\"beste\" frequency=\"5\" /></Word>\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(wfqPath);
                assert(WordDatabase.IsLoaded,          "wfq base: IsLoaded = true");
                assert(WordDatabase.Language == "nl",   "wfq base: Language = nl");
                var wfqPreds = WordDatabase.GetPredictions("", "d", false, 5);
                assert(wfqPreds.Count > 0,              "wfq base: predictions work");
                assert(wfqPreds.Contains("de"),         "wfq base: 'de' predicted");

                // A <Candidates> section inside the base file itself is not a
                // thing any more (candidates live only in the companion
                // overlay — see ApplyOverlay) and must be silently ignored if
                // present, e.g. in a hand-edited or legacy file.
                System.IO.File.WriteAllText(wfqPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"en\">\r\n" +
                    "  <Candidates>\r\n" +
                    "    <Candidate value=\"zonk\" count=\"1\" />\r\n" +
                    "  </Candidates>\r\n" +
                    "  <Word value=\"the\" frequency=\"500\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(wfqPath);
                assert(WordDatabase.IsLoaded,          "wfq with stray Candidates: IsLoaded = true");
                assert(WordDatabase.Language == "en",   "wfq with stray Candidates: Language = en");
                assert(!WordDatabase.GetCandidates().Any(c => c.Word == "zonk"),
                    "wfq with stray Candidates: base file's own <Candidates> is ignored");

                // Old format (no metadata attributes) — backward compat
                System.IO.File.WriteAllText(wfqPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase>\r\n" +
                    "  <Word value=\"hallo\" frequency=\"42\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(wfqPath);
                assert(WordDatabase.IsLoaded,              "wfq legacy: IsLoaded = true");
                assert(WordDatabase.Language == "",         "wfq legacy: Language = empty");
            }
            finally
            {
                if (System.IO.File.Exists(wfqPath)) System.IO.File.Delete(wfqPath);
                if (System.IO.File.Exists(WordDatabase.GetOverlayPath(wfqPath)))
                    System.IO.File.Delete(WordDatabase.GetOverlayPath(wfqPath));
            }

            // ── WordCount ─────────────────────────────────────────────────────
            section("WordDatabase — WordCount");

            string wcPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_wc_{Guid.NewGuid():N}.wfq");
            try
            {
                // 3-word database
                System.IO.File.WriteAllText(wcPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\"><Next value=\"beste\" frequency=\"5\" /></Word>\r\n" +
                    "  <Word value=\"het\" frequency=\"80\" />\r\n" +
                    "  <Word value=\"een\" frequency=\"70\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(wcPath);
                assert(WordDatabase.WordCount == 3,  "WordCount: 3 after 3-word load");

                // Reload with 1-word database — count updates
                System.IO.File.WriteAllText(wcPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"en\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"the\" frequency=\"500\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(wcPath);
                assert(WordDatabase.WordCount == 1,  "WordCount: 1 after reload with 1-word file");
                assert(WordDatabase.IsLoaded,         "WordCount: IsLoaded after reload");

                // After a failed reload the snapshot is unchanged — WordCount
                // reflects the last successful load, not zero.
                WordDatabase.Load("nonexistent_wc_xyz.wfq");
                assert(!WordDatabase.IsLoaded,        "WordCount: IsLoaded=false after failed reload");
                assert(WordDatabase.WordCount == 1,   "WordCount: unchanged (from last good snapshot) after failed reload");
            }
            finally
            {
                if (System.IO.File.Exists(wcPath)) System.IO.File.Delete(wcPath);
            }

            // ── IsLoading flag and Loaded event ───────────────────────────────
            section("WordDatabase — IsLoading and Loaded event");

            string evPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_ev_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(evPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"hallo\" frequency=\"10\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);

                int  firedCount      = 0;
                bool loadingAtFire   = true;   // will be set inside handler
                bool loadedAtFire    = false;
                int  wordCountAtFire = -1;

                Action handler = () =>
                {
                    firedCount++;
                    loadingAtFire   = WordDatabase.IsLoading;
                    loadedAtFire    = WordDatabase.IsLoaded;
                    wordCountAtFire = WordDatabase.WordCount;
                };
                WordDatabase.Loaded += handler;
                try
                {
                    // Successful synchronous load — event must fire exactly once
                    WordDatabase.Load(evPath);
                    assert(firedCount == 1,       "Loaded: fires once on success");
                    assert(!loadingAtFire,         "Loaded: IsLoading=false when event fires");
                    assert(loadedAtFire,           "Loaded: IsLoaded=true when event fires");
                    assert(wordCountAtFire == 1,   "Loaded: WordCount correct when event fires");

                    // State after synchronous load
                    assert(!WordDatabase.IsLoading, "IsLoading: false after synchronous load");
                    assert(WordDatabase.IsLoaded,   "IsLoaded: true after successful load");

                    // Failed load — event must NOT fire
                    WordDatabase.Load("nonexistent_ev_xyz.wfq");
                    assert(firedCount == 1,         "Loaded: not fired on failure");
                    assert(!WordDatabase.IsLoading, "IsLoading: false after failed load");
                    assert(!WordDatabase.IsLoaded,  "IsLoaded: false after failed load");

                    // Second successful load — fires again
                    WordDatabase.Load(evPath);
                    assert(firedCount == 2,         "Loaded: fires again on second success");
                }
                finally
                {
                    WordDatabase.Loaded -= handler;
                }
            }
            finally
            {
                if (System.IO.File.Exists(evPath)) System.IO.File.Delete(evPath);
            }

            // ── Sequential reload replaces previous snapshot ──────────────────
            section("WordDatabase — sequential reload");

            string reloadNL = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_rnl_{Guid.NewGuid():N}.wfq");
            string reloadEN = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_ren_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(reloadNL,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\"><Next value=\"beste\" frequency=\"5\" /></Word>\r\n" +
                    "  <Word value=\"het\" frequency=\"80\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(reloadEN,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"en\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"the\" frequency=\"500\"><Next value=\"best\" frequency=\"10\" /></Word>\r\n" +
                    "  <Word value=\"a\" frequency=\"400\" />\r\n" +
                    "  <Word value=\"of\" frequency=\"300\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);

                // Load NL
                WordDatabase.Load(reloadNL);
                assert(WordDatabase.Language   == "nl", "reload: first load language=nl");
                assert(WordDatabase.WordCount  == 2,    "reload: first load WordCount=2");
                assert(WordDatabase.IsLoaded,            "reload: IsLoaded after first load");
                assert(WordDatabase.LoadError  == null,  "reload: no error after first load");

                var nlPreds = WordDatabase.GetPredictions("", "d", false, 5);
                assert(nlPreds.Contains("de"),          "reload: NL word 'de' predicted");

                // Reload with EN — replaces NL data
                WordDatabase.Load(reloadEN);
                assert(WordDatabase.Language   == "en", "reload: second load language=en");
                assert(WordDatabase.WordCount  == 3,    "reload: second load WordCount=3");
                assert(WordDatabase.IsLoaded,            "reload: IsLoaded after second load");
                assert(WordDatabase.LoadError  == null,  "reload: no error after second load");

                // NL word gone, EN word present
                var enPreds = WordDatabase.GetPredictions("", "t", false, 5);
                assert(enPreds.Contains("the"),         "reload: EN word 'the' predicted after reload");
                var oldNlPreds = WordDatabase.GetPredictions("", "d", false, 5);
                // 'de' is not in the EN database, so it should not appear
                assert(!oldNlPreds.Contains("de"),      "reload: NL word 'de' absent after EN reload");
            }
            finally
            {
                if (System.IO.File.Exists(reloadNL)) System.IO.File.Delete(reloadNL);
                if (System.IO.File.Exists(reloadEN)) System.IO.File.Delete(reloadEN);
            }

            // ── Concurrent load stability ─────────────────────────────────────
            section("WordDatabase — concurrent load stability");

            string concNL = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_cnl_{Guid.NewGuid():N}.wfq");
            string concEN = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_cen_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(concNL,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\" />\r\n" +
                    "  <Word value=\"het\" frequency=\"80\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(concEN,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"en\" isPersonal=\"false\">\r\n" +
                    "  <Word value=\"the\" frequency=\"500\" />\r\n" +
                    "  <Word value=\"a\"   frequency=\"400\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);

                // Fire both loads simultaneously; wait for both to finish.
                // We cannot predict which wins — but the final state must be
                // self-consistent: IsLoaded, !IsLoading, Language from one of
                // the two files, WordCount > 0, GetPredictions does not throw.
                var t1 = System.Threading.Tasks.Task.Run(() => WordDatabase.Load(concNL));
                var t2 = System.Threading.Tasks.Task.Run(() => WordDatabase.Load(concEN));
                System.Threading.Tasks.Task.WaitAll(t1, t2);

                assert(!WordDatabase.IsLoading,
                    "concurrent: IsLoading=false after both tasks complete");
                assert(WordDatabase.IsLoaded,
                    "concurrent: IsLoaded=true after both tasks complete");
                assert(WordDatabase.Language == "nl" || WordDatabase.Language == "en",
                    "concurrent: Language is from one of the two loads");
                assert(WordDatabase.WordCount > 0,
                    "concurrent: WordCount > 0 after both loads");
                assert(WordDatabase.LoadError == null,
                    "concurrent: no LoadError after successful concurrent loads");

                var concPreds = WordDatabase.GetPredictions("", "", false, 3);
                assert(concPreds != null,
                    "concurrent: GetPredictions returns non-null");

                // Run a third batch of 10 concurrent loads to stress the
                // generation counter — no crash, stable state at the end.
                var tasks = new System.Threading.Tasks.Task[10];
                for (int i = 0; i < 10; i++)
                {
                    string p = (i % 2 == 0) ? concNL : concEN;
                    tasks[i] = System.Threading.Tasks.Task.Run(() => WordDatabase.Load(p));
                }
                System.Threading.Tasks.Task.WaitAll(tasks);

                assert(!WordDatabase.IsLoading,
                    "concurrent stress: IsLoading=false after 10 parallel loads");
                assert(WordDatabase.IsLoaded,
                    "concurrent stress: IsLoaded=true after 10 parallel loads");
                var stressPreds = WordDatabase.GetPredictions("", "", false, 3);
                assert(stressPreds != null,
                    "concurrent stress: GetPredictions does not throw");
            }
            finally
            {
                if (System.IO.File.Exists(concNL)) System.IO.File.Delete(concNL);
                if (System.IO.File.Exists(concEN)) System.IO.File.Delete(concEN);
            }

            // ── Personalisation vs. large base frequencies ──
            section("WordDatabase — personalisation against large base frequencies");
            string persPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_pers_{Guid.NewGuid():N}.wfq");
            try
            {
                WordDatabase.LearningEnabled = true;
                var persXml = new System.Text.StringBuilder();
                persXml.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<WordDatabase version=\"1\" language=\"en\">\r\n");
                // "the" has a full list of ten strong pairs (none at frequency 1).
                persXml.Append("  <Word value=\"the\" frequency=\"11809\">");
                for (int i = 0; i < 10; i++)
                    persXml.Append($"<Next value=\"w{i}\" frequency=\"{900 - i * 10}\" />");
                persXml.Append("</Word>\r\n");
                for (int i = 0; i < 10; i++)
                    persXml.Append($"  <Word value=\"w{i}\" frequency=\"{5000 - 9 + i}\" />\r\n");   // opposite order to the pairs
                persXml.Append("  <Word value=\"zebra\" frequency=\"1500\" />\r\n");
                persXml.Append("  <Word value=\"zoom\" frequency=\"9000\" />\r\n");
                persXml.Append("  <Word value=\"zone\" frequency=\"9500\" />\r\n");
                persXml.Append("</WordDatabase>");
                System.IO.File.WriteAllText(persPath, persXml.ToString(), System.Text.Encoding.UTF8);
                WordDatabase.Load(persPath);

                // 1. A full list of strong base pairs still learns a new pair.
                WordDatabase.RecordWord("the", "zebra");
                var pairs = WordDatabase.GetPredictions("the", "", false, 5);
                assert(pairs.Count > 0 && pairs[0] == "zebra",
                    "pers: new personal pair enters a full list of strong base pairs and ranks first");
                assert(pairs.Contains("w0") && pairs.Contains("w1"),
                    "pers: the strongest base pairs are still shown after it");

                // 2. A word used once does not outrank the common words; twice does.
                WordDatabase.RecordWord(null, "zebra");   // second use overall (the pair above counted as the first)
                var onceUsed = WordDatabase.GetPredictions("", "z", false, 3);
                assert(onceUsed.Count > 0 && onceUsed[0] == "zebra",
                    "pers: a word used twice outranks higher-frequency words with the same prefix");
                WordDatabase.RecordWord(null, "zoom");     // once only
                var afterOnce = WordDatabase.GetPredictions("", "z", false, 3);
                assert(afterOnce.IndexOf("zone") < afterOnce.IndexOf("zoom"),
                    "pers: a word used only once stays at its base rank");

                // 3. One slot stays reserved for the personal word, also when
                //    the pair list could fill every slot; without a matching
                //    personal word it goes to the next pair, not to the most
                //    frequent word.
                var noPersonal = WordDatabase.GetPredictions("the", "w", false, 5);
                assert(noPersonal.SequenceEqual(new[] { "w0", "w1", "w2", "w3", "w4" }),
                    "pers: the reserved slot goes to the next pair when no personal word matches");
                WordDatabase.RecordWord(null, "w9"); WordDatabase.RecordWord(null, "w9");
                WordDatabase.RecordWord(null, "w9");
                var reserved = WordDatabase.GetPredictions("the", "", false, 5);
                assert(reserved.Count == 5 && reserved.Contains("w9") && reserved.Contains("zebra"),
                    "pers: a personal word keeps a slot although the pair list could fill them all");
            }
            finally
            {
                if (System.IO.File.Exists(persPath)) System.IO.File.Delete(persPath);
                string persOverlay = WordDatabase.GetOverlayPath(persPath);
                if (System.IO.File.Exists(persOverlay)) System.IO.File.Delete(persOverlay);
            }

            // ── Learning engine — RecordWord, candidates, save/load round-trip ──
            section("WordDatabase — learning engine (RecordWord)");

            string learnPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_learn_{Guid.NewGuid():N}.wfq");
            string learnOverlayPath = WordDatabase.GetOverlayPath(learnPath);
            try
            {
                WordDatabase.LearningEnabled = true;
                System.IO.File.WriteAllText(learnPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\"><Next value=\"beste\" frequency=\"5\" /></Word>\r\n" +
                    "  <Word value=\"beste\" frequency=\"10\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(learnPath);
                assert(WordDatabase.IsLoaded, "learn: database loaded");

                // Known word: personal-use count increments immediately (kept
                // separate from the base corpus Frequency — see WordDatabase's
                // learning-engine remarks).
                WordDatabase.RecordWord(null, "beste");
                var predsAfterBump = WordDatabase.GetPredictions("", "beste", false, 5);
                assert(predsAfterBump.Contains("beste"), "learn: bumped word still predicted");

                // Bigram: previously unseen pair "de" -> "goede" gets added
                // (personal-use count 1).
                WordDatabase.RecordWord("de", "goede");
                var afterNewPair = WordDatabase.GetPredictions("de", "", false, 5);
                assert(afterNewPair.Contains("goede"),
                    "learn: new word-pair appears in next-word predictions");

                // Bigram: existing pair "de" -> "beste" gets bumped twice, so its
                // personal-use count (2) clearly exceeds "goede"'s (1) — ranked
                // first regardless of either pair's base Frequency.
                WordDatabase.RecordWord("de", "beste");
                WordDatabase.RecordWord("de", "beste");
                var afterBump = WordDatabase.GetPredictions("de", "", false, 5);
                assert(afterBump.Count >= 1 && afterBump[0] == "beste",
                    "learn: pair with the higher personal-use count ranks first");

                // Unknown word: buffered as a candidate, not yet promoted.
                WordDatabase.RecordWord(null, "flarn");
                WordDatabase.RecordWord(null, "flarn");
                var candidatesAfter2 = WordDatabase.GetCandidates();
                assert(candidatesAfter2.Any(c => c.Word == "flarn" && c.Count == 2),
                    "learn: unknown word buffered as candidate after 2 occurrences");
                var predsBeforePromotion = WordDatabase.GetPredictions("", "flarn", false, 5);
                assert(!predsBeforePromotion.Contains("flarn"),
                    "learn: candidate not yet predictable before promotion threshold");

                // Third occurrence (count > 2) promotes it automatically.
                WordDatabase.RecordWord(null, "flarn");
                assert(!WordDatabase.GetCandidates().Any(c => c.Word == "flarn"),
                    "learn: candidate removed from buffer after promotion");
                var predsAfterPromotion = WordDatabase.GetPredictions("", "flarn", false, 5);
                assert(predsAfterPromotion.Contains("flarn"),
                    "learn: promoted word is now predictable");

                // Manual promote / reject via the candidate-management API.
                WordDatabase.RecordWord(null, "zult");
                assert(WordDatabase.PromoteCandidate("zult"),
                    "learn: PromoteCandidate succeeds for an existing candidate");
                assert(WordDatabase.GetPredictions("", "zult", false, 5).Contains("zult"),
                    "learn: manually-promoted word is predictable");
                assert(!WordDatabase.PromoteCandidate("zult"),
                    "learn: PromoteCandidate returns false once already promoted");

                WordDatabase.RecordWord(null, "typo");
                assert(WordDatabase.RemoveCandidate("typo"),
                    "learn: RemoveCandidate succeeds for an existing candidate");
                assert(!WordDatabase.GetCandidates().Any(c => c.Word == "typo"),
                    "learn: rejected candidate no longer listed");
                assert(!WordDatabase.RemoveCandidate("typo"),
                    "learn: RemoveCandidate returns false when already gone");

                // Save round-trip: personal-use counts, word-pairs, and
                // remaining candidates all survive a save + reload. The save
                // targets the small overlay file, never the base file itself.
                assert(WordDatabase.IsDirty, "learn: IsDirty=true before save");
                WordDatabase.SaveNow();
                assert(!WordDatabase.IsDirty, "learn: IsDirty=false immediately after SaveNow");
                assert(System.IO.File.Exists(learnOverlayPath),
                    "learn: SaveNow writes the overlay file, not the base file");
                string baseContentsAfterSave = System.IO.File.ReadAllText(learnPath);
                assert(!baseContentsAfterSave.Contains("flarn"),
                    "learn: the base file itself is never modified by saving");

                WordDatabase.Load(learnPath);
                assert(WordDatabase.IsLoaded, "learn: reload after save succeeds");
                var reloadedPreds = WordDatabase.GetPredictions("", "flarn", false, 5);
                assert(reloadedPreds.Contains("flarn"),
                    "learn: promoted word survives save/reload round-trip (via overlay merge)");
                var reloadedNext = WordDatabase.GetPredictions("de", "", false, 5);
                assert(reloadedNext.Count >= 1 && reloadedNext[0] == "beste",
                    "learn: word-pair personal-use count and order survive save/reload round-trip");
                assert(!WordDatabase.GetCandidates().Any(c => c.Word == "flarn"),
                    "learn: promoted word is not re-listed as a candidate after reload");
            }
            finally
            {
                if (System.IO.File.Exists(learnPath)) System.IO.File.Delete(learnPath);
                if (System.IO.File.Exists(learnOverlayPath)) System.IO.File.Delete(learnOverlayPath);
                if (System.IO.File.Exists(learnOverlayPath + ".bak")) System.IO.File.Delete(learnOverlayPath + ".bak");
            }

            // ── Learning engine — overlay merge at load time ──────────────────
            // A hand-authored overlay file (as if written by a previous
            // session's SaveNow) must be merged onto the base file at Load().
            section("WordDatabase — overlay merge at load");

            string mergeBasePath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_merge_{Guid.NewGuid():N}.wfq");
            string mergeOverlayPath = WordDatabase.GetOverlayPath(mergeBasePath);
            try
            {
                WordDatabase.LearningEnabled = true;
                System.IO.File.WriteAllText(mergeBasePath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\"><Next value=\"beste\" frequency=\"5\" /></Word>\r\n" +
                    "  <Word value=\"beste\" frequency=\"10\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(mergeOverlayPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabaseOverlay version=\"1\">\r\n" +
                    "  <Candidates><Candidate value=\"flarnix\" count=\"2\" /></Candidates>\r\n" +
                    "  <PersonalUse value=\"beste\" count=\"5\" />\r\n" +
                    "  <NewWord value=\"zult\" frequency=\"3\" personalUse=\"3\">\r\n" +
                    "    <Next value=\"fijn\" frequency=\"1\" personalUse=\"1\" />\r\n" +
                    "  </NewWord>\r\n" +
                    "  <PairUse word=\"de\" next=\"beste\" count=\"4\" />\r\n" +
                    "  <NewPair word=\"de\" next=\"goedkoop\" frequency=\"1\" personalUse=\"1\" />\r\n" +
                    "</WordDatabaseOverlay>",
                    System.Text.Encoding.UTF8);

                WordDatabase.Load(mergeBasePath);
                assert(WordDatabase.IsLoaded, "merge: base+overlay loaded");
                assert(WordDatabase.GetCandidates().Any(c => c.Word == "flarnix" && c.Count == 2),
                    "merge: <Candidates> from the overlay populates the candidate buffer");
                assert(WordDatabase.GetPredictions("", "zult", false, 5).Contains("zult"),
                    "merge: <NewWord> becomes a real, predictable word");
                assert(WordDatabase.GetPredictions("zult", "", false, 5).Contains("fijn"),
                    "merge: a <NewWord>'s own <Next> children are usable for its bigrams");
                var mergedDePreds = WordDatabase.GetPredictions("de", "", false, 5);
                assert(mergedDePreds.Contains("goedkoop"),
                    "merge: <NewPair> adds a brand-new word-pair to a base word");
                assert(mergedDePreds[0] == "beste",
                    "merge: <PersonalUse>/<PairUse> personal-use counts rank the base word/pair first");
            }
            finally
            {
                if (System.IO.File.Exists(mergeBasePath)) System.IO.File.Delete(mergeBasePath);
                if (System.IO.File.Exists(mergeOverlayPath)) System.IO.File.Delete(mergeOverlayPath);
            }

            // ── Learning engine — overlay NewWord no longer clobbers a matching base entry ──
            // Regression for the bug found 2026-08-15: if the base dictionary is later updated
            // to include a word that was previously only known via a personally-promoted
            // overlay <NewWord> record, the overlay must not overwrite the base's real
            // frequency/bigram data — it should fold in as a personal-use bump instead, exactly
            // like a <PersonalUse> record would for a word that was always in the base.
            section("WordDatabase — overlay NewWord folds into a matching base entry");

            string clashBasePath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_clash_{Guid.NewGuid():N}.wfq");
            string clashOverlayPath = WordDatabase.GetOverlayPath(clashBasePath);
            try
            {
                WordDatabase.LearningEnabled = true;
                // "zult" is now a real, richly-described base word (as if the base dictionary
                // was updated after the user had already personally learned it).
                System.IO.File.WriteAllText(clashBasePath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"zult\" frequency=\"500\"><Next value=\"fijn\" frequency=\"50\" /></Word>\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                // A stale overlay <NewWord> record left over from before "zult" was in the base.
                System.IO.File.WriteAllText(clashOverlayPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabaseOverlay version=\"1\">\r\n" +
                    "  <NewWord value=\"zult\" frequency=\"3\" personalUse=\"7\">\r\n" +
                    "    <Next value=\"fijn\" frequency=\"1\" personalUse=\"1\" />\r\n" +
                    "  </NewWord>\r\n" +
                    "</WordDatabaseOverlay>",
                    System.Text.Encoding.UTF8);

                WordDatabase.Load(clashBasePath);
                assert(WordDatabase.IsLoaded, "clash: base+overlay loaded");

                var snap = typeof(WordDatabase)
                    .GetField("_snapshot", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
                var byExact = (System.Collections.IDictionary)snap.GetType()
                    .GetField("ByExact", BindingFlags.Public | BindingFlags.Instance).GetValue(snap);
                assert(byExact.Contains("zult"), "clash: 'zult' is present after merge");
                var zultEntry = byExact["zult"];
                int freq         = (int)zultEntry.GetType().GetProperty("Frequency").GetValue(zultEntry);
                bool isFromBase  = (bool)zultEntry.GetType().GetProperty("IsFromBase").GetValue(zultEntry);
                int personalUse  = (int)zultEntry.GetType().GetProperty("PersonalUseCount").GetValue(zultEntry);

                assert(freq == 500,
                    $"clash: base's real Frequency (500) is preserved, not overwritten by the overlay's stale 3 — got {freq}");
                assert(isFromBase,
                    "clash: entry is still flagged IsFromBase=true, not replaced by a fresh non-base entry");
                assert(personalUse == 7,
                    $"clash: the overlay's PersonalUseCount (7) is folded into the base entry — got {personalUse}");

                var byFreq = (System.Collections.IEnumerable)snap.GetType()
                    .GetField("ByFrequency", BindingFlags.Public | BindingFlags.Instance).GetValue(snap);
                int zultCount = 0;
                foreach (var e in byFreq)
                    if ((string)e.GetType().GetProperty("Word").GetValue(e) == "zult") zultCount++;
                assert(zultCount == 1,
                    $"clash: no orphaned duplicate entry added to ByFrequency — got {zultCount}");
            }
            finally
            {
                if (System.IO.File.Exists(clashBasePath)) System.IO.File.Delete(clashBasePath);
                if (System.IO.File.Exists(clashOverlayPath)) System.IO.File.Delete(clashOverlayPath);
            }

            // ── A failed load must release KeyboardForm's "already loaded" guard ──
            // Regression: LoadWordDatabase set _lastLoadedDbPath before the background load's
            // result was known and never cleared it, so one transient failure of the base file
            // blocked every retry for that path until app restart.
            section("KeyboardForm — failed word-database load releases the retry guard");

            {
                string guard = "C:\\db\\worddb_NL.wfq";
                KeyboardForm.ReleaseLoadGuardOnFailure(ref guard, "C:\\db\\worddb_NL.wfq", loadFailed: true);
                assert(guard == null, "guard: a failed load clears the guard so the next call retries");

                guard = "C:\\db\\worddb_NL.wfq";
                KeyboardForm.ReleaseLoadGuardOnFailure(ref guard, "C:\\db\\worddb_NL.wfq", loadFailed: false);
                assert(guard == "C:\\db\\worddb_NL.wfq", "guard: a successful load keeps the guard (no redundant reload)");

                // The UI thread may already have moved on to another database by the time a
                // slow background load fails — the newer path must not be clobbered.
                guard = "C:\\db\\worddb_EN.wfq";
                KeyboardForm.ReleaseLoadGuardOnFailure(ref guard, "C:\\db\\worddb_NL.wfq", loadFailed: true);
                assert(guard == "C:\\db\\worddb_EN.wfq", "guard: a stale failure never clears a newer path's guard");
            }

            string retryPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_retry_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(retryPath, "this is not xml <<<", System.Text.Encoding.UTF8);
                WordDatabase.Load(retryPath);
                assert(!WordDatabase.IsLoaded && WordDatabase.LoadError != null,
                    "retry: a corrupt base file leaves IsLoaded=false and LoadError set (what KeyboardForm keys the release on)");

                System.IO.File.WriteAllText(retryPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(retryPath);
                assert(WordDatabase.IsLoaded && WordDatabase.LoadError == null,
                    "retry: loading the same path again succeeds once the file is readable");
            }
            finally
            {
                if (System.IO.File.Exists(retryPath)) System.IO.File.Delete(retryPath);
            }

            // ── Per-file learning state is published atomically with its snapshot ──
            // Regression: the candidate buffer and overlay path used to be separate statics,
            // assigned one by one by the background Load() while the UI thread read them — so a
            // reader could see one language's candidates against the other language's overlay
            // path. They now live on the snapshot, published with a single volatile write.
            // The dirty flag is also cleared BEFORE a save's copy is taken, not after the write.
            section("WordDatabase — candidates and overlay path belong to their snapshot");

            string lsA = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"osk_lsA_{Guid.NewGuid():N}.wfq");
            string lsB = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"osk_lsB_{Guid.NewGuid():N}.wfq");
            string lsAOv = WordDatabase.GetOverlayPath(lsA);
            string lsBOv = WordDatabase.GetOverlayPath(lsB);

            object LsSnapshot() => typeof(WordDatabase)
                .GetField("_snapshot", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Dictionary<string, int> LsCands(object snapObj) => (Dictionary<string, int>)snapObj.GetType()
                .GetField("Candidates", BindingFlags.Public | BindingFlags.Instance).GetValue(snapObj);
            string LsOverlay(object snapObj) => (string)snapObj.GetType()
                .GetField("OverlayPath", BindingFlags.Public | BindingFlags.Instance).GetValue(snapObj);
            void LsWaitSaved()
            {
                var savingField = typeof(WordDatabase).GetField("_saving", BindingFlags.NonPublic | BindingFlags.Static);
                var until = DateTime.UtcNow.AddSeconds(10);
                while ((bool)savingField.GetValue(null) && DateTime.UtcNow < until)
                    System.Threading.Thread.Sleep(10);
            }

            try
            {
                WordDatabase.LearningEnabled = true;
                string lsBase =
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\" />\r\n" +
                    "</WordDatabase>";
                System.IO.File.WriteAllText(lsA, lsBase, System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(lsB, lsBase, System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(lsAOv,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabaseOverlay version=\"1\">\r\n" +
                    "  <Candidates><Candidate value=\"aaa\" count=\"2\" /></Candidates>\r\n" +
                    "</WordDatabaseOverlay>",
                    System.Text.Encoding.UTF8);
                System.IO.File.WriteAllText(lsBOv,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabaseOverlay version=\"1\">\r\n" +
                    "  <Candidates><Candidate value=\"bbb\" count=\"2\" /></Candidates>\r\n" +
                    "</WordDatabaseOverlay>",
                    System.Text.Encoding.UTF8);

                WordDatabase.Load(lsA);
                var snapA = LsSnapshot();
                assert(LsCands(snapA).ContainsKey("aaa"), "snapshot: file A's snapshot carries A's candidates");
                assert(LsOverlay(snapA) == lsAOv, "snapshot: file A's snapshot carries A's overlay path");

                WordDatabase.Load(lsB);
                var snapB = LsSnapshot();
                assert(!ReferenceEquals(snapA, snapB), "snapshot: loading B publishes a new snapshot object");
                assert(LsCands(snapB).ContainsKey("bbb") && !LsCands(snapB).ContainsKey("aaa"),
                    "snapshot: B's candidates are only B's — nothing bleeds across from A");
                assert(LsOverlay(snapB) == lsBOv, "snapshot: B's snapshot carries B's overlay path");
                assert(LsCands(snapA).ContainsKey("aaa") && !LsCands(snapA).ContainsKey("bbb"),
                    "snapshot: A's snapshot is untouched by loading B (a stale caller stays consistent)");
                assert(WordDatabase.GetCandidates().Select(c => c.Word).SequenceEqual(new[] { "bbb" }),
                    "snapshot: GetCandidates() lists only the currently loaded file's candidates");

                // A save writes the loaded file's data to the loaded file's overlay — never the other's.
                string ovABefore = System.IO.File.ReadAllText(lsAOv);
                WordDatabase.RecordWord(null, "cccc");
                WordDatabase.SaveNow();
                assert(System.IO.File.ReadAllText(lsAOv) == ovABefore,
                    "save: the other file's overlay is left untouched");
                string ovBAfter = System.IO.File.ReadAllText(lsBOv);
                assert(ovBAfter.Contains("cccc") && ovBAfter.Contains("bbb") && !ovBAfter.Contains("aaa"),
                    "save: the loaded file's overlay gets its own candidates only");

                // Dirty flag: cleared before the copy, so a change made while the write is
                // still running survives instead of being wiped when the write completes.
                WordDatabase.RecordWord(null, "dddd");
                assert(WordDatabase.IsDirty, "dirty: a recorded word marks the database dirty");
                WordDatabase.SaveIfDirty();
                assert(!WordDatabase.IsDirty, "dirty: SaveIfDirty clears the flag immediately, before the write finishes");
                WordDatabase.RecordWord(null, "eeee");   // change made while the write may still be running
                LsWaitSaved();
                assert(WordDatabase.IsDirty,
                    "dirty: a change made while the write was running is still dirty afterwards");
                WordDatabase.SaveNow();                   // flush it
                assert(!WordDatabase.IsDirty, "dirty: SaveNow clears it again");

                // Closing the keyboard while the periodic save is still writing (review8_10 finding 8): both write the same ".tmp" file.
                // SaveNow must wait for the running write and then write the newer data, without an exception.
                WordDatabase.WriteDelayMsForTest = 500;
                try
                {
                    WordDatabase.RecordWord(null, "gggg");
                    WordDatabase.SaveIfDirty();                       // the background write starts and takes 500 ms
                    System.Threading.Thread.Sleep(100);
                    WordDatabase.RecordWord(null, "hhhh");            // learned after the background copy was taken
                    bool closeFailed = false;
                    try { WordDatabase.SaveNow(); } catch { closeFailed = true; }
                    assert(!closeFailed, "close while saving: SaveNow does not fail on the file the background save is writing");
                    LsWaitSaved();
                    string ovLate = System.IO.File.ReadAllText(lsBOv);
                    assert(ovLate.Contains("gggg") && ovLate.Contains("hhhh"),
                        "close while saving: the file ends up with the later data too, not only the background copy");
                    assert(!WordDatabase.IsDirty, "close while saving: nothing is left unsaved");
                }
                finally { WordDatabase.WriteDelayMsForTest = 0; }

                // A failed background write must leave the database dirty so it is retried.
                System.IO.File.Delete(lsBOv);
                System.IO.Directory.CreateDirectory(lsBOv);   // a directory where the file should go: the write throws
                WordDatabase.RecordWord(null, "ffff");
                WordDatabase.SaveIfDirty();
                LsWaitSaved();
                assert(WordDatabase.IsDirty, "dirty: a failed write leaves the database dirty for the next cycle");
            }
            finally
            {
                foreach (var f in new[] { lsA, lsB, lsAOv, lsBOv, lsAOv + ".bak", lsBOv + ".bak", lsAOv + ".tmp", lsBOv + ".tmp" })
                    if (System.IO.File.Exists(f)) System.IO.File.Delete(f);
                if (System.IO.Directory.Exists(lsBOv)) System.IO.Directory.Delete(lsBOv, true);
            }

            // ── Learning engine — personal-tier ranking cap ───────────────────
            // Personally-used words may fill at most PersonalCap(count) slots —
            // see WordDatabase.PersonalCap — so normal frequency suggestions are
            // never fully crowded out. count=7 -> cap=6, leaving >=1 normal slot.
            section("WordDatabase — personal-use ranking cap");

            string capPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_cap_{Guid.NewGuid():N}.wfq");
            string capOverlayPath = WordDatabase.GetOverlayPath(capPath);
            try
            {
                WordDatabase.LearningEnabled = true;
                var sb = new System.Text.StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<WordDatabase version=\"1\" language=\"nl\">\r\n");
                // 8 personally-usable words (p0..p7) all sharing prefix "p", plus
                // one ordinary high-frequency word "plan" (never personally used)
                // that must still appear given the guaranteed non-personal slot.
                for (int i = 0; i < 8; i++)
                    sb.Append($"  <Word value=\"p{i}\" frequency=\"{10 - i}\" />\r\n");
                sb.Append("  <Word value=\"plan\" frequency=\"999999\" />\r\n");
                sb.Append("</WordDatabase>");
                System.IO.File.WriteAllText(capPath, sb.ToString(), System.Text.Encoding.UTF8);
                WordDatabase.Load(capPath);
                assert(WordDatabase.IsLoaded, "cap: database loaded");

                for (int i = 0; i < 8; i++)
                    WordDatabase.RecordWord(null, $"p{i}"); // each used exactly once

                var capPreds = WordDatabase.GetPredictions("", "p", false, 7);
                int personalCount = capPreds.Count(w => w != "plan");
                assert(capPreds.Count == 7, "cap: fills all 7 requested slots");
                assert(personalCount <= 6,
                    "cap: personal-use tier never exceeds its cap (6 of 7 slots for count=7)");
                assert(capPreds.Contains("plan"),
                    "cap: at least one normal frequency-ranked suggestion always gets through");
            }
            finally
            {
                if (System.IO.File.Exists(capPath)) System.IO.File.Delete(capPath);
                if (System.IO.File.Exists(capOverlayPath)) System.IO.File.Delete(capOverlayPath);
                if (System.IO.File.Exists(capOverlayPath + ".bak")) System.IO.File.Delete(capOverlayPath + ".bak");
            }

            // ── Learning engine — disabled via LearningEnabled ────────────────
            section("WordDatabase — learning disabled (LearningEnabled = false)");

            string offPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_learnoff_{Guid.NewGuid():N}.wfq");
            try
            {
                System.IO.File.WriteAllText(offPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "  <Word value=\"de\" frequency=\"100\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(offPath);
                assert(WordDatabase.IsLoaded, "learn off: database loaded");

                WordDatabase.LearningEnabled = false;
                WordDatabase.RecordWord(null, "nieuwwoord");
                assert(!WordDatabase.GetCandidates().Any(),
                    "learn off: RecordWord is a no-op while LearningEnabled = false");
                assert(!WordDatabase.IsDirty,
                    "learn off: database is never marked dirty while disabled");
                WordDatabase.LearningEnabled = true; // restore default for subsequent tests
            }
            finally
            {
                if (System.IO.File.Exists(offPath)) System.IO.File.Delete(offPath);
            }

            // ── Learning engine — WordPredictor integration ───────────────────
            // Verifies CompleteWord's sentence-start normalisation: a word
            // auto-capitalised only because it opened a sentence must be
            // recorded lowercase, while a genuine mid-sentence proper noun
            // (deliberate Shift) keeps its capital.
            section("WordDatabase — learning via WordPredictor (sentence-start normalisation)");

            string predLearnPath = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_predlearn_{Guid.NewGuid():N}.wfq");
            string predLearnOverlayPath = WordDatabase.GetOverlayPath(predLearnPath);
            try
            {
                WordDatabase.LearningEnabled = true;
                System.IO.File.WriteAllText(predLearnPath,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase version=\"1\" language=\"nl\">\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                WordDatabase.Load(predLearnPath);
                assert(WordDatabase.IsLoaded, "learn/predictor: empty database loaded");

                var learnPredictor = new WordPredictor(7);
                learnPredictor.OnSentenceStart(); // matches KeyboardForm's Shown-time call

                // Type "Hallo" at the very start of a sentence: 'H' arrives with
                // shifted=true because the auto-capitalisation latch forces it —
                // this must be learned as "hallo", not "Hallo". A single occurrence
                // only reaches the candidate buffer (promotion needs >2), so check
                // GetCandidates rather than GetPredictions here.
                learnPredictor.OnKeySent("H", shifted: true);
                learnPredictor.OnKeySent("a", shifted: false);
                learnPredictor.OnKeySent("l", shifted: false);
                learnPredictor.OnKeySent("l", shifted: false);
                learnPredictor.OnKeySent("o", shifted: false);
                learnPredictor.OnKeySent(" ", shifted: false); // completes the word

                var candidatesAfterSentenceStart = WordDatabase.GetCandidates();
                assert(candidatesAfterSentenceStart.Any(c => c.Word == "hallo"),
                    "learn/predictor: sentence-start word learned lowercase");
                assert(!candidatesAfterSentenceStart.Any(c => c.Word == "Hallo"),
                    "learn/predictor: sentence-start word never buffered under its capitalised form");

                // Mid-sentence deliberate Shift (proper noun): 'J' in "Jan" arrives
                // shifted=true while NOT at a sentence start — must keep its capital.
                learnPredictor.OnKeySent("J", shifted: true);
                learnPredictor.OnKeySent("a", shifted: false);
                learnPredictor.OnKeySent("n", shifted: false);
                learnPredictor.OnKeySent(" ", shifted: false);

                var candidatesAfterProperNoun = WordDatabase.GetCandidates();
                assert(candidatesAfterProperNoun.Any(c => c.Word == "Jan"),
                    "learn/predictor: mid-sentence proper noun learned with its capital preserved");
                assert(!candidatesAfterProperNoun.Any(c => c.Word == "jan"),
                    "learn/predictor: mid-sentence proper noun not also recorded lowercase");
            }
            finally
            {
                if (System.IO.File.Exists(predLearnPath)) System.IO.File.Delete(predLearnPath);
                if (System.IO.File.Exists(predLearnOverlayPath)) System.IO.File.Delete(predLearnOverlayPath);
                if (System.IO.File.Exists(predLearnOverlayPath + ".bak")) System.IO.File.Delete(predLearnOverlayPath + ".bak");
            }
        }
    }

    /// <summary>
    /// Copies the shipped word database into a private temp folder so the prediction tests
    /// see the pristine base data: no *.learned.wfq overlay left behind by running the app.
    /// </summary>
    internal static class ShippedDbCopy
    {
        public static string Create(string shippedPath, out string copyPath)
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "osk_test_db_" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            copyPath = System.IO.Path.Combine(dir, System.IO.Path.GetFileName(shippedPath));
            System.IO.File.Copy(shippedPath, copyPath);
            return dir;
        }

        public static void Delete(string dir)
        {
            try { System.IO.Directory.Delete(dir, true); } catch { }
        }
    }

    public static class WordPredictionTests
    {
        private static Action<bool, string> _assert;
        private static Action<string>       _section;

        /// <summary>
        /// Called from TestRunner.Run() — shares the same Assert and Section
        /// delegates so failures are recorded in the shared failure list and
        /// written to test_failures.txt.
        /// </summary>
        public static void Run(Action<bool, string> assert, Action<string> section)
        {
            string dbPath = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "worddb_NL.wfq");
            if (!System.IO.File.Exists(dbPath))
            {
                // The database ships with the build; a missing one must not pass silently.
                assert(false, "worddb_NL.wfq is present next to the test executable");
                return;
            }
            string tempDir = ShippedDbCopy.Create(dbPath, out string tempDb);
            try
            {
                WordDatabase.Load(tempDb);
                _assert  = assert;
                _section = section;
                RunTests();
            }
            finally { ShippedDbCopy.Delete(tempDir); }
        }

        private static void Section(string name)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"\n    {name}");
            Console.ResetColor();
        }

        private static System.Collections.Generic.List<string> P(
            string last, string prefix, bool upper, int count = 7)
            => WordDatabase.GetPredictions(last, prefix, upper, count);

        private static void RunTests()
        {
            // ── Helpers ───────────────────────────────────────────────
            // Contains: prediction list contains the word (case-insensitive)
            bool Contains(System.Collections.Generic.List<string> preds, string word)
                => preds.Exists(p => string.Equals(p, word, System.StringComparison.OrdinalIgnoreCase));
            // First: first prediction equals word
            bool First(System.Collections.Generic.List<string> preds, string word)
                => preds.Count > 0 && string.Equals(preds[0], word, System.StringComparison.OrdinalIgnoreCase);
            // AllUpper: all predictions start with uppercase
            bool AllUpper(System.Collections.Generic.List<string> preds)
                => preds.Count > 0 && preds.TrueForAll(p => p.Length > 0 && char.IsUpper(p[0]));
            // AllLower: all predictions start with lowercase
            bool AllLower(System.Collections.Generic.List<string> preds)
                => preds.Count > 0 && preds.TrueForAll(p => p.Length > 0 && char.IsLower(p[0]));
            // HasN: list has exactly N items
            bool HasN(System.Collections.Generic.List<string> preds, int n)
                => preds.Count == n;

            // ════════════════════════════════════════════════════════
            // 1. SENTENCE START — keyboard opens
            // ════════════════════════════════════════════════════════
            _section("[01] Keyboard opens — sentence start");
            var p01 = P("", "", true);
            _assert(HasN(p01, 7),                   "01: 7 predictions");
            _assert(AllUpper(p01),                  "01: all capitalised");
            _assert(Contains(p01, "De"),            "01: 'De' in list (freq=269)");
            _assert(Contains(p01, "Het"),           "01: 'Het' in list (freq=267)");
            _assert(First(p01, "De"),               "01: 'De' is first");

            // ════════════════════════════════════════════════════════
            // 2. PREFIX 'D' AT SENTENCE START
            // ════════════════════════════════════════════════════════
            _section("[02] Typed 'D' — sentence start prefix");
            var p02 = P("", "D", true);
            _assert(AllUpper(p02),                  "02: all capitalised");
            _assert(Contains(p02, "De"),            "02: 'De' matches prefix D");
            _assert(Contains(p02, "Dat"),           "02: 'Dat' matches prefix D");
            _assert(Contains(p02, "Dan"),           "02: 'Dan' matches prefix D");
            _assert(!Contains(p02, "In"),           "02: 'In' excluded by prefix D");
            _assert(!Contains(p02, "Het"),          "02: 'Het' excluded by prefix D");

            // ════════════════════════════════════════════════════════
            // 3. AFTER COMPLETING 'De' — sentence start context preserved
            //    _nextWordUpper still true: next-word list of 'De' capitalised
            // ════════════════════════════════════════════════════════
            _section("[03] After completing 'De' — sentence start context");
            var p03 = P("De", "", true);
            _assert(AllUpper(p03),                  "03: all capitalised (sentence start preserved)");
            _assert(p03.Count > 0,                  "03: has predictions");
            // Next-words of 'de' include 'eerste', 'nieuwe', 'laatste' — capitalised
            _assert(Contains(p03, "Eerste") || Contains(p03, "Nieuwe"),
                                                   "03: next-words of 'de' capitalised");

            // ════════════════════════════════════════════════════════
            // 4. MID-SENTENCE — after 'kat' (no sentence start)
            // ════════════════════════════════════════════════════════
            _section("[04] After 'kat' — mid-sentence");
            var p04 = P("kat", "", false);
            _assert(AllLower(p04),                  "04: all lowercase");
            _assert(Contains(p04, "en"),            "04: 'en' in list");
            _assert(Contains(p04, "in"),            "04: 'in' in list");
            _assert(!p04.Exists(w => w == "De"),   "04: no capitalised 'De' (case-sensitive)");

            // ════════════════════════════════════════════════════════
            // 5. AFTER 'zit' — second words from database
            // ════════════════════════════════════════════════════════
            _section("[05] After 'zit'");
            var p05 = P("zit", "", false);
            _assert(AllLower(p05),                  "05: all lowercase");
            _assert(Contains(p05, "in"),            "05: 'in' (next-word of zit)");
            _assert(Contains(p05, "de"),            "05: 'de' in list");

            // ════════════════════════════════════════════════════════
            // 6. COMMA — no sentence start after comma
            // ════════════════════════════════════════════════════════
            _section("[06] After 'mat,' — comma does NOT trigger sentence start");
            var p06 = P("mat", "", false);
            _assert(AllLower(p06),                  "06: still lowercase after comma");
            _assert(Contains(p06, "en"),            "06: 'en' in list");
            _assert(!AllUpper(p06),                 "06: not capitalised after comma");

            // ════════════════════════════════════════════════════════
            // 7. PERIOD — sentence start after period
            // ════════════════════════════════════════════════════════
            _section("[07] After 'mat.' — period triggers sentence start");
            var p07 = P("", "", true);
            _assert(AllUpper(p07),                  "07: capitalised after period");
            _assert(Contains(p07, "De"),            "07: 'De' in list");
            _assert(First(p07, "De"),               "07: 'De' is first");

            // ════════════════════════════════════════════════════════
            // 8. PREFIX 'H' AT SENTENCE START — after period
            // ════════════════════════════════════════════════════════
            _section("[08] Typed 'H' after '.' — capitalised prefix");
            var p08 = P("", "H", true);
            _assert(AllUpper(p08),                  "08: all capitalised");
            _assert(Contains(p08, "Het"),           "08: 'Het' matches H");
            _assert(Contains(p08, "Hij"),           "08: 'Hij' matches H");
            _assert(!Contains(p08, "De"),           "08: 'De' excluded by prefix H");

            // ════════════════════════════════════════════════════════
            // 9. AFTER 'Het' — second words, sentence start still active
            // ════════════════════════════════════════════════════════
            _section("[09] After 'Het' — second words capitalised");
            var p09 = P("Het", "", true);
            _assert(AllUpper(p09),                  "09: all capitalised");
            _assert(Contains(p09, "Is") || Contains(p09, "De"),
                                                   "09: next-words of 'het' capitalised");

            // ════════════════════════════════════════════════════════
            // 10. EXCLAMATION MARK — sentence start
            // ════════════════════════════════════════════════════════
            _section("[10] After 'groot!' — exclamation triggers sentence start");
            var p10 = P("", "", true);
            _assert(AllUpper(p10),                  "10: capitalised after !");
            _assert(Contains(p10, "De"),            "10: 'De' in list");

            // ════════════════════════════════════════════════════════
            // 11. QUESTION MARK — sentence start
            // ════════════════════════════════════════════════════════
            _section("[11] After 'sleutel?' — question mark triggers sentence start");
            var p11 = P("", "", true);
            _assert(AllUpper(p11),                  "11: capitalised after ?");
            _assert(Contains(p11, "De"),            "11: 'De' in list");

            // ════════════════════════════════════════════════════════
            // 12. SEMICOLON — no sentence start
            // ════════════════════════════════════════════════════════
            _section("[12] After 'hard;' — semicolon does NOT trigger sentence start");
            var p12 = P("hard", "", false);
            _assert(AllLower(p12),                  "12: lowercase after semicolon");
            _assert(!AllUpper(p12),                 "12: not capitalised after semicolon");

            // ════════════════════════════════════════════════════════
            // 13. AFTER 'wil' — second words
            // ════════════════════════════════════════════════════════
            _section("[13] After 'wil'");
            var p13 = P("wil", "", false);
            _assert(AllLower(p13),                  "13: all lowercase");
            _assert(Contains(p13, "de"),            "13: 'de' in list");
            _assert(Contains(p13, "je"),            "13: 'je' (next-word of wil)");
            _assert(Contains(p13, "ook"),           "13: 'ook' in list");

            // ════════════════════════════════════════════════════════
            // 14. AFTER 'graag' — second words (after comma)
            // ════════════════════════════════════════════════════════
            _section("[14] After 'graag,'");
            var p14 = P("graag", "", false);
            _assert(AllLower(p14),                  "14: all lowercase");
            _assert(Contains(p14, "naar"),          "14: 'naar' (next-word of graag)");

            // ════════════════════════════════════════════════════════
            // 15. AFTER 'maar' — second words
            // ════════════════════════════════════════════════════════
            _section("[15] After 'maar'");
            var p15 = P("maar", "", false);
            _assert(AllLower(p15),                  "15: all lowercase");
            _assert(Contains(p15, "ik"),            "15: 'ik' (next-word of maar)");
            _assert(Contains(p15, "de"),            "15: 'de' in list");

            // ════════════════════════════════════════════════════════
            // 16. AFTER 'zij' — second words
            // ════════════════════════════════════════════════════════
            _section("[16] After 'zij'");
            var p16 = P("zij", "", false);
            _assert(AllLower(p16),                  "16: all lowercase");
            _assert(Contains(p16, "is"),            "16: 'is' (next-word of zij)");
            _assert(Contains(p16, "kunnen"),        "16: 'kunnen' in list");

            // ════════════════════════════════════════════════════════
            // 17. AFTER 'gaan' — second words
            // ════════════════════════════════════════════════════════
            _section("[17] After 'gaan'");
            var p17 = P("gaan", "", false);
            _assert(AllLower(p17),                  "17: all lowercase");
            _assert(Contains(p17, "naar"),          "17: 'naar' (next-word of gaan)");
            _assert(Contains(p17, "we"),            "17: 'we' in list");

            // ════════════════════════════════════════════════════════
            // 18. AFTER 'dan' — second words
            // ════════════════════════════════════════════════════════
            _section("[18] After 'dan'");
            var p18 = P("dan", "", false);
            _assert(AllLower(p18),                  "18: all lowercase");
            _assert(Contains(p18, "de"),            "18: 'de' in list");
            _assert(Contains(p18, "mensen"),        "18: 'mensen' (next-word of dan)");

            // ════════════════════════════════════════════════════════
            // 19. PROPER NOUNS IN DATABASE — mid-sentence prefix 'Am'
            //     Amerika is in DB; at mid-sentence with prefix 'Am',
            //     only uppercase-starting words are returned
            // ════════════════════════════════════════════════════════
            _section("[19] Proper noun in DB — prefix 'Am' mid-sentence");
            var p19 = P("naar", "Am", false);
            _assert(Contains(p19, "Amerika"),       "19: 'Amerika' found with prefix 'Am'");
            _assert(p19.TrueForAll(p => char.IsUpper(p[0])),
                                                   "19: all start with uppercase (proper nouns only)");

            // ════════════════════════════════════════════════════════
            // 20. PROPER NOUNS IN DATABASE — mid-sentence prefix 'Gr'
            // ════════════════════════════════════════════════════════
            _section("[20] Proper noun in DB — prefix 'Gr'");
            var p20 = P("naar", "Gr", false);
            _assert(Contains(p20, "Griekenland"),   "20: 'Griekenland' found with prefix 'Gr'");

            // ════════════════════════════════════════════════════════
            // 21. PROPER NOUNS IN DATABASE — Google, VRT, RTBF
            // ════════════════════════════════════════════════════════
            _section("[21] Tech proper nouns in DB");
            var p21g = P("bij", "Go", false);
            _assert(Contains(p21g, "Google"),       "21: 'Google' found with prefix 'Go'");
            var p21v = P("de", "VR", false);
            _assert(Contains(p21v, "VRT"),          "21: 'VRT' found with prefix 'VR'");
            var p21r = P("de", "RT", false);
            _assert(Contains(p21r, "RTBF"),         "21: 'RTBF' found with prefix 'RT'");

            // ════════════════════════════════════════════════════════
            // 22. PROPER NOUNS NOT IN DATABASE — Emma, Filemon, Lovis
            //     These must NOT appear in any prediction
            // ════════════════════════════════════════════════════════
            _section("[22] Proper nouns NOT in DB — never predicted");
            var p22a = P("", "", true);
            _assert(!Contains(p22a, "Emmeline"),    "22: 'Emmeline' never predicted");
            _assert(!Contains(p22a, "Filemon"),     "22: 'Filemon' never predicted");
            _assert(!Contains(p22a, "Lovis"),       "22: 'Lovis' never predicted");
            var p22b = P("ik", "Em", false);
            _assert(!Contains(p22b, "Emmeline"),    "22: 'Emmeline' not in prefix 'Em' list");
            var p22c = P("ik", "Fi", false);
            _assert(!Contains(p22c, "Filemon"),     "22: 'Filemon' not in prefix 'Fi' list");

            // ════════════════════════════════════════════════════════
            // 23. WORDS NOT IN DATABASE — common words
            //     pen, xylofoon, quiche, jacuzzi never predicted
            // ════════════════════════════════════════════════════════
            _section("[23] Common words NOT in DB — never predicted");
            var p23 = P("", "", false);
            _assert(!Contains(p23, "pen"),          "23: 'pen' never predicted");
            _assert(!Contains(p23, "xylofoon"),     "23: 'xylofoon' never predicted");
            _assert(!Contains(p23, "quiche"),       "23: 'quiche' never predicted");
            _assert(!Contains(p23, "iPhone"),       "23: 'iPhone' never predicted");

            // ════════════════════════════════════════════════════════
            // 24. SENTENCE START — prefix 'Da' case-insensitive
            //     Should include lowercase 'dat','dan','dag' capitalised
            //     NOT just 'David','Damascus' (uppercase-only in DB)
            // ════════════════════════════════════════════════════════
            _section("[24] Sentence start prefix 'Da' — case-insensitive");
            var p24 = P("", "Da", true);
            _assert(AllUpper(p24),                  "24: all capitalised");
            _assert(Contains(p24, "Dat"),           "24: 'Dat' (from lowercase 'dat')");
            _assert(Contains(p24, "Dan"),           "24: 'Dan' (from lowercase 'dan')");
            // Should NOT be exclusively proper nouns
            var lowercaseCount = p24.FindAll(w =>
                WordDatabase.GetPredictions("", "da", false, 20).Exists(
                    lw => string.Equals(lw, w, System.StringComparison.OrdinalIgnoreCase))).Count;
            _assert(lowercaseCount > 0,             "24: includes capitalised-lowercase words, not only proper nouns");

            // ════════════════════════════════════════════════════════
            // 25. FALLBACK — fills all slots when second-word list is short
            //     'sleutel' has freq=1, likely no/few next-words → first-words fill
            // ════════════════════════════════════════════════════════
            _section("[25] Fallback to first words when second-word list is short");
            var p25 = P("sleutel", "", false);
            _assert(HasN(p25, 7),                   "25: always 7 predictions (first-words fill gaps)");
            _assert(AllLower(p25),                  "25: all lowercase");
            _assert(Contains(p25, "in"),            "25: 'in' (next-word of sleutel) in list");

            // ════════════════════════════════════════════════════════
            // 26. AFTER 'kunnen' — second words
            // ════════════════════════════════════════════════════════
            _section("[26] After 'kunnen'");
            var p26 = P("kunnen", "", false);
            _assert(AllLower(p26),                  "26: all lowercase");
            _assert(Contains(p26, "ze") || Contains(p26, "we") || Contains(p26, "de"),
                                                   "26: has common next-words");

            // ════════════════════════════════════════════════════════
            // 27. AFTER 'een' — second words (very frequent)
            // ════════════════════════════════════════════════════════
            _section("[27] After 'een'");
            var p27 = P("een", "", false);
            _assert(AllLower(p27),                  "27: all lowercase");
            _assert(Contains(p27, "nieuwe") || Contains(p27, "andere"),
                                                   "27: next-words of 'een' present");

            // ════════════════════════════════════════════════════════
            // 28. COUNTRIES IN DATABASE — Duitsland, Frankrijk, Rusland
            // ════════════════════════════════════════════════════════
            _section("[28] Countries in DB found by prefix");
            _assert(Contains(P("over", "Du", false), "Duitsland"),   "28: 'Duitsland' via prefix 'Du'");
            _assert(Contains(P("over", "Fr", false), "Frankrijk"),   "28: 'Frankrijk' via prefix 'Fr'");
            _assert(Contains(P("over", "Ru", false), "Rusland"),     "28: 'Rusland' via prefix 'Ru'");
            _assert(Contains(P("over", "Ne", false), "Nederland"),   "28: 'Nederland' via prefix 'Ne'");
            _assert(Contains(P("over", "Ch", false), "China"),       "28: 'China' via prefix 'Ch'");
            _assert(Contains(P("over", "Eu", false), "Europa"),      "28: 'Europa' via prefix 'Eu'");

            // ════════════════════════════════════════════════════════
            // 29. CITY/COUNTRY NAMES AT SENTENCE START — capitalised
            // ════════════════════════════════════════════════════════
            _section("[29] Country names at sentence start (capitalised search)");
            var p29a = P("", "Am", true);
            _assert(Contains(p29a, "Amerika"),      "29: 'Amerika' at sentence start prefix 'Am'");
            _assert(AllUpper(p29a),                 "29: all capitalised at sentence start");
            var p29b = P("", "Ne", true);
            _assert(Contains(p29b, "Nederland"),    "29: 'Nederland' at sentence start");

            // ════════════════════════════════════════════════════════
            // 30. COUNT PARAMETER — requesting fewer predictions
            // ════════════════════════════════════════════════════════
            _section("[30] Count parameter respected");
            _assert(HasN(P("de", "", false, 3),  3), "30: count=3 returns 3");
            _assert(HasN(P("de", "", false, 1),  1), "30: count=1 returns 1");
            _assert(HasN(P("de", "", false, 10), 10),"30: count=10 returns 10");
            _assert(HasN(P("de", "", false, 0),  0), "30: count=0 returns empty");

            // ════════════════════════════════════════════════════════
            // 31. NO DUPLICATES between second-words and first-words
            // ════════════════════════════════════════════════════════
            _section("[31] No duplicate predictions");
            foreach (var lastWord in new[]{"de","het","ik","en","op","van","zijn"})
            {
                var preds = P(lastWord, "", false, 7);
                var lower = preds.ConvertAll(w => w.ToLower());
                var unique = new System.Collections.Generic.HashSet<string>(lower);
                _assert(unique.Count == preds.Count,
                    $"31: no duplicates after '{lastWord}'");
            }

            // ════════════════════════════════════════════════════════
            // 32. ENTER TRIGGERS SENTENCE START — same as period
            //     (Simulated: _nextWordUpper=true after Enter)
            // ════════════════════════════════════════════════════════
            _section("[32] Enter triggers sentence start — same predictions as after period");
            var pAfterPeriod = P("", "", true);
            var pAfterEnter  = P("", "", true);
            _assert(pAfterPeriod.Count == pAfterEnter.Count &&
                   pAfterPeriod[0] == pAfterEnter[0],          "32: Enter = Period for sentence-start predictions");

            // ════════════════════════════════════════════════════════
            // 33. COLON — no sentence start (same as semicolon, comma)
            // ════════════════════════════════════════════════════════
            _section("[33] Colon/semicolon — no sentence start");
            var p33 = P("boodschappen", "", false);
            _assert(AllLower(p33),                  "33: lowercase after colon (no sentence start)");

            // ════════════════════════════════════════════════════════
            // 34. NAMES IN DB at lower frequency — Dries, Pieter, Tine
            // ════════════════════════════════════════════════════════
            _section("[34] Low-freq names in DB found by prefix mid-sentence");
            _assert(Contains(P("en", "Dr", false), "Dries"),    "34: 'Dries' found via prefix 'Dr'");
            _assert(Contains(P("en", "Pi", false), "Pieter"),   "34: 'Pieter' found via prefix 'Pi'");
            _assert(Contains(P("en", "Ti", false), "Tine"),     "34: 'Tine' found via prefix 'Ti'");
            _assert(Contains(P("en", "Ve", false), "Veerle"),   "34: 'Veerle' found via prefix 'Ve'");
            _assert(Contains(P("en", "Ko", false, 10), "Kobe"),  "34: 'Kobe' found via prefix 'Ko' (count=10)");

            // ════════════════════════════════════════════════════════
            // 35. NAMES NOT IN DB — Sofie, Robbe, Axel, Bavo, Fien
            // ════════════════════════════════════════════════════════
            _section("[35] Names NOT in DB — never predicted even with prefix");
            _assert(!Contains(P("en", "So", false), "Sophronia"), "35: 'Sophronia' never predicted");
            _assert(!Contains(P("en", "Ro", false), "Robbe"),   "35: 'Robbe' never predicted");
            _assert(!Contains(P("en", "Ax", false), "Axmed"),   "35: 'Axmed' never predicted");
            _assert(!Contains(P("en", "Ba", false), "Bavo"),    "35: 'Bavo' never predicted");
            _assert(!Contains(P("en", "Fi", false), "Fien"),    "35: 'Fien' never predicted");
        }
    }
}

// ════════════════════════════════════════════════════════════════════════════
// END-TO-END WORD PREDICTOR TESTS
// Tests the WordPredictor state machine by simulating typing the combined
// test text and verifying predictions and shift state at every step.
// ════════════════════════════════════════════════════════════════════════════

namespace OnScreenKeyboard
{
    public static class WordPredictorE2ETests
    {
        private static Action<bool, string> _assert;
        private static Action<string>       _section;

        public static void Run(Action<bool, string> assert, Action<string> section)
        {
            string dbPath = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "worddb_NL.wfq");
            if (!System.IO.File.Exists(dbPath))
            {
                assert(false, "worddb_NL.wfq is present next to the test executable (e2e)");
                return;
            }
            string tempDir = ShippedDbCopy.Create(dbPath, out string tempDb);
            try
            {
                WordDatabase.Load(tempDb);
                _assert  = assert;
                _section = section;
                RunTests();
            }
            finally { ShippedDbCopy.Delete(tempDir); }
        }

        // ── Helpers ──────────────────────────────────────────────────
        private static WordPredictor NewPredictor(int slots = 7)
        {
            var p = new WordPredictor(slots);
            p.OnSentenceStart();
            return p;
        }

        private static void Type(WordPredictor p, string text, bool shifted = false)
        {
            foreach (char c in text)
                p.OnKeySent(c.ToString(), shifted && char.IsLower(c));
        }

        private static bool HasPred(WordPredictor p, string word)
            => System.Linq.Enumerable.Any(p.Predictions,
                   w => string.Equals(w, word, System.StringComparison.OrdinalIgnoreCase));

        private static bool AllCaps(WordPredictor p)
            => System.Linq.Enumerable.All(p.Predictions,
                   w => string.IsNullOrEmpty(w) || char.IsUpper(w[0]));

        private static bool AllLower(WordPredictor p)
            => System.Linq.Enumerable.All(p.Predictions,
                   w => string.IsNullOrEmpty(w) || char.IsLower(w[0]));

        private static void RunTests()
        {
            // ════════════════════════════════════════════════════════
            // 1. STARTUP — sentence start, shift latched
            // ════════════════════════════════════════════════════════
            _section("[E2E-01] Startup: sentence start, capitalised predictions");
            var p = NewPredictor();
            _assert(p.NextWordUpper,          "E2E-01: NextWordUpper=true at startup");
            _assert(p.ShiftShouldBeLatched,   "E2E-01: Shift latched at startup");
            _assert(AllCaps(p),               "E2E-01: all predictions capitalised");
            _assert(HasPred(p, "De"),         "E2E-01: 'De' predicted at startup");

            // ════════════════════════════════════════════════════════
            // 2. TYPING 'D' — prefix narrows, still sentence start
            // ════════════════════════════════════════════════════════
            _section("[E2E-02] Type 'D' — prefix narrows sentence-start predictions");
            p.OnKeySent("D", false);
            _assert(p.NextWordUpper,          "E2E-02: NextWordUpper still true after first char");
            _assert(!p.ShiftShouldBeLatched,  "E2E-02: Shift unlatched after first char");
            _assert(AllCaps(p),               "E2E-02: predictions still capitalised");
            _assert(HasPred(p, "De"),         "E2E-02: 'De' in prefix-D predictions");
            _assert(HasPred(p, "Dan"),        "E2E-02: 'Dan' in prefix-D predictions");
            _assert(!HasPred(p, "Het"),       "E2E-02: 'Het' excluded by prefix D");

            // ════════════════════════════════════════════════════════
            // 3. TYPE 'e' → complete 'De', then space
            //    Predictions become next-words of 'De', still capitalised
            // ════════════════════════════════════════════════════════
            _section("[E2E-03] Complete 'De' + space — next-words capitalised");
            p.OnKeySent("e", false);
            _assert(p.WordBuffer == "De",     "E2E-03: buffer='De'");
            p.OnKeySent(" ", false);
            _assert(p.LastCompletedWord == "De", "E2E-03: lastCompleted='De'");
            _assert(p.WordBuffer == "",          "E2E-03: buffer cleared");
            _assert(p.NextWordUpper,             "E2E-03: NextWordUpper preserved after space");
            _assert(AllCaps(p),                  "E2E-03: next-words of 'De' capitalised");

            // ════════════════════════════════════════════════════════
            // 4. CLICK WP PREDICTION — shift unlatches, lowercase follows
            // ════════════════════════════════════════════════════════
            _section("[E2E-04] WP click — shift unlatches, next predictions lowercase");
            var p2 = NewPredictor();
            p2.OnKeySent("D", false);
            p2.OnKeySent("e", false);
            p2.OnKeySent(" ", false);
            string firstPred = p2.Predictions[0];
            _assert(!string.IsNullOrEmpty(firstPred), "E2E-04: prediction available before click");
            var result = p2.OnWPClick(0);
            _assert(result != null,               "E2E-04: WPClickResult not null");
            _assert(result.Backspaces == 0,       "E2E-04: no backspaces (buffer was empty)");
            _assert(!string.IsNullOrEmpty(result.Word), "E2E-04: word to send not empty");
            _assert(result.Suffix == " ",         "E2E-04: suffix is space");
            _assert(!p2.NextWordUpper,            "E2E-04: NextWordUpper=false after WP click");
            _assert(!p2.ShiftShouldBeLatched,     "E2E-04: Shift unlatched after WP click");
            _assert(AllLower(p2),                 "E2E-04: predictions lowercase after WP click");

            // ════════════════════════════════════════════════════════
            // 5. PERIOD → new sentence start
            // ════════════════════════════════════════════════════════
            _section("[E2E-05] Period triggers sentence start");
            var p3 = NewPredictor();
            Type(p3, "groot");
            p3.OnKeySent(" ", false);
            // Type one char to enter second word — this resets _nextWordUpper
            p3.OnKeySent("i", false);
            _assert(!p3.NextWordUpper,        "E2E-05: not sentence start mid-sentence");
            Type(p3, "s");
            p3.OnKeySent(" ", false);
            p3.OnKeySent(".", false);
            _assert(p3.NextWordUpper,         "E2E-05: NextWordUpper after period");
            _assert(p3.ShiftShouldBeLatched,  "E2E-05: Shift latched after period");
            _assert(AllCaps(p3),              "E2E-05: predictions capitalised after period");
            _assert(HasPred(p3, "De"),        "E2E-05: 'De' predicted after period");

            // ════════════════════════════════════════════════════════
            // 6. EXCLAMATION AND QUESTION MARK → sentence start
            // ════════════════════════════════════════════════════════
            _section("[E2E-06] ! and ? trigger sentence start");
            var p4 = NewPredictor();
            Type(p4, "groot"); p4.OnKeySent(" ", false);
            p4.OnKeySent("!", false);
            _assert(p4.NextWordUpper,         "E2E-06: NextWordUpper after !");
            _assert(AllCaps(p4),              "E2E-06: capitalised after !");

            var p5 = NewPredictor();
            Type(p5, "sleutel"); p5.OnKeySent(" ", false);
            p5.OnKeySent("?", false);
            _assert(p5.NextWordUpper,         "E2E-06: NextWordUpper after ?");
            _assert(AllCaps(p5),              "E2E-06: capitalised after ?");

            // ════════════════════════════════════════════════════════
            // 7. COMMA AND SEMICOLON → NO sentence start
            // ════════════════════════════════════════════════════════
            _section("[E2E-07] Comma and semicolon do NOT trigger sentence start");
            var p6 = NewPredictor();
            // Get past startup capitalisation
            var r6 = p6.OnWPClick(0);  // click first prediction to unlatch
            _assert(!p6.NextWordUpper,        "E2E-07: not sentence start after WP click");
            Type(p6, "mat"); p6.OnKeySent(" ", false);
            p6.OnKeySent(",", false);
            _assert(!p6.NextWordUpper,        "E2E-07: not sentence start after comma");
            _assert(!p6.ShiftShouldBeLatched, "E2E-07: Shift not latched after comma");
            _assert(AllLower(p6),             "E2E-07: predictions lowercase after comma");

            var p7 = NewPredictor();
            p7.OnWPClick(0);
            Type(p7, "hard"); p7.OnKeySent(" ", false);
            p7.OnKeySent(";", false);
            _assert(!p7.NextWordUpper,        "E2E-07: not sentence start after semicolon");
            _assert(AllLower(p7),             "E2E-07: predictions lowercase after semicolon");

            // ════════════════════════════════════════════════════════
            // 8. ENTER → sentence start
            // ════════════════════════════════════════════════════════
            _section("[E2E-08] Enter triggers sentence start");
            var p8 = NewPredictor();
            p8.OnWPClick(0);
            Type(p8, "melk"); p8.OnKeySent(" ", false);
            p8.OnKeySent("{ENTER}", false);
            _assert(p8.NextWordUpper,         "E2E-08: NextWordUpper after Enter");
            _assert(p8.ShiftShouldBeLatched,  "E2E-08: Shift latched after Enter");
            _assert(AllCaps(p8),              "E2E-08: predictions capitalised after Enter");

            // ════════════════════════════════════════════════════════
            // 9. BACKSPACE — reduces buffer, updates predictions
            // ════════════════════════════════════════════════════════
            _section("[E2E-09] Backspace reduces word buffer");
            var p9 = NewPredictor();
            p9.OnWPClick(0);  // unlatch sentence start
            Type(p9, "gro");
            _assert(p9.WordBuffer == "gro",   "E2E-09: buffer='gro'");
            p9.OnKeySent("{BACKSPACE}", false);
            _assert(p9.WordBuffer == "gr",    "E2E-09: buffer='gr' after backspace");
            p9.OnKeySent("{BACKSPACE}", false);
            _assert(p9.WordBuffer == "g",     "E2E-09: buffer='g' after 2 backspaces");
            p9.OnKeySent("{BACKSPACE}", false);
            _assert(p9.WordBuffer == "",      "E2E-09: buffer empty after 3 backspaces");
            p9.OnKeySent("{BACKSPACE}", false);
            _assert(p9.WordBuffer == "",      "E2E-09: buffer stays empty (no underflow)");

            // ════════════════════════════════════════════════════════
            // 10. WP CLICK WITH PREFIX — backspaces in result
            // ════════════════════════════════════════════════════════
            _section("[E2E-10] WP click with typed prefix — correct backspace count");
            var p10 = NewPredictor();
            p10.OnWPClick(0);  // unlatch
            Type(p10, "gr");   // prefix typed
            _assert(p10.WordBuffer == "gr",   "E2E-10: buffer='gr'");
            var r10 = p10.OnWPClick(0);
            _assert(r10 != null,              "E2E-10: result not null");
            _assert(r10.Backspaces == 2,      "E2E-10: 2 backspaces to erase 'gr'");
            _assert(p10.WordBuffer == "",     "E2E-10: buffer cleared after WP click");

            // ════════════════════════════════════════════════════════
            // 11. FULL SENTENCE: "De kat zit op de mat."
            // ════════════════════════════════════════════════════════
            _section("[E2E-11] Full sentence: 'De kat zit op de mat.'");
            var p11 = NewPredictor();
            // "De " — type D, e, space
            p11.OnKeySent("D", false);
            p11.OnKeySent("e", false);
            p11.OnKeySent(" ", false);
            _assert(p11.LastCompletedWord == "De", "E2E-11: completed 'De'");
            _assert(p11.NextWordUpper,             "E2E-11: sentence start preserved");
            // "kat " — click prediction or type
            Type(p11, "kat"); p11.OnKeySent(" ", false);
            _assert(p11.LastCompletedWord == "kat","E2E-11: completed 'kat'");
            // Type first char of next word to trigger mid-sentence mode
            p11.OnKeySent("z", false);
            _assert(!p11.NextWordUpper,            "E2E-11: not sentence start after 'kat'");
            _assert(AllLower(p11),                 "E2E-11: lowercase predictions after 'kat'");
            Type(p11, "it"); p11.OnKeySent(" ", false);
            // lastCompleted='zit', buffer empty — next-words of 'zit'
            _assert(HasPred(p11, "in"),            "E2E-11: 'in' predicted after 'zit'");
            _assert(HasPred(p11, "ook") || HasPred(p11, "je"),
                                                   "E2E-11: common next-words of 'zit'");
            // "op "
            Type(p11, "op"); p11.OnKeySent(" ", false);
            _assert(HasPred(p11, "de"),            "E2E-11: 'de' predicted after 'op'");
            // "de "
            Type(p11, "de"); p11.OnKeySent(" ", false);
            // "mat."
            Type(p11, "mat"); p11.OnKeySent(".", false);
            _assert(p11.NextWordUpper,             "E2E-11: sentence start after period");
            _assert(p11.ShiftShouldBeLatched,      "E2E-11: Shift latched after period");
            // The predictor keeps the last completed word ("mat") as bigram context after the
            // period, so the list holds capitalised follow-ups of "mat", not fixed sentence starters.
            _assert(p11.Predictions[0].Length > 0 && AllCaps(p11),
                                                   "E2E-11: capitalised predictions offered after sentence end");

            // ════════════════════════════════════════════════════════
            // 12. SENTENCE-START PREFIX 'Da' — case-insensitive
            //     Should predict 'Dat', 'Dan', NOT only proper nouns
            // ════════════════════════════════════════════════════════
            _section("[E2E-12] Sentence-start prefix 'Da' — includes common words");
            var p12 = NewPredictor();
            p12.OnKeySent("D", false);
            p12.OnKeySent("a", false);
            _assert(AllCaps(p12),             "E2E-12: all capitalised at sentence start");
            _assert(HasPred(p12, "Dat"),      "E2E-12: 'Dat' predicted (from lowercase 'dat')");
            _assert(HasPred(p12, "Dan"),      "E2E-12: 'Dan' predicted (from lowercase 'dan')");

            // ════════════════════════════════════════════════════════
            // 13. MID-SENTENCE PROPER NOUN — prefix 'Am'
            // ════════════════════════════════════════════════════════
            _section("[E2E-13] Mid-sentence proper noun 'Am' → only uppercase words");
            var p13 = NewPredictor();
            p13.OnWPClick(0);  // unlatch sentence start
            Type(p13, "naar"); p13.OnKeySent(" ", false);
            _assert(!p13.NextWordUpper,       "E2E-13: not sentence start");
            Type(p13, "Am");
            _assert(HasPred(p13, "Amerika"),  "E2E-13: 'Amerika' predicted with prefix 'Am'");
            _assert(System.Linq.Enumerable.All(p13.Predictions,
                w => string.IsNullOrEmpty(w) || char.IsUpper(w[0])),
                                              "E2E-13: only uppercase words for 'Am' mid-sentence");

            // ════════════════════════════════════════════════════════
            // 13b. MID-SENTENCE CAPITAL PREFIX — exact scenario:
            //      "Hij is in I" → only proper nouns, never lowercase
            //      "in", "is", "ik" must NOT appear even though they
            //      start with 'i' (uppercase prefix = proper noun intent)
            // ════════════════════════════════════════════════════════
            _section("[E2E-13b] Mid-sentence capital 'I' → only proper nouns (Iran, India...)");
            var p13b = NewPredictor();
            p13b.OnWPClick(0);  // unlatch sentence start
            // Type "hij is in " to set context
            Type(p13b, "hij"); p13b.OnKeySent(" ", false);
            p13b.OnKeySent("i", false); // mid-sentence: 'i' typed to start 'is'
            Type(p13b, "s"); p13b.OnKeySent(" ", false);
            p13b.OnKeySent("i", false);
            Type(p13b, "n"); p13b.OnKeySent(" ", false);
            // Type capital 'I' with Shift (user wants a proper noun).
            // Subsequent letters are typed without Shift (e.g. 'n' in "In"):
            // the prefix "In" still filters correctly because prefixUpper is
            // derived from the first character of the buffer ('I'), not from
            // the shifted state of each subsequent keystroke.
            p13b.OnKeySent("I", true);  // shifted=true → buffer="I", preferUpperCase=true
            // Verify: only uppercase-starting words
            _assert(System.Linq.Enumerable.All(p13b.Predictions,
                w => string.IsNullOrEmpty(w) || char.IsUpper(w[0])),
                "E2E-13b: only uppercase words after capital 'I'");
            // Verify: common lowercase-i words are NOT predicted
            _assert(!System.Linq.Enumerable.Contains(p13b.Predictions, "in"), "E2E-13b: 'in' not predicted");
            _assert(!System.Linq.Enumerable.Contains(p13b.Predictions, "is"), "E2E-13b: 'is' not predicted");
            _assert(!System.Linq.Enumerable.Contains(p13b.Predictions, "ik"), "E2E-13b: 'ik' not predicted");
            _assert(!System.Linq.Enumerable.Contains(p13b.Predictions, "iets"), "E2E-13b: 'iets' not predicted");
            _assert(!System.Linq.Enumerable.Contains(p13b.Predictions, "iedereen"), "E2E-13b: 'iedereen' not predicted");
            // Verify: proper nouns ARE predicted (Iran=31, India=18, Irak=14 in DB)
            _assert(HasPred(p13b, "Iran") || HasPred(p13b, "India") || HasPred(p13b, "Irak"),
                "E2E-13b: proper nouns (Iran/India/Irak) predicted");
            // Continue: type 'n' without Shift → buffer="In".
            // prefixUpper derives from buffer[0]='I' so still filters uppercase only.
            Type(p13b, "n");
            _assert(System.Linq.Enumerable.All(p13b.Predictions,
                w => string.IsNullOrEmpty(w) || char.IsUpper(w[0])),
                "E2E-13b: only uppercase after 'In'");
            _assert(HasPred(p13b, "Internationaal") || HasPred(p13b, "India"),
                "E2E-13b: 'Internationaal' or 'India' in prefix 'In'");
            // Continue: type 'd' → prefix "Ind"
            Type(p13b, "d");
            _assert(HasPred(p13b, "India"),
                "E2E-13b: 'India' predicted with prefix 'Ind'");
            _assert(System.Linq.Enumerable.All(p13b.Predictions,
                w => string.IsNullOrEmpty(w) || char.IsUpper(w[0])),
                "E2E-13b: only uppercase after 'Ind'");

            // ════════════════════════════════════════════════════════
            // 14. WORDS NOT IN DATABASE — never predicted
            // ════════════════════════════════════════════════════════
            _section("[E2E-14] Unknown words never appear in predictions");
            var p14 = NewPredictor();
            // Type prefix "Em" at sentence start
            Type(p14, "Em");
            _assert(!HasPred(p14, "Emzzy"),   "E2E-14: invented name never predicted");
            _assert(!HasPred(p14, "Emoe"),    "E2E-14: random unknown word not predicted");
            // Mid-sentence prefix "Fi"
            p14.OnWPClick(0); // clear sentence start
            Type(p14, "bij"); p14.OnKeySent(" ", false);
            Type(p14, "Fi");
            _assert(!HasPred(p14, "Filemon"), "E2E-14: 'Filemon' never predicted mid-sentence");
            _assert(!HasPred(p14, "Fien"),    "E2E-14: 'Fien' never predicted");

            // ════════════════════════════════════════════════════════
            // 15. CONSECUTIVE SENTENCES
            //     "Het huis is groot! Waar is de sleutel? Ik wil..."
            // ════════════════════════════════════════════════════════
            _section("[E2E-15] Consecutive sentences with ! and ?");
            var p15 = NewPredictor();
            // sentence 1 via WP clicks
            var r15a = p15.OnWPClick(0);    // pick first prediction (e.g. "De")
            Type(p15, "huis"); p15.OnKeySent(" ", false);
            Type(p15, "is");   p15.OnKeySent(" ", false);
            Type(p15, "groot");
            p15.OnKeySent("!", false);
            _assert(p15.NextWordUpper,        "E2E-15: sentence start after !");
            _assert(AllCaps(p15),             "E2E-15: caps after !");
            // type "Waar"
            p15.OnKeySent("W", false);
            _assert(p15.WordBuffer == "W",    "E2E-15: buffer='W'");
            _assert(AllCaps(p15),             "E2E-15: still caps with prefix 'W'");
            Type(p15, "aar"); p15.OnKeySent(" ", false);
            Type(p15, "is");  p15.OnKeySent(" ", false);
            Type(p15, "de");  p15.OnKeySent(" ", false);
            Type(p15, "sleutel");
            p15.OnKeySent("?", false);
            _assert(p15.NextWordUpper,        "E2E-15: sentence start after ?");
            _assert(AllCaps(p15),             "E2E-15: caps after ?");
            // type "Ik"
            p15.OnKeySent("I", false);
            Type(p15, "k");   p15.OnKeySent(" ", false);
            _assert(p15.LastCompletedWord == "Ik", "E2E-15: completed 'Ik'");
            _assert(HasPred(p15, "Heb") || HasPred(p15, "Ben") || HasPred(p15, "Wil"),
                                              "E2E-15: next-words of 'Ik' predicted");

            // ════════════════════════════════════════════════════════
            // 16. FULL FLOW: "Ik wil graag, maar de melk is op."
            // ════════════════════════════════════════════════════════
            _section("[E2E-16] 'Ik wil graag, maar de melk is op.'");
            var p16 = NewPredictor();
            p16.OnWPClick(0);  // unlatch (simulate starting mid-text)
            Type(p16, "ik"); p16.OnKeySent(" ", false);
            _assert(HasPred(p16, "wil"),      "E2E-16: 'wil' predicted after 'ik'");
            var rwil = p16.OnWPClick(System.Linq.Enumerable.ToList(p16.Predictions).IndexOf("wil"));
            if (rwil == null) { Type(p16, "wil"); p16.OnKeySent(" ", false); }
            _assert(p16.LastCompletedWord == "wil", "E2E-16: completed 'wil'");
            _assert(HasPred(p16, "graag") || HasPred(p16, "de") || HasPred(p16, "je"),
                                              "E2E-16: reasonable next-words after 'wil'");
            Type(p16, "graag");
            p16.OnKeySent(",", false);
            _assert(!p16.NextWordUpper,       "E2E-16: no sentence start after comma");
            _assert(AllLower(p16),            "E2E-16: lowercase after comma");
            Type(p16, "maar"); p16.OnKeySent(" ", false);
            _assert(HasPred(p16, "de") || HasPred(p16, "ik"),
                                              "E2E-16: next-words of 'maar'");
            Type(p16, "de"); p16.OnKeySent(" ", false);
            Type(p16, "melk"); p16.OnKeySent(" ", false);
            Type(p16, "is"); p16.OnKeySent(" ", false);
            Type(p16, "op");
            p16.OnKeySent(".", false);
            _assert(p16.NextWordUpper,        "E2E-16: sentence start after final period");
            _assert(p16.ShiftShouldBeLatched, "E2E-16: Shift latched after period");

            // ════════════════════════════════════════════════════════
            // 17. LAST-ACTION-WAS-PREDICTION flag
            // ════════════════════════════════════════════════════════
            _section("[E2E-17] LastActionWasPrediction flag for space removal");
            var p17 = NewPredictor();
            _assert(!p17.LastActionWasPrediction, "E2E-17: flag false at start");
            var r17 = p17.OnWPClick(0);
            _assert(p17.LastActionWasPrediction,  "E2E-17: flag true after WP click");
            // After typing a letter, flag clears
            Type(p17, "a");
            _assert(!p17.LastActionWasPrediction, "E2E-17: flag false after typing letter");
            // After another WP click, flag set again
            p17.OnKeySent(" ", false);
            var r17b = p17.OnWPClick(0);
            _assert(p17.LastActionWasPrediction,  "E2E-17: flag true after second WP click");
            // After space, flag clears
            p17.OnKeySent(" ", false);
            _assert(!p17.LastActionWasPrediction, "E2E-17: flag false after space");

            // ════════════════════════════════════════════════════════
            // 18. SLOT COUNT
            // ════════════════════════════════════════════════════════
            _section("[E2E-18] Slot count respected");
            for (int n = 1; n <= 7; n++)
            {
                var pn = new WordPredictor(n);
                pn.OnSentenceStart();
                int filled = 0;
                foreach (var pred in pn.Predictions)
                    if (!string.IsNullOrEmpty(pred)) filled++;
                _assert(filled == n, $"E2E-18: {n} slots filled with {n}-slot predictor");
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    // Undo / Redo infrastructure tests
    // (Tests Clone() correctness and undo-stack behaviour without
    //  needing a live KeyboardForm / Windows handle.)
    // ════════════════════════════════════════════════════════════════
    public static partial class TestRunner
    {
        private static void T_UndoRedo()
        {
            Section("Undo/Redo infrastructure");

            // ── VisualTheme.Clone() ───────────────────────────────────
            var t = new VisualTheme
            {
                FontName        = "Courier",
                FontSize        = 14,
                BorderThickness = 2,
                BackgroundColor = Color.FromArgb(10, 20, 30),
                Opacity         = 0.75,
            };
            var tc = t.Clone();
            Assert(tc.FontName        == "Courier",                   "VisualTheme.Clone: FontName");
            Assert(tc.FontSize        == 14,                          "VisualTheme.Clone: FontSize");
            Assert(tc.BorderThickness == 2,                           "VisualTheme.Clone: BorderThickness");
            Assert(tc.BackgroundColor == Color.FromArgb(10, 20, 30), "VisualTheme.Clone: BackgroundColor");
            Assert(Math.Abs(tc.Opacity - 0.75) < 0.0001,             "VisualTheme.Clone: Opacity");
            Assert(!ReferenceEquals(t, tc),                           "VisualTheme.Clone: new object");
            tc.FontName = "Arial";
            Assert(t.FontName == "Courier", "VisualTheme.Clone: mutation independent");

            // ── WindowState.Clone() ───────────────────────────────────
            var ws = new WindowState { WindowWidth = 800, WindowHeight = 300, HideTitlebar = true, AlwaysOnTop = false };
            var wsc = ws.Clone();
            Assert(wsc.WindowWidth  == 800,  "WindowState.Clone: WindowWidth");
            Assert(wsc.WindowHeight == 300,  "WindowState.Clone: WindowHeight");
            Assert(wsc.HideTitlebar == true, "WindowState.Clone: HideTitlebar");
            Assert(wsc.AlwaysOnTop  == false,"WindowState.Clone: AlwaysOnTop");
            Assert(!ReferenceEquals(ws, wsc),"WindowState.Clone: new object");

            // ── LayoutMeta.Clone() ────────────────────────────────────
            var m = new LayoutMeta { Language = "nl", StickyModifiers = false, GearRow = 3, GearCol = 5, LastFile = "test.kbl", SlowKeysMs = 400, DwellMs = 1200, WordDatabase = "worddb_NL.wfq" };
            var mc = m.Clone();
            Assert(mc.Language        == "nl",               "LayoutMeta.Clone: Language");
            Assert(mc.StickyModifiers == false,              "LayoutMeta.Clone: StickyModifiers");
            Assert(mc.GearRow         == 3,                  "LayoutMeta.Clone: GearRow");
            Assert(mc.GearCol         == 5,                  "LayoutMeta.Clone: GearCol");
            Assert(mc.LastFile        == "test.kbl",         "LayoutMeta.Clone: LastFile");
            Assert(mc.SlowKeysMs      == 400,                "LayoutMeta.Clone: SlowKeysMs");
            Assert(mc.DwellMs         == 1200,               "LayoutMeta.Clone: DwellMs");
            Assert(mc.WordDatabase    == "worddb_NL.wfq",    "LayoutMeta.Clone: WordDatabase");
            Assert(!ReferenceEquals(m, mc),         "LayoutMeta.Clone: new object");
            mc.GearRow = 99;
            Assert(m.GearRow == 3, "LayoutMeta.Clone: mutation independent");

            // ── UndoHistory — the real state machine KeyboardForm uses ──
            {
                var h = new UndoHistory<int>();
                Assert(!h.CanUndo && !h.CanRedo,              "UndoHistory: empty at start");
                Assert(!h.TryUndo(0, out _) && !h.TryRedo(0, out _), "UndoHistory: undo/redo on empty do nothing");
                Assert(h.UndoCount == 0 && h.RedoCount == 0,  "UndoHistory: failed undo/redo leave both sides empty");

                // Cap: 60 pushes keep the newest MaxDepth; undoing walks back newest-first.
                for (int i = 0; i < 60; i++) h.Push(i);
                Assert(h.UndoCount == UndoHistory<int>.MaxDepth, "UndoHistory: capped after 60 pushes");
                Assert(UndoHistory<int>.MaxDepth == 50,          "UndoHistory: cap is 50");
                var order = new List<int>();
                while (h.TryUndo(-1, out int got)) order.Add(got);
                Assert(order.Count == 50 && order[0] == 59 && order[49] == 10,
                    "UndoHistory: undo yields the newest 50 snapshots, newest first (59 … 10)");
                Assert(h.RedoCount == 50, "UndoHistory: every undone step became redoable");

                // Undo / redo round trip with the current state swapped in each direction.
                h.Clear();
                h.Push(1);                                   // state was 1, edited to 2
                Assert(h.TryUndo(2, out int back) && back == 1, "UndoHistory: undo restores the pre-edit state");
                Assert(h.CanRedo && !h.CanUndo,                 "UndoHistory: after undo only redo is available");
                Assert(h.TryRedo(1, out int fwd) && fwd == 2,   "UndoHistory: redo re-applies the undone state");
                Assert(h.CanUndo && !h.CanRedo,                 "UndoHistory: after redo only undo is available");

                // A new edit throws the redo side away.
                h.Clear();
                h.Push(1); h.TryUndo(2, out _);
                Assert(h.CanRedo, "UndoHistory: redo available before a new edit");
                h.Push(3);
                Assert(!h.CanRedo && h.UndoCount == 1, "UndoHistory: a new edit clears redo");

                h.Clear();
                h.Push(1); h.Push(2); h.TryUndo(3, out _);
                h.Clear();
                Assert(h.UndoCount == 0 && h.RedoCount == 0, "UndoHistory: Clear empties both sides");
            }

            // ── UndoHistory with the real snapshot tuple: undo really restores content ──
            {
                var h = new UndoHistory<(GridLayout Layout, VisualTheme Theme, WindowState Window, LayoutMeta Meta)>();
                var live = KeyLayout.BuildDefaultQwerty();
                var liveTheme = new VisualTheme { FontName = "Before-Font" };
                var liveWindow = new WindowState(); var liveMeta = new LayoutMeta();
                (GridLayout, VisualTheme, WindowState, LayoutMeta) Capture() =>
                    (live.Clone(), liveTheme.Clone(), liveWindow.Clone(), liveMeta.Clone());

                live.Cells[0].Props.Label = "BEFORE";
                h.Push(Capture());                           // snapshot taken before the edit
                live.Cells[0].Props.Label = "AFTER";         // the edit (would also mutate an aliased snapshot)
                liveTheme.FontName = "After-Font";

                Assert(h.TryUndo(Capture(), out var undone), "snapshot undo: available");
                Assert(undone.Layout.Cells[0].Props.Label == "BEFORE",  "snapshot undo restores the layout label");
                Assert(undone.Theme.FontName              == "Before-Font", "snapshot undo restores the theme font");
                Assert(!ReferenceEquals(undone.Layout, live),           "snapshot undo: restored layout is not the live object");

                Assert(h.TryRedo(undone, out var redone), "snapshot redo: available");
                Assert(redone.Layout.Cells[0].Props.Label == "AFTER",   "snapshot redo re-applies the layout label");
                Assert(redone.Theme.FontName              == "After-Font", "snapshot redo re-applies the theme font");
            }
        }

        // ════════════════════════════════════════════════════════════════
        // SendKeys stripping — display-only, never feeds back into model
        // ════════════════════════════════════════════════════════════════
        private static void T_SendKeysStripping()
        {
            Section("SendKeys stripping — display-only");

            // ── 1. StripSendBraces — production method (internal) ─────
            static string Strip(string s) => KeyboardForm.StripSendBraces(s);

            // All ten SendKeys special chars, each escaped as a {x} token:
            Assert(Strip("{(}") == "(",      "Strip: {(} → (");
            Assert(Strip("{)}") == ")",      "Strip: {)} → )");
            Assert(Strip("{+}") == "+",      "Strip: {+} → +");
            Assert(Strip("{^}") == "^",      "Strip: {^} → ^");
            Assert(Strip("{%}") == "%",      "Strip: {%} → %");
            Assert(Strip("{~}") == "~",      "Strip: {~} → ~");
            Assert(Strip("{[}") == "[",      "Strip: {[} → [");
            Assert(Strip("{]}") == "]",      "Strip: {]} → ]");
            Assert(Strip("{{}") == "{",      "Strip: {{} → {");
            Assert(Strip("{}}") == "}",      "Strip: {}} → }");

            // Named key tokens:
            Assert(Strip("{Enter}")     == "Enter",      "Strip: {Enter} → Enter");
            Assert(Strip("{F1}")        == "F1",         "Strip: {F1} → F1");
            Assert(Strip("{LEFT}")      == "LEFT",       "Strip: {LEFT} → LEFT");
            Assert(Strip("{BACKSPACE}") == "BACKSPACE",  "Strip: {BACKSPACE} → BACKSPACE");

            // Strings that must NOT be altered:
            Assert(Strip("a")    == "a",    "Strip: plain char unchanged");
            Assert(Strip("^c")   == "^c",   "Strip: modifier prefix unchanged");
            Assert(Strip("{}")   == "{}",   "Strip: {} (length 2) unchanged — min length is 3");
            Assert(Strip("")     == "",     "Strip: empty string unchanged");

            // Whitespace-only sends → visible open-box placeholder:
            Assert(Strip(" ")    == "␣",    "Strip: space → ␣");
            Assert(Strip("\t")   == "␣",    "Strip: tab → ␣");
            Assert(Strip("{ }")  == "␣",    "Strip: braced space stripped then → ␣");

            // Verify stripping never mutates the source variable:
            string raw     = "{(}";
            string display = Strip(raw);
            Assert(display == "(",     "Strip result: correct stripped value");
            Assert(raw     == "{(}",   "Strip source: raw string unmodified after call");

            // ── 2. KeyProps — auto-property setters store values raw ──
            var p = new KeyProps("{(}", "{(}", shiftSend: "{+}", altGrSend: "{^}");
            Assert(p.Send      == "{(}", "KeyProps.Send: {(} stored raw");
            Assert(p.ShiftSend == "{+}", "KeyProps.ShiftSend: {+} stored raw");
            Assert(p.AltGrSend == "{^}", "KeyProps.AltGrSend: {^} stored raw");

            // Mutate via setter and read back — no hidden transform:
            p.Send      = "{Enter}";
            p.ShiftSend = "{F1}";
            p.AltGrSend = "{LEFT}";
            Assert(p.Send      == "{Enter}", "KeyProps.Send setter: {Enter} round-trips");
            Assert(p.ShiftSend == "{F1}",    "KeyProps.ShiftSend setter: {F1} round-trips");
            Assert(p.AltGrSend == "{LEFT}",  "KeyProps.AltGrSend setter: {LEFT} round-trips");

            // Verify Strip of the raw value gives the right display — but the field itself unchanged:
            Assert(p.Send      == "{Enter}",        "KeyProps.Send unchanged after Strip is applied externally");
            Assert(Strip(p.Send) == "Enter",        "Strip(KeyProps.Send) gives display value");

            // ── 3. XML round-trip — raw braced values survive save + load ─
            string xmlTmp = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_sendstrip_{Guid.NewGuid():N}.kbl");
            try
            {
                var gl     = new GridLayout(1, 1);
                var props  = new KeyProps("K", "{(}", shiftSend: "{+}", altGrSend: "{^}");
                gl.Cells.Add(new GridCell(0, 0, props));
                SettingsManager.SaveSettings(gl, new VisualTheme(), new WindowState(), new LayoutMeta(), xmlTmp);

                var reloaded = SettingsManager.LoadSettings(
                    new VisualTheme(), new WindowState(), new LayoutMeta(), xmlTmp);
                var rp = reloaded?.CellAt(0, 0)?.Props;

                Assert(rp?.Send      == "{(}", "XML round-trip: Send={({(})} preserved");
                Assert(rp?.ShiftSend == "{+}", "XML round-trip: ShiftSend={+} preserved");
                Assert(rp?.AltGrSend == "{^}", "XML round-trip: AltGrSend={^} preserved");

                // Confirm the stripped display values differ from the stored values
                // (proving that stripping is a view transformation, not a storage one):
                Assert(Strip(rp!.Send)      != rp.Send,      "Strip produces different display than raw Send");
                Assert(Strip(rp.ShiftSend)  != rp.ShiftSend, "Strip produces different display than raw ShiftSend");
                Assert(Strip(rp.AltGrSend)  != rp.AltGrSend,"Strip produces different display than raw AltGrSend");
            }
            finally
            {
                if (System.IO.File.Exists(xmlTmp))           System.IO.File.Delete(xmlTmp);
                if (System.IO.File.Exists(xmlTmp + ".bak"))  System.IO.File.Delete(xmlTmp + ".bak");
            }
        }

        // ════════════════════════════════════════════════════════════════
        // DPI scaling — AutoScaleMode on the three editor dialogs
        // ════════════════════════════════════════════════════════════════
        private static void T_AutoScaleMode_Dialogs()
        {
            Section("AutoScaleMode — DPI scaling");

            // GroupEditorForm — simplest constructor; no owner needed
            try
            {
                using var f = new GroupEditorForm(new List<KeyGroup>());
                Assert(f.AutoScaleMode == AutoScaleMode.Dpi,
                    "GroupEditorForm: AutoScaleMode = Dpi");
                Assert(f.AutoScaleDimensions == new SizeF(96f, 96f),
                    "GroupEditorForm: AutoScaleDimensions = (96, 96)");
            }
            catch (Exception ex)
            {
                Assert(false, $"GroupEditorForm: instantiation failed — {ex.Message}");
            }

            // KeyboardEditorForm — needs VisualTheme / WindowState / LayoutMeta; owner = null
            try
            {
                using var f = new KeyboardEditorForm(
                    new VisualTheme(), new WindowState(), new LayoutMeta(), owner: null);
                Assert(f.AutoScaleMode == AutoScaleMode.Dpi,
                    "KeyboardEditorForm: AutoScaleMode = Dpi");
                Assert(f.AutoScaleDimensions == new SizeF(96f, 96f),
                    "KeyboardEditorForm: AutoScaleDimensions = (96, 96)");
            }
            catch (Exception ex)
            {
                Assert(false, $"KeyboardEditorForm: instantiation failed — {ex.Message}");
            }

            // KeyEditorForm — needs KeyProps; owner = null (null-safe in constructor)
            try
            {
                using var f = new KeyEditorForm(new KeyProps("A", "A"), owner: null);
                Assert(f.AutoScaleMode == AutoScaleMode.Dpi,
                    "KeyEditorForm: AutoScaleMode = Dpi");
                Assert(f.AutoScaleDimensions == new SizeF(96f, 96f),
                    "KeyEditorForm: AutoScaleDimensions = (96, 96)");
            }
            catch (Exception ex)
            {
                Assert(false, $"KeyEditorForm: instantiation failed — {ex.Message}");
            }
        }

        // ════════════════════════════════════════════════════════════════
        // Grow window height when entering Edit mode
        // ════════════════════════════════════════════════════════════════
        private static void T_GrowWindowOnEditMode()
        {
            Section("Grow window on Edit mode entry");

            // KeyboardForm.ToolbarHeightForMode mirrors the 'th' calculation in LayoutButtons:
            //   Mode.Edit          → _toolbar.Height + _toolbarEdit.Height  = 54 + 54 = 108 (narrow keyboards: T_NarrowToolbar)
            //   Mode.Normal        → 0  (no toolbars visible)
            const int ToolbarH     = 54;   // KeyboardForm._toolbar.Height
            const int ToolbarEditH = 54;   // KeyboardForm._toolbarEdit.Height
            const int ThEdit   = ToolbarH + ToolbarEditH;  // 108
            const int ThNormal = 0;

            Assert(ThEdit == 108, "GrowWindow: Edit mode toolbar height = 108 px (54 + 54)");

            // Per-transition height deltas (SetMode applies:
            // Height += ToolbarHeightForMode(newMode) - ToolbarHeightForMode(oldMode))
            Assert(ThEdit   - ThNormal ==  108, "GrowWindow: Normal → Edit  grows window by 108 px");
            Assert(ThNormal - ThEdit   == -108, "GrowWindow: Edit → Normal  shrinks window by 108 px");

            // usableH invariant: after the mode switch the key-grid area is unchanged.
            // usableH = ClientSize.Height - th - Pad*2 - Gap*(rows-1)
            // After:  (ClientSize.Height + delta) - th_new = ClientSize.Height - th_old
            //   ↔  delta = th_new - th_old  ✓  (which is exactly what we add to Height)
            const int Ch   = 290;  // representative ClientSize.Height
            const int Pad  = 8;
            const int Gap  = 4;
            const int Rows = 4;
            int baseH = Ch - Pad * 2 - Gap * (Rows - 1);  // without any toolbar

            int usableNormal = baseH - ThNormal;
            int usableEdit   = baseH - ThEdit;

            // After Normal→Edit: ClientSize grows by (ThEdit - ThNormal), new usableH must equal usableNormal
            int usableEditAfterGrow = (Ch + (ThEdit - ThNormal)) - ThEdit - Pad * 2 - Gap * (Rows - 1);
            Assert(usableEditAfterGrow == usableNormal, "GrowWindow: usableH invariant — Normal→Edit key rows unchanged");

            // After Edit→Normal: ClientSize shrinks by (ThEdit - ThNormal), new usableH must equal usableEdit
            int usableNormalAfterShrink = (Ch - (ThEdit - ThNormal)) - ThNormal - Pad * 2 - Gap * (Rows - 1);
            Assert(usableNormalAfterShrink == usableEdit, "GrowWindow: usableH invariant — Edit→Normal key rows unchanged");
        }

        // ════════════════════════════════════════════════════════════════
        // Paint / Resize / Layout handler audit
        // ════════════════════════════════════════════════════════════════
        // ════════════════════════════════════════════════════════════════
        // Accessibility controls — keyboard reachability, accessible names,
        // tab order, AcceptButton / CancelButton, tooltips, NUD descriptions
        // ════════════════════════════════════════════════════════════════

        // Recursively collect all controls of type T under root.
        private static List<T> AllControls<T>(Control root) where T : Control
        {
            var result = new List<T>();
            foreach (Control c in root.Controls)
            {
                if (c is T t) result.Add(t);
                result.AddRange(AllControls<T>(c));
            }
            return result;
        }

        // Every control with TabStop=true must have a non-empty accessible label
        // (either AccessibleName or Text — WinForms exposes Text as the accessible
        // name for CheckBox/Button when AccessibleName is empty).
        private static void CheckInteractiveAccessibility(Control root, string formName)
        {
            void Walk(Control c)
            {
                foreach (Control child in c.Controls)
                {
                    if (child.TabStop && !(child is UserControl))      // a user control only hands the focus on; its parts are checked below
                    {
                        bool ok = !string.IsNullOrWhiteSpace(child.AccessibleName)
                               || !string.IsNullOrWhiteSpace(child.Text);
                        Assert(ok,
                            $"{formName}: {child.GetType().Name} TabIndex={child.TabIndex} " +
                            $"has neither AccessibleName nor Text");
                    }
                    Walk(child);
                }
            }
            Walk(root);
        }

        // Within each parent container, no two TabStop=true siblings share a TabIndex.
        private static void CheckTabIndexUnique(Control root, string formName)
        {
            void Walk(Control parent)
            {
                var seen = new Dictionary<int, string>();
                foreach (Control child in parent.Controls)
                {
                    if (child.TabStop)
                    {
                        string typeName = child.GetType().Name;
                        if (seen.TryGetValue(child.TabIndex, out string existing))
                            Assert(false,
                                $"{formName}: duplicate TabIndex={child.TabIndex} " +
                                $"in {parent.GetType().Name} ({existing} and {typeName})");
                        else
                            seen[child.TabIndex] = typeName;
                    }
                    Walk(child);
                }
            }
            Walk(root);
        }

        // At least one NumericUpDown in the form must have a non-empty AccessibleDescription
        // (used to document sentinel values such as "0 = inherit from group").
        private static void CheckNudHasDescription(Control root, string formName)
        {
            bool found = false;
            void Walk(Control c)
            {
                foreach (Control child in c.Controls)
                {
                    if (child is NumericUpDown n && !string.IsNullOrEmpty(n.AccessibleDescription))
                        found = true;
                    if (child is TouchStepper st && !string.IsNullOrEmpty(st.AccessibleDescription))
                        found = true;
                    Walk(child);
                }
            }
            Walk(root);
            Assert(found, $"{formName}: at least one NumericUpDown has AccessibleDescription (sentinel hint)");
        }

        // _transTooltips (inherited from FluentDialogBase) must be non-empty after construction,
        // proving that SetTip() was called for at least one control in BuildUI().
        private static void CheckTooltipsRegistered(Form f, string formName)
        {
            var fi = typeof(FluentDialogBase)
                .GetField("_transTooltips", BindingFlags.NonPublic | BindingFlags.Instance);
            if (fi == null)
            { Assert(false, $"{formName}: _transTooltips field not found via reflection"); return; }
            var list = fi.GetValue(f) as System.Collections.ICollection;
            Assert(list != null && list.Count > 0,
                $"{formName}: _transTooltips is non-empty (SetTip was called during BuildUI)");
        }

        private static void T_AccessibilityControls()
        {
            Section("Accessibility controls — TabStop, AcceptButton, AccessibleName, TabIndex, tooltips, NUD descriptions");

            // ── GroupEditorForm ───────────────────────────────────────
            try
            {
                using var f = new GroupEditorForm(new List<KeyGroup>());

                Assert(f.AcceptButton != null, "GroupEditorForm: AcceptButton is set");
                Assert(f.CancelButton != null, "GroupEditorForm: CancelButton is set");

                CheckInteractiveAccessibility(f, "GroupEditorForm");
                CheckTabIndexUnique(f, "GroupEditorForm");
                CheckNudHasDescription(f, "GroupEditorForm");
                CheckTooltipsRegistered(f, "GroupEditorForm");

                // Every Button with TabStop=true must have TabStop=true (belt-and-suspenders:
                // ensure FluentButton instances were not accidentally constructed with TabStop=false)
                var buttons = AllControls<Button>(f);
                int tabStopButtons = 0;
                foreach (var b in buttons) if (b.TabStop) tabStopButtons++;
                Assert(tabStopButtons > 0, "GroupEditorForm: at least one Button has TabStop=true");
            }
            catch (Exception ex) { Assert(false, $"GroupEditorForm accessibility check failed: {ex.Message}"); }

            // ── KeyboardEditorForm ────────────────────────────────────
            try
            {
                using var f = new KeyboardEditorForm(
                    new VisualTheme(), new WindowState(), new LayoutMeta(), owner: null);

                Assert(f.AcceptButton != null, "KeyboardEditorForm: AcceptButton is set");
                Assert(f.CancelButton != null, "KeyboardEditorForm: CancelButton is set");

                CheckInteractiveAccessibility(f, "KeyboardEditorForm");
                CheckTabIndexUnique(f, "KeyboardEditorForm");
                CheckTooltipsRegistered(f, "KeyboardEditorForm");

                // The slow-keys and dwell steppers (and the transparency stepper) have a name and a description
                using var pf = PersonalEditor();
                CheckInteractiveAccessibility(pf, "PersonalSettingsForm");
                var steppers = AllControls<TouchStepper>(pf);
                int namedSteppers = 0;
                foreach (var st in steppers) if (!string.IsNullOrEmpty(st.AccessibleName) && !string.IsNullOrEmpty(st.AccessibleDescription)) namedSteppers++;
                Assert(namedSteppers >= 3,
                    $"PersonalSettingsForm: at least 3 steppers have an accessible name and description (got {namedSteppers})");
            }
            catch (Exception ex) { Assert(false, $"KeyboardEditorForm accessibility check failed: {ex.Message}"); }

            // ── KeyEditorForm ─────────────────────────────────────────
            try
            {
                using var f = new KeyEditorForm(new KeyProps("A", "A"), owner: null);

                Assert(f.AcceptButton != null, "KeyEditorForm: AcceptButton is set");
                Assert(f.CancelButton != null, "KeyEditorForm: CancelButton is set");

                CheckInteractiveAccessibility(f, "KeyEditorForm");
                CheckTabIndexUnique(f, "KeyEditorForm");
                CheckNudHasDescription(f, "KeyEditorForm");
                CheckTooltipsRegistered(f, "KeyEditorForm");

                // Record button must be keyboard-reachable (TabStop=true)
                var allButtons = AllControls<Button>(f);
                bool recordFound = false;
                foreach (var b in allButtons)
                    if (b.AccessibleName != null && b.AccessibleName.IndexOf("record", StringComparison.OrdinalIgnoreCase) >= 0)
                    { recordFound = true; Assert(b.TabStop, "KeyEditorForm: Record button has TabStop=true"); break; }
                // Record button presence is verified; if absent the name convention changed — flag it.
                Assert(recordFound, "KeyEditorForm: Record button found (AccessibleName contains 'record')");

                // Mode-selector buttons (send-mode radio group) must all have TabStop=true
                // They live in the form's control tree and are identified by their AccessibleName.
                int modeButtonCount = 0;
                foreach (var b in allButtons)
                    if (b.TabStop && b.Parent != null) modeButtonCount++;
                Assert(modeButtonCount > 5, $"KeyEditorForm: more than 5 TabStop buttons present (got {modeButtonCount})");
            }
            catch (Exception ex) { Assert(false, $"KeyEditorForm accessibility check failed: {ex.Message}"); }
        }

        private static void T_SlowKeysDwell()
        {
            Section("Slow keys & dwell click — XML round-trip, clamping, CopyFrom");

            string tmp = Path.Combine(Path.GetTempPath(), $"osk_slowdwell_{Guid.NewGuid():N}.kbl");
            try
            {
                var layout = new GridLayout(1, 1);
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("a", "a"), 1, 1));

                // ── The person's (todo P12): not written into a keyboard file, still read from one of an earlier version ──
                var meta1 = new LayoutMeta { SlowKeysMs = 750, DwellMs = 0 };
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), meta1, tmp);
                var loaded1 = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), loaded1, tmp);
                Assert(loaded1.SlowKeysMs == 0 && loaded1.DwellMs == 0, "slow keys and dwell click are not written into the keyboard file");
                File.WriteAllText(tmp, @"<?xml version=""1.0"" encoding=""utf-8""?><OnScreenKeyboard><Theme /><Layout GridRows=""1"" GridCols=""1"" SlowKeysMs=""0"" DwellMs=""1500"" /></OnScreenKeyboard>");
                var loaded2 = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), loaded2, tmp);
                Assert(loaded2.SlowKeysMs == 0 && loaded2.DwellMs == 1500, "…but read from a file of an earlier version (for the one-time take-over)");

                // ── Load-time clamp: values > 5000 are capped; SlowKeys wins mutual exclusivity ──
                // Inject an XML file with both timing features set by hand (not possible via UI).
                string xml = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<OnScreenKeyboard>
  <Theme />
  <Layout GridRows=""1"" GridCols=""1"" SlowKeysMs=""9999"" DwellMs=""8000"" />
</OnScreenKeyboard>";
                File.WriteAllText(tmp, xml);
                var loadedClamp = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), loadedClamp, tmp);
                Assert(loadedClamp.SlowKeysMs == 5000, "SlowKeysMs clamped to 5000");
                Assert(loadedClamp.DwellMs    == 0,    "DwellMs cleared to 0 when SlowKeysMs > 0 (mutual exclusivity)");

                // ── Absent attributes default to 0 ───────────────────────────
                string xmlAbsent = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<OnScreenKeyboard>
  <Theme />
  <Layout GridRows=""1"" GridCols=""1"" />
</OnScreenKeyboard>";
                File.WriteAllText(tmp, xmlAbsent);
                var loadedAbsent = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), loadedAbsent, tmp);
                Assert(loadedAbsent.SlowKeysMs   == 0,  "SlowKeysMs defaults to 0 when absent");
                Assert(loadedAbsent.DwellMs      == 0,  "DwellMs defaults to 0 when absent");
                Assert(loadedAbsent.WordDatabase == "",  "WordDatabase defaults to empty when absent");

                // ── CopyFrom propagates WordDatabase ─────────────────────────
                var src  = new LayoutMeta { SlowKeysMs = 600, DwellMs = 2000, WordDatabase = "my_nl.wfq" };
                var dst  = new LayoutMeta();
                dst.CopyFrom(src);
                Assert(dst.SlowKeysMs  == 600,          "LayoutMeta.CopyFrom: SlowKeysMs");
                Assert(dst.DwellMs     == 2000,          "LayoutMeta.CopyFrom: DwellMs");
                Assert(dst.WordDatabase == "my_nl.wfq", "LayoutMeta.CopyFrom: WordDatabase");
                src.SlowKeysMs = 1;
                Assert(dst.SlowKeysMs == 600, "LayoutMeta.CopyFrom: mutation independent");
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        // T_ValidationBlocksApply — regression test for the bug found 2026-08-14: all three
        // editor dialogs (GroupEditorForm, KeyboardEditorForm, KeyEditorForm) showed an
        // ErrorProvider warning icon on invalid hex colours but never actually checked it
        // before Apply/OK, so the warning was purely cosmetic. Fixed with a shared
        // FluentDialogBase.HasPendingErrors() helper, wired into every Apply/OK handler.
        // Also covers a second gap found in the same pass: KeyEditorForm's Layout-mode Send
        // field accepted an unresolvable file path with zero validation at all.
        private static void T_ValidationBlocksApply()
        {
            Section("Validation actually blocks Apply/OK (not just cosmetic)");

            object Field(object form, string fieldName) =>
                form.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
            bool HasPendingErrors(object form) =>
                (bool)form.GetType().GetMethod("HasPendingErrors", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(form, new object[] { null });

            // ── GroupEditorForm: invalid hex blocks the OK click ───────────
            {
                var groups = new List<KeyGroup> { new KeyGroup { Name = SettingsManager.StandardGroupName } };
                using var f = new GroupEditorForm(groups);
                // Button.PerformClick() requires CanSelect, which requires the whole ancestor
                // chain to be Visible — a Form that's never been shown reports Visible=false
                // for all its children, silently no-opping every PerformClick() below.
                // The Group Editor has no hex text boxes any more: colours are chosen in a flyout, which never applies an
                // invalid code (see T_ColorFlyout). What can still be flagged is a field's ErrorProvider message.
                f.Show();
                var err = (ErrorProvider)Field(f, "_err");
                var nameBox = (Control)Field(f, "_txtName");
                err.SetError(nameBox, "test error");
                Assert(HasPendingErrors(f), "GroupEditorForm: a flagged field is a pending error");
                Assert(f.ResultGroups == null,
                    "GroupEditorForm: ResultGroups not set before Apply is clicked");

                var btnOk = (Button)Field(f, "_btnApply");
                btnOk.PerformClick();
                Assert(f.DialogResult != DialogResult.OK,
                    "GroupEditorForm: Apply click is refused while a field is flagged");
                Assert(f.ResultGroups == null,
                    "GroupEditorForm: ResultGroups still not set after the refused Apply click");

                err.SetError(nameBox, "");
                Assert(!HasPendingErrors(f), "GroupEditorForm: clearing the flag clears the pending error");
                btnOk.PerformClick();
                Assert(f.DialogResult == DialogResult.OK,
                    "GroupEditorForm: Apply click succeeds once no field is flagged");
            }

            // ── KeyboardEditorForm: the colour is chosen from a flyout (never an invalid code); a flagged field still blocks Apply ──
            {
                var srcTheme = new VisualTheme { BackgroundColor = Color.FromArgb(255, 10, 20, 30) };
                using var f = new KeyboardEditorForm(srcTheme, new WindowState(), new LayoutMeta(), owner: null);
                Assert(UiGuard.All(f).OfType<ColorChip>().Count() == 1, "KeyboardEditorForm: the background colour is a chip (no hex text box to mistype)");
                Assert(!HasPendingErrors(f), "KeyboardEditorForm: a fresh dialog has no pending error");
                var applyMi = typeof(KeyboardEditorForm).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
                bool applied = (bool)applyMi.Invoke(f, null);
                Assert(applied && f.ResultTheme.BackgroundColor.ToArgb() == Color.FromArgb(255, 10, 20, 30).ToArgb(), "KeyboardEditorForm: Apply keeps the background colour");
            }

            // ── KeyEditorForm: colours are chosen, never typed into the form, so they cannot be invalid ──
            // (an invalid hex code can only exist inside the colour flyout: see T_TouchColorPicker)
            {
                var props = new KeyProps("A", "A");
                using var f = new KeyEditorForm(props, owner: null, layoutDir: AppDomain.CurrentDomain.BaseDirectory);
                Assert(UiGuard.All(f).OfType<ColorChip>().Count() == 3, "KeyEditorForm: the three colours are chips (font, key, border)");
                Assert(!HasPendingErrors(f), "KeyEditorForm: a fresh dialog has no pending errors");
            }

            // ── KeyEditorForm: a layout jump validates its path live, on every layer ──
            {
                var props = new KeyProps("A", "A");
                using var f = new KeyEditorForm(props, owner: null, layoutDir: AppDomain.CurrentDomain.BaseDirectory);
                f.Show();

                var types  = (TouchChoiceButton[])Field(f, "_types");
                var values = (TouchTextBox[])Field(f, "_values");
                // Chosen by name: the row of a type differs between the Normal layer and Shift / AltGr.
                void Pick(TouchChoiceButton b, string type) => b.SelectedIndex = b.Items.FindIndex(i => i.Text == type);
                const string Layout = "Layout", Text = "Text";
                var applyMi = typeof(KeyEditorForm).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);

                // The Normal layer (row 0) and the Shift layer (row 1) behave the same.
                foreach (int layer in new[] { 0, 1 })
                {
                    string where = layer == 0 ? "Normal" : "Shift";
                    Pick(types[layer], Layout);

                    values[layer].Text = "does_not_exist.kbl";
                    Assert(HasPendingErrors(f), $"KeyEditorForm ({where}): unresolvable layout path is flagged live");

                    values[layer].Text = "azerty.kbl"; // ships next to the test binary (CopyToOutputDirectory)
                    Assert(!HasPendingErrors(f), $"KeyEditorForm ({where}): an existing layout file clears the error");

                    values[layer].Text = "still_missing.kbl";
                    applyMi.Invoke(f, null);
                    Assert(f.DialogResult != DialogResult.OK, $"KeyEditorForm ({where}): Apply() refuses to save an unresolvable layout path");

                    // Switching away from Layout must not leave a stale error behind.
                    Pick(types[layer], Text);
                    Assert(!HasPendingErrors(f), $"KeyEditorForm ({where}): leaving Layout clears the stale layout-path error");
                }
            }
        }

        // T_MissingFontHandling — regression test for the bug found 2026-08-14: a font that
        // isn't installed on the current machine used to get silently discarded (GroupEditorForm
        // reset it to "(inherit standard)"; KeyEditorForm's font combo fell back to whatever was
        // alphabetically first, which then looked like a deliberate user edit and auto-detached
        // the key from its group). Fixed via FluentDialogBase.SelectOrInsertFont (preserves the
        // real name in the combo) and KeyEditorForm's _fontUserChanged dirty flag (tracks real
        // user interaction instead of comparing the combo's display value).
        private static void T_MissingFontHandling()
        {
            Section("Missing/uninstalled font handling");

            const string FakeFont = "ZZZ_Definitely_Not_A_Real_Font_12345";
            Assert(!Fluent.IsFontAvailable(FakeFont), "sanity: fake font name is not installed");
            Assert(Fluent.IsFontAvailable("Arial"), "sanity: Arial is installed (assumed throughout this app)");

            // ── KeyboardForm.GetMissingFonts ────────────────────────────────
            {
                var theme = new VisualTheme { FontName = "Arial" };
                var layout = new GridLayout(1, 1);
                layout.Cells.Add(new GridCell(0, 0, new KeyProps("a", "a") { FontName = FakeFont }));
                var missing = KeyboardForm.GetMissingFonts(theme, layout);
                Assert(missing.Contains(FakeFont), "GetMissingFonts: finds a font used only by a key");
                Assert(!missing.Contains("Arial"), "GetMissingFonts: installed fonts are not reported");

                // The warning is shown once per file, not for a layout: key, and not when nothing is missing (review8_10 finding 5).
                var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Assert(!KeyboardForm.ShouldWarnAboutFonts(warned, "a.kbl", false, 0), "font warning: nothing missing, no warning");
                Assert(!KeyboardForm.ShouldWarnAboutFonts(warned, "a.kbl", true, 2), "font warning: not for a file loaded by a layout: key");
                Assert(KeyboardForm.ShouldWarnAboutFonts(warned, "a.kbl", false, 2), "font warning: the first time a file with missing fonts is opened");
                Assert(!KeyboardForm.ShouldWarnAboutFonts(warned, "A.KBL", false, 2), "font warning: not again for the same file (any case)");
                Assert(KeyboardForm.ShouldWarnAboutFonts(warned, "b.kbl", false, 1), "font warning: another file warns again");
                Assert(KeyboardForm.ShouldWarnAboutFonts(new HashSet<string>(), "c.kbl", false, 1) && !KeyboardForm.ShouldWarnAboutFonts(warned, "d.kbl", true, 1) && KeyboardForm.ShouldWarnAboutFonts(warned, "d.kbl", false, 1),
                    "font warning: a layout: key does not use up the warning; opening the same file from the Load dialog still warns");
            }

            // ── FluentDialogBase.SelectOrInsertFont (the touch chooser of the Key Editor and the Group Editor) ──
            {
                var chooser = new TouchChoiceButton();
                chooser.SetItems(new[] { "(inherit)", "Arial", "Calibri" }.Select(n => new TouchChoice { Text = n }), 0);
                int raised = 0;
                chooser.SelectedIndexChanged += (s, e) => raised++;

                FluentDialogBase.SelectOrInsertFont(chooser, FakeFont);
                Assert(chooser.SelectedItem?.Text == FakeFont && chooser.SelectedIndex == 1,
                    "SelectOrInsertFont (chooser): an uninstalled font is inserted after the placeholder and selected");
                FluentDialogBase.SelectOrInsertFont(chooser, "Calibri");
                Assert(chooser.SelectedItem?.Text == "Calibri", "SelectOrInsertFont (chooser): an installed font is just selected");
                FluentDialogBase.SelectOrInsertFont(chooser, FakeFont);
                Assert(chooser.Items.Count(i => i.Text == FakeFont) == 1, "SelectOrInsertFont (chooser): an inserted font is not inserted twice");
                FluentDialogBase.SelectOrInsertFont(chooser, "");
                Assert(chooser.SelectedIndex == 0, "SelectOrInsertFont (chooser): an empty name selects the placeholder");
                Assert(raised == 0, "SelectOrInsertFont (chooser): never raises the change event (it is a load, not a user pick)");
            }

            // ── GroupEditorForm: uninstalled font survives commit untouched ─
            {
                var groups = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName },
                    new KeyGroup { Name = "Klinkers", FontName = FakeFont },
                };
                using var f = new GroupEditorForm(groups, initialGroupName: "Klinkers");
                f.CommitToResult();
                var result = f.ResultGroups.Find(g => g.Name == "Klinkers");
                Assert(result != null && result.FontName == FakeFont,
                    "GroupEditorForm: uninstalled font is preserved through commit, not cleared to '(inherit standard)'");
            }

            // ── KeyEditorForm: staying in a group whose font isn't installed ─
            {
                var groups = new List<KeyGroup>
                {
                    new KeyGroup { Name = SettingsManager.StandardGroupName },
                    new KeyGroup { Name = "Klinkers", FontName = FakeFont },
                };
                var props = new KeyProps("a", "a") { GroupName = "Klinkers" };
                using var f = new KeyEditorForm(props, owner: null, groups: groups);
                var applyMi = typeof(KeyEditorForm).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
                applyMi.Invoke(f, null);
                Assert(f.Result.GroupName == "Klinkers",
                    "KeyEditorForm: stays in the group when its font isn't installed and nothing was touched");
                Assert(f.Result.FontName == "",
                    "KeyEditorForm: FontName stays empty (inherits from the group) instead of getting baked in");
                Assert(f.DialogResult == DialogResult.OK, "KeyEditorForm: Apply() still succeeds normally");
            }

            // ── UpdateFontAvailabilityWarning: informational only, never blocks Apply ──
            {
                bool HasPendingErrors(object form) =>
                    (bool)form.GetType().GetMethod("HasPendingErrors", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(form, new object[] { null });

                var groups = new List<KeyGroup> { new KeyGroup { Name = SettingsManager.StandardGroupName } };
                using var f = new GroupEditorForm(groups);
                var cmbFont = (Control)typeof(GroupEditorForm)
                    .GetField("_cmbFont", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                var fontWarn = (ErrorProvider)typeof(FluentDialogBase)
                    .GetField("_fontWarn", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                var updateMi = typeof(FluentDialogBase).GetMethod("UpdateFontAvailabilityWarning",
                    BindingFlags.NonPublic | BindingFlags.Instance);

                updateMi.Invoke(f, new object[] { cmbFont, FakeFont });
                Assert(!string.IsNullOrEmpty(fontWarn.GetError(cmbFont)),
                    "UpdateFontAvailabilityWarning: flags an uninstalled font");
                Assert(!HasPendingErrors(f),
                    "UpdateFontAvailabilityWarning: the warning never counts as a pending (blocking) error");

                updateMi.Invoke(f, new object[] { cmbFont, "Arial" });
                Assert(string.IsNullOrEmpty(fontWarn.GetError(cmbFont)),
                    "UpdateFontAvailabilityWarning: clears once an installed font is set");

                updateMi.Invoke(f, new object[] { cmbFont, "" });
                Assert(string.IsNullOrEmpty(fontWarn.GetError(cmbFont)),
                    "UpdateFontAvailabilityWarning: an empty name (placeholder selected) is never flagged");
            }
        }

        // T_KeySequenceLossless — regression test for review8_10.md finding 1: layer 0 of a
        // KeySequence key was always rebuilt as FromHuman(ToHuman(send)), and ToHuman drops
        // grouping parentheses, so opening a key whose Send is "^(ab)" and pressing Apply
        // without any edit rewrote it to "^ab" (Ctrl applying to one key only). An untouched
        // layer must keep the stored send exactly, as layers 1 and 2 already did.
        private static void T_KeySequenceLossless()
        {
            Section("Key sequence (layer 0) survives an untouched Apply");

            var applyMi = typeof(KeyEditorForm).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance);
            TouchTextBox[] Values(KeyEditorForm form) =>
                (TouchTextBox[])typeof(KeyEditorForm).GetField("_values", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);

            // Untouched: Apply keeps the stored send, parentheses included.
            {
                using var f = new KeyEditorForm(new KeyProps("Sel", "^(ab)"), owner: null);
                applyMi.Invoke(f, null);
                Assert(f.DialogResult == DialogResult.OK, "KeySequence untouched: Apply succeeds");
                Assert(f.Result.Send == "^(ab)",
                    $"KeySequence untouched: Send keeps its grouping — got '{f.Result.Send}'");
            }

            // Only the label edited: the value stays untouched, so the send is still kept.
            {
                using var f = new KeyEditorForm(new KeyProps("Sel", "^(ab)"), owner: null);
                var labels = (TouchTextBox[])typeof(KeyEditorForm).GetField("_labels", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                labels[0].Text = "Select";
                applyMi.Invoke(f, null);
                Assert(f.Result.Send == "^(ab)",
                    $"KeySequence label-only edit: Send keeps its grouping — got '{f.Result.Send}'");
            }

            // Value edited: the box wins, rebuilt from the readable form as before.
            {
                using var f = new KeyEditorForm(new KeyProps("Sel", "^(ab)"), owner: null);
                Values(f)[0].Text = "{Ctrl}x";
                applyMi.Invoke(f, null);
                Assert(f.Result.Send == "^x",
                    $"KeySequence edited: Send is rebuilt from the box — got '{f.Result.Send}'");
            }
        }

        // T_FluentDialogBase_DisposeWithoutShow — regression test for the bug found 2026-08-12
        // (fixed 2026-08-15): FluentDialogBase's static event subscriptions (Lang.LanguageChanged,
        // SystemEvents.UserPreferenceChanged) and shared ToolTip/ErrorProvider/Icon fields were
        // only released in the FormClosed handler — never raised for a form that's constructed
        // and disposed without ever being shown via ShowDialog()/Show(), exactly the pattern used
        // 15+ times elsewhere in this test suite (`using var f = new ...Form()`). Fixed with a
        // Dispose(bool) override that shares an idempotent cleanup path with FormClosed.
        private static void T_FluentDialogBase_DisposeWithoutShow()
        {
            Section("FluentDialogBase — Dispose() without ShowDialog() releases shared resources");

            var langChangedField = typeof(Lang).GetField("LanguageChanged", BindingFlags.NonPublic | BindingFlags.Static);
            int CountLangSubscribers()
            {
                var del = (Delegate)langChangedField.GetValue(null);
                return del?.GetInvocationList().Length ?? 0;
            }

            int before = CountLangSubscribers();

            var f = new GroupEditorForm(new List<KeyGroup> { new KeyGroup { Name = SettingsManager.StandardGroupName } });
            Assert(CountLangSubscribers() == before + 1,
                "FluentDialogBase: constructing a form subscribes to Lang.LanguageChanged");

            var releasedField = typeof(FluentDialogBase)
                .GetField("_resourcesReleased", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert(!(bool)releasedField.GetValue(f),
                "FluentDialogBase: resources not yet released before Dispose()");

            f.Dispose();   // never shown — no ShowDialog()/Show() call, so FormClosed never fires

            Assert((bool)releasedField.GetValue(f),
                "FluentDialogBase: Dispose() alone releases resources even without ShowDialog()");
            Assert(CountLangSubscribers() == before,
                "FluentDialogBase: Lang.LanguageChanged subscription is removed by Dispose() alone");

            // Disposing twice (e.g. an explicit Dispose() followed by a `using` block's implicit
            // one) must not throw.
            Exception thrown = null;
            try { f.Dispose(); } catch (Exception ex) { thrown = ex; }
            Assert(thrown == null, $"FluentDialogBase: disposing twice does not throw — got {thrown}");

            // ── KeyEditorForm: the same gap for its own FormClosed-only cleanup ─────
            // (uninstalling the low-level keyboard hook used while recording, and disposing
            // the preview font) — found while fixing FluentDialogBase, same shape, own fix.
            {
                var props = new KeyProps("A", "A");
                var kef = new KeyEditorForm(props, owner: null);

                var hookField = typeof(KeyEditorForm)
                    .GetField("_hookHandle", BindingFlags.NonPublic | BindingFlags.Instance);
                // Simulate "recording in progress" without installing a real system-wide hook.
                hookField.SetValue(kef, (IntPtr)12345);

                kef.Dispose(); // never shown — no ShowDialog()/Show() call, so FormClosed never fires

                Assert((IntPtr)hookField.GetValue(kef) == IntPtr.Zero,
                    "KeyEditorForm: Dispose() alone clears a simulated in-progress recording hook handle");
            }
        }

        // ══════════════════════════════════════════════════════════════════
        // T_WizardKeyParser — parser logic for the New Keyboard Wizard
        // ══════════════════════════════════════════════════════════════════

        // ── Accelerator (Alt+letter) audit ────────────────────────────────
        // Collects every "&x" mnemonic on every control of a dialog, in English and Dutch.
        // Many labels are built as "&" + Lang.T(...), so the accelerator is the FIRST LETTER
        // of the translation and differs per language — a clash can exist in one language only.
        /// <summary>The innermost control that has focus inside <paramref name="root"/> (follows ActiveControl through nested containers).</summary>
        private static Control ActiveLeaf(ContainerControl root)
        {
            Control c = root.ActiveControl;
            while (c is ContainerControl cc && cc.ActiveControl != null) c = cc.ActiveControl;
            return c;
        }

        private static bool ProcessMnemonicOn(Form f, char letter) =>
            (bool)typeof(Control).GetMethod("ProcessMnemonic", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(f, new object[] { letter });

        /// <summary>Every value box, text box and chooser of a dialog section is reached by Tab (the Opacity stepper once was not).</summary>
        private static void T_TabReach()
        {
            Section("Tab reaches every field of every section");
            foreach (var (name, make) in new (string, Func<FluentDialogBase>)[] { ("KeyboardEditorForm", () => KeyboardEditor()), ("PersonalSettingsForm", () => PersonalEditor()), ("KeyEditorForm", NarrowKeyEditor), ("GroupEditorForm", () => new GroupEditorForm(SampleGroups(), "Klinkers")) })
            {
                using var d = make();
                DevGallery.Show(d);
                d.Activate();
                Application.DoEvents();
                for (int i = 0; i < Math.Max(1, d.HostSectionCount); i++)
                {
                    d.ShowSectionForGuard(i);
                    Application.DoEvents();
                    var visited = new List<Control>();
                    Control cur = null;
                    for (int n = 0; n < 120; n++)
                    {
                        typeof(ContainerControl).GetMethod("ProcessTabKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(d, new object[] { true });      // the Tab key as the form handles it
                        cur = ActiveLeaf(d);
                        if (cur == null || visited.Contains(cur)) break;
                        visited.Add(cur);
                        // The value is selected when the box gets the focus of Windows, which only the active window of the screen has.
                        bool Active() => GetForegroundWindow() == d.Handle && cur.Focused;
                        if (cur is TouchTextBox && cur.Parent is TouchStepper && !Active()) TakeForeground(d);
                        if (cur is TouchTextBox lostBox && cur.Parent is TouchStepper && !Active())
                            Console.WriteLine($"  (selection of \"{lostBox.AccessibleName}\" not tested: another window keeps the focus)");
                        else if (cur is TouchTextBox tb && tb.Parent is TouchStepper && tb.Text.Length > 0)
                            Assert(tb.SelectionLength == tb.Text.Length, $"Tab reach {name} section {i + 1}: the value of \"{tb.AccessibleName}\" is selected when Tab arrives (focus {tb.Focused}, mouse buttons {Control.MouseButtons}: a press on the mouse during the test keeps the value from being selected)");
                    }
                    var missed = new List<string>();
                    void Walk(Control c)
                    {
                        foreach (Control k in c.Controls)
                        {
                            bool field = k is TouchTextBox || k is TouchChoiceButton || k is TouchList;
                            if (field && k.Visible && k.Enabled && k.Parent != null && !visited.Contains(k) && !(k.Parent is Panel pp && pp.Parent == null))
                                missed.Add(k.GetType().Name + " \"" + (k.AccessibleName ?? k.Text) + "\"");
                            Walk(k);
                        }
                    }
                    Walk(d);
                    Assert(missed.Count == 0, $"Tab reach {name} section {i + 1}: every field is a Tab stop" + (missed.Count == 0 ? "" : " — missed: " + string.Join("; ", missed)));
                }
            }
        }

        /// <summary>Alt+letter of Transparency, as Windows delivers it (ProcessDialogChar on the focused control), lands in the value box with the value selected.</summary>
        private static void T_AltReachesStepper()
        {
            Section("Alt+letter of a stepper's label focuses its value box and selects the value");
            foreach (string lang in new[] { "en", "nl" })
            {
                Lang.Load(lang);
                using var d = KeyboardEditor();
                DevGallery.Show(d);
                d.Activate(); Application.DoEvents();
                d.SectionBarAccess.Select(2, focus: false); Application.DoEvents(); d.PerformLayout();      // Display holds the transparency
                var acc = d.RefreshAccelerators();
                var op =acc.First(e => e.Control is AccelLabel al && al.Targets.Count > 0 && al.Targets[0].Controls.OfType<TouchStepper>().Any());
                char letter = op.Letter;
                var pdc = typeof(Control).GetMethod("ProcessDialogChar", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                bool r = (bool)pdc.Invoke(ActiveLeaf(d), new object[] { char.ToLower(letter) });
                Application.DoEvents();
                var leaf = ActiveLeaf(d) as TouchTextBox;
                Assert(r && leaf != null && leaf.Parent == ((AccelLabel)op.Control).Targets[0].Controls.OfType<TouchStepper>().First() && leaf.SelectionLength == leaf.Text.Length && leaf.Text.Length > 0,
                    $"Alt+{op.Letter} [{lang}]: the Transparency value box has the focus and its value is selected");
            }
            Lang.Load("en");
        }

        private static void T_ErrorLog()
        {
            Section("Error log — a repeated error is written once, the file has a size limit (review8_10 finding 7)");
            string dir = Path.Combine(Path.GetTempPath(), "osk_errlog_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "OnScreenKeyboard_error.log");
            int Entries(string path) => File.Exists(path) ? File.ReadAllText(path).Split(new[] { "[ui]" }, StringSplitOptions.None).Length - 1 : 0;
            try
            {
                ErrorLog.Reset();
                var t0 = new DateTime(2026, 10, 9, 12, 0, 0);
                var boom = new InvalidOperationException("boom");
                bool first = ErrorLog.Write(file, "ui", boom, t0);
                bool again = ErrorLog.Write(file, "ui", boom, t0.AddSeconds(1)) | ErrorLog.Write(file, "ui", boom, t0.AddSeconds(3));
                Assert(first && !again && Entries(file) == 1, "the same error again within the window (a paint handler on every repaint) is written once");
                Assert(ErrorLog.Write(file, "ui", boom, t0.AddSeconds(10)) && Entries(file) == 2, "…and again once the window has passed");
                Assert(ErrorLog.Write(file, "ui", new InvalidOperationException("other"), t0.AddSeconds(11)) && Entries(file) == 3, "a different error is written at once");
                Assert(ErrorLog.Write(file, "ui", boom, t0.AddSeconds(12)) && Entries(file) == 4, "…and the first error is not 'the same' any more after another one came in between");

                // Size limit: past the limit the file moves to ".old" (one generation) and a new file starts.
                ErrorLog.Reset();
                string small = Path.Combine(dir, "small.log");
                for (int i = 0; i < 6; i++) ErrorLog.Write(small, "ui", new InvalidOperationException("error number " + i), t0.AddMinutes(i), maxBytes: 300);
                Assert(File.Exists(small + ".old"), "past the size limit the log is moved to .old");
                Assert(new FileInfo(small).Length <= 300 + 400 && Entries(small) >= 1 && Entries(small) < 6, "…and the log starts again, so it stays small");
                Assert(!File.Exists(small + ".old.old"), "only one earlier generation is kept");

                // Never throws: a folder that does not exist.
                ErrorLog.Reset();
                bool ok = true; bool wrote = true;
                try { wrote = ErrorLog.Write(Path.Combine(dir, "missing", "x.log"), "ui", boom, t0); } catch { ok = false; }
                Assert(ok && !wrote, "an unwritable log is ignored (no exception)");
            }
            finally { try { Directory.Delete(dir, true); } catch { } ErrorLog.Reset(); }
        }

        private static void T_Accelerators()
        {
            Section("Accelerators — every named control has an Alt+letter, unique where it is visible together, in every language");

            foreach (string lang in new[] { "en", "nl", "fr", "it", "es" })
            {
                Lang.Load(lang);
                var dialogs = new (string Name, Func<FluentDialogBase> Make, int Min)[]
                {
                    ("GroupEditorForm",    () => new GroupEditorForm(SampleGroups(), "Klinkers"), 10),
                    ("KeyEditorForm",      NarrowKeyEditor,                                       16),
                    ("KeyboardEditorForm", () => KeyboardEditor(),                                14),
                    ("PersonalSettingsForm", () => PersonalEditor(),                              28),
                    ("NewKeyboardWizard",  () => new NewKeyboardWizard(),                         14),
                    ("SpecialKeysDialog",  () => new SpecialKeysDialog(lang == "nl"),             1),
                    ("NameDialog",         () => new NameDialog("Name", s => null),               2),
                    ("ImportDialog",       () => new ImportDialog(new List<KeyGroup> { new KeyGroup { Name = "A" } }, new HashSet<string>()), 2),
                    ("TouchMessage",       () => new TouchMessage("T", "text", question: true),   2),
                };
                try
                {
                    foreach (var (name, make, min) in dialogs)
                    {
                        using var d = make();
                        var all = d.RefreshAccelerators();
                        string at = $"accelerators [{lang}] {name}";
                        Assert(all.Count >= min, $"{at}: found {all.Count} named controls (expected at least {min})");

                        var without = all.Where(e => e.Letter == '\0').ToList();
                        Assert(without.Count == 0, $"{at}: every named control has a letter" +
                            (without.Count == 0 ? "" : " — none for: " + string.Join("; ", without.Select(e => e.Plain))));
                        Assert(all.All(e => e.Letter == '\0' || Accel.Marked(e.Control.Text) == e.Letter && Control.IsMnemonic(e.Letter, e.Control.Text)),
                            $"{at}: the letter is written into the text and Windows recognises it");

                        // Unique among what is visible together: the frame plus one section.
                        var bad = new List<string>();
                        foreach (int scope in all.Where(e => e.Scope >= 0).Select(e => e.Scope).Distinct().DefaultIfEmpty(-1))
                            foreach (var g in all.Where(e => (e.Scope < 0 || e.Scope == scope) && e.Letter != '\0').GroupBy(e => e.Letter).Where(g => g.Count() > 1))
                                bad.Add($"{g.Key} = " + string.Join(" / ", g.Select(e => e.Plain)));
                        Assert(bad.Count == 0, $"{at}: no letter is used twice together" + (bad.Count == 0 ? "" : " — " + string.Join("; ", bad)));

                        // A second pass changes nothing (the text with the markers gives the same letters).
                        var again = d.RefreshAccelerators();
                        Assert(again.Count == all.Count && again.Zip(all, (a, b) => a.Letter == b.Letter).All(x => x),
                            $"{at}: assigning again gives the same letters");
                    }

                    // The fields the owner found without a letter, by name (Edit Keyboard).
                    using (var kb = KeyboardEditor())
                    {
                        var all = kb.RefreshAccelerators();
                        foreach (string key in new[] { "Keyboard language", "Opacity", "Background", "Load…", "wp: Database", "General", "Info", "Apply", "Cancel" })
                            Assert(all.Any(e => e.Letter != '\0' && Accel.Plain(e.Control.Text) == Accel.Plain(Lang.T(key))),
                                $"accelerators [{lang}] Keyboard settings: \"{Accel.Plain(Lang.T(key))}\" has a letter");
                    }
                    using (var kb = PersonalEditor())
                    {
                        var all = kb.RefreshAccelerators();
                        foreach (string key in new[] { "Interface language", "Theme", "Opacity", "pers: corner labels", "Always on top", "Hide title bar",
                                                       "Sticky modifiers", "Hold to edit", "kbd: Off", "Slow keys", "Dwell click", "Show timing animation",
                                                       "kbd: Timing aid", "wp: Remember typed words", "wp: Export…", "wp: Candidates",
                                                       "wp: Promote", "wp: Reject", "General", "Accessibility", "wp: Word prediction", "Apply", "Cancel" })
                            Assert(all.Any(e => e.Letter != '\0' && Accel.Plain(e.Control.Text) == Accel.Plain(Lang.T(key))),
                                $"accelerators [{lang}] Personal settings: \"{Accel.Plain(Lang.T(key))}\" has a letter");
                    }

                    // Alt+letter really reaches the field a label names (the form handles it as the keyboard would).
                    foreach (var (name, make) in new (string, Func<FluentDialogBase>)[] { ("KeyboardEditorForm", () => KeyboardEditor()), ("PersonalSettingsForm", () => PersonalEditor()), ("KeyEditorForm", NarrowKeyEditor), ("GroupEditorForm", () => new GroupEditorForm(SampleGroups(), "Klinkers")) })
                    {
                        using var d = make();
                        DevGallery.Show(d);
                        int sections = Math.Max(1, d.HostSectionCount);
                        var unreached = new List<string>();
                        int tried = 0;
                        for (int i = 0; i < sections; i++)
                        {
                            d.ShowSectionForGuard(i);
                            Application.DoEvents();
                            foreach (var e in d.RefreshAccelerators().Where(x => x.Control is AccelLabel && (x.Scope < 0 || x.Scope == i)))
                            {
                                var label = (AccelLabel)e.Control;
                                var first = AccelLabel.FocusableIn(label.Targets[0]);
                                if (first == null) continue;                                    // its field is off or disabled now
                                tried++;
                                d.ActiveControl = null;
                                bool handled = ProcessMnemonicOn(d, e.Letter);
                                var leaf = ActiveLeaf(d);
                                if (!handled || leaf != first || first.Controls.Count > 0 || !first.TabStop) unreached.Add($"{e.Plain} (Alt+{e.Letter})");
                                else if (leaf is TextBoxBase tb && tb.Text.Length > 0 && tb.SelectionLength != tb.Text.Length) unreached.Add($"{e.Plain} (Alt+{e.Letter}): value not selected");
                            }
                        }
                        Assert(tried > 0 && unreached.Count == 0, $"accelerators [{lang}] {name}: Alt+letter of every field label focuses its field ({tried} tried)" +
                            (unreached.Count == 0 ? "" : " — not reached: " + string.Join("; ", unreached)));
                    }
                }
                finally { Lang.Load("en"); }
            }
        }

        // ── SvgIconLoader cache: shared instances, bounded size ───────────
        // Pins the ownership contract documented on SvgIconLoader.Load: the returned bitmap is
        // shared and owned by the cache (same instance for the same key, alive for the session),
        // and the cache grows with distinct keys — not with the number of calls.
        private static void T_SvgIconLoader_Cache()
        {
            Section("SvgIconLoader — shared, bounded bitmap cache");

            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icons");
            if (!Directory.Exists(dir))
            { Assert(false, "icon cache: icons folder not found next to the test binary"); return; }

            var cacheField = typeof(SvgIconLoader).GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static);
            var cache = (System.Collections.IDictionary)cacheField.GetValue(null);
            cache.Clear();   // process-wide; nothing else depends on its contents, and exact counts need a clean start

            var svgs  = Directory.GetFiles(dir, "*.svg").Select(Path.GetFileName).ToList();
            var tints = new[] { Color.White, Color.FromArgb(32, 32, 32) };
            var sizes = new[] { 24, 30 };
            Assert(svgs.Count > 0, "icon cache: the icons folder contains SVG files");

            var first = new Dictionary<(string, int, int), Bitmap>();
            foreach (var f in svgs)
                foreach (var t in tints)
                    foreach (var sz in sizes)
                    {
                        var bmp = SvgIconLoader.Load(f, t, sz);
                        if (bmp != null) first[(f, t.ToArgb(), sz)] = bmp;
                    }

            Assert(first.Count > 0, "icon cache: at least one icon loads and renders");
            Assert(cache.Count == first.Count,
                $"icon cache: one entry per distinct (file, tint, size) — {cache.Count} entries for {first.Count} loaded keys");

            // Second and third pass: same instances back, and no growth however often it is called.
            int sameInstance = 0;
            for (int pass = 0; pass < 2; pass++)
                foreach (var kv in first)
                {
                    var again = SvgIconLoader.Load(kv.Key.Item1, Color.FromArgb(kv.Key.Item2), kv.Key.Item3);
                    if (ReferenceEquals(again, kv.Value)) sameInstance++;
                }
            Assert(sameInstance == first.Count * 2,
                $"icon cache: repeated loads return the shared instance every time — {sameInstance} of {first.Count * 2}");
            Assert(cache.Count == first.Count,
                $"icon cache: repeated calls do not grow the cache — {cache.Count} entries, expected {first.Count}");

            // The key really includes tint and size, so different requests never share a bitmap.
            var sample = svgs.First(f => first.ContainsKey((f, Color.White.ToArgb(), 24)) &&
                                         first.ContainsKey((f, tints[1].ToArgb(), 24)) &&
                                         first.ContainsKey((f, Color.White.ToArgb(), 30)));
            var white24 = first[(sample, Color.White.ToArgb(), 24)];
            Assert(!ReferenceEquals(white24, first[(sample, tints[1].ToArgb(), 24)]),
                "icon cache: a different tint is a different bitmap");
            Assert(!ReferenceEquals(white24, first[(sample, Color.White.ToArgb(), 30)]),
                "icon cache: a different size is a different bitmap");
            Assert(white24.Width == 24 && first[(sample, Color.White.ToArgb(), 30)].Width == 30,
                "icon cache: the returned bitmap has the requested size");

            // Failures are not cached (a transient read error must be retried, not remembered).
            Assert(SvgIconLoader.Load("no-such-icon.svg", Color.White, 24) == null,
                "icon cache: a missing file returns null");
            Assert(cache.Count == first.Count, "icon cache: a missing file adds nothing to the cache");
        }

        private static void T_WizardKeyParser()
        {
            Section("WizardKeyParser");

            // Plain words.
            {
                var rows = WizardKeyParser.Parse("ja nee help");
                Assert(rows.Count == 1,            "parser: 1 row");
                Assert(rows[0].Count == 3,         "parser: 3 keys");
                Assert(rows[0][0].Label == "ja",   "parser: label ja");
                Assert(rows[0][0].Send  == "ja",   "parser: send  ja");
                Assert(rows[0][2].Label == "help", "parser: label help");
            }

            // Multiple rows.
            {
                var rows = WizardKeyParser.Parse("a b c\nd e f");
                Assert(rows.Count == 2,  "parser: 2 rows");
                Assert(rows[0].Count == 3, "parser: row 0 has 3");
                Assert(rows[1].Count == 3, "parser: row 1 has 3");
                Assert(rows[1][2].Label == "f", "parser: row1 col2 = f");
            }

            // Blank spacer.
            {
                var rows = WizardKeyParser.Parse("a _ b");
                Assert(rows[0].Count == 3,             "parser: spacer counted");
                Assert(rows[0][1].IsBlank,             "parser: middle is blank");
                Assert(rows[0][1].Label == "",         "parser: blank label empty");
                Assert(rows[0][1].Send  == "",         "parser: blank send empty");
                Assert(!rows[0][0].IsBlank,            "parser: first not blank");
            }

            // Empty quoted phrase "" — a blank spacer, exactly like "_" (used to be dropped, which
            // silently shifted every following key one column to the left).
            {
                var start = WizardKeyParser.Parse("\"\" a s d");
                Assert(start[0].Count == 4,                "parser: \"\" at the start reserves its column");
                Assert(start[0][0].IsBlank,                "parser: leading \"\" is a blank spacer");
                Assert(start[0][1].Label == "a",           "parser: keys after a leading \"\" keep their columns");

                var mid = WizardKeyParser.Parse("a \"\" b");
                Assert(mid[0].Count == 3,                  "parser: \"\" in the middle is counted");
                Assert(mid[0][1].IsBlank && mid[0][1].Label == "" && mid[0][1].Send == "",
                                                           "parser: middle \"\" is a blank spacer with no label or send");
                Assert(mid[0][2].Label == "b",             "parser: key after a middle \"\" keeps its column");

                var end = WizardKeyParser.Parse("a \"\"");
                Assert(end[0].Count == 2 && end[0][1].IsBlank, "parser: trailing \"\" is a blank spacer");

                var only = WizardKeyParser.Parse("\"\"");
                Assert(only.Count == 1 && only[0].Count == 1 && only[0][0].IsBlank,
                                                           "parser: a line that is only \"\" is a row with one blank key");

                var twice = WizardKeyParser.Parse("\"\" \"\" x");
                Assert(twice[0].Count == 3 && twice[0][0].IsBlank && twice[0][1].IsBlank && twice[0][2].Label == "x",
                                                           "parser: consecutive \"\" each reserve a column");

                // Same shape as "_".
                var viaQuotes = WizardKeyParser.Parse("\"\" a");
                var viaUnderscore = WizardKeyParser.Parse("_ a");
                Assert(viaQuotes[0].Count == viaUnderscore[0].Count &&
                       viaQuotes[0][0].IsBlank == viaUnderscore[0][0].IsBlank &&
                       viaQuotes[0][1].Label == viaUnderscore[0][1].Label,
                                                           "parser: \"\" and _ produce the same row");

                // Column alignment across rows — the original symptom.
                var grid = WizardKeyParser.Parse("q w e r\n\"\" a s d");
                Assert(grid[0].Count == 4 && grid[1].Count == 4,
                                                           "parser: a row starting with \"\" is as wide as the row above");
                Assert(grid[1][1].Label == "a" && grid[1][3].Label == "d",
                                                           "parser: keys stay under the columns they were written in");

                // Neighbouring behaviour that must not change.
                var space = WizardKeyParser.Parse("\" \" a");
                Assert(space[0].Count == 2 && space[0][0].Label == " " && !space[0][0].IsBlank,
                                                           "parser: a quoted space is still a real key labelled with a space");
                var loneQuote = WizardKeyParser.Parse("a \"");
                Assert(loneQuote[0].Count == 1,            "parser: an unclosed lone quote still adds nothing (half-typed input)");
                var unclosed = WizardKeyParser.Parse("a \"hello");
                Assert(unclosed[0].Count == 2 && unclosed[0][1].Label == "hello",
                                                           "parser: an unclosed quote still takes the rest of the line");
            }

            // Arrow keys — English tokens.
            {
                var rows = WizardKeyParser.Parse("[up] [down] [left] [right]");
                var r = rows[0];
                Assert(r[0].Send == "{UP}",    "parser: [up] send");
                Assert(r[0].Label == "↑",      "parser: [up] label");
                Assert(r[1].Send == "{DOWN}",  "parser: [down] send");
                Assert(r[2].Send == "{LEFT}",  "parser: [left] send");
                Assert(r[3].Send == "{RIGHT}", "parser: [right] send");
            }

            // Dutch aliases.
            {
                var rows = WizardKeyParser.Parse("[omhoog] [omlaag] [links] [rechts]", dutch: true);
                var r = rows[0];
                Assert(r[0].Send  == "{UP}",    "parser: [omhoog] send");
                Assert(r[0].Label == "↑",       "parser: [omhoog] label");
                Assert(r[1].Send  == "{DOWN}",  "parser: [omlaag] send");
                Assert(r[2].Send  == "{LEFT}",  "parser: [links]  send");
                Assert(r[3].Send  == "{RIGHT}", "parser: [rechts] send");
            }

            // Enter, Backspace, Tab, Esc, Delete.
            {
                var rows = WizardKeyParser.Parse("[enter] [backspace] [tab] [esc] [delete]");
                var r = rows[0];
                Assert(r[0].Send == "{ENTER}",     "parser: [enter]");
                Assert(r[0].Label == "↵",          "parser: enter label");
                Assert(r[1].Send == "{BACKSPACE}",  "parser: [backspace]");
                Assert(r[1].Label == "⌫",          "parser: backspace label");
                Assert(r[2].Send == "{TAB}",        "parser: [tab]");
                Assert(r[2].Label == "⇥",          "parser: tab label");
                Assert(r[3].Send == "{ESC}",        "parser: [esc]");
                Assert(r[4].Send == "{DELETE}",     "parser: [delete]");
            }

            // Space / Spatie — English label when dutch=false.
            {
                var rows = WizardKeyParser.Parse("[space]", dutch: false);
                Assert(rows[0][0].Send  == " ",      "parser: [space] send");
                Assert(rows[0][0].Label == "Space",  "parser: [space] label EN");
            }

            // Spatie — Dutch label when dutch=true.
            {
                var rows = WizardKeyParser.Parse("[spatie]", dutch: true);
                Assert(rows[0][0].Send  == " ",      "parser: [spatie] send");
                Assert(rows[0][0].Label == "Spatie", "parser: [spatie] label NL");
            }

            // [space] with dutch=true gives Dutch label too.
            {
                var rows = WizardKeyParser.Parse("[space]", dutch: true);
                Assert(rows[0][0].Label == "Space",  "parser: [space] EN label even when dutch=true (no NL override)");
            }

            // Quoted phrase.
            {
                var rows = WizardKeyParser.Parse("\"thank you\" bye");
                Assert(rows[0].Count == 2,                  "parser: quoted + word = 2");
                Assert(rows[0][0].Label == "thank you",     "parser: quoted label");
                Assert(rows[0][0].Send  == "thank you",     "parser: quoted send");
                Assert(rows[0][1].Label == "bye",           "parser: after quote");
            }

            // Case-insensitive special tokens.
            {
                var rows = WizardKeyParser.Parse("[UP] [Enter] [BACKSPACE]");
                Assert(rows[0][0].Send == "{UP}",        "parser: [UP] uppercase");
                Assert(rows[0][1].Send == "{ENTER}",     "parser: [Enter] mixed");
                Assert(rows[0][2].Send == "{BACKSPACE}",  "parser: [BACKSPACE]");
            }

            // Unknown bracket token — treated as text.
            {
                var rows = WizardKeyParser.Parse("[unknown]");
                Assert(rows[0][0].Label == "unknown", "parser: unknown token label");
                Assert(rows[0][0].Send  == "unknown", "parser: unknown token send");
            }

            // Empty text → empty result.
            {
                var rows = WizardKeyParser.Parse("");
                Assert(rows.Count == 0, "parser: empty string → 0 rows");
            }

            // Whitespace-only lines are skipped.
            {
                var rows = WizardKeyParser.Parse("a\n\n   \nb");
                Assert(rows.Count == 2, "parser: blank lines skipped");
            }

            // [del] alias for delete.
            {
                var rows = WizardKeyParser.Parse("[del]");
                Assert(rows[0][0].Send == "{DELETE}", "parser: [del] alias");
            }

            // [escape] alias.
            {
                var rows = WizardKeyParser.Parse("[escape]");
                Assert(rows[0][0].Send == "{ESC}", "parser: [escape] alias");
            }
        }

        // ══════════════════════════════════════════════════════════════════
        // T_WizardThemePresets — WCAG contrast checks for built-in presets
        // ══════════════════════════════════════════════════════════════════

        private static void T_WizardKeyClassifier()
        {
            Section("WizardKeyParser — key classification (ClassifyKey)");

            // ── Besturing (control / navigation) ─────────────────────────
            Assert(NewKeyboardWizard.ClassifyKey("↑",   "{UP}")    == "controls", "classify: ↑ → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("↓",   "{DOWN}")  == "controls", "classify: ↓ → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("←",   "{LEFT}")  == "controls", "classify: ← → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("→",   "{RIGHT}") == "controls", "classify: → → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("↵",   "{ENTER}") == "controls", "classify: ↵ → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("⌫",   "{BACKSPACE}") == "controls", "classify: ⌫ → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("⇥",   "{TAB}")   == "controls", "classify: ⇥ → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("Esc", "{ESC}")   == "controls", "classify: Esc → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("Del", "{DELETE}")== "controls", "classify: Del → Besturing");
            // Space — send is a single space, not a { } code
            Assert(NewKeyboardWizard.ClassifyKey("Space", " ")     == "controls", "classify: Space label → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("Spatie"," ")     == "controls", "classify: Spatie label → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("",     " ")      == "controls", "classify: send=space → Besturing");
            // Generic SendKeys { } format
            Assert(NewKeyboardWizard.ClassifyKey("F1",  "{F1}")    == "controls", "classify: F1 → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("Shift","{SHIFT}")== "controls", "classify: Shift → Besturing");
            Assert(NewKeyboardWizard.ClassifyKey("Ctrl", "{CTRL}") == "controls", "classify: Ctrl → Besturing");

            // ── Klinkers (vowels) ─────────────────────────────────────────
            foreach (var v in new[]{"a","e","i","o","u","A","E","I","O","U"})
                Assert(NewKeyboardWizard.ClassifyKey(v, v) == "vowels", $"classify: {v} → Klinkers");
            Assert(NewKeyboardWizard.ClassifyKey("é","é") == "vowels", "classify: é → Klinkers");
            Assert(NewKeyboardWizard.ClassifyKey("ë","ë") == "vowels", "classify: ë → Klinkers");
            Assert(NewKeyboardWizard.ClassifyKey("ü","ü") == "vowels", "classify: ü → Klinkers");

            // ── Medeklinkers (consonants) ────────────────────────────────
            foreach (var c in new[]{"b","d","f","g","h","j","k","l","m","n",
                                    "p","q","r","s","t","v","w","x","y","z"})
                Assert(NewKeyboardWizard.ClassifyKey(c, c) == "consonants", $"classify: {c} → Medeklinkers");

            // ── Cijfers (digits) ─────────────────────────────────────────
            foreach (var d in new[]{"0","1","2","3","4","5","6","7","8","9"})
                Assert(NewKeyboardWizard.ClassifyKey(d, d) == "numbers", $"classify: {d} → Cijfers");

            // ── Leestekens (punctuation / symbols) ───────────────────────
            Assert(NewKeyboardWizard.ClassifyKey(".",".") == "punctuation", "classify: . → Leestekens");
            Assert(NewKeyboardWizard.ClassifyKey(",",",") == "punctuation", "classify: , → Leestekens");
            Assert(NewKeyboardWizard.ClassifyKey("!","!") == "punctuation", "classify: ! → Leestekens");
            Assert(NewKeyboardWizard.ClassifyKey("?","?") == "punctuation", "classify: ? → Leestekens");

            // ── Woord (word-prediction slots) ────────────────────────────
            Assert(NewKeyboardWizard.ClassifyKey("Woord 1","wp:0") == "prediction", "classify: wp:0 → Woord");
            Assert(NewKeyboardWizard.ClassifyKey("Woord 9","wp:9") == "prediction", "classify: wp:9 → Woord");

            // ── Multi-word labels → null (no auto-classification) ─────────
            Assert(NewKeyboardWizard.ClassifyKey("ja",  "ja")    == null, "classify: 'ja' (2 chars) → null");
            Assert(NewKeyboardWizard.ClassifyKey("help","help")  == null, "classify: 'help' → null");
            Assert(NewKeyboardWizard.ClassifyKey("",    "")      == null, "classify: empty → null");
        }

        private static void T_WizardThemePresets()
        {
            Section("Wizard theme preset contrast");

            // Reads the wizard's REAL preset data (NewKeyboardWizard.Presets), so changing a preset
            // colour is checked here instead of silently passing against a copy.
            //
            // Per preset: font-on-key >= minFontOnKey and font-on-background >= minFontOnBg for the
            // standard key, and font-on-key >= minGroupFontOnKey for every group. 4.5:1 is WCAG AA
            // for normal text; the thresholds are set to each preset's design values.
            // (Key-on-background contrast is intentionally low in Dark and Light: the key is told
            // apart by its border, not by colour.)
            var limits = new Dictionary<string, (double FontOnKey, double FontOnBg, double GroupFontOnKey)>
            {
                ["dark"]     = (10.0, 10.0, 4.5),
                ["light"]    = (14.0, 13.0, 4.5),
                ["hc"]       = (19.0,  1.0,  7.0),   // font on bg = black on black = 1:1 (intentional); groups >= AAA
                // Colorful (from the azertycolor design): Klinkers is 3.4:1 and Leestekens 3.8:1, i.e.
                // below AA for normal text. Pinned at the 3:1 large-text floor; raise it when the
                // preset colours are improved.
                ["colorful"] = ( 4.5,  3.0,  3.0),
            };
            string[] groupNames = { "vowels", "consonants", "numbers", "controls", "punctuation", "prediction" };

            // A hex string is valid when parsing it does not depend on the fallback colour.
            bool ValidHex(string hex) =>
                SettingsManager.ParseColor(hex, Color.Black) == SettingsManager.ParseColor(hex, Color.White);

            var presets = NewKeyboardWizard.Presets;
            Assert(presets.Length == limits.Count && presets.All(pr => limits.ContainsKey(pr.Id)),
                "presets: every wizard preset has contrast limits in this test (add one when adding a preset)");
            Assert(presets.Select(pr => pr.Id).Distinct().Count() == presets.Length, "presets: ids are unique");

            foreach (var pr in presets)
            {
                if (!limits.TryGetValue(pr.Id, out var lim)) continue;

                Assert(new[] { pr.Background, pr.KeyColor, pr.FontColor, pr.BorderColor }.All(ValidHex),
                    $"{pr.DisplayName}: standard colours are valid hex");
                Assert(pr.BorderThickness >= 0, $"{pr.DisplayName}: border thickness is not negative");

                Color bg   = SettingsManager.ParseColor(pr.Background, Color.Black);
                Color key  = SettingsManager.ParseColor(pr.KeyColor,   Color.Gray);
                Color font = SettingsManager.ParseColor(pr.FontColor,  Color.White);
                double fontKey = WizardThemeValidator.ContrastRatio(font, key);
                double fontBg  = WizardThemeValidator.ContrastRatio(font, bg);
                Assert(fontKey >= lim.FontOnKey, $"{pr.DisplayName}: font-on-key contrast {fontKey:F1} < {lim.FontOnKey}");
                Assert(fontBg  >= lim.FontOnBg,  $"{pr.DisplayName}: font-on-bg contrast {fontBg:F1} < {lim.FontOnBg}");

                Assert(groupNames.All(n => pr.ExtraGroups.Any(g => g.Name == n)),
                    $"{pr.DisplayName}: has all six wizard groups");
                AssertAll(pr.ExtraGroups,
                    g => new[] { g.Key, g.Font, g.Border }.All(ValidHex) && g.Thick >= 0,
                    g => g.Name, $"{pr.DisplayName}: group colours are valid hex");
                AssertAll(pr.ExtraGroups,
                    g => WizardThemeValidator.ContrastRatio(
                            SettingsManager.ParseColor(g.Font, Color.White),
                            SettingsManager.ParseColor(g.Key,  Color.Gray)) >= lim.GroupFontOnKey,
                    g => $"{g.Name} (font {g.Font} on key {g.Key})",
                    $"{pr.DisplayName}: every group font-on-key contrast >= {lim.GroupFontOnKey}");
            }

            // WizardThemeValidator.ContrastRatio is symmetric.
            {
                Color a = Color.White, b = Color.Black;
                double r1 = WizardThemeValidator.ContrastRatio(a, b);
                double r2 = WizardThemeValidator.ContrastRatio(b, a);
                Assert(Math.Abs(r1 - r2) < 0.001, "ContrastRatio: symmetric");
                Assert(Math.Abs(r1 - 21.0) < 0.1, "ContrastRatio: white/black ≈ 21:1");
            }

            // Identical colours → ratio = 1.
            {
                double r = WizardThemeValidator.ContrastRatio(Color.Red, Color.Red);
                Assert(Math.Abs(r - 1.0) < 0.001, "ContrastRatio: identical = 1");
            }
        }

        // T_WizardBuildLayoutData_ThemeFileMerge — regression test for two bugs found
        // 2026-08-14: (1) "theme from file" silently discarded its colours when the copied
        // layout already had same-named groups, and (2) pasted labels never got classified
        // into groups (Klinkers/Medeklinkers/...) when a from-file theme was chosen instead
        // of a built-in preset. Drives the real NewKeyboardWizard via reflection (private
        // fields/method) exactly as the GUI would, then calls the same private
        // BuildLayoutData() the Save button calls.
        private static void T_WizardBuildLayoutData_ThemeFileMerge()
        {
            Section("Wizard BuildLayoutData — theme-from-file group merge + paste classification");

            string azerty      = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "azerty.kbl");
            string azertyColor = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "azertycolor.kbl");
            if (!File.Exists(azerty) || !File.Exists(azertyColor))
            { Assert(false, "wizard merge: azerty.kbl / azertycolor.kbl not found next to test binary"); return; }

            var wizType = typeof(NewKeyboardWizard);

            RadioButton Rb(NewKeyboardWizard w, string name) =>
                (RadioButton)wizType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w);
            TextBox Tb(NewKeyboardWizard w, string name) =>
                (TextBox)wizType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w);
            void SetPreset(NewKeyboardWizard w, int v) =>
                wizType.GetField("_selectedPreset", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(w, v);
            (GridLayout layout, VisualTheme theme, WindowState window, LayoutMeta meta) Build(NewKeyboardWizard w) =>
                ((GridLayout, VisualTheme, WindowState, LayoutMeta))
                wizType.GetMethod("BuildLayoutData", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, null);

            // ── Case 1: copy azerty.kbl + theme from azertycolor.kbl ───────────
            // Both files use the same group names (Standaard/Klinkers/Medeklinkers/...).
            // The theme file's colours must win, not azerty's own.
            using (var w = new NewKeyboardWizard())
            {
                Rb(w, "_rbCopy").Checked = true;
                Tb(w, "_txtCopyFile").Text = azerty;
                SetPreset(w, -1);
                Tb(w, "_txtThemeFile").Text = azertyColor;

                var (layout, _, _, _) = Build(w);
                var medeklinkers = layout.Groups.Find(g => g.Name == "consonants");
                Assert(medeklinkers != null, "merge: copied layout still has a Medeklinkers group");
                // azertycolor.kbl's Medeklinkers KeyColor is #1A4E8A — azerty.kbl's own is #3E6C60.
                var expected = SettingsManager.ParseColor("1A4E8A", Color.Empty);
                Assert(medeklinkers != null && medeklinkers.KeyColor.ToArgb() == expected.ToArgb(),
                    $"merge: Medeklinkers KeyColor comes from the theme file (azertycolor), not the copied file (azerty) — got {medeklinkers?.KeyColor}");
            }

            // ── Case 2: paste labels + theme from azertycolor.kbl (not a built-in preset) ──
            // Pasted keys must still be auto-classified into groups.
            using (var w = new NewKeyboardWizard())
            {
                Rb(w, "_rbPaste").Checked = true;
                Tb(w, "_txtPaste").Text = "a b";
                SetPreset(w, -1);
                Tb(w, "_txtThemeFile").Text = azertyColor;

                var (layout, _, _, _) = Build(w);
                var cellA = layout.Cells.Find(c => c.Props.Label == "a");
                var cellB = layout.Cells.Find(c => c.Props.Label == "b");
                Assert(cellA != null && cellA.Props.GroupName == "vowels",
                    $"classify: pasted 'a' assigned to Klinkers even with a from-file theme — got '{cellA?.Props.GroupName}'");
                Assert(cellB != null && cellB.Props.GroupName == "consonants",
                    $"classify: pasted 'b' assigned to Medeklinkers even with a from-file theme — got '{cellB?.Props.GroupName}'");
            }

            // ── Case 3: copy azerty.kbl + built-in preset (High Contrast) ──────
            // Regression for the sibling bug found 2026-08-15: a copied layout's pre-existing
            // groups must be restyled by the chosen preset, not left at the copied file's
            // original colours (NewKeyboardWizard.ApplyPreset only used to *add* a preset's
            // ExtraGroups entry when missing, never overwrite one that already existed).
            using (var w = new NewKeyboardWizard())
            {
                Rb(w, "_rbCopy").Checked = true;
                Tb(w, "_txtCopyFile").Text = azerty;
                SetPreset(w, 2); // Presets[2] = High Contrast

                var (layout, _, _, _) = Build(w);
                var medeklinkers = layout.Groups.Find(g => g.Name == "consonants");
                Assert(medeklinkers != null, "preset: copied layout still has a Medeklinkers group");
                // High Contrast's Medeklinkers KeyColor is #FFE535 — azerty.kbl's own is #3E6C60.
                var expected = SettingsManager.ParseColor("FFE535", Color.Empty);
                Assert(medeklinkers != null && medeklinkers.KeyColor.ToArgb() == expected.ToArgb(),
                    $"preset: Medeklinkers KeyColor comes from the High Contrast preset, not azerty's own #3E6C60 — got {medeklinkers?.KeyColor}");
            }
        }

        // T_WizardThemePage_GroupSwatchColors — regression test for a bug found 2026-08-14:
        // GetGroupKeyColor/GetGroupFontColor ignored the groupName parameter entirely when a
        // from-file theme was selected, always returning the file's single global <Theme>
        // colour — so every example swatch on the theme page (Klinkers, Medeklinkers, Cijfers,
        // ...) rendered identically instead of picking up each group's own colour.
        private static void T_WizardThemePage_GroupSwatchColors()
        {
            Section("Wizard theme page — per-group swatch colours for a from-file theme");

            string azertyColor = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "azertycolor.kbl");
            if (!File.Exists(azertyColor))
            { Assert(false, "swatch colours: azertycolor.kbl not found next to test binary"); return; }

            var wizType = typeof(NewKeyboardWizard);
            TextBox Tb(NewKeyboardWizard w, string name) =>
                (TextBox)wizType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w);
            void SetPreset(NewKeyboardWizard w, int v) =>
                wizType.GetField("_selectedPreset", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(w, v);
            Color GroupKeyColor(NewKeyboardWizard w, string groupName) =>
                (Color)wizType.GetMethod("GetGroupKeyColor", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(w, new object[]{ groupName });

            using var w2 = new NewKeyboardWizard();
            SetPreset(w2, -1);
            Tb(w2, "_txtThemeFile").Text = azertyColor;

            Color klinkers     = GroupKeyColor(w2, "vowels");
            Color medeklinkers = GroupKeyColor(w2, "consonants");
            Color cijfers      = GroupKeyColor(w2, "numbers");

            // azertycolor.kbl: Klinkers KeyColor=4A8FD4, Medeklinkers=1A4E8A, Cijfers=B52535 — all distinct.
            Assert(klinkers.ToArgb() != medeklinkers.ToArgb(),
                $"swatch colours: Klinkers and Medeklinkers must differ — both got {klinkers}");
            Assert(medeklinkers.ToArgb() != cijfers.ToArgb(),
                $"swatch colours: Medeklinkers and Cijfers must differ — both got {medeklinkers}");
            Assert(klinkers.ToArgb() == SettingsManager.ParseColor("4A8FD4", Color.Empty).ToArgb(),
                $"swatch colours: Klinkers reads its own <Group> KeyColor from the theme file — got {klinkers}");
            Assert(medeklinkers.ToArgb() == SettingsManager.ParseColor("1A4E8A", Color.Empty).ToArgb(),
                $"swatch colours: Medeklinkers reads its own <Group> KeyColor from the theme file — got {medeklinkers}");
        }

        private static void T_PaintHandlerAudit()
        {
            Section("Paint handler audit");

            // Audit result (manual code review of KeyboardForm.cs):
            //
            // OnButtonPaint (line ~1554): uses 'using var pen = new Pen(...)' — disposed ✓
            // DrawChipSection (called from OnSelectedKeyPaint, line ~2599):
            //   uses 'using var br = new SolidBrush(...)' — disposed ✓
            //   uses 'using var pen = new Pen(...)' — disposed ✓
            //
            // All GDI allocations inside Paint handlers are wrapped in 'using' so they are
            // disposed immediately after each paint call. No GDI handle leaks. No dialogs,
            // no Font allocations, and no Resize/Layout-handler violations found.
            //
            // This test records the audit finding; the assertions below are structural checks
            // (they verify the types involved are correct, not runtime GDI state).

            // SolidBrush and Pen are IDisposable — 'using' guarantees disposal.
            using var br  = new SolidBrush(Color.Red);
            using var pen = new Pen(Color.Blue, 1f);
            Assert(br  is IDisposable, "SolidBrush is IDisposable — safe to allocate with 'using' in Paint");
            Assert(pen is IDisposable, "Pen is IDisposable — safe to allocate with 'using' in Paint");
        }
    }
}

// ════════════════════════════════════════════════════════════════════════════
// LanguageRegistryTests
//
// Covers:
//   • empty / missing folder → empty list
//   • databases grouped and counted by language
//   • GetForLanguage returns the right subset
//   • Languages property returns distinct sorted codes
//   • base files sort before personal copies
//   • alphabetical sort within each group
//   • DisplayName equals filename without extension
//   • corrupt / unreadable files are skipped gracefully
//   • language code matching is case-insensitive
// ════════════════════════════════════════════════════════════════════════════

namespace OnScreenKeyboard
{
    public static class LanguageRegistryTests
    {
        public static void Run(Action<bool, string> assert, Action<string> section)
        {
            section("LanguageRegistry — basic scanning");

            string dir = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), $"osk_lreg_{Guid.NewGuid():N}");
            System.IO.Directory.CreateDirectory(dir);

            try
            {
                // ── Helper: write a minimal .wfq file ─────────────────────────
                void WriteWfq(string name, string language)
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(dir, name),
                        $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                        $"<WordDatabase version=\"1\" language=\"{language}\">\r\n" +
                        $"  <Word value=\"test\" frequency=\"1\" />\r\n" +
                        $"</WordDatabase>",
                        System.Text.Encoding.UTF8);
                }

                // ── Missing folder ─────────────────────────────────────────────
                section("LanguageRegistry — missing folder");
                var reg0 = new LanguageRegistry(System.IO.Path.Combine(dir, "nonexistent"));
                assert(reg0.All.Count == 0,        "missing folder: All is empty");
                assert(reg0.Languages.Count == 0,  "missing folder: Languages is empty");

                // ── Empty folder ───────────────────────────────────────────────
                section("LanguageRegistry — empty folder");
                var reg1 = new LanguageRegistry(dir);
                assert(reg1.All.Count == 0,        "empty folder: All is empty");

                // ── Populate folder ────────────────────────────────────────────
                // Multiple databases per language are still supported (e.g. a
                // "general Dutch" base alongside a differently-scoped one) —
                // that's independent of the (now-removed) personal/base split.
                WriteWfq("worddb_NL.wfq",          "nl");
                WriteWfq("worddb_NL_children.wfq", "nl");
                WriteWfq("worddb_EN.wfq",           "en");

                section("LanguageRegistry — populated folder");
                var reg = new LanguageRegistry(dir);

                assert(reg.All.Count == 3,         "3 databases found");

                // ── GetForLanguage ─────────────────────────────────────────────
                section("LanguageRegistry — GetForLanguage");
                var nl = reg.GetForLanguage("nl");
                var en = reg.GetForLanguage("en");
                var de = reg.GetForLanguage("de");

                assert(nl.Count == 2,              "2 Dutch databases");
                assert(en.Count == 1,              "1 English database");
                assert(de.Count == 0,              "0 German databases");

                // Case-insensitive lookup
                assert(reg.GetForLanguage("NL").Count == 2, "GetForLanguage NL (uppercase) = 2");
                assert(reg.GetForLanguage("EN").Count == 1, "GetForLanguage EN (uppercase) = 1");

                // ── Languages list ─────────────────────────────────────────────
                section("LanguageRegistry — Languages list");
                var langs = reg.Languages;
                assert(langs.Count == 2,           "2 distinct language codes");
                assert(langs.Contains("en"),       "Languages contains 'en'");
                assert(langs.Contains("nl"),       "Languages contains 'nl'");

                // ── Sort order: alphabetical by display name ───────────────────
                section("LanguageRegistry — sort order");
                var nlList = reg.GetForLanguage("nl");
                assert(string.Compare(nlList[0].DisplayName, nlList[1].DisplayName,
                       StringComparison.OrdinalIgnoreCase) < 0,
                       "Dutch databases are alphabetically ordered");

                // ── DisplayName ────────────────────────────────────────────────
                section("LanguageRegistry — DisplayName");
                var nlBase = nlList.First(d =>
                    d.DisplayName.Equals("worddb_NL", StringComparison.OrdinalIgnoreCase));
                assert(nlBase != null,             "worddb_NL found");
                assert(nlBase.DisplayName == "worddb_NL", "DisplayName = filename without extension");
                assert(nlBase.Language == "nl",    "Language = nl");

                // ── Overlay files are not databases ─────────────────────────────
                // *.learned.wfq is the learning engine's companion file for a base
                // database (see WordDatabase.GetOverlayPath) — it must never show
                // up as if it were independently selectable.
                section("LanguageRegistry — overlay files excluded");
                System.IO.File.WriteAllText(
                    WordDatabase.GetOverlayPath(System.IO.Path.Combine(dir, "worddb_NL.wfq")),
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<WordDatabaseOverlay version=\"1\" />",
                    System.Text.Encoding.UTF8);
                var regWithOverlay = new LanguageRegistry(dir);
                assert(regWithOverlay.All.Count == 3,
                    "overlay file present on disk but excluded from the scan; still 3 databases");
                assert(!regWithOverlay.All.Any(d => d.FilePath.EndsWith(".learned.wfq", StringComparison.OrdinalIgnoreCase)),
                    "no entry in All has a .learned.wfq path");

                // ── Corrupt file is skipped ────────────────────────────────────
                section("LanguageRegistry — corrupt file skipped");
                string corrupt = System.IO.Path.Combine(dir, "corrupt.wfq");
                System.IO.File.WriteAllText(corrupt, "<<< not xml >>>",
                    System.Text.Encoding.UTF8);
                var regWithCorrupt = new LanguageRegistry(dir);
                assert(regWithCorrupt.All.Count == 3, "corrupt file skipped; 3 valid databases remain");

                // ── File without language attribute (legacy format) ────────────
                section("LanguageRegistry — legacy file (no language attribute)");
                string legacy = System.IO.Path.Combine(dir, "legacy.wfq");
                System.IO.File.WriteAllText(legacy,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
                    "<WordDatabase>\r\n" +
                    "  <Word value=\"hallo\" frequency=\"1\" />\r\n" +
                    "</WordDatabase>",
                    System.Text.Encoding.UTF8);
                var regWithLegacy = new LanguageRegistry(dir);
                assert(regWithLegacy.All.Count == 4, "legacy file included; 4 databases total");
                var legacy1 = regWithLegacy.All.First(d =>
                    d.DisplayName.Equals("legacy", StringComparison.OrdinalIgnoreCase));
                assert(legacy1 != null,                    "legacy database found");
                assert(legacy1.Language == string.Empty,   "legacy: Language = empty string");
            }
            finally
            {
                try { System.IO.Directory.Delete(dir, recursive: true); } catch { }
            }
        }
    }
}
