// KeyboardEditorTests.cs — the window Keyboard settings (KeyboardEditorForm); the person's settings: PersonalEditorTests.cs.
//
//   • strict UI guards (44 px, no clipped text, nothing sticks out, fits 1366 x 768, stacked controls share one width)
//   • Apply keeps every value it does not edit (reflection over all properties, so a field added later is covered)
//   • every control writes its field; the settings of the person pass through untouched; Save As / Load / Save as text
//   • word list chooser (through the WordPredictionBackend seam: no real database is touched)
//   • alignment: the right edges of stacked controls line up

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static WordPredictionBackend FakeBackend(Func<IReadOnlyList<(string Word, int Count)>> candidates = null, bool overlayExists = false) =>
            new WordPredictionBackend
            {
                Candidates = candidates ?? (() => new List<(string Word, int Count)>()),
                Databases  = () => new List<DatabaseInfo> { new DatabaseInfo(@"C:\fake\worddb_NL.wfq", "nl"), new DatabaseInfo(@"C:\fake\worddb_EN.wfq", "en") },
                IsLoaded = () => true, LoadedLanguage = () => "nl", WordCount = () => 1234,
                OverlayPath = p => p + ".learned", FileExists = p => overlayExists,
                Promote = w => true, Reject = w => true,
                LearnedWords = () => new List<(string Word, int Count, bool IsNew)>(), Forget = w => false,
                // No real database is read or written: an import reports that it worked, and nothing is loaded again.
                IsLoading = () => false,
                ImportLearned = (basePath, language, file) => new WordDatabase.LearnedImportResult { Ok = true, Words = 4, Pairs = 3, Candidates = 2 },
                ReloadIfLoaded = basePath => { },
            };

        private static KeyboardEditorForm KeyboardEditor(LayoutMeta meta = null, WordPredictionBackend backend = null, VisualTheme theme = null, WindowState window = null) =>
            new KeyboardEditorForm(theme ?? new VisualTheme(), window ?? new WindowState(), meta ?? new LayoutMeta(), null,
                null, backend ?? FakeBackend());

        /// <summary>Compares every readable and writable public property; reports the first one that differs.</summary>
        private static string FirstDifference(object expected, object actual)
        {
            foreach (var p in expected.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
                object a = p.GetValue(expected), b = p.GetValue(actual);
                bool same = a is Color ca && b is Color cb ? ca.ToArgb() == cb.ToArgb()
                          : a is System.Collections.Generic.Dictionary<string, string> da && b is System.Collections.Generic.Dictionary<string, string> db
                              ? da.Count == db.Count && da.All(kv => db.TryGetValue(kv.Key, out string v) && v == kv.Value)      // titles and descriptions: by content
                          : Equals(a, b);
                if (!same) return $"{p.Name}: {a} became {b}";
            }
            return null;
        }

        private static int RightEdge(Control c) => c.RectangleToScreen(c.ClientRectangle).Right;

        private static void T_KeyboardEditorGuards()
        {
            Section("Keyboard Editor (new) — strict UI guards (all sections, languages and themes)");

            // (a) an explicit word list, the person's own values (each gives a line of text in Appearance)
            var savedPersonal = UserSettings.Personal;
            try
            {
                UserSettings.SetPersonal(new PersonalSettings { CornerLabels = false, Opacity = 0.8 });
                CheckDialogGuards("KeyboardEditor (with the person's values)", () => KeyboardEditor(new LayoutMeta { ShowCornerLabels = false, WordDatabase = "worddb_NL.wfq" }));
            }
            finally { UserSettings.SetPersonal(savedPersonal); }
            // (b) defaults
            CheckDialogGuards("KeyboardEditor (defaults)", () => KeyboardEditor());
            // (c) a stored database that is not found
            CheckDialogGuards("KeyboardEditor (database not found)", () => KeyboardEditor(new LayoutMeta { WordDatabase = "old_db.wfq" }));

            using var f = KeyboardEditor();
            DevGallery.Show(f);
            var named = UiGuard.All(f).Where(Touch.IsPointerControl).Where(c => string.IsNullOrWhiteSpace(c.AccessibleName) && string.IsNullOrWhiteSpace(c.Text)).ToList();
            Assert(named.Count == 0, $"Keyboard Editor: every pointer control has a name ({(named.Count > 0 ? named[0].GetType().Name : "")})");
            CheckInteractiveAccessibility(f, "KeyboardEditorForm");
            CheckTabIndexUnique(f, "KeyboardEditorForm");
            CheckTooltipsRegistered(f, "KeyboardEditorForm");
        }

        private static void T_KeyboardEditor()
        {
            Section("Keyboard Editor (new) — Apply keeps what it does not edit, every control writes its field");

            // ── Untouched: every field comes back as it went in (odd values on purpose) ──
            foreach (var (slow, dwell) in new[] { (50, 0), (0, 7000), (0, 0), (3000, 0) })
            {
                var theme = new VisualTheme { Opacity = 0.755, BackgroundColor = Color.FromArgb(10, 20, 30), FontName = "Odd Font", FontSize = 17,
                    FontColor = Color.FromArgb(1, 2, 3), KeyColor = Color.FromArgb(4, 5, 6), BorderColor = Color.FromArgb(7, 8, 9), BorderThickness = 3 };
                var window = new WindowState { WindowWidth = 800, WindowHeight = 300, AlwaysOnTop = false, HideTitlebar = true };
                var meta = new LayoutMeta { Language = "nl", LastFile = "x.kbl", GearRow = 2, GearCol = 5,StickyModifiers = false, HoldToEdit = true,
                    SlowKeysMs = slow, DwellMs = dwell, ShowTimingAnimation = false, ShowCornerLabels = false, WordDatabase = "missing.wfq", WordLearningEnabled = false };
                using var f = KeyboardEditor(meta, theme: theme, window: window);
                Assert(f.ApplyForTest(), $"slow {slow} / dwell {dwell}: Apply succeeds");
                string d1 = FirstDifference(theme, f.ResultTheme), d2 = FirstDifference(window, f.ResultWindow), d3 = FirstDifference(meta, f.ResultMeta);
                Assert(d1 == null, $"slow {slow} / dwell {dwell}: the theme comes back identical {(d1 != null ? "— " + d1 : "")}");
                Assert(d2 == null, $"slow {slow} / dwell {dwell}: the window state comes back identical {(d2 != null ? "— " + d2 : "")}");
                Assert(d3 == null, $"slow {slow} / dwell {dwell}: the layout meta comes back identical {(d3 != null ? "— " + d3 : "")}");
            }
            using (var f = KeyboardEditor())
            {
                f.ApplyForTest();
                Assert(!ReferenceEquals(f.ResultMeta, null) && f.FileAction == KeyboardFileAction.None && f.DialogResult == DialogResult.OK, "Apply: OK and no file action");
            }

            // ── Each control writes its field ──
            foreach (bool v in new[] { true, false })
            {
                using var f = KeyboardEditor();
                Chk(f, "_chkCornerLabels").Checked = v;
                f.ApplyForTest();
                Assert(f.ResultMeta.ShowCornerLabels == v, $"corner labels {v}");
            }
            using (var f = KeyboardEditor())
            {
                Priv<TouchStepper>(f, "_stpOpacity").Value = 25;
                Priv<ColorChip>(f, "_chipBackground").SetOwn(Color.FromArgb(200, 10, 20));
                f.ApplyForTest();
                Assert(Math.Abs(f.ResultTheme.Opacity - 0.75) < 1e-9, $"opacity stepper 25 → opacity 0.75 ({f.ResultTheme.Opacity})");
                Assert(f.ResultTheme.BackgroundColor.ToArgb() == Color.FromArgb(200, 10, 20).ToArgb(), "the background chip writes the background colour");
            }
            { // title and description, per language of the keyboard
                var m = new LayoutMeta { Language = "nl" };
                m.Titles["nl"] = "Mijn bord"; m.Titles["en"] = "My board"; m.Descriptions["en"] = "About it";
                using var f = KeyboardEditor(meta: m);
                var title = Priv<TouchTextBox>(f, "_txtTitle"); var desc = Priv<TouchTextBox>(f, "_txtDescription");
                Assert(title.Text == "Mijn bord" && desc.Text == "", "the title and description are shown in the keyboard's language");
                title.Text = "  Nieuw  "; desc.Text = "Omschrijving";
                f.ApplyForTest();
                Assert(f.ResultMeta.Titles["nl"] == "Nieuw" && f.ResultMeta.Descriptions["nl"] == "Omschrijving", "…what is typed is stored (trimmed) under that language");
                Assert(f.ResultMeta.Titles["en"] == "My board" && f.ResultMeta.Descriptions["en"] == "About it", "…and the texts in the other languages stay as they were");
                title.Text = "";
                f.ApplyForTest();
                Assert(!f.ResultMeta.Titles.ContainsKey("nl"), "…an empty title removes that language's title");
            }
            using (var f = KeyboardEditor()) { Priv<TouchStepper>(f, "_stpOpacity").Value = 80; f.ApplyForTest(); Assert(Math.Abs(f.ResultTheme.Opacity - 0.2) < 1e-9, "opacity stepper 80 → 0.2"); }
            using (var f = KeyboardEditor(theme: new VisualTheme { Opacity = 1.0 })) { f.ApplyForTest(); Assert(f.ResultTheme.Opacity == 1.0, "an untouched opaque window stays opaque"); }
            using (var f = KeyboardEditor(theme: new VisualTheme { Opacity = 0.755 })) { f.ApplyForTest(); Assert(f.ResultTheme.Opacity == 0.755, "an untouched 0.755 is not rounded to 0.76 (kept as it is)"); }

            Section("Keyboard Editor (new) — the Style section: a standard style for an open keyboard");
            using (var f = KeyboardEditor())
            {
                var style = Priv<TouchChoiceButton>(f, "_cmbStyle");
                Assert(style.Items.Count == NewKeyboardWizard.Presets.Length + 1 && style.SelectedIndex == 0, "style chooser: 'keep the current style' and the standard styles of the wizard, keep selected");
                f.ApplyForTest();
                Assert(f.ResultTheme.BackgroundColor.ToArgb() == new VisualTheme().BackgroundColor.ToArgb(), "keep: the theme is not touched");
            }
            using (var f = KeyboardEditor())
            {
                var style = Priv<TouchChoiceButton>(f, "_cmbStyle");
                int hc = 1 + Array.FindIndex(NewKeyboardWizard.Presets, p => p.Id == "hc");
                style.SelectedIndex = hc;
                f.ApplyForTest();
                var p0 = NewKeyboardWizard.Presets[hc - 1];
                Assert(f.ResultTheme.BackgroundColor.ToArgb() == SettingsManager.ParseColor(p0.Background, Color.Empty).ToArgb(), "a chosen style is applied with Apply: the background of the theme");
                Assert(f.ResultGroups.Any(x => x.Name == "controls") && f.ResultGroups.First(x => x.Name == SettingsManager.StandardGroupName).KeyColor.ToArgb() == SettingsManager.ParseColor(p0.KeyColor, Color.Empty).ToArgb(),
                    "…the standard group and the groups of the style");
            }

            Section("Keyboard Editor (new) — Save As, Load, Save as text, Cancel, language");
            using (var f = KeyboardEditor()) { Chk(f, "_chkCornerLabels").Checked = false; Assert(f.ApplyForTest(KeyboardFileAction.SaveAs) && f.FileAction == KeyboardFileAction.SaveAs && !f.ResultMeta.ShowCornerLabels,
                "Save As: the file action is set and the result already holds the edit made just before"); }
            using (var f = KeyboardEditor()) { DevGallery.Show(f); ClickButton(Priv<FluentButton>(f, "_btnExportText")); Assert(f.FileAction == KeyboardFileAction.ExportText && f.DialogResult == DialogResult.OK, "Save as text applies the edits and closes with the export action"); }
            using (var f = KeyboardEditor())
            {
                DevGallery.Show(f);
                Chk(f, "_chkCornerLabels").Checked = false;
                ClickButton(Priv<FluentButton>(f, "_btnLoadFile"));
                Assert(f.FileAction == KeyboardFileAction.Load && f.DialogResult == DialogResult.OK && !f.ResultMeta.ShowCornerLabels,
                    "Load applies the edits (none is lost), asks nothing and closes; the keyboard then opens Open a keyboard (owner 2026-12-20)");
            }
            using (var f = KeyboardEditor()) { DevGallery.Show(f); ClickButton(Priv<FluentButton>(f, "_btnApply")); Assert(f.FileAction == KeyboardFileAction.None && f.DialogResult == DialogResult.OK, "the Apply button: OK, no file action"); }
            Assert(!Enum.GetNames(typeof(KeyboardFileAction)).Contains("Save"), "there is no Save: every change is saved at once");

            string was = Lang.CurrentCode;
            try
            {
                Lang.Load("en");
                using var f = KeyboardEditor();
                DevGallery.Show(f);
                Lang.Load("nl");
                Assert(f.Text == "Toetsenbordinstellingen", "the language of the screens changes while the window is open: it translates itself (title)");
                Assert(Accel.Plain(f.SectionBarAccess.Tabs[0].Text) == "Algemeen" && Accel.Plain(f.SectionBarAccess.Tabs[1].Text) == "Taal", "…and the section titles");
                Assert(Priv<TouchChoiceButton>(f, "_cmbWPDatabase").Items[0].Text == "(automatisch)", "…and the '(auto)' row of the word list");
            }
            finally { Lang.Load(was); }

            Section("Keyboard Editor (new) — word list chooser");
            using (var f = KeyboardEditor(new LayoutMeta { WordDatabase = "" }))
            {
                var db = Priv<TouchChoiceButton>(f, "_cmbWPDatabase");
                Assert(db.Items.Count == 3 && db.SelectedIndex == 0, "database chooser: '(auto)' and the two base files, auto selected");
                db.SelectedIndex = 2; f.ApplyForTest();
                Assert(f.ResultMeta.WordDatabase == "worddb_EN.wfq", "choosing a file stores its file name");
            }
            using (var f = KeyboardEditor(new LayoutMeta { WordDatabase = "worddb_nl.WFQ" }))
            {
                f.ApplyForTest();
                Assert(f.ResultMeta.WordDatabase == "worddb_NL.wfq", "a stored name is matched ignoring case (and stored as the real file name)");
            }
            using (var f = KeyboardEditor(new LayoutMeta { WordDatabase = "gone.wfq" }))
            {
                var db = Priv<TouchChoiceButton>(f, "_cmbWPDatabase");
                Assert(db.Items.Count == 4 && db.SelectedIndex == 1 && db.SelectedItem.Text.Contains("gone.wfq"), "a stored database that is not found stays as an extra, selected row");
                var warn = (ErrorProvider)typeof(FluentDialogBase).GetField("_fontWarn", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                Assert(!string.IsNullOrEmpty(warn.GetError(db)), "…with a warning on it");
                bool pending = (bool)typeof(FluentDialogBase).GetMethod("HasPendingErrors", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(f, new object[] { null });
                Assert(!pending, "…which never blocks Apply");
                f.ApplyForTest();
                Assert(f.ResultMeta.WordDatabase == "gone.wfq", "…and Apply stores it unchanged (the old dialog silently rewrote it to '(auto)')");
            }

            Section("Keyboard Editor (new) — errors switch to the section that holds them; resources");
            var holders = new[] { "_btnLoadFile", "_cmbKeyboardLanguage", "_chipBackground", "_txtTitle" };
            for (int s = 0; s < holders.Length; s++)
            {
                using var f = KeyboardEditor();
                DevGallery.Show(f);
                var err = (ErrorProvider)typeof(FluentDialogBase).GetField("_err", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                var ctrl = (Control)typeof(KeyboardEditorForm).GetField(holders[s], BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                f.SectionBarAccess.Select((s + 1) % holders.Length, focus: false);
                err.SetError(ctrl, "x");
                Assert(!f.ApplyForTest() && f.DialogResult != DialogResult.OK, $"section {s + 1}: an error blocks Apply");
                Assert(f.SectionBarAccess.SelectedIndex == s && f.SectionBarAccess.HasError(s), $"section {s + 1}: the dialog switches to it and marks it");
                err.SetError(ctrl, "");
                Assert(f.ApplyForTest() && !f.SectionBarAccess.HasError(s), $"section {s + 1}: once the error is gone Apply works and the mark clears");
            }
            using (var f = KeyboardEditor()) Assert(f.Text == "Keyboard settings" && f.SectionBarAccess.Count == 4, "window title and four sections (General, Language, Appearance, Info)");

            // The static event handler is removed when the form is disposed, even when it was never shown.
            var loadedField = typeof(WordDatabase).GetField("Loaded", BindingFlags.NonPublic | BindingFlags.Static);
            int Subscribers() => ((Delegate)loadedField?.GetValue(null))?.GetInvocationList().Length ?? 0;
            int before = Subscribers();
            var tmp = KeyboardEditor();
            Assert(Subscribers() == before + 1, "the form subscribes to WordDatabase.Loaded");
            tmp.Dispose();
            Assert(Subscribers() == before, "…and unsubscribes when disposed (even if never shown)");
        }

        private static TouchCheckBox Chk(KeyboardEditorForm f, string name) => Priv<TouchCheckBox>(f, name);

        private static void T_KeyboardEditorAlignment()
        {
            Section("Keyboard Editor (new) — stacked controls share one width, right edges line up");

            using var f = KeyboardEditor(new LayoutMeta { WordDatabase = "worddb_NL.wfq" });
            DevGallery.Show(f);
            void GoTo(int i) { f.SectionBarAccess.Select(i, focus: false); Application.DoEvents(); f.PerformLayout(); }
            bool Same(string what, params Control[] cs) { int lo = cs.Min(RightEdge), hi = cs.Max(RightEdge); Assert(hi - lo <= 1, $"{what}: right edges {string.Join(", ", cs.Select(RightEdge))}"); return hi - lo <= 1; }

            GoTo(0);
            var s1 = Priv<FluentButton>(f, "_btnSaveAsFile"); var s2 = Priv<FluentButton>(f, "_btnLoadFile"); var s3 = Priv<FluentButton>(f, "_btnExportText");
            Assert(s1.Width == s2.Width && s2.Width == s3.Width, $"General: Save As, Load and Save as text have one width ({s1.Width}, {s2.Width}, {s3.Width})");

            GoTo(1);
            Same("Language: the language and the word list", Priv<TouchChoiceButton>(f, "_cmbKeyboardLanguage"), Priv<TouchChoiceButton>(f, "_cmbWPDatabase"));

            GoTo(2);
            Assert(UiGuard.StackedEdges(f, visibleOnly: false).Count == 0, "the alignment guard finds nothing in any section");
        }
    }
}
