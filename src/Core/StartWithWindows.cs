// StartWithWindows.cs — "Start with Windows" (Personal settings › General): the entry that makes Windows start the keyboard when this
// user signs in.
//
// It is a value under HKCU\...\CurrentVersion\Run: per user, so no administrator rights are needed, and it is the only place — the
// installer's "start with Windows" task asks the program to write the same value (--start-with-windows). The registry itself is the
// setting; nothing is kept in user.xml or in a keyboard file, so the check box always shows what Windows will really do, also after
// the person switched it off in Task Manager or Windows Settings (those keep their choice under StartupApproved).

using System;
using System.IO;
using Microsoft.Win32;

namespace OnScreenKeyboard
{
    internal static class StartWithWindows
    {
        /// <summary>Command-line argument with which the installer switches it on, as the user who started the installation.</summary>
        internal const string Argument = "--start-with-windows";

        /// <summary>Name of the registry value. One name for every copy of the program, so two keyboards never both start.</summary>
        internal const string ValueName = "EditableOSK";

        // Under HKEY_CURRENT_USER. Not constants: the tests point them at keys of their own and never touch the real ones.
        internal static string RunKey      = @"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        /// <summary>
        /// True when Windows starts the keyboard at sign-in: the entry is there, the program it names exists (a copy that was moved or
        /// removed starts nothing) and the entry has not been switched off in Task Manager or Windows Settings.
        /// </summary>
        internal static bool IsOn
        {
            get
            {
                try
                {
                    using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                    if (run?.GetValue(ValueName) is not string command || !File.Exists(ProgramOf(command))) return false;
                    using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                    // The first byte is even for "enabled", odd for "disabled"; no value means enabled.
                    return !(approved?.GetValue(ValueName) is byte[] state && state.Length > 0 && (state[0] & 1) != 0);
                }
                catch { return false; }
            }
        }

        /// <summary>
        /// Switches it on or off. False when Windows did not allow the change.
        /// </summary>
        /// <param name="program">The program to start; the running one when null.</param>
        internal static bool Set(bool on, string program = null)
        {
            try
            {
                using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) run.SetValue(ValueName, "\"" + (program ?? Environment.ProcessPath) + "\"", RegistryValueKind.String);
                    else run.DeleteValue(ValueName, throwOnMissingValue: false);
                }
                // A "disabled" left over from Task Manager would keep a new entry from starting: switching on means on.
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
                approved?.DeleteValue(ValueName, throwOnMissingValue: false);
                return true;
            }
            catch { return false; }
        }

        /// <summary>The program in a Run command: the quoted part, or the whole command when it has no quotes.</summary>
        internal static string ProgramOf(string command)
        {
            command = (command ?? "").Trim();
            if (!command.StartsWith('"')) return command;
            int end = command.IndexOf('"', 1);
            return end > 0 ? command.Substring(1, end - 1) : command.Substring(1);
        }
    }
}
