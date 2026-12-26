// AppearanceTests.cs — the look of the keyboard in one place (owner 2026-12-26): Keyboard settings › Appearance (ready-made style, background,
// stylegroups), Edit Key › Appearance (the stylegroup, then only this key), and one rule for Cancel and Undo.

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
        private static KeyboardEditorForm StyledEditor(List<KeyGroup> groups, params string[] keyGroups) =>
            new KeyboardEditorForm(new VisualTheme { BackgroundColor = Color.FromArgb(1, 2, 3) }, new WindowState(), new LayoutMeta(), null, groups, FakeBackend(), keyGroups);

        private static void T_Appearance()
        {
            Section("Keyboard settings › Appearance — a style, the background and the stylegroups work together");
            int Row(string id) => 1 + Array.FindIndex(NewKeyboardWizard.Presets, p => p.Id == id);
            Color Rgb(string hex) => SettingsManager.ParseColor(hex, Color.Empty);
            bool Eq(Color a, Color b) => a.ToArgb() == b.ToArgb();
            List<KeyGroup> Groups() => new List<KeyGroup>
            {
                new KeyGroup { Name = SettingsManager.StandardGroupName, KeyColor = Color.Navy, FontColor = Color.White, BorderColor = Color.Gray, BorderThickness = 1, FontName = "Arial" },
                new KeyGroup { Name = "vowels", KeyColor = Color.Red, BorderThickness = -1, FontName = "Georgia" },
                new KeyGroup { Name = "mine", KeyColor = Color.Lime, BorderThickness = -1 },
            };
            var colorful = NewKeyboardWizard.Presets[Row("colorful") - 1];
            var light    = NewKeyboardWizard.Presets[Row("light") - 1];

            // ── A background chosen after the style is kept (before, the style won without a word) ──
            var source = Groups();
            using (var f = StyledEditor(source))
            {
                var style = Priv<TouchChoiceButton>(f, "_cmbStyle"); var back = Priv<ColorChip>(f, "_chipBackground");
                style.SelectedIndex = Row("colorful");
                Assert(Eq(back.Value, Rgb(colorful.Background)), "choosing a style shows its background on the chip at once");
                back.SetOwn(Color.FromArgb(9, 8, 7)); RaiseValueChanged(back);
                Assert(style.SelectedIndex == Row("colorful") && style.SelectedItem.Text == "Colorful (adapted)", $"the style is then called adapted ('{style.SelectedItem.Text}')");
                f.ApplyForTest();
                Assert(Eq(f.ResultTheme.BackgroundColor, Color.FromArgb(9, 8, 7)) && Eq(f.ResultTheme.KeyColor, Rgb(colorful.KeyColor)), "…and Apply keeps the chosen background with the colours of the style");
                Assert(Eq(source[1].KeyColor, Color.Red) && source.Count == 3, "the groups of the keyboard itself are not touched: the window works on copies");
            }

            // ── Another style, and back to the current one ──
            using (var f = StyledEditor(Groups()))
            {
                var style = Priv<TouchChoiceButton>(f, "_cmbStyle"); var back = Priv<ColorChip>(f, "_chipBackground");
                back.SetOwn(Color.Teal); RaiseValueChanged(back);
                Assert(style.SelectedItem.Text == Lang.T("style: keep current"), "a background without a ready-made style: nothing is called adapted");
                style.SelectedIndex = Row("colorful"); style.SelectedIndex = Row("light");
                Assert(Eq(back.Value, Rgb(light.Background)) && style.SelectedItem.Text == "Light", "another style replaces the first one");
                style.SelectedIndex = 0;
                f.ApplyForTest();
                Assert(Eq(f.ResultTheme.BackgroundColor, Color.Teal), "back to the current style: the background from before the styles");
                Assert(f.ResultGroups.Select(g => g.Name).SequenceEqual(new[] { "standard", "vowels", "mine" }), $"…without the groups the styles added ({string.Join(", ", f.ResultGroups.Select(g => g.Name))})");
                Assert(Eq(f.ResultGroups[1].KeyColor, Color.Red) && f.ResultGroups[1].BorderThickness == -1 && f.ResultGroups[1].FontColor.IsEmpty && Eq(f.ResultGroups[0].KeyColor, Color.Navy),
                    "…and with the own colours and borders of the groups");
            }

            // ── Stylegroups changed from this window ──
            using (var f = StyledEditor(Groups(), "vowels", "vowels", "mine", ""))
            {
                var style = Priv<TouchChoiceButton>(f, "_cmbStyle");
                style.SelectedIndex = Row("light");
                using (var g = new GroupEditorForm(Priv<List<KeyGroup>>(f, "_groups"), "vowels", Priv<List<string>>(f, "_keyGroups")))
                {
                    g.CommitToResult();
                    f.TakeGroups(g.ResultGroups, g.Changes);
                    Assert(style.SelectedItem.Text == "Light", "Manage Stylegroups applied without a change: the style is not called adapted");
                }
                using (var g = new GroupEditorForm(Priv<List<KeyGroup>>(f, "_groups"), "vowels", Priv<List<string>>(f, "_keyGroups")))
                {
                    Assert(Priv<Label>(g, "_lblUsage").Text == "Applies to 2 keys.", $"Manage Stylegroups says how many keys a group is used by ('{Priv<Label>(g, "_lblUsage").Text}')");
                    Priv<ColorChip>(g, "_chipKey").SetOwn(Color.Orange);
                    g.CommitToResult();
                    f.TakeGroups(g.ResultGroups, g.Changes);
                }
                Assert(style.SelectedItem.Text == "Light (adapted)", "a changed stylegroup: the style is called adapted");
                var groups = Priv<List<KeyGroup>>(f, "_groups").Where(g => g.Name != "mine").ToList();
                f.TakeGroups(groups, new GroupRenames(null, new HashSet<string> { "mine" }));
                style.SelectedIndex = 0;
                f.ApplyForTest();
                Assert(!f.ResultGroups.Any(g => g.Name == "mine"), "back to the current style does not bring back a stylegroup the person deleted");
                Assert(f.ResultGroups.Find(g => g.Name == "vowels").FontName == "Georgia" && Eq(f.ResultGroups.Find(g => g.Name == "vowels").KeyColor, Color.Red), "…the other groups have their own look again");
                Assert(f.GroupChanges.Count == 1 && f.GroupChanges[0].Map("mine") == "", "the deleted group is handed to the caller, so its keys can follow");
            }

            Section("Manage Stylegroups — how many keys a group is used by");
            string Usage(string id, params string[] keys) => GroupEditorForm.UsageText(id, keys);
            Assert(Usage("vowels", "vowels", "x") == "Applies to 1 key." && Usage("vowels", "x") == "No key uses this stylegroup." && Usage("vowels", "vowels", "vowels", "vowels") == "Applies to 3 keys.", "none, one, more");
            Assert(Usage(SettingsManager.StandardGroupName, "x") == Lang.T("group: base hint") && GroupEditorForm.UsageText("vowels", null) == "", "the base explains itself; without the keys nothing is said");
            Assert(GroupNames.Display(new KeyGroup { Name = SettingsManager.StandardGroupName }) == "All keys (base)", "the standard group is shown as 'All keys (base)'");

            Section("Edit Key › Appearance — the stylegroup of the key, then only this key");
            KeyEditorForm Key(string group, List<KeyGroup> groups) => new KeyEditorForm(new KeyProps("a", "a") { GroupName = group }, null, groups: groups, otherKeyGroups: new[] { "vowels", "mine" });
            {
                var own = Groups();
                using var f = Key("vowels", own);
                var btn = Priv<FluentButton>(f, "_btnGroupEdit"); var use = Priv<Label>(f, "_lblGroupUse"); var group = Priv<TouchChoiceButton>(f, "_cmbGroup");
                Assert(Accel.Plain(btn.Text) == "Edit group…" && use.Text == "Applies to 2 keys.", $"a key in a group: the button edits that group, the line counts its keys, this one included ('{btn.Text}', '{use.Text}')");
                group.SelectedIndex = 0;
                Assert(Accel.Plain(btn.Text) == "Stylegroups…" && use.Text == Lang.T("group: key has none"), $"no group: the button opens the list ('{btn.Text}', '{use.Text}')");
                group.SelectedIndex = 1 + own.FindIndex(g => g.Name == "vowels");
                f.LeaveGroupAnswer = (t, m) => true;
                Priv<ColorChip>(f, "_chipKey").OpenPicker(keepOpen: true)?.Close();
                Assert(group.SelectedIndex == 0 && use.Text == Lang.T("group: key has none"), "taken out of its group by a change of colour: the line says it");
                // The stylegroups edited now: the look the key kept is not replaced.
                var changed = Groups(); changed[0].KeyColor = Color.Pink;
                f.TakeGroups(changed, new GroupRenames(null, null));
                Assert(Eq(Priv<ColorChip>(f, "_chipKey").Value, Color.Red), "…and it keeps the look it showed when the stylegroups are edited afterwards");
            }
            {
                var own = Groups();
                using var f = Key("vowels", own);
                var changed = Groups(); changed[1].KeyColor = Color.Orange;
                f.TakeGroups(changed, new GroupRenames(null, null));
                Assert(Eq(Priv<ColorChip>(f, "_chipKey").Value, Color.Orange), "a changed stylegroup shows on the key in the window");
                Assert(Eq(own[1].KeyColor, Color.Red) && f.ResultGroupsChanged && Eq(f.ResultGroups[1].KeyColor, Color.Orange), "…but the keyboard still has its own: Cancel drops the change");
                f.TakeGroups(changed.Where(g => g.Name != "vowels").ToList(), new GroupRenames(null, new HashSet<string> { "vowels" }));
                Assert(Priv<TouchChoiceButton>(f, "_cmbGroup").SelectedIndex == 0 && f.GroupChanges.Count == 1, "the group of the key deleted: the key has no group, and the caller is told");
            }

            T_AppearanceUndo();
        }

        /// <summary>The colour flyout raises ValueChanged; a test sets the value and raises it.</summary>
        private static void RaiseValueChanged(ColorChip chip) =>
            ((EventHandler)typeof(ColorChip).GetField("ValueChanged", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(chip))?.Invoke(chip, EventArgs.Empty);

        private static void T_AppearanceUndo()
        {
            Section("Stylegroups changed from a dialog — one Undo brings back the groups and the group of every key");
            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_look_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            try
            {
                KeyboardForm.WordDatabaseDisabledForTest = true;
                string app = Path.Combine(work, "app"); Directory.CreateDirectory(app);
                UserData.ReadyMadeFolderOverride = app;
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();
                string file = Path.Combine(app, "look.kbl");
                var layout = new GridLayout(1, 2)
                {
                    Cells = { new GridCell(0, 0, new KeyProps("a", "a") { GroupName = "vowels" }), new GridCell(0, 1, new KeyProps("b", "b") { GroupName = "mine" }) },
                    Groups = { new KeyGroup { Name = SettingsManager.StandardGroupName, KeyColor = Color.Navy }, new KeyGroup { Name = "vowels", KeyColor = Color.Red }, new KeyGroup { Name = "mine", KeyColor = Color.Lime } },
                };
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState { WindowWidth = 400, WindowHeight = 200 }, new LayoutMeta(), file);
                var f = new KeyboardForm(file);
                try
                {
                    f.Opacity = 0; f.ShowInTaskbar = false; f.Show(); Application.DoEvents();
                    GridLayout Now() => Priv<GridLayout>(f, "_layout");
                    void Call(string name, params object[] args) => typeof(KeyboardForm).GetMethod(name, Hidden).Invoke(f, args);
                    string KeyGroups() => string.Join(",", Now().Cells.OrderBy(c => c.Col).Select(c => c.Props.GroupName));
                    Assert(KeyGroups() == "vowels,mine", $"the test keyboard ({KeyGroups()})");
                    Call("PushUndo");
                    var changed = Now().Groups.Select(g => g.Clone()).Where(g => g.Name != "mine").ToList();
                    changed.Find(g => g.Name == "vowels").KeyColor = Color.Orange;
                    Call("TakeGroups", changed, new List<GroupRenames> { new GroupRenames(null, new HashSet<string> { "mine" }) });
                    Assert(KeyGroups() == "vowels," && Now().Groups.Count == 2, $"taken over: the keys follow the deleted group ({KeyGroups()})");
                    Call("Undo");
                    Assert(KeyGroups() == "vowels,mine" && Now().Groups.Find(g => g.Name == "vowels").KeyColor.ToArgb() == Color.Red.ToArgb() && Now().Groups.Any(g => g.Name == "mine"),
                        $"one Undo brings everything back ({KeyGroups()})");
                }
                finally { f.Close(); f.Dispose(); }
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
