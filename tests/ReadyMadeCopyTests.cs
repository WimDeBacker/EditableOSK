// ReadyMadeCopyTests.cs — a changed ready-made keyboard becomes the person's own file (todo 11.5, keyboard_storage.md 4.2): the first change
// copies it to the keyboards folder under the same name, with <Info Origin="…">; moving or resizing the window is no change; opening the
// ready-made keyboard again opens the original, and its next change is a new copy under a free name (nothing is overwritten); the layout
// keys find a changed companion next to the copy and the original otherwise.

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_ReadyMadeCopy()
        {
            Section("Ready-made keyboard — the first change makes it your own file (todo 11.5)");

            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_readymade_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            KeyboardForm f = null;
            try
            {
                string app = Path.Combine(work, "app");
                Directory.CreateDirectory(app);
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();
                UserData.ReadyMadeFolderOverride = app;
                KeyboardForm.WordDatabaseDisabledForTest = true;
                string mine = UserData.KeyboardsFolder;

                GridCell First(GridLayout l) => l.Cells.First(c => c.Row == 0 && c.Col == 0);
                string Make(string name, string label)
                {
                    var l = KeyLayout.BuildDefaultQwerty();
                    First(l).Props = new KeyProps(label, label);
                    string path = Path.Combine(app, name);
                    SettingsManager.SaveSettings(l, new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                    return path;
                }
                var fileMeta = new LayoutMeta();
                string LabelInFile(string path) { fileMeta = new LayoutMeta(); return First(SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), fileMeta, path)).Props.Label; }
                string az = Make("Az.kbl", "A"), digits = Make("Cijfers.kbl", "1");
                string azCopy = Path.Combine(mine, "Az.kbl"), digitsCopy = Path.Combine(mine, "Cijfers.kbl");

                // ── The Origin is written and read back; a file without it reads as no copy ──
                var m = new LayoutMeta { Origin = "Az.kbl" };
                string roundTrip = Path.Combine(work, "rt.kbl");
                SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState(), m, roundTrip);
                var back = new LayoutMeta();
                SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), back, roundTrip);
                Assert(back.Origin == "Az.kbl" && File.ReadAllText(roundTrip).Contains("Origin=\"Az.kbl\""), "the origin is written as <Info Origin=\"…\"> and read back");
                LabelInFile(az);
                Assert(fileMeta.Origin == "", "a ready-made keyboard has no origin");
                Assert(UserData.IsReadyMade(az) && !UserData.IsReadyMade(azCopy), "a file in the program's folder is ready-made, one in your folder is not");

                f = new KeyboardForm(az);
                object Call(string method, params object[] args) => typeof(KeyboardForm).GetMethod(method, Hidden).Invoke(f, args);
                string Open() => Priv<string>(f, "_currentFilePath");
                GridLayout OnScreen() => Priv<GridLayout>(f, "_layout");
                var modeType = typeof(KeyboardForm).GetMethod("SetMode", Hidden).GetParameters()[0].ParameterType;
                void Edit(string label)                      // as a change made in Edit mode: select, keep the undo step, change, save
                {
                    Call("SetMode", Enum.Parse(modeType, "Edit"));
                    typeof(KeyboardForm).GetField("_selectedCell", Hidden).SetValue(f, First(OnScreen()));
                    Call("PushUndo");
                    First(OnScreen()).Props = new KeyProps(label, label);
                    Call("AutoSave");
                }

                Assert(Open() == az && !File.Exists(azCopy), "opening a ready-made keyboard makes no copy");
                Priv<WindowState>(f, "_window").WindowWidth += 120; Priv<WindowState>(f, "_window").WindowHeight += 40;
                int widthBefore = Priv<WindowState>(f, "_window").WindowWidth;
                Call("AutoSave");
                var resized = new WindowState();
                SettingsManager.LoadSettings(new VisualTheme(), resized, new LayoutMeta(), SettingsManager.DefaultPath);
                Assert(Open() == az && !File.Exists(azCopy) && resized.WindowWidth == widthBefore, "moving or resizing its window makes no copy either (the size goes to settings.xml)");

                Edit("A2");
                Assert(Open() == azCopy && File.Exists(azCopy), "the first change copies it to your folder, under the same name, and goes on in the copy");
                Assert(LabelInFile(azCopy) == "A2" && fileMeta.Origin == "Az.kbl", "…with the change, and the original named as its origin");
                Assert(LabelInFile(az) == "A", "…and the ready-made keyboard stays as it was");
                Edit("A3");
                var files = Directory.GetFiles(mine, "*.kbl").Select(Path.GetFileName).ToArray();
                Assert(LabelInFile(azCopy) == "A3" && files.Length == 1, $"a next change goes into the same copy (no second file): {string.Join(", ", files)}");

                // ── Opening the ready-made keyboard again opens the original; its next change is a new copy, the first one stays (owner 2026-12-20) ──
                Call("ApplyLoadedSettings", az, false);
                Assert(Open() == az && First(OnScreen()).Props.Label == "A", "opening the ready-made keyboard you changed opens the original");
                Edit("B");
                string azCopy2 = Path.Combine(mine, "Az (2).kbl");
                Assert(Open() == azCopy2 && LabelInFile(azCopy2) == "B" && fileMeta.Origin == "Az.kbl", "its change makes a new copy under a free name, with its origin");
                Assert(LabelInFile(azCopy) == "A3", "…and the first copy is not touched (nothing is ever overwritten)");

                // ── Layout keys: a companion is looked for next to the open file, then in the program's folder ──
                Call("ApplyLoadedSettings", azCopy, false);
                string Resolve(string name) => (string)Call("ResolveLayoutPath", name);
                Assert(string.Equals(Path.GetFullPath(Resolve("Cijfers.kbl")), Path.GetFullPath(digits), StringComparison.OrdinalIgnoreCase),
                    "from your copy, a layout key finds the ready-made companion you did not change");
                Call("ApplyLoadedSettings", digits, true);
                Edit("2");
                Assert(Open() == digitsCopy && LabelInFile(digitsCopy) == "2" && fileMeta.Origin == "Cijfers.kbl", "the companion opened by a layout key is copied at its first change too");
                Call("ApplyLoadedSettings", azCopy, false);
                Assert(Resolve("Cijfers.kbl") == digitsCopy, "…and from then on your copy finds your changed companion");
                Call("ApplyLoadedSettings", digits, false);
                Assert(Open() == digits, "the ready-made companion itself still opens as the original");

                // ── Undo of the change that made the copy: the copy stays your file ──
                Call("ApplyLoadedSettings", Make("Qw.kbl", "Q"), false);
                Edit("Q2");
                Call("Undo");
                string qwCopy = Path.Combine(mine, "Qw.kbl");
                Assert(Open() == qwCopy && LabelInFile(qwCopy) == "Q", "undoing the first change goes on in the copy (it does not go back to the ready-made file)");

                // ── Keyboards from elsewhere are remembered for the list; those of your folder and the program are not ──
                string usb = Path.Combine(work, "usb"); Directory.CreateDirectory(usb);
                string home = Path.Combine(usb, "home.kbl");
                SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState(), new LayoutMeta(), home);
                Call("ApplyLoadedSettings", home, false);
                Assert(UserSettings.RecentKeyboards.Count == 1 && UserSettings.RecentKeyboards[0] == home, "a keyboard opened from another folder is remembered (only that one)");

                // ── An unchanged ready-made keyboard is opened again at the next start, not settings.xml (todo 11.7) ──
                Call("ApplyLoadedSettings", Make("Wi.kbl", "W"), false);
                f.Size = new System.Drawing.Size(777, f.Height);      // as a resize by the person (closing writes the real width)
                Priv<WindowState>(f, "_window").WindowWidth = 777;
                Call("AutoSave");
                var inSettings = new LayoutMeta(); var settingsWindow = new WindowState();
                SettingsManager.LoadSettings(new VisualTheme(), settingsWindow, inSettings, SettingsManager.DefaultPath);
                Assert(inSettings.LastFile == Path.Combine(app, "Wi.kbl") && settingsWindow.WindowWidth == 777,
                    $"settings.xml names the unchanged ready-made keyboard as the last file (and keeps its window size): {inSettings.LastFile}, {settingsWindow.WindowWidth}, open {Open()}");
            }
            finally
            {
                if (f != null) { _ = f.Handle; f.Close(); f.Dispose(); }
                f = null;
            }
            try
            {
                string app = Path.Combine(work, "app");
                f = new KeyboardForm();
                Assert(Priv<string>(f, "_currentFilePath") == Path.Combine(app, "Wi.kbl") && Priv<WindowState>(f, "_window").WindowWidth == 777,
                    "the next start opens that ready-made keyboard, with the window size of settings.xml");
                f.Close(); f.Dispose(); f = null;

                T_MoveOutOfSettings(work, app);
            }
            finally
            {
                if (f != null) { _ = f.Handle; f.Close(); f.Dispose(); }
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

        /// <summary>The one-time move of a keyboard that is only in settings.xml (todo 11.7). Runs inside T_ReadyMadeCopy's folders.</summary>
        private static void T_MoveOutOfSettings(string work, string app)
        {
            Section("Keyboard only in settings.xml — moved to your folder once (todo 11.7)");
            const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
            string Move(string settings) => (string)typeof(KeyboardForm).GetMethod("MoveOutOfSettings", Static).Invoke(null, new object[] { settings });
            GridCell First(GridLayout l) => l.Cells.First(c => c.Row == 0 && c.Col == 0);
            string mine = UserData.KeyboardsFolder;
            foreach (var old in Directory.GetFiles(mine)) File.Delete(old);

            string Write(string path, string label, bool titled, string lastFile = "")
            {
                var l = KeyLayout.BuildDefaultQwerty();
                First(l).Props = new KeyProps(label, label);
                var meta = new LayoutMeta { LastFile = lastFile };
                if (titled) { meta.Titles["en"] = "Mine test"; meta.Titles["nl"] = "Mijn proef"; }
                SettingsManager.SaveSettings(l, new VisualTheme(), new WindowState { WindowWidth = 640 }, meta, path);
                return path;
            }
            var read = new LayoutMeta();
            string Label(string p) { read = new LayoutMeta(); return First(SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), read, p)).Props.Label; }

            string ready = Write(Path.Combine(app, "Mt.kbl"), "M", titled: true);
            string settings = Path.Combine(work, "settings_test.xml");

            Write(settings, "M", titled: true);
            Assert(Move(settings) == ready && Directory.GetFiles(mine, "*.kbl").Length == 0, "an unchanged ready-made keyboard: it is opened again, no file is made");

            Write(settings, "M2", titled: true);
            string copy = Path.Combine(mine, "Mt.kbl");
            Assert(Move(settings) == copy && Label(copy) == "M2" && read.Origin == "Mt.kbl", "a changed ready-made keyboard (known by its titles) becomes its copy, with its origin");
            Label(settings);
            Assert(read.LastFile == copy, "…and settings.xml names it, so the next start opens it");
            Assert(Move(settings) == copy && Directory.GetFiles(mine, "*.kbl").Length == 1, "moving again finds the same file (nothing new is made)");

            Write(settings, "M3", titled: true);
            string second = Path.Combine(mine, "Mt (2).kbl");
            Assert(Move(settings) == second && Label(second) == "M3" && read.Origin == "Mt.kbl" && Label(copy) == "M2",
                "a different file of that name is already there: it is kept, and the keyboard becomes another copy under a free name");

            Write(settings, "K", titled: false);
            string plain = Path.Combine(mine, "keyboard.kbl");
            Assert(Move(settings) == plain && Label(plain) == "K" && read.Origin == "", "a keyboard that is no ready-made one is saved as keyboard.kbl");

            File.WriteAllText(settings, "<not a keyboard");
            Assert(Move(settings) == null, "a settings.xml that cannot be read is left alone");
        }
    }
}
