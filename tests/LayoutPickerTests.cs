// LayoutPickerTests.cs — "Open a keyboard": the ready-made layouts with a title and a description per language (todo Priority 5, step 5.8, done
// first because the layouts live in Program Files, where nobody looks).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_LayoutPicker()
        {
            Section("Open a keyboard — the ready-made layouts with title and description");

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string file in new[] { "azerty.kbl", "azertycolor.kbl", "qwerty.kbl", "azerty_fr.kbl", "qwerty_it.kbl", "qwerty_es.kbl", "math.kbl", "Scanning.kbl", "ScanningCijfers.kbl" })
            {
                var info = SettingsManager.ReadInfo(Path.Combine(baseDir, file));
                Assert(info != null, $"{file}: its info can be read");
                if (info == null) continue;
                var (titles, descriptions, language) = info.Value;
                Assert(titles.ContainsKey("nl") && titles.ContainsKey("en") && descriptions.ContainsKey("nl") && descriptions.ContainsKey("en"),
                    $"{file}: a title and a description in Dutch and in English");
                Assert(descriptions["nl"].Length > 20 && descriptions["en"].Length > 20 && descriptions.Values.All(d => d.Length <= 160), $"{file}: descriptions are one or two lines (20–160 characters)");
                Assert(new[] { "fr", "it", "es" }.All(l => titles.ContainsKey(l) && descriptions.ContainsKey(l)), $"{file}: a title and a description in French, Italian and Spanish too");
                Assert(language.Length > 0, $"{file}: it names the language of the keyboard");
            }
            Assert(SettingsManager.ReadInfo(Path.Combine(baseDir, "does not exist.kbl")) == null, "a file that cannot be read gives no info (no exception)");

            // The list: in the language of the screens, sorted by title.
            var nl = LayoutInfo.FromFolder(baseDir, "nl");
            var en = LayoutInfo.FromFolder(baseDir, "en");
            Assert(nl.Count >= 4 && en.Count == nl.Count, $"the folder of the program lists its layouts ({nl.Count})");
            Assert(nl.Any(i => i.Title == "Wiskunde") && en.Any(i => i.Title == "Mathematics"), "titles follow the language of the screens (Wiskunde / Mathematics)");
            Assert(nl.Select(i => i.Title).SequenceEqual(nl.Select(i => i.Title).OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)), "the list is sorted by title");
            Assert(LayoutInfo.FromFolder(baseDir, "fr").First(i => Path.GetFileName(i.Path) == "math.kbl").Title == "Mathématiques" &&
                   LayoutInfo.FromFolder(baseDir, "es").First(i => Path.GetFileName(i.Path) == "math.kbl").Title == "Matemáticas", "French and Spanish titles follow the language of the screens");
            Assert(LayoutInfo.FromFolder(baseDir, "de").First(i => Path.GetFileName(i.Path) == "math.kbl").Title == "Wiskunde",
                "a language the layout has no title in: the language of the keyboard itself (Dutch), then English");

            // A layout without info is listed under its file name; the info of a saved layout survives a save and a load.
            string dir = Path.Combine(Path.GetTempPath(), "osk_lp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var layout = new GridLayout(1, 1) { Cells = { new GridCell(0, 0, new KeyProps("a", "a")) }, Groups = { new KeyGroup { Name = "standard" } } };
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), new LayoutMeta(), Path.Combine(dir, "zonder titel.kbl"));
                var meta = new LayoutMeta { Language = "nl" };
                meta.Titles["nl"] = "Mijn toetsenbord"; meta.Descriptions["nl"] = "Een proef.";
                SettingsManager.SaveSettings(layout, new VisualTheme(), new WindowState(), meta, Path.Combine(dir, "mijn.kbl"));
                var list = LayoutInfo.FromFolder(dir, "en");
                Assert(list.Count == 2 && list.Any(i => i.Title == "zonder titel" && i.Description == "") && list.Any(i => i.Title == "Mijn toetsenbord" && i.Description == "Een proef."),
                    "a layout without a title is listed by its file name; one with a title by that title (the language of the keyboard when the screens' language has none)");
                var back = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), back, Path.Combine(dir, "mijn.kbl"));
                Assert(back.Titles["nl"] == "Mijn toetsenbord" && back.Descriptions["nl"] == "Een proef.", "title and description survive a save and a load");
                Assert(!File.ReadAllText(Path.Combine(dir, "zonder titel.kbl")).Contains("<Info"), "a layout without titles is written without an Info element");
            }
            finally { try { Directory.Delete(dir, true); } catch { } }

            // The dialog.
            var items = new List<LayoutInfo>
            {
                new LayoutInfo { Path = @"C:\x\a.kbl", Title = "A", Description = "Eerste." },
                new LayoutInfo { Path = @"C:\x\b.kbl", Title = "B", Description = "Tweede." },
            };
            using (var d = new LayoutPickerDialog(items))
            {
                var list = Priv<TouchList>(d, "_list");
                var desc = Priv<System.Windows.Forms.Label>(d, "_description");
                Assert(list.Items.Count == 2 && list.SelectedIndex == 0 && desc.Text == "Eerste.", "the dialog lists the layouts, the first is selected and its description is shown");
                list.SelectedIndex = 1;
                Assert(desc.Text == "Tweede.", "another row: its description");
                typeof(LayoutPickerDialog).GetMethod("Choose", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(d, null);
                Assert(d.ChosenPath == @"C:\x\b.kbl" && !d.BrowseRequested && d.DialogResult == System.Windows.Forms.DialogResult.OK, "Open gives the file of the chosen row");
            }
            using (var d = new LayoutPickerDialog(items))
            {
                var browse = UiGuard.All(d).OfType<FluentButton>().First(b => b.Text == Lang.T("layouts: other"));
                browse.GetType().GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(browse, new object[] { EventArgs.Empty });
                Assert(d.BrowseRequested && d.ChosenPath == null && d.DialogResult == System.Windows.Forms.DialogResult.OK, "'Other file…' asks the caller for the ordinary file dialog");
            }
            using (var d = new LayoutPickerDialog(new List<LayoutInfo>()))
            {
                var open = UiGuard.All(d).OfType<FluentButton>().First(b => b.Text == Lang.T("layouts: open"));
                Assert(!open.Enabled && Priv<TouchList>(d, "_list").EmptyText == Lang.T("layouts: none"), "no layouts: Open is off and the list says so");
                Assert(Priv<TouchList>(d, "_mine").EmptyText == Lang.T("layouts: mine none"), "…and My keyboards says what will come there");
            }

            T_LayoutPickerTwoParts();
        }

        /// <summary>Open a keyboard in two parts (todo 11.6): My keyboards (the folder, a changed copy marked, files from elsewhere), ready-made ones.</summary>
        private static void T_LayoutPickerTwoParts()
        {
            Section("Open a keyboard — My keyboards and Ready-made keyboards, Back to the original (todo 11.6)");

            string work = Path.Combine(Path.GetTempPath(), "osk_lp2_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride;
            try
            {
                string app = Path.Combine(work, "app"), mine = Path.Combine(work, "mine"), usb = Path.Combine(work, "usb");
                foreach (var d in new[] { app, mine, usb }) Directory.CreateDirectory(d);
                string Make(string folder, string file, string title, string origin = "")
                {
                    var meta = new LayoutMeta { Language = "en", Origin = origin };
                    if (title != null) meta.Titles["en"] = title;
                    string p = Path.Combine(folder, file);
                    SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState(), meta, p);
                    return p;
                }
                Make(app, "azerty.kbl", "AZERTY"); Make(app, "math.kbl", "Mathematics"); Make(app, "Scanning.kbl", "Scanning");
                string copy = Make(mine, "Scanning.kbl", "Scanning", origin: "Scanning.kbl");
                string own  = Make(mine, "klas.kbl", "Class 3B");
                string gone = Make(mine, "math.kbl", "My maths", origin: "nothing.kbl");      // an origin that is not in the program: no copy
                string home = Make(usb, "home.kbl", "Home"), home2 = Make(usb, "home2.kbl", "Home 2");
                var recent = new[] { home2, Path.Combine(usb, "deleted.kbl"), copy, Path.Combine(app, "azerty.kbl"), home };

                var (m, r) = LayoutInfo.ForPicker(mine, recent, app, "en");
                Assert(m.Select(i => i.Title).SequenceEqual(new[] { "Class 3B", "My maths", string.Format(Lang.T("layouts: changed"), "Scanning"), "Home 2", "Home" }),
                    "My keyboards: the folder by title (a changed copy marked), then the keyboards from elsewhere, newest first: " + string.Join(" | ", m.Select(i => i.Title)));
                Assert(m.Single(i => i.Path == copy).OriginalPath == Path.Combine(app, "Scanning.kbl") && m.Single(i => i.Path == own).OriginalPath == null
                       && m.Single(i => i.Path == gone).OriginalPath == null, "only a file whose origin is a ready-made keyboard of the program is a changed copy");
                Assert(m.Count(i => i.Place == LayoutPlace.Elsewhere) == 2, "a file from elsewhere that is gone, and a file of the program or of your folder, are not listed again from the recent list");
                Assert(r.Select(i => i.Title).SequenceEqual(new[] { "AZERTY", "Mathematics", "Scanning" }), "Ready-made: always all of them, also those you have a changed copy of");
                var (m0, r0) = LayoutInfo.ForPicker(Path.Combine(work, "not made yet"), null, app, "en");
                Assert(m0.Count == 0 && r0.Count == 3, "no folder of your own yet: My keyboards is empty, all ready-made keyboards are listed");

                // Two changed copies of one ready-made keyboard: the file name tells them apart.
                string copy2 = Make(mine, "Scanning (2).kbl", "Scanning", origin: "Scanning.kbl");
                var (m2, _) = LayoutInfo.ForPicker(mine, null, app, "en");
                string changed = string.Format(Lang.T("layouts: changed"), "Scanning");
                Assert(m2.Single(i => i.Path == copy).Title == changed + " – Scanning" && m2.Single(i => i.Path == copy2).Title == changed + " – Scanning (2)",
                    "two keyboards of the same title get their file name added: " + string.Join(" | ", m2.Select(i => i.Title)));
                Assert(m2.Single(i => i.Path == own).Title == "Class 3B", "…a title of its own stays as it is");
                File.Delete(copy2);

                // ── The dialog: one choice across both lists ──
                using (var d = new LayoutPickerDialog(m, r, own))
                {
                    var lm = Priv<TouchList>(d, "_mine"); var lr = Priv<TouchList>(d, "_list");
                    Assert(lm.SelectedIndex == 0 && lr.SelectedIndex == -1, "the open keyboard is selected");
                    Assert(!UiGuard.All(d).OfType<FluentButton>().Any(b => b.Text.Replace("&", "").StartsWith("Back to") || b.Text.Replace("&", "").StartsWith("Terug naar")),
                        "there is no Back to the original: the ready-made keyboard stays in its list");
                    lr.SelectedIndex = 2;
                    Assert(lm.SelectedIndex == -1, "choosing a ready-made keyboard clears the choice in My keyboards");
                    lm.SelectedIndex = 2;
                    Assert(lr.SelectedIndex == -1 && Priv<System.Windows.Forms.Label>(d, "_description").Text.StartsWith(Lang.T("layouts: changed hint")),
                        "a changed copy: the text below says so");
                    lm.SelectedIndex = 4;
                    Assert(Priv<System.Windows.Forms.Label>(d, "_description").Text.Contains(string.Format(Lang.T("layouts: elsewhere"), "usb")), "a keyboard from elsewhere: the text names its folder");
                    lr.SelectedIndex = 2;
                    typeof(LayoutPickerDialog).GetMethod("Choose", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(d, null);
                    Assert(d.ChosenPath == Path.Combine(app, "Scanning.kbl"), "the ready-made keyboard you have a copy of opens as the original");
                }
                using (var d = new LayoutPickerDialog(new List<LayoutInfo>(), r))
                    Assert(Priv<TouchList>(d, "_list").SelectedIndex == 0, "nothing of your own: the first ready-made keyboard is selected");

                // ── The recent list in user.xml ──
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();

                // ── A layout key: what it stores for the chosen keyboard always leads back to that keyboard ──
                UserData.ReadyMadeFolderOverride = app;
                string myDir = UserData.EnsureKeyboardsFolder();
                string mineScan = Make(myDir, "Scanning.kbl", "Scanning", origin: "Scanning.kbl"), mineKlas = Make(myDir, "klas.kbl", "Class 3B");
                string dev = Make(Directory.CreateDirectory(myDir + "-Dev").FullName, "x.kbl", "X");
                string appAz = Path.Combine(app, "azerty.kbl"), appScan = Path.Combine(app, "Scanning.kbl");
                void Link(string file, string dir, string expected, string what)
                {
                    string link = UserData.LayoutLinkTo(file, dir);
                    Assert(link == expected && UserData.ResolveLayoutLink(link, dir) == file, $"layout key, {what}: {link}");
                }
                Link(appAz, myDir, "azerty.kbl", "a ready-made keyboard from a keyboard of your own: its name");
                Link(appAz, app, "azerty.kbl", "a ready-made keyboard from a ready-made one: its name");
                Link(appAz, null, "azerty.kbl", "a ready-made keyboard from a keyboard without a file: its name");
                Link(appScan, myDir, appScan, "the original of a keyboard you have a copy of: its full path, not your copy");
                Link(appScan, app, appScan, "…also from a ready-made keyboard, which moves to your folder with this change");
                Link(mineScan, myDir, "Scanning.kbl", "your changed copy from a keyboard next to it: its name");
                Link(mineKlas, app, mineKlas, "a keyboard of your own from a ready-made one: its full path");
                Link(home, myDir, home, "a keyboard from elsewhere: its full path");
                Link(dev, myDir, dev, "a folder whose name only begins the same: its full path");
                Assert(UserSettings.RecentKeyboards.Count == 0, "no keyboards from elsewhere at first");
                for (int i = 0; i < UserSettings.RecentMax + 3; i++) UserSettings.AddRecentKeyboard(Path.Combine(usb, $"k{i}.kbl"));
                UserSettings.AddRecentKeyboard(Path.Combine(usb, "k5.kbl"));
                UserSettings.Reset();
                var list = UserSettings.RecentKeyboards;
                Assert(list.Count == UserSettings.RecentMax && list[0] == Path.Combine(usb, "k5.kbl") && list[1] == Path.Combine(usb, $"k{UserSettings.RecentMax + 2}.kbl")
                       && list.Count(p => p.EndsWith("k5.kbl")) == 1, "at most ten, newest first, each once, kept in user.xml");
            }
            finally
            {
                UserData.DirectoryOverride = savedData; UserData.ReadyMadeFolderOverride = savedReady; UserSettings.Reset();
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
}
