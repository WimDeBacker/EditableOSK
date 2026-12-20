// KeyboardsFolderTests.cs — the folder for the person's own keyboards (todo 11.4): Documents\EditableOSK for the installed program, offered by the
// wizard and Save As, and listed by Open a keyboard.

using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_KeyboardsFolder()
        {
            Section("Keyboards folder — Documents\\EditableOSK for your own keyboards (todo 11.4)");

            string savedData = UserData.DirectoryOverride;
            string work = Path.Combine(Path.GetTempPath(), "osk_kbfolder_" + Guid.NewGuid().ToString("N"));
            try
            {
                UserData.DirectoryOverride = work;
                string folder = UserData.KeyboardsFolder;
                Assert(folder == Path.Combine(work, "Keyboards"), "a test run keeps its keyboards inside its own data folder (never in the real Documents)");
                Assert(!Directory.Exists(folder), "the folder is not made before it is needed");
                Assert(UserData.EnsureKeyboardsFolder() == folder && Directory.Exists(folder), "EnsureKeyboardsFolder makes it and gives its path");

                // The rule without the test override: the installed program uses Documents\EditableOSK, a test version Documents\EditableOSK-Dev.
                UserData.DirectoryOverride = null;
                string real = UserData.KeyboardsFolder;
                Assert(Path.GetDirectoryName(real) == UserData.DocumentsFolder && Path.GetFileName(real) == (UserData.UsesStandardFolder ? "EditableOSK" : "EditableOSK-Dev"),
                    $"without the test folder: in Documents, EditableOSK for the installed program, EditableOSK-Dev for a test version ({real})");
                UserData.DirectoryOverride = work;

                // ── The wizard offers it, and makes it when the keyboard is created ──
                Directory.Delete(folder, true);
                using (var w = Wizard())
                {
                    Assert(Priv<System.Windows.Forms.TextBox>(w, "_txtFolder").Text == folder, "the wizard offers the keyboards folder");
                    w.ConfirmReplace = n => true;
                    WizSet(w, "_txtFileName", "mijn");
                    WizCall<object>(w, "TryCreate");
                    Assert(w.CreatedFilePath == Path.Combine(folder, "mijn.kbl") && File.Exists(w.CreatedFilePath), "creating a keyboard there makes the folder first (it did not exist yet)");
                }

                // ── Edit Keyboard › General: no folder buttons (owner 2026-12-20: Open a keyboard lists the folder; the settings folder holds
                //    nothing a person opens by hand) ──
                foreach (string name in new[] { "_btnOpenFolder", "_btnOpenDataFolder", "_btnSaveFile" })
                    Assert(typeof(KeyboardEditorForm).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance) == null, $"Edit Keyboard has no {name}");
            }
            finally
            {
                UserData.DirectoryOverride = savedData;
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
}
