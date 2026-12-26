// PersonalSettingsTests.cs — the person's settings (todo P12, notes two_windows.md part S): kept in user.xml, the same for every keyboard,
// taken once from the keyboard of an earlier version, never written into a keyboard file, so a change never copies a ready-made keyboard;
// the person's corner labels and transparency go before the keyboard's.

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_PersonalSettings()
        {
            Section("Personal settings — the same for every keyboard, in user.xml (todo P12)");

            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_personal_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            KeyboardForm f = null;
            void Fresh(string name) { UserData.DirectoryOverride = Path.Combine(work, name); UserSettings.Reset(); }
            try
            {
                KeyboardForm.WordDatabaseDisabledForTest = true;

                // ── Storage ──
                Fresh("store");
                var d = UserSettings.Personal;
                Assert(!UserSettings.HasPersonal && d.StickyModifiers && !d.HoldToEdit && d.SlowKeysMs == 0 && d.DwellMs == 0 && d.ShowTimingAnimation
                       && d.AlwaysOnTop && !d.HideTitlebar && d.WordLearningEnabled && d.CornerLabels == null && d.Opacity == null,
                    "nothing stored yet: the defaults of today, and \"as the keyboard\" for the corner labels and the transparency");
                var p = new PersonalSettings { StickyModifiers = false, HoldToEdit = true, DwellMs = 900, ShowTimingAnimation = false, AlwaysOnTop = false,
                                               HideTitlebar = true, WordLearningEnabled = false, CornerLabels = false, Opacity = 0.7 };
                UserSettings.SetPersonal(p);
                UserSettings.Reset();
                var r = UserSettings.Personal;
                Assert(UserSettings.HasPersonal && r.SameAs(p), "stored in user.xml and read back as they were");
                Assert(File.ReadAllText(UserData.FileFor("user.xml")).Contains("<Personal "), "user.xml has a <Personal> element");
                var copy = UserSettings.Personal; copy.DwellMs = 3000;
                Assert(UserSettings.Personal.DwellMs == 900, "Personal gives a copy: changing it changes nothing until SetPersonal");
                Assert(r.CornerLabelsFor(true) == false && new PersonalSettings().CornerLabelsFor(false) == false && new PersonalSettings { CornerLabels = true }.CornerLabelsFor(false),
                    "corner labels: the person's value goes first, the keyboard's counts without one");
                Assert(Math.Abs(r.OpacityFor(1.0) - 0.7) < 1e-9 && Math.Abs(new PersonalSettings().OpacityFor(0.85) - 0.85) < 1e-9,
                    "transparency: the person's value goes first, the keyboard's counts without one");

                // ── The one-time take-over ──
                Fresh("takeover");
                Assert(UserSettings.TakeOverPersonal(new LayoutMeta { StickyModifiers = false, SlowKeysMs = 400, WordLearningEnabled = false }, new WindowState { HideTitlebar = true }),
                    "the first time, the values of the open keyboard are taken");
                var t = UserSettings.Personal;
                Assert(!t.StickyModifiers && t.SlowKeysMs == 400 && !t.WordLearningEnabled && t.HideTitlebar && t.CornerLabels == null && t.Opacity == null,
                    "…the person-only ones; the corner labels and the transparency stay the keyboard's");
                Assert(!UserSettings.TakeOverPersonal(new LayoutMeta { StickyModifiers = true }, new WindowState()) && !UserSettings.Personal.StickyModifiers,
                    "a second time nothing is taken");

                // ── At the start of the new version: settings.xml of an earlier version gives the person's settings ──
                string app = Path.Combine(work, "app");
                Directory.CreateDirectory(app);
                UserData.ReadyMadeFolderOverride = app;
                Fresh("start");
                string Old(string path, string attrs)
                {
                    SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState(), new LayoutMeta { LastFile = path }, path);
                    File.WriteAllText(path, File.ReadAllText(path).Replace("<Layout ", "<Layout " + attrs + " "));
                    return path;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsManager.DefaultPath));
                Old(SettingsManager.DefaultPath, "StickyModifiers=\"0\" DwellMs=\"1200\" HideTitlebar=\"1\" AlwaysOnTop=\"0\"");
                f = new KeyboardForm();
                var s = UserSettings.Personal;
                Assert(UserSettings.HasPersonal && !s.StickyModifiers && s.DwellMs == 1200 && s.HideTitlebar && !s.AlwaysOnTop,
                    "the first start takes the person's settings from settings.xml");
                Assert(Priv<PersonalSettings>(f, "_personal").SameAs(s), "…and the keyboard uses them at once");
                f.Close(); f.Dispose(); f = null;

                // ── The same on every keyboard; a change never copies a ready-made keyboard ──
                Fresh("switch");
                string az = Old(Path.Combine(app, "Az.kbl"), "StickyModifiers=\"1\" DwellMs=\"0\"");
                string bz = Old(Path.Combine(app, "Bz.kbl"), "StickyModifiers=\"1\" SlowKeysMs=\"700\"");
                f = new KeyboardForm(az);
                UserSettings.SetPersonal(new PersonalSettings { StickyModifiers = false, DwellMs = 1000, Opacity = 0.6 });
                typeof(KeyboardForm).GetMethod("RefreshPersonal", Hidden).Invoke(f, null);
                typeof(KeyboardForm).GetMethod("AutoSave", Hidden).Invoke(f, null);
                Assert(!Directory.Exists(UserData.KeyboardsFolder) || !Directory.GetFiles(UserData.KeyboardsFolder, "*.kbl").Any(),
                    "a change of the person's settings on a ready-made keyboard makes no copy");
                using (var dlg = new PersonalSettingsForm(Priv<PersonalSettings>(f, "_personal"), Priv<LayoutMeta>(f, "_meta"), 1.0, FakeBackend()))
                {
                    bool undo = Priv<ToolbarButton>(f, "_btnUndo").Enabled;
                    Priv<TouchCheckBox>(dlg, "_chkHideTitlebar").Checked = true;
                    dlg.ApplyForTest();
                    typeof(KeyboardForm).GetMethod("ApplyPersonal", Hidden).Invoke(f, new object[] { dlg });
                    Assert(UserSettings.Personal.HideTitlebar && f.FormBorderStyle == System.Windows.Forms.FormBorderStyle.None, "Apply in Personal settings is stored and shows at once");
                    Assert(Priv<string>(f, "_currentFilePath") == az && (!Directory.Exists(UserData.KeyboardsFolder) || !Directory.GetFiles(UserData.KeyboardsFolder, "*.kbl").Any())
                           && !undo && !Priv<ToolbarButton>(f, "_btnUndo").Enabled, "…makes no copy of the ready-made keyboard and is no step of Undo");
                }
                typeof(KeyboardForm).GetMethod("ApplyLoadedSettings", Hidden).Invoke(f, new object[] { bz, true });     // as a layout key
                var after = Priv<PersonalSettings>(f, "_personal");
                Assert(Priv<string>(f, "_currentFilePath") == bz && !after.StickyModifiers && after.DwellMs == 1000 && after.SlowKeysMs == 0,
                    "another keyboard (also one of an earlier version that carries other values) keeps the person's settings");
                Assert(Math.Abs(f.Opacity - 0.6) < 0.01, "the person's transparency goes before the keyboard's");
                string written = File.ReadAllText(SettingsManager.DefaultPath);
                Assert(!written.Contains("StickyModifiers=") && !written.Contains("DwellMs="), "settings.xml no longer holds the person's settings");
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
    }
}
