// LayoutLaunchTests.cs — opening a .kbl by double-click (todo Priority 5): reading the file from the command line and handing it
// to a keyboard that is already running.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_LayoutLaunch()
        {
            Section("Open a .kbl layout — command line and hand-over to a running keyboard");

            string dir = Path.Combine(Path.GetTempPath(), "osk layout launch " + Guid.NewGuid().ToString("N"));   // a folder with spaces
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "mijn toetsenbord.kbl");
            File.WriteAllText(file, "<x/>");
            try
            {
                Assert(LayoutLaunch.FindLayoutArgument(new[] { file }, dir) == file, "an absolute path with spaces is found");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "\"" + file + "\"" }, dir) == file, "a path in quotes is found");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "mijn toetsenbord.kbl" }, dir) == file, "a relative path is made absolute against the current folder");
                Assert(LayoutLaunch.FindLayoutArgument(new string[0], dir) == null, "no argument: nothing to open");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "--test" }, dir) == null, "an option is not a file");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "--gallery", file }, dir) == file, "an option is skipped, the file after it is taken");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { Path.Combine(dir, "bestaat niet.kbl") }, dir) == null, "a file that does not exist is ignored");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "a<b|c.kbl" }, dir) == null, "an invalid file name does not throw");
                Assert(LayoutLaunch.FindLayoutArgument(new[] { "", "  ", file }, dir) == file, "empty arguments are skipped");

                Assert(LayoutLaunch.IsAcceptable(file), "an existing absolute .kbl file is acceptable");
                Assert(LayoutLaunch.IsAcceptable(file.ToUpperInvariant().Replace(dir.ToUpperInvariant(), dir)), "the extension is matched without regard to case");
                string txt = Path.Combine(dir, "x.txt"); File.WriteAllText(txt, "x");
                Assert(!LayoutLaunch.IsAcceptable(txt), "another file type is refused");
                Assert(!LayoutLaunch.IsAcceptable("mijn toetsenbord.kbl"), "a relative path is refused");
                Assert(!LayoutLaunch.IsAcceptable(null) && !LayoutLaunch.IsAcceptable(""), "nothing is refused");
                Assert(!LayoutLaunch.IsAcceptable(Path.Combine(dir, "weg.kbl")), "a missing file is refused");

                // Hand-over through the pipe, on a name of its own so a keyboard that happens to run does not take part.
                string suffix = "." + Guid.NewGuid().ToString("N");
                Assert(!LayoutLaunch.TrySendToRunning(file, 100, suffix), "no running keyboard: the hand-over fails, the caller starts its own");

                string got = null; var received = new ManualResetEventSlim(false);
                var listener = LayoutLaunch.Listen(p => { got = p; received.Set(); }, suffix);
                Assert(LayoutLaunch.TrySendToRunning(file, 3000, suffix), "a running keyboard takes the file");
                Assert(received.Wait(3000) && got == file, "the keyboard receives exactly that path");

                got = null; received.Reset();
                LayoutLaunch.TrySendToRunning(txt, 3000, suffix);
                Assert(!received.Wait(400) && got == null, "a path that is not a .kbl file is not passed on");

                received.Reset();
                Assert(LayoutLaunch.TrySendToRunning(file, 3000, suffix) && received.Wait(3000) && got == file, "a second file is taken as well");

                var second = LayoutLaunch.Listen(p => { }, suffix);
                Assert(second.Join(2000), "a second listener on the same name gives up quietly");
                Assert(listener.IsAlive, "the first listener keeps running");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            OpenedLayoutHasItsOwnUndo();
        }

        // A keyboard window (never shown) edits keyboard A and then opens B: the undo steps of A must not be applied to B, because
        // every undo is saved into the open file.
        private static void OpenedLayoutHasItsOwnUndo()
        {
            Section("Open a .kbl layout — the undo steps do not follow to the other keyboard");

            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_open_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            KeyboardForm f = null;
            try
            {
                Directory.CreateDirectory(work);
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();
                KeyboardForm.WordDatabaseDisabledForTest = true;

                GridCell First(GridLayout l) => l.Cells.First(c => c.Row == 0 && c.Col == 0);
                string Make(string name)
                {
                    var l = KeyLayout.BuildDefaultQwerty();
                    First(l).Props = new KeyProps(name, name);
                    string path = Path.Combine(work, name + ".kbl");
                    SettingsManager.SaveSettings(l, new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                    return path;
                }
                string LabelInFile(string path) => First(SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), path)).Props.Label;
                string a = Make("A"), b = Make("B");

                f = new KeyboardForm(a);
                object Call(string method, params object[] args) => typeof(KeyboardForm).GetMethod(method, Hidden).Invoke(f, args);
                var modeType = typeof(KeyboardForm).GetMethod("SetMode", Hidden).GetParameters()[0].ParameterType;
                string ModeNow() => typeof(KeyboardForm).GetField("_mode", Hidden).GetValue(f).ToString();
                GridCell Selected() => Priv<GridCell>(f, "_selectedCell");
                GridLayout OnScreen() => Priv<GridLayout>(f, "_layout");
                bool CanUndo() => Priv<ToolbarButton>(f, "_btnUndo").Enabled;
                bool CanRedo() => Priv<ToolbarButton>(f, "_btnRedo").Enabled;
                void Edit(string label)                      // as a change made in Edit mode: select, keep the undo step, change, save
                {
                    Call("SetMode", Enum.Parse(modeType, "Edit"));
                    typeof(KeyboardForm).GetField("_selectedCell", Hidden).SetValue(f, First(OnScreen()));
                    Call("PushUndo");
                    First(OnScreen()).Props = new KeyProps(label, label);
                    Call("AutoSave");
                }

                // A double-click on B while A is being edited.
                Edit("A2");
                Assert(CanUndo() && LabelInFile(a) == "A2", "keyboard A is edited, with a step to undo");
                Call("OpenLayoutFromOutside", b);
                Assert(ModeNow() == "Normal" && Selected() == null, "a double-clicked file: Edit mode is left and no key stays selected");
                Assert(!CanUndo() && !CanRedo(), "…and there is nothing to undo or redo");
                Call("Undo");
                Assert(First(OnScreen()).Props.Label == "B" && LabelInFile(b) == "B" && LabelInFile(a) == "A2", "…Undo leaves B and its file as they are");

                // Load (the toolbar button, the list of keyboards and the Edit Keyboard window all end here): Edit mode stays.
                Edit("B2"); Edit("B3");
                Call("Undo");
                Assert(CanUndo() && CanRedo(), "keyboard B is edited, with steps to undo and redo");
                typeof(KeyboardForm).GetField("_selectedCell", Hidden).SetValue(f, First(OnScreen()));
                Call("ApplyLoadedSettings", a, false);
                Assert(ModeNow() == "Edit" && Selected() == null, "Load while editing: Edit mode stays, no key stays selected");
                Assert(!CanUndo() && !CanRedo(), "…and the steps of the previous keyboard are gone");
                Call("Undo"); Call("Redo");
                Assert(First(OnScreen()).Props.Label == "A2" && LabelInFile(a) == "A2" && LabelInFile(b) == "B2", "…Undo and Redo leave both files as they are");
            }
            finally
            {
                if (f != null) { _ = f.Handle; f.Close(); f.Dispose(); }      // with a handle, Close runs the window's own clean-up
                SendKeysHelper.SetUiControl(null);
                KeyboardForm.WordDatabaseDisabledForTest = false;
                GroupNames.KeyboardLanguage = savedLanguageOf;
                ToolbarButton.IsLightTheme = savedLight;
                UserData.DirectoryOverride = savedData; UserSettings.Reset();
                Lang.Load(savedLang);
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
}
