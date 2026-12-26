// PersonalEditorTests.cs — the window Personal settings (PersonalSettingsForm, todo 12.5) and the toolbar with its button (12.6).
//
//   • strict UI guards; Apply keeps every value that was not touched; every control writes its field
//   • the two levels: "as the keyboard" or a value of the person; the hint in Keyboard settings
//   • the timing aid radio group; Cancel and the language; learned words: import, export, candidates (WordPredictionBackend seam)
//   • the toolbar of Edit mode at every width of the keyboard

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static PersonalSettingsForm PersonalEditor(PersonalSettings p = null, LayoutMeta kb = null, WordPredictionBackend backend = null, double opacity = 1.0) =>
            new PersonalSettingsForm(p ?? new PersonalSettings(), kb ?? new LayoutMeta(), opacity, backend ?? FakeBackend());

        private static void T_PersonalEditorImport()
        {
            Section("Personal settings window — importing learned words (todo Priority 4)");

            // The button: next to Export, possible without anything learned, not while the database loads.
            using (var f = PersonalEditor())
            {
                var imp = Priv<FluentButton>(f, "_btnWPImport"); var exp = Priv<FluentButton>(f, "_btnWPExport");
                Assert(imp != null && imp.Enabled && !exp.Enabled, "Import is available while Export is not (nothing learned yet on this PC)");
                Assert(imp.Text.Replace("&", "") == Lang.T("wp: Import…"), "the button says Import…");
            }
            using (var f = PersonalEditor(backend: new WordPredictionBackend
                { Databases = () => new List<DatabaseInfo> { new DatabaseInfo(@"C:\fake\worddb_NL.wfq", "nl") }, IsLoaded = () => false, LoadedLanguage = () => "", WordCount = () => 0,
                  Candidates = () => new List<(string, int)>(), OverlayPath = p => p + ".learned", FileExists = p => false, IsLoading = () => true }))
                Assert(!Priv<FluentButton>(f, "_btnWPImport").Enabled, "Import is off while the database is still loading");

            // No confirmation, no import.
            {
                int calls = 0;
                var be = FakeBackend(); be.ImportLearned = (b, l, file) => { calls++; return new WordDatabase.LearnedImportResult { Ok = true }; };
                using var f = PersonalEditor(backend: be);
                f.ImportConfirm = (t, q) => false; f.ImportNotice = (t, m) => { };
                f.ImportLearnedWordsFrom(@"C:\x\worddb_NL.learned.wfq");
                Assert(calls == 0, "answering No to the question imports nothing");
            }

            // Yes: the file, the database and its language go to the import; the database is loaded again; the notice says what was added.
            {
                string gotBase = null, gotLang = null, gotFile = null, reloaded = null, notice = null, question = null;
                var be = FakeBackend();
                be.ImportLearned = (b, l, file) => { gotBase = b; gotLang = l; gotFile = file; return new WordDatabase.LearnedImportResult { Ok = true, Words = 4, Pairs = 3, Candidates = 2 }; };
                be.ReloadIfLoaded = b => reloaded = b;
                using var f = PersonalEditor(kb: new LayoutMeta { Language = "nl" }, backend: be);       // "(auto)" picks the database of the keyboard's language
                f.ImportConfirm = (t, q) => { question = q; return true; }; f.ImportNotice = (t, m) => notice = m;
                f.ImportLearnedWordsFrom(@"C:\x\mine.learned.wfq");
                Assert(gotBase == @"C:\fake\worddb_NL.wfq" && gotLang == "nl" && gotFile == @"C:\x\mine.learned.wfq", "Yes: the chosen database, its language and the file are imported");
                Assert(reloaded == @"C:\fake\worddb_NL.wfq", "…and the database is loaded again so the words count at once");
                Assert(question.Contains("mine.learned.wfq") && question.Contains(".bak"), "the question names the file and says the old file is kept as a backup");
                Assert(notice == string.Format(Lang.T("wp: Import done"), 4, 3, 2), $"the message says what was added ('{notice}')");
            }

            // Every reason a file is refused is said in words, and nothing is loaded again.
            foreach (var (error, detail, expected) in new[]
            {
                ("notOverlay", (string)null, Lang.T("wp: import not valid")), ("empty", null, Lang.T("wp: import empty")), ("corrupt", null, Lang.T("wp: import corrupt")),
                ("missing", null, Lang.T("wp: import missing")), ("loading", null, Lang.T("wp: import loading")), ("targetCorrupt", null, Lang.T("wp: import target corrupt")),
                ("language", "en", string.Format(Lang.T("wp: import wrong language"), "en", "nl")),
            })
            {
                string notice = null; bool reloaded = false;
                var be = FakeBackend();
                be.ImportLearned = (b, l, file) => new WordDatabase.LearnedImportResult { Ok = false, Error = error, Detail = detail };
                be.ReloadIfLoaded = b => reloaded = true;
                using var f = PersonalEditor(kb: new LayoutMeta { Language = "nl" }, backend: be);
                f.ImportConfirm = (t, q) => true; f.ImportNotice = (t, m) => notice = m;
                f.ImportLearnedWordsFrom(@"C:\x\f.wfq");
                Assert(notice != null && notice.Contains(expected) && notice.Contains(Lang.T("wp: Import failed")) && !reloaded, $"refused ({error}): the reason is shown and nothing is loaded again");
            }

            // Dutch: every text exists and differs from the English one.
            string was = Lang.CurrentCode;
            try
            {
                Lang.Load("nl");
                foreach (var key in new[] { "wp: Import…", "wp: Import learned words", "wp: tip import", "wp: import confirm", "wp: Import done", "wp: Import failed", "wp: import not valid",
                                            "wp: import empty", "wp: import corrupt", "wp: import missing", "wp: import loading", "wp: import wrong language", "wp: import target corrupt" })
                {
                    string nl = Lang.T(key);
                    Lang.Load("en");
                    string en = Lang.T(key);
                    Lang.Load("nl");
                    Assert(nl != key && nl != en, $"Dutch text for \"{key}\"");
                }
            }
            finally { Lang.Load(was); }
        }

        private static void T_PersonalEditorGuards()
        {
            Section("Personal settings window — strict UI guards (all sections, languages and themes)");
            Func<IReadOnlyList<(string Word, int Count)>> manyCandidates = () =>
                new List<(string Word, int Count)> { ("kapstok", 2), ("tuinhek", 2), ("een-heel-lang-kandidaatwoord-dat-niet-past", 1), ("fietspomp", 1), ("wasbeer", 1) };

            CheckDialogGuards("PersonalSettings (everything on)", () => PersonalEditor(
                new PersonalSettings { HoldToEdit = true, SlowKeysMs = 300, HideTitlebar = true, CornerLabels = true, Opacity = 0.8 },
                new LayoutMeta { Language = "fr-BE", WordDatabase = "worddb_NL.wfq" }, FakeBackend(manyCandidates, overlayExists: true)));
            CheckDialogGuards("PersonalSettings (defaults)", () => PersonalEditor());

            using var f = PersonalEditor(backend: FakeBackend(manyCandidates));
            DevGallery.Show(f);
            f.SectionBarAccess.Select(4, focus: false); Application.DoEvents(); f.PerformLayout();
            var list = Priv<TouchList>(f, "_lstWPCandidates");
            Assert(list.ItemHeight >= 44, $"Personal settings: candidate rows are at least 44 px tall ({list.ItemHeight})");
            var named = UiGuard.All(f).Where(Touch.IsPointerControl).Where(c => string.IsNullOrWhiteSpace(c.AccessibleName) && string.IsNullOrWhiteSpace(c.Text)).ToList();
            Assert(named.Count == 0, $"Personal settings: every pointer control has a name ({(named.Count > 0 ? named[0].GetType().Name : "")})");
            CheckInteractiveAccessibility(f, "PersonalSettingsForm");
            CheckTabIndexUnique(f, "PersonalSettingsForm");
            CheckTooltipsRegistered(f, "PersonalSettingsForm");
        }

        private static void T_PersonalEditor()
        {
            Section("Personal settings window — Apply keeps what was not touched, every control writes its field");
            foreach (var (slow, dwell) in new[] { (50, 0), (0, 7000), (0, 0), (3000, 0) })
            {
                var p = new PersonalSettings { StickyModifiers = false, HoldToEdit = true, SlowKeysMs = slow, DwellMs = dwell, ShowTimingAnimation = false, AlwaysOnTop = false,
                                               HideTitlebar = true, WordLearningEnabled = false, CornerLabels = false, Opacity = 0.755 };
                using var f = PersonalEditor(p);
                Assert(f.ApplyForTest() && f.ResultPersonal.SameAs(p), $"slow {slow} / dwell {dwell}: everything comes back as it went in (also an opacity of 0.755)");
            }
            using (var f = PersonalEditor())
                Assert(f.Text == "Personal settings" && f.SectionBarAccess.Count == 6 && f.ApplyForTest() && f.ResultPersonal.SameAs(new PersonalSettings()),
                    "six sections (General, Accessibility, Display, Typing, Word prediction, Info); untouched defaults stay the defaults");
            foreach (bool v in new[] { true, false })
            {
                using var f = PersonalEditor();
                foreach (string n in new[] { "_chkAlwaysOnTop", "_chkHideTitlebar", "_chkStickyMods", "_chkHoldToEdit", "_chkTimingAnimation", "_chkWPLearning", "_chkAutoTypography", "_chkSpaceAfterPrediction" })
                    Chk(f, n).Checked = v;
                f.ApplyForTest();
                var r = f.ResultPersonal;
                Assert(r.AlwaysOnTop == v && r.HideTitlebar == v && r.StickyModifiers == v && r.HoldToEdit == v && r.ShowTimingAnimation == v && r.WordLearningEnabled == v
                       && f.ResultAutoTypography == v && f.ResultSpaceAfterPrediction == v, $"check boxes {v}: each writes its field");
            }
            for (int i = 0; i < 3; i++)
            {
                using var f = PersonalEditor();
                Priv<TouchChoiceButton>(f, "_cmbToolbarTheme").SelectedIndex = i;
                f.ApplyForTest();
                Assert((int)f.ResultAppTheme == i, $"theme row {i} gives {(ToolbarTheme)i} (explicit, not by index luck)");
            }

            Section("Personal settings window — as the keyboard, or a value of the person");
            foreach (var (index, value) in new (int, bool?)[] { (0, null), (1, true), (2, false) })
            {
                using var f = PersonalEditor(new PersonalSettings { CornerLabels = index == 0 ? true : null });
                Priv<TouchChoiceButton>(f, "_cmbCornerLabels").SelectedIndex = index;
                f.ApplyForTest();
                Assert(f.ResultPersonal.CornerLabels == value, $"corner labels row {index} gives {(value?.ToString() ?? "as the keyboard")}");
                using var again = PersonalEditor(f.ResultPersonal);
                Assert(Priv<TouchChoiceButton>(again, "_cmbCornerLabels").SelectedIndex == index, "…and is shown again");
            }
            using (var f = PersonalEditor(opacity: 0.75))
            {
                var cmb = Priv<TouchChoiceButton>(f, "_cmbOpacity"); var stp = Priv<TouchStepper>(f, "_stpOpacity");
                Assert(cmb.SelectedIndex == 0 && !stp.Enabled && stp.Value == 25, "transparency as the keyboard: the keyboard's value is shown, greyed");
                cmb.SelectedIndex = 1;
                Assert(stp.Enabled, "a value of my own: the stepper can be used");
                stp.Value = 40; f.ApplyForTest();
                Assert(f.ResultPersonal.Opacity is double o && Math.Abs(o - 0.6) < 1e-9, "…and its value is the person's (40 % → 0.6)");
            }
            using (var f = PersonalEditor(new PersonalSettings { Opacity = 0.6 }))
            {
                Priv<TouchChoiceButton>(f, "_cmbOpacity").SelectedIndex = 0; f.ApplyForTest();
                Assert(f.ResultPersonal.Opacity == null, "back to \"as the keyboard\": no value of the person any more");
            }
            var savedPersonal = UserSettings.Personal;
            try
            {
                int Hints(KeyboardEditorForm k) => UiGuard.All(k).OfType<Label>().Count(l => l.Text.StartsWith(Lang.T("pers: hint").Replace("{0}", "")));
                UserSettings.SetPersonal(new PersonalSettings());
                using (var k = KeyboardEditor()) Assert(Hints(k) == 0, "Keyboard settings says nothing while the person has no value of their own");
                UserSettings.SetPersonal(new PersonalSettings { CornerLabels = false, Opacity = 0.8 });
                using (var k = KeyboardEditor()) Assert(Hints(k) == 2, "Keyboard settings says it under both settings when the person's value goes first");
            }
            finally { UserSettings.SetPersonal(savedPersonal); }

            Section("Personal settings window — the timing aid radio group");
            using (var f = PersonalEditor())
            {
                var off = Priv<TouchRadioButton>(f, "_optTimingOff"); var slow = Priv<TouchRadioButton>(f, "_optSlowKeys"); var dwell = Priv<TouchRadioButton>(f, "_optDwell");
                var stpS = Priv<TouchStepper>(f, "_stpSlowKeys"); var stpD = Priv<TouchStepper>(f, "_stpDwell"); var anim = Chk(f, "_chkTimingAnimation");
                Assert(off.Checked && !slow.Checked && !dwell.Checked, "default: Off is selected");
                Assert(!stpS.Enabled && !stpD.Enabled && !anim.Enabled, "Off: both steppers and the animation check box are disabled");
                slow.Checked = true;
                Assert(!off.Checked && slow.Checked && !dwell.Checked && stpS.Enabled && !stpD.Enabled && anim.Enabled, "Slow keys: its stepper and the animation check box are enabled, Dwell's stepper is not");
                dwell.Checked = true;
                Assert(!slow.Checked && dwell.Checked && !stpS.Enabled && stpD.Enabled && anim.Enabled, "Dwell click: selecting it clears Slow keys; the steppers swap");
                stpD.Value = 2500; stpS.Value = 400;
                anim.Checked = false;
                off.Checked = true;
                Assert(!anim.Enabled && !anim.Checked, "Off: the animation check box is disabled and keeps its value");
                f.ApplyForTest();
                Assert(f.ResultPersonal.SlowKeysMs == 0 && f.ResultPersonal.DwellMs == 0, "Off stores 0 and 0 (the steppers' values are not stored)");
                Assert(!f.ResultPersonal.ShowTimingAnimation, "the animation setting is stored even while its check box is disabled");
            }
            using (var f = PersonalEditor()) { Priv<TouchRadioButton>(f, "_optSlowKeys").Checked = true; Priv<TouchStepper>(f, "_stpSlowKeys").Value = 450; f.ApplyForTest();
                Assert(f.ResultPersonal.SlowKeysMs == 450 && f.ResultPersonal.DwellMs == 0, "Slow keys 450 is stored, Dwell is 0"); }
            using (var f = PersonalEditor()) { Priv<TouchRadioButton>(f, "_optDwell").Checked = true; Priv<TouchStepper>(f, "_stpDwell").Value = 1800; f.ApplyForTest();
                Assert(f.ResultPersonal.DwellMs == 1800 && f.ResultPersonal.SlowKeysMs == 0, "Dwell click 1800 is stored, Slow keys is 0"); }
            using (var f = PersonalEditor(new PersonalSettings { SlowKeysMs = 800, DwellMs = 1200 }))
                Assert(Priv<TouchRadioButton>(f, "_optSlowKeys").Checked && !Priv<TouchRadioButton>(f, "_optDwell").Checked && Priv<TouchStepper>(f, "_stpSlowKeys").Value == 800,
                    "both values stored: Slow keys is shown (the first option), with its own value");
            using (var f = PersonalEditor(new PersonalSettings { SlowKeysMs = 50 }))
                Assert(Priv<TouchStepper>(f, "_stpSlowKeys").Value == 50 && Priv<TouchStepper>(f, "_stpSlowKeys").Minimum <= 50, "a value below the usual range is shown as it is (the range widens)");
            using (var f = PersonalEditor())      // the radio buttons move with the arrow keys and are one group
            {
                DevGallery.Show(f);
                f.SectionBarAccess.Select(1, focus: false); Application.DoEvents(); f.PerformLayout();
                var off = Priv<TouchRadioButton>(f, "_optTimingOff"); var slow = Priv<TouchRadioButton>(f, "_optSlowKeys");
                Key(off, Keys.Down);
                Assert(slow.Checked, "arrow Down on Off selects Slow keys");
                Assert(off.Parent == slow.Parent && off.Parent == Priv<TouchRadioButton>(f, "_optDwell").Parent, "the three radio buttons are one group (one parent)");
            }

            Section("Personal settings window — Cancel and the language of the screens");
            string was = Lang.CurrentCode;
            try
            {
                Lang.Load("en");
                int nl = Lang.GetAvailable().FindIndex(l => l.Code == "nl");
                Assert(nl >= 0, "Dutch is available");
                using (var f = PersonalEditor(kb: new LayoutMeta { Language = "nl" }))
                {
                    DevGallery.Show(f);
                    Priv<TouchChoiceButton>(f, "_cmbLanguage").SelectedIndex = nl;
                    Assert(Lang.CurrentCode == "nl", "the language changes live");
                    Assert(f.Text == "Persoonlijke instellingen", "…and the window translates itself (title)");
                    Assert(Accel.Plain(f.SectionBarAccess.Tabs[0].Text) == "Algemeen" && Accel.Plain(f.SectionBarAccess.Tabs[3].Text) == "Typen", "…and the section titles");
                    Assert(Priv<TouchChoiceButton>(f, "_cmbToolbarTheme").Items[0].Text == "Donker", "…and the theme rows");
                    Assert(Priv<TouchChoiceButton>(f, "_cmbCornerLabels").Items[0].Text == "Zoals het toetsenbord" && Priv<TouchChoiceButton>(f, "_cmbOpacity").Items[1].Text == "Eigen waarde", "…and the rows of the two levels");
                    Assert(Priv<Label>(f, "_lblImmediateHint").Text.StartsWith("Toevoegen") && Priv<Label>(f, "_lblWPInfo").Text.StartsWith("Woordenlijst"), "…and the hint labels");
                    f.DialogResult = DialogResult.Cancel; f.Close();
                    Assert(Lang.CurrentCode == "en", "Cancel restores the language that was active when the window opened");
                }
                using (var f = PersonalEditor())
                {
                    DevGallery.Show(f);
                    Priv<TouchChoiceButton>(f, "_cmbLanguage").SelectedIndex = nl;
                    f.ApplyForTest();
                    Assert(Lang.CurrentCode == "nl", "Apply keeps the language that was chosen");
                }
            }
            finally { Lang.Load(was); }

            Section("Personal settings window — learned words, candidates, export");
            bool learning = WordDatabase.LearningEnabled;
            try
            {
                WordDatabase.LearningEnabled = true;
                using var f = PersonalEditor();
                Chk(f, "_chkWPLearning").Checked = false;
                Assert(WordDatabase.LearningEnabled, "toggling 'Remember typed words' does not switch the engine while the window is open");
                f.ApplyForTest();
                Assert(WordDatabase.LearningEnabled && !f.ResultPersonal.WordLearningEnabled, "Apply gives the setting; the engine is switched by the caller after OK");
            }
            finally { WordDatabase.LearningEnabled = learning; }

            var words = new List<(string Word, int Count)> { ("kapstok", 2), ("tuinhek", 1) };
            var promoted = new List<string>(); var rejected = new List<string>();
            var backend = FakeBackend(() => words.ToList());
            backend.Promote = w => { promoted.Add(w); words.RemoveAll(x => x.Word == w); return true; };
            backend.Reject  = w => { rejected.Add(w);  words.RemoveAll(x => x.Word == w); return true; };
            using (var f = PersonalEditor(backend: backend))
            {
                var list = Priv<TouchList>(f, "_lstWPCandidates"); var pro = Priv<FluentButton>(f, "_btnWPPromote"); var rej = Priv<FluentButton>(f, "_btnWPReject");
                Assert(list.Items.Count == 2 && list.Items[0].ToString() == "kapstok (2)", "candidates: listed as 'word (count)'");
                Assert(!pro.Enabled && !rej.Enabled, "candidates: Promote and Reject need a selection");
                list.SelectedIndex = 1;
                Assert(pro.Enabled && rej.Enabled, "candidates: …and are enabled once a row is selected");
                ClickButton(pro);
                Assert(promoted.SequenceEqual(new[] { "tuinhek" }) && list.Items.Count == 1, "Promote: the plain word is promoted and the list refreshes");
                list.SelectedIndex = 0;
                ClickButton(rej);
                Assert(rejected.SequenceEqual(new[] { "kapstok" }) && list.Items.Count == 0, "Reject: the word is rejected and the list refreshes");
                Assert(list.EmptyText == Lang.T("wp: no candidates"), "an empty list says there are no candidates yet");
                Chk(f, "_chkWPLearning").Checked = false;
                Assert(!list.Enabled && !pro.Enabled && list.EmptyText == Lang.T("wp: learning off hint"), "learning off: the list and the buttons are disabled and the list says why");
            }
            words = new List<(string Word, int Count)> { ("kapstok", 2), ("tuinhek", 1), ("wasbeer", 1) };
            using (var f = PersonalEditor(backend: backend))
            {
                var list = Priv<TouchList>(f, "_lstWPCandidates");
                list.SelectedIndex = 1;
                words = new List<(string Word, int Count)> { ("wasbeer", 3), ("tuinhek", 1) };       // a refresh with another order
                typeof(PersonalSettingsForm).GetMethod("PopulateCandidates", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(f, null);
                Assert(list.SelectedItem?.ToString() == "tuinhek (1)", "the selection is kept by word when the list is refreshed");
            }
            foreach (bool exists in new[] { false, true })
                using (var f = PersonalEditor(kb: new LayoutMeta { WordDatabase = "worddb_NL.wfq" }, backend: FakeBackend(overlayExists: exists)))
                {
                    var exp = Priv<FluentButton>(f, "_btnWPExport"); var hint = Priv<Label>(f, "_lblExportHint");
                    Assert(exp.Enabled == exists, $"export is {(exists ? "enabled when learned words exist" : "disabled while nothing was learned")}");
                    Assert((hint.Text == "") == exists, "the export hint is shown exactly while Export is disabled");
                }
            foreach (var (language, file, shown) in new[] { ("en", "", "EN"), ("nl-BE", "", "NL"), ("nl", "worddb_EN.wfq", "EN"), ("nl", "gone.wfq", null) })
                using (var f = PersonalEditor(kb: new LayoutMeta { Language = language, WordDatabase = file }))
                    Assert(Priv<Label>(f, "_lblWPInfo").Text == (shown == null ? Lang.T("wp: No database loaded") : string.Format(Lang.T("wp: list of keyboard"), shown)),
                        $"the learned words are those of the word list of the open keyboard ({language}, \"{file}\" → {shown ?? "none"})");

            Section("Personal settings window — errors switch to the section that holds them; resources");
            var holders = new[] { "_cmbLanguage", "_chkStickyMods", "_cmbCornerLabels", "_chkAutoTypography", "_chkWPLearning" };
            for (int s = 0; s < holders.Length; s++)
            {
                using var f = PersonalEditor();
                DevGallery.Show(f);
                var err = (ErrorProvider)typeof(FluentDialogBase).GetField("_err", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                var ctrl = Priv<Control>(f, holders[s]);
                f.SectionBarAccess.Select((s + 1) % holders.Length, focus: false);
                err.SetError(ctrl, "x");
                Assert(!f.ApplyForTest() && f.DialogResult != DialogResult.OK && f.SectionBarAccess.SelectedIndex == s && f.SectionBarAccess.HasError(s),
                    $"section {s + 1}: an error blocks Apply, the window switches to it and marks it");
                err.SetError(ctrl, "");
                Assert(f.ApplyForTest() && !f.SectionBarAccess.HasError(s), $"section {s + 1}: once the error is gone Apply works and the mark clears");
            }
            var loadedField = typeof(WordDatabase).GetField("Loaded", BindingFlags.NonPublic | BindingFlags.Static);
            int Subscribers() => ((Delegate)loadedField?.GetValue(null))?.GetInvocationList().Length ?? 0;
            int before = Subscribers();
            var tmp = PersonalEditor();
            Assert(Subscribers() == before + 1, "the window subscribes to WordDatabase.Loaded");
            tmp.Dispose();
            Assert(Subscribers() == before, "…and unsubscribes when disposed (even if never shown)");
        }

        private static void T_PersonalEditorAlignment()
        {
            Section("Personal settings window — stacked controls share one width, right edges line up");
            using var f = PersonalEditor(new PersonalSettings { SlowKeysMs = 300 }, new LayoutMeta { WordDatabase = "worddb_NL.wfq" }, FakeBackend(() => new List<(string Word, int Count)> { ("kapstok", 2) }));
            DevGallery.Show(f);
            void GoTo(int i) { f.SectionBarAccess.Select(i, focus: false); Application.DoEvents(); f.PerformLayout(); }
            void Same(string what, params Control[] cs) { int lo = cs.Min(RightEdge), hi = cs.Max(RightEdge); Assert(hi - lo <= 1, $"{what}: right edges {string.Join(", ", cs.Select(RightEdge))}"); }

            GoTo(0);
            Assert(Priv<TouchChoiceButton>(f, "_cmbLanguage").Width == Priv<TouchChoiceButton>(f, "_cmbToolbarTheme").Width, "General: the two choosers have one width");
            GoTo(1);
            var group = (Control)Priv<TouchRadioButton>(f, "_optSlowKeys").Parent.Parent;     // the TouchGroup around the grid
            Same("Accessibility: Sticky modifiers, Hold to enter edit mode and the timing group", Chk(f, "_chkStickyMods"), Chk(f, "_chkHoldToEdit"), group);
            Same("Accessibility: Off, Slow keys, Dwell click and the animation check box", Priv<TouchRadioButton>(f, "_optTimingOff"), Priv<TouchRadioButton>(f, "_optSlowKeys"), Priv<TouchRadioButton>(f, "_optDwell"), Chk(f, "_chkTimingAnimation"));
            Same("Accessibility: the two steppers", Priv<TouchStepper>(f, "_stpSlowKeys"), Priv<TouchStepper>(f, "_stpDwell"));
            GoTo(2);
            Same("Display: Always on top and Hide title bar", Chk(f, "_chkAlwaysOnTop"), Chk(f, "_chkHideTitlebar"));
            Same("Display: the two choosers", Priv<TouchChoiceButton>(f, "_cmbCornerLabels"), Priv<TouchChoiceButton>(f, "_cmbOpacity"));
            GoTo(3);
            Same("Typing: the three check boxes", Chk(f, "_chkAutoTypography"), Chk(f, "_chkFrenchSpacing"), Chk(f, "_chkSpaceAfterPrediction"));
            GoTo(4);
            Same("Word prediction: Remember typed words and the three buttons", Chk(f, "_chkWPLearning"), Priv<FluentButton>(f, "_btnWPLearned"), Priv<FluentButton>(f, "_btnWPExport"), Priv<FluentButton>(f, "_btnWPImport"));
            Same("Word prediction: the candidate list and Reject", Priv<Panel>(f, "_candidateFrame"), Priv<FluentButton>(f, "_btnWPReject"));
            var pro = Priv<FluentButton>(f, "_btnWPPromote"); var rej = Priv<FluentButton>(f, "_btnWPReject");
            Assert(Math.Abs(pro.Width - rej.Width) <= 1, $"Word prediction: Promote and Reject have one width ({pro.Width}, {rej.Width})");
            Assert(UiGuard.StackedEdges(f, visibleOnly: false).Count == 0, "the alignment guard finds nothing in any section");
        }

        private static TouchCheckBox Chk(PersonalSettingsForm f, string name) => Priv<TouchCheckBox>(f, name);

        // ── The toolbar of Edit mode ─────────────────────────────────

        private static void T_NarrowToolbar()
        {
            Section("Toolbar of Edit mode — Personal and Keyboard; every button fits at every width of the keyboard (todo 12.6)");
            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_toolbar_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            try
            {
                KeyboardForm.WordDatabaseDisabledForTest = true;
                string app = Path.Combine(work, "app"); Directory.CreateDirectory(app);
                UserData.ReadyMadeFolderOverride = app;
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();
                foreach (int width in new[] { 1050, 750, 485, 400 })
                {
                    string file = Path.Combine(app, $"w{width}.kbl");
                    SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState { WindowWidth = width, WindowHeight = 300 }, new LayoutMeta(), file);
                    var f = new KeyboardForm(file);
                    try
                    {
                        f.Opacity = 0; f.ShowInTaskbar = false; f.Show(); Application.DoEvents();
                        var mode = typeof(KeyboardForm).GetMethod("SetMode", Hidden);
                        int normal = f.Height, client = f.ClientSize.Width;
                        mode.Invoke(f, new[] { Enum.Parse(mode.GetParameters()[0].ParameterType, "Edit") });
                        Application.DoEvents();
                        var bar1 = Priv<Panel>(f, "_toolbar"); var bar2 = Priv<Panel>(f, "_toolbarEdit");
                        Assert(f.Height - normal == KeyboardForm.ToolbarHeightFor(client) && bar1.Height + bar2.Height == KeyboardForm.ToolbarHeightFor(client),
                            $"{width}: the window grows by the height of the toolbars ({f.Height - normal})");
                        Assert(bar2.Height == (client >= KeyboardForm.ToolbarOneLineWidth ? 54 : 104), $"{width}: the second bar has {(client >= KeyboardForm.ToolbarOneLineWidth ? "one line" : "two lines")} ({bar2.Height})");
                        foreach (var bar in new[] { bar1, bar2 })
                        {
                            var all = bar.Controls.OfType<ToolbarButton>().Where(b => b.Visible).ToList();
                            Assert(all.Count == (bar == bar1 ? 7 : 13), $"{width}: every button is there ({all.Count})");
                            Assert(all.All(b => bar.ClientRectangle.Contains(b.Bounds)), $"{width}: no button sticks out");
                            Assert(!all.Any(a => all.Any(b => a != b && a.Bounds.IntersectsWith(b.Bounds))), $"{width}: no two buttons overlap");
                            var chip = Priv<Control>(f, bar == bar1 ? "_lblFilename" : "_lblSelectedKey");
                            Assert(!all.Any(b => chip.Width > 0 && b.Bounds.IntersectsWith(chip.Bounds)), $"{width}: the text beside the buttons covers none");
                            Assert(all.All(b => b.IconOnly == client < KeyboardForm.ToolbarWordsWidth && b.Text.Length > 0 && b.IconImage != null), $"{width}: words on a wide keyboard, icons only on a narrow one; the name is always there");
                            Assert(all.All(b => b.Height >= 44 && b.Width >= (client >= 400 ? 44 : 41)), $"{width}: big enough to touch (the smallest is {all.Min(b => b.Width)} wide)");
                        }
                        var personal = Priv<ToolbarButton>(f, "_btnPersonal"); var keyboard = Priv<ToolbarButton>(f, "_btnEditKeyboard"); var exit = Priv<ToolbarButton>(f, "_btnExitEdit");
                        Assert(personal.Right <= keyboard.Left && keyboard.Right <= exit.Left, $"{width}: Personal, Keyboard, Exit from left to right");
                        mode.Invoke(f, new[] { Enum.Parse(mode.GetParameters()[0].ParameterType, "Normal") });
                        Assert(f.Height == normal, $"{width}: leaving Edit mode gives the height back");
                    }
                    finally { f.Close(); f.Dispose(); }
                }
            }
            finally
            {
                SendKeysHelper.SetUiControl(null);
                KeyboardForm.WordDatabaseDisabledForTest = false;
                GroupNames.KeyboardLanguage = savedLanguageOf;
                ToolbarButton.IsLightTheme = savedLight;
                UserData.ReadyMadeFolderOverride = savedReady;
                UserData.DirectoryOverride = savedData; UserSettings.Reset();
                Lang.Load(savedLang);
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
}
