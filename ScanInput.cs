// ScanInput.cs — the switch keys of scanning. The keyboard never takes the focus, so the key of a switch is caught system-wide with a
// low-level keyboard hook and swallowed (the program that has the focus must not type it). Esc is caught the same way while a scan runs:
// it pauses the scan (the select key starts it again).
// Keys sent by this program itself (SendInput, flag "injected") always pass, also when they are the same key as the switch.
// Shift, Ctrl and Alt as a switch are either side (see ScanSettings.IsSwitch); both sides of one switch held together are one press.
// AltGr arrives as an extra left Ctrl (marked by its scan code) before the right Alt: that Ctrl is never a switch, and it is taken
// along when the right Alt is one, so the program that is typed in never gets half of the pair.
// Handle() holds the decisions and works without a hook, so the tests can drive it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace OnScreenKeyboard
{
    internal sealed class ScanInput : IDisposable
    {
        private readonly Func<ScanSettings> _settings;
        private readonly Action _press, _step, _escape, _back;
        private readonly Action<bool> _hold;                // the select switch goes down / up while it acts on release (the highlight waits)
        private readonly Func<bool> _running;               // Esc is taken only while a scan runs (null: always)
        private readonly HashSet<int> _swallowed = new();   // keys whose key-down was taken: their repeats and key-up are taken too

        /// <summary>The scan code of the left Ctrl that Windows adds in front of AltGr (a real Ctrl key has 0x1D).</summary>
        internal const int AltGrCtrlScanCode = 0x21D;
        private const int VkLControl = 0xA2, VkRMenu = 0xA5;
        private bool _altGrCtrlTaken;                       // AltGr's extra Ctrl went down and was taken: its key-up is taken too

        /// <summary>Test seam: Install() does not set the system-wide hook (a real hook would catch the keys of the whole machine).</summary>
        internal static bool HookDisabledForTest;

        internal ScanInput(Func<ScanSettings> settings, Action press, Action step, Action escape, Func<bool> running = null, Action back = null, Action<bool> hold = null)
        { _settings = settings; _press = press; _step = step; _escape = escape; _running = running; _back = back ?? (() => { }); _hold = hold ?? (_ => { }); }

        /// <summary>Whether the key event is taken (true) or goes on to the program that has the focus (false).</summary>
        internal bool Handle(int vk, bool down, bool injected, int scanCode = 0)
        {
            if (injected) return false;
            var s = _settings();
            if (vk == VkLControl && scanCode == AltGrCtrlScanCode)
            {
                if (!down) { bool had = _altGrCtrlTaken; _altGrCtrlTaken = false; return had; }
                if (ScanSettings.IsSwitch(s.SelectKey, VkRMenu) || (s.TwoSwitch && ScanSettings.IsSwitch(s.StepKey, VkRMenu))
                    || (s.BackSwitch && ScanSettings.IsSwitch(s.BackKey, VkRMenu))) _altGrCtrlTaken = true;
                return _altGrCtrlTaken;
            }
            if (!down)
            {
                bool taken = _swallowed.Remove(vk);
                if (taken && ScanSettings.IsSwitch(s.SelectKey, vk) && !Held(s.SelectKey))
                {
                    // Select on release, or a long press in use (the length of the press is only known now): the release is the press. The
                    // scanner knows whether it was held long enough (it showed the ring) and then restarts or steps back instead of selecting.
                    if (s.SelectOnRelease || s.BackLongPress) _press();
                    _hold(false);                                                          // after the action: it still sees the highlight as it was held
                }
                return taken;
            }
            if (_swallowed.Contains(vk)) return true;                  // auto-repeat of a key that is held

            if (vk == ScanSettings.VkEscape)
            {
                if (_running != null && !_running()) return false;      // no scan to pause: Esc is a normal key
                _swallowed.Add(vk); _escape(); return true;
            }
            if (ScanSettings.IsSwitch(s.SelectKey, vk))
            {
                bool already = Held(s.SelectKey);                       // the other Shift / Ctrl / Alt of the same switch
                _swallowed.Add(vk);
                if (already) return true;
                if (!s.SelectOnRelease && !s.BackLongPress) _press();
                else _hold(true);
                return true;
            }
            if (s.TwoSwitch && ScanSettings.IsSwitch(s.StepKey, vk))  { bool already = Held(s.StepKey); _swallowed.Add(vk); if (!already) _step(); return true; }
            if (s.BackSwitch && ScanSettings.IsSwitch(s.BackKey, vk)) { bool already = Held(s.BackKey); _swallowed.Add(vk); if (!already) _back(); return true; }
            return false;
        }

        /// <summary>Whether a key of this switch is down (and was taken).</summary>
        private bool Held(int configured) => _swallowed.Any(k => ScanSettings.IsSwitch(configured, k));

        // ── The hook ──────────────────────────────────────────────────
        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string lpModuleName);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        private const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        private const uint LLKHF_INJECTED = 0x10;

        private IntPtr _hook = IntPtr.Zero;
        private HookProc _proc;                                         // kept in a field so the GC cannot free it while the hook is active

        internal bool Installed => _hook != IntPtr.Zero;

        /// <summary>Starts catching the switch keys. False when the system refused the hook.</summary>
        internal bool Install()
        {
            if (Installed || HookDisabledForTest) return Installed;
            _proc = Callback;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            return Installed;
        }

        internal void Uninstall()
        {
            _swallowed.Clear();
            _altGrCtrlTaken = false;
            if (_hook == IntPtr.Zero) return;
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        public void Dispose() => Uninstall();

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = (int)wParam;
                bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN, up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                if (down || up)
                {
                    var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                    // The actions only queue work for the window (the hook must answer within a fraction of a second or Windows drops it).
                    if (Handle((int)k.vkCode, down, (k.flags & LLKHF_INJECTED) != 0, (int)k.scanCode)) return (IntPtr)1;
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }
    }
}
