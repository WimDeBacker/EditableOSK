// DialogOwnerTests.cs — todo Priority 0: a window the keyboard opens without an owner opens BEHIND the always-on-top keyboard (which never
// becomes the active window) and cannot be used. The guards of the dialogs cannot show it (their windows are invisible), so this test reads
// the source: every file dialog, message box and dialog of the program is opened with an owner.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_DialogOwners()
        {
            Section("Windows opened by the keyboard always have an owner (they would open behind the keyboard otherwise)");

            string dir = AppDomain.CurrentDomain.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, "OnScreenKeyboard.csproj"))) dir = Path.GetDirectoryName(dir.TrimEnd('\\'));
            if (dir == null) { Assert(true, "owners: the source is not next to the test binary (an installed copy): not checked"); return; }

            var bad = new List<string>();
            int shown = 0;
            // The program's own source is under src\ (the tests are in tests\, the one-off tools in tools\).
            foreach (string file in Directory.GetFiles(Path.Combine(dir, "src"), "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                // The gallery opens windows that nobody uses.
                if (name == "DevGallery.cs") continue;
                string text = File.ReadAllText(file);

                foreach (Match m in Regex.Matches(text, @"\.ShowDialog\(\s*\)"))
                    bad.Add($"{name}: ShowDialog() without an owner (line {LineOf(text, m.Index)})");
                shown += Regex.Matches(text, @"\.ShowDialog\(").Count;

                foreach (Match m in Regex.Matches(text, @"MessageBox\.Show\(\s*([^,)]*)"))
                {
                    string first = m.Groups[1].Value.Trim();
                    shown++;
                    if (!(first == "this" || first.StartsWith("DialogOwner(") || first.EndsWith("owner", StringComparison.OrdinalIgnoreCase)))
                        bad.Add($"{name}: MessageBox.Show without an owner (line {LineOf(text, m.Index)}: '{first}')");
                }

                foreach (Match m in Regex.Matches(text, @"TouchMessage\.(Confirm|Info)\(\s*([^,)]*)"))
                {
                    string first = m.Groups[2].Value.Trim();
                    shown++;
                    if (!(first == "this" || first.EndsWith("owner", StringComparison.OrdinalIgnoreCase)))
                        bad.Add($"{name}: TouchMessage.{m.Groups[1].Value} without an owner (line {LineOf(text, m.Index)}: '{first}')");
                }
            }
            Assert(shown > 20, $"owners: the source was read ({shown} places that open a window)");
            Assert(bad.Count == 0, "owners: every file dialog, message box and dialog is opened with an owner" + (bad.Count == 0 ? "" : " — " + string.Join("; ", bad)));
        }

        private static void T_DialogZOrderWatch()
        {
            Section("A dialog that ends up behind its owner is raised again");

            using var owner = new System.Windows.Forms.Form { TopMost = true, ShowInTaskbar = false, Opacity = 0.01, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Size = new System.Drawing.Size(80, 80), Location = new System.Drawing.Point(0, 0) };
            using var dlg   = new System.Windows.Forms.Form { TopMost = true, ShowInTaskbar = false, Opacity = 0.01, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Size = new System.Drawing.Size(80, 80), Location = new System.Drawing.Point(0, 0) };
            owner.Show();
            dlg.Show();
            dlg.BringToFront();
            Assert(!FluentDialogBase.IsBehindOwner(dlg), "z-order: a freshly shown dialog is in front of its owner");

            // Raise the owner above the dialog, as whatever intermittently does it in practice.
            SetWindowPosForTest(owner.Handle);
            Assert(FluentDialogBase.IsBehindOwner(dlg), "z-order: the raised owner is detected above the dialog");
            Assert(FluentDialogBase.EnsureInFront(dlg), "z-order: EnsureInFront reports that it had to raise the dialog");
            Assert(!FluentDialogBase.IsBehindOwner(dlg), "z-order: the dialog is in front of its owner again");
            Assert(!FluentDialogBase.EnsureInFront(dlg), "z-order: nothing is done when the dialog is already in front");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        private static void SetWindowPosForTest(IntPtr h) => SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);

        private static int LineOf(string text, int index) => text.Take(index).Count(c => c == '\n') + 1;
    }
}
