// StartWithWindowsTests.cs — "Start with Windows" (Edit Keyboard › General). The test run points StartWithWindows at registry keys of
// its own (see TestRunner.Run), so nothing here changes what Windows starts.

using System;
using System.IO;
using Microsoft.Win32;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_StartWithWindows()
        {
            Section("Start with Windows — the entry for this user, and its check box under General");

            Assert(!StartWithWindows.RunKey.Contains(@"CurrentVersion\Run"), "the tests do not use the real Run key");
            if (StartWithWindows.RunKey.Contains(@"CurrentVersion\Run")) return;

            string here = Environment.ProcessPath;
            StartWithWindows.Set(false);
            Assert(!StartWithWindows.IsOn, "off when there is no entry");

            Assert(StartWithWindows.Set(true), "switching it on succeeds");
            using (var run = Registry.CurrentUser.OpenSubKey(StartWithWindows.RunKey))
                Assert(run?.GetValue(StartWithWindows.ValueName) as string == "\"" + here + "\"", "the entry is the running program, quoted (a path may hold spaces)");
            Assert(StartWithWindows.IsOn, "…and it reads as on");

            // Task Manager and Windows Settings keep their own "disabled" next to the entry: 3 = disabled, 2 = enabled.
            using (var approved = Registry.CurrentUser.CreateSubKey(StartWithWindows.ApprovedKey))
            {
                approved.SetValue(StartWithWindows.ValueName, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
                Assert(!StartWithWindows.IsOn, "switched off in Task Manager: reads as off");
                approved.SetValue(StartWithWindows.ValueName, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
                Assert(StartWithWindows.IsOn, "switched on there: reads as on");
                approved.SetValue(StartWithWindows.ValueName, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
            }
            Assert(StartWithWindows.Set(true) && StartWithWindows.IsOn, "switching it on again also lifts the 'disabled' of Task Manager");

            string gone = Path.Combine(Path.GetTempPath(), "osk_not_there_" + Guid.NewGuid().ToString("N"), "OnScreenKeyboard.exe");
            StartWithWindows.Set(true, gone);
            Assert(!StartWithWindows.IsOn, "an entry for a program that is no longer there reads as off");

            Assert(StartWithWindows.ProgramOf("\"C:\\a b\\x.exe\" --y") == @"C:\a b\x.exe" && StartWithWindows.ProgramOf(@"C:\x.exe") == @"C:\x.exe",
                "the program is read from a command with and without quotes");

            Assert(StartWithWindows.Set(false), "switching it off succeeds");
            using (var run = Registry.CurrentUser.OpenSubKey(StartWithWindows.RunKey))
                Assert(run?.GetValue(StartWithWindows.ValueName) == null, "…and removes the entry");
            Assert(StartWithWindows.Set(false), "switching off what is already off is not an error");

            // The check box shows what Windows will do, and Apply hands its state back; the dialog itself writes nothing.
            foreach (bool on in new[] { false, true })
            {
                StartWithWindows.Set(on);
                using var f = KeyboardEditor();
                Assert(Chk(f, "_chkStartWithWindows").Checked == on && f.ResultStartWithWindows == on, $"{(on ? "on" : "off")}: the check box shows it");
                Chk(f, "_chkStartWithWindows").Checked = !on;
                Assert(f.ResultStartWithWindows == on, "…a click alone changes nothing (Cancel keeps the old state)");
                f.ApplyForTest();
                Assert(f.ResultStartWithWindows == !on && StartWithWindows.IsOn == on, "…Apply hands the new state to the keyboard, which writes it");
            }
            StartWithWindows.Set(false);
        }
    }
}
