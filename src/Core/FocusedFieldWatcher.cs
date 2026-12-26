// FocusedFieldWatcher.cs — is the field the person types in a password field?
//
//   • Windows UI Automation (the interface screen readers use) tells which element has the keyboard focus and whether it is a password field.
//     Only that is asked, with the kind of the element and its number: never its name or its text.
//   • Everything runs on a thread of its own (multithreaded apartment, no windows), as Microsoft prescribes for a UI Automation client: a
//     program that does not answer never holds up the keyboard.
//   • FieldJudge holds the rules and knows nothing of Windows, so they can be tested.

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace OnScreenKeyboard
{
    /// <summary>What is known of the field the person types in.</summary>
    internal enum FieldKind
    {
        /// <summary>Not a password field, as far as Windows can tell.</summary>
        Normal,
        /// <summary>The focus has just moved; the answer is on its way. Nothing is learned meanwhile.</summary>
        Pending,
        /// <summary>The program gave no answer. Nothing is learned.</summary>
        Unknown,
        /// <summary>A password field: nothing is learned, suggested or corrected.</summary>
        Password,
    }

    /// <summary>What UI Automation said about the element with the focus.</summary>
    internal readonly record struct FieldInfo(bool Known, bool IsPassword, bool IsText, string Id, IntPtr Window)
    {
        internal static readonly FieldInfo NoAnswer = new FieldInfo(false, false, false, "", IntPtr.Zero);
        internal static readonly FieldInfo Own      = new FieldInfo(true,  false, false, "", IntPtr.Zero);
    }

    /// <summary>
    /// Makes a <see cref="FieldKind"/> of what was found. A field that was a password field stays one until the person goes to another text
    /// field of that window: "show password" makes an ordinary text field of it, and the button for that takes the focus for a moment.
    /// </summary>
    internal sealed class FieldJudge
    {
        private string _passwordId = "";
        private IntPtr _passwordWindow;

        internal FieldKind Judge(FieldInfo field)
        {
            if (!field.Known) return FieldKind.Unknown;
            if (field.IsPassword)
            {
                _passwordId = field.Id ?? ""; _passwordWindow = field.Window;
                return FieldKind.Password;
            }
            if (_passwordId.Length > 0 && field.Window == _passwordWindow)
            {
                if (field.Id == _passwordId) return FieldKind.Password;
                if (field.IsText) _passwordId = "";
            }
            return FieldKind.Normal;
        }
    }

    /// <summary>
    /// Reports the kind of the focused field: after every change of focus, and after a key (<see cref="CheckSoon"/>) for programs that do
    /// not report the focus. The report comes on a background thread.
    /// </summary>
    internal sealed unsafe class FocusedFieldWatcher : IDisposable
    {
        private const int TimeoutMs = 1000;      // how long a program may take to answer
        private const int SettleMs  = 120;       // after a key: time for the program to handle it (Tab moves the focus)
        private const int RetryMs   = 250;       // one more try after no answer

        private readonly Action<FieldKind> _report;
        private readonly AutoResetEvent    _wake  = new AutoResetEvent(false);
        private readonly FieldJudge        _judge = new FieldJudge();
        private volatile bool _stop;
        private int _moves;                      // counts the changes of focus: an answer from before the last one is not used
        private int _afterKey;
        private readonly bool _ownWindowsToo;    // for the test, whose fields are in this program

        internal FocusedFieldWatcher(Action<FieldKind> report, bool ownWindowsToo = false) { _report = report; _ownWindowsToo = ownWindowsToo; }

        internal void Start()
        {
            var thread = new Thread(Run) { IsBackground = true, Name = "Focused field" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        /// <summary>A key was sent: look again in a moment.</summary>
        internal void CheckSoon() { Volatile.Write(ref _afterKey, 1); _wake.Set(); }

        public void Dispose() { _stop = true; _wake.Set(); }

        private void FocusMoved()
        {
            if (_stop) return;
            Interlocked.Increment(ref _moves);
            _report(FieldKind.Pending);
            _wake.Set();
        }

        private void Run()
        {
            IntPtr uia = IntPtr.Zero, handler = IntPtr.Zero;
            try
            {
                Guid clsid = ClsidAutomation8, iid = IidAutomation2;
                Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out uia));
                PutTimeout(uia, SlotPutConnectionTimeout);
                PutTimeout(uia, SlotPutTransactionTimeout);

                handler = Marshal.GetComInterfaceForObject(new FocusHandler(FocusMoved), typeof(IFocusChangedHandler));
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)Slot(uia, SlotAddFocusHandler))(uia, IntPtr.Zero, handler));

                int looked = 0;
                do
                {
                    if (Interlocked.Exchange(ref _afterKey, 0) == 1) Thread.Sleep(SettleMs);
                    int moves = Volatile.Read(ref _moves);
                    Look(uia);
                    // Right after a change of focus the answer can still be about the field before it: look a second time.
                    if (moves != looked && !_wake.WaitOne(SettleMs)) { Look(uia); _wake.WaitOne(); }
                    else if (moves == looked) _wake.WaitOne();
                    looked = moves;
                } while (!_stop);
            }
            catch (Exception ex)
            {
                // Without UI Automation it is never known what the person types in: the safe side, nothing is learned.
                Program.LogError("password fields: UI Automation", ex);
                if (!_stop) _report(FieldKind.Unknown);
            }
            finally
            {
                if (uia != IntPtr.Zero)
                {
                    if (handler != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)Slot(uia, SlotRemoveFocusHandler))(uia, handler);
                    Marshal.Release(uia);
                }
                if (handler != IntPtr.Zero) Marshal.Release(handler);
            }
        }

        private void Look(IntPtr uia)
        {
            int moves = Volatile.Read(ref _moves);
            var field = Focused(uia);
            if (!field.Known && !_stop && moves == Volatile.Read(ref _moves)) { Thread.Sleep(RetryMs); field = Focused(uia); }
            if (_stop || moves != Volatile.Read(ref _moves)) return;      // the focus moved on meanwhile: it is looked at again
            _report(_judge.Judge(field));
        }

        private FieldInfo Focused(IntPtr uia)
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return FieldInfo.NoAnswer;
            GetWindowThreadProcessId(window, out uint process);
            if (process == (uint)Environment.ProcessId && !_ownWindowsToo) return FieldInfo.Own;     // our own dialogs have no password fields

            IntPtr element = IntPtr.Zero;
            try
            {
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(uia, SlotGetFocusedElement))(uia, &element) < 0 || element == IntPtr.Zero)
                    return FieldInfo.NoAnswer;
                int password = 0, type = 0;
                if (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(element, SlotIsPassword))(element, &password) < 0) return FieldInfo.NoAnswer;
                if (((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(element, SlotControlType))(element, &type) < 0) type = 0;
                return new FieldInfo(true, password != 0, type is ControlEdit or ControlDocument or ControlComboBox, RuntimeId(element), window);
            }
            finally { if (element != IntPtr.Zero) Marshal.Release(element); }
        }

        private static string RuntimeId(IntPtr element)
        {
            IntPtr array = IntPtr.Zero;
            if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(element, SlotGetRuntimeId))(element, &array) < 0 || array == IntPtr.Zero) return "";
            try
            {
                if (SafeArrayGetUBound(array, 1, out int last) < 0 || SafeArrayAccessData(array, out IntPtr data) < 0) return "";
                try { return string.Join(".", new ReadOnlySpan<int>((void*)data, last + 1).ToArray()); }
                finally { SafeArrayUnaccessData(array); }
            }
            finally { SafeArrayDestroy(array); }
        }

        private static void PutTimeout(IntPtr uia, int slot) => ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Slot(uia, slot))(uia, TimeoutMs);

        /// <summary>For the test: the timeouts as UI Automation gives them back, which shows that the numbers of the slots are right.</summary>
        internal static (uint Connection, uint Transaction) TimeoutsForTest()
        {
            (uint, uint) result = default;
            var thread = new Thread(() =>
            {
                Guid clsid = ClsidAutomation8, iid = IidAutomation2;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out IntPtr uia) < 0) return;
                PutTimeout(uia, SlotPutConnectionTimeout); PutTimeout(uia, SlotPutTransactionTimeout);
                uint c = 0, t = 0;
                ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Slot(uia, SlotPutConnectionTimeout - 1))(uia, &c);
                ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)Slot(uia, SlotPutTransactionTimeout - 1))(uia, &t);
                Marshal.Release(uia);
                result = (c, t);
            });
            thread.SetApartmentState(ApartmentState.MTA); thread.Start(); thread.Join();
            return result;
        }

        /// <summary>For the test: what UI Automation says about one window (of any program), asked as for the focused element.</summary>
        internal static FieldInfo AskWindowForTest(IntPtr hwnd)
        {
            var result = FieldInfo.NoAnswer;
            var thread = new Thread(() =>
            {
                Guid clsid = ClsidAutomation8, iid = IidAutomation2;
                if (CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out IntPtr uia) < 0) return;
                IntPtr element = IntPtr.Zero;
                if (((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(uia, SlotElementFromHandle))(uia, hwnd, &element) >= 0 && element != IntPtr.Zero)
                {
                    int password = 0, type = 0;
                    ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(element, SlotIsPassword))(element, &password);
                    ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(element, SlotControlType))(element, &type);
                    result = new FieldInfo(true, password != 0, type == ControlEdit, RuntimeId(element), hwnd);
                    Marshal.Release(element);
                }
                Marshal.Release(uia);
            });
            thread.SetApartmentState(ApartmentState.MTA); thread.IsBackground = true; thread.Start();
            // The window may be one of this thread: it must be able to answer.
            while (!thread.Join(10)) System.Windows.Forms.Application.DoEvents();
            return result;
        }

        // ── COM ───────────────────────────────────────────────────────
        // The few functions that are used, by their place in the interfaces of UIAutomationClient.h (the first three are those of IUnknown).

        private const int SlotElementFromHandle = 6, SlotGetFocusedElement = 8, SlotAddFocusHandler = 39, SlotRemoveFocusHandler = 40;     // IUIAutomation
        private const int SlotPutConnectionTimeout = 61, SlotPutTransactionTimeout = 63;                                                 // IUIAutomation2
        private const int SlotGetRuntimeId = 4, SlotControlType = 21, SlotIsPassword = 35;                                               // IUIAutomationElement
        private const int ControlComboBox = 50003, ControlEdit = 50004, ControlDocument = 50030;

        private static readonly Guid ClsidAutomation8 = new Guid("e22ad333-b25f-460c-83d0-0581107395c9");
        private static readonly Guid IidAutomation2   = new Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a");

        private static void* Slot(IntPtr com, int index) => (*(void***)com)[index];

        [ComImport, Guid("c270f6b5-5c69-4290-9745-7a7f97169468"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFocusChangedHandler { [PreserveSig] int HandleFocusChangedEvent(IntPtr sender); }

        private sealed class FocusHandler : IFocusChangedHandler
        {
            private readonly Action _moved;
            internal FocusHandler(Action moved) { _moved = moved; }
            public int HandleFocusChangedEvent(IntPtr sender) { _moved(); return 0; }
        }

        [DllImport("ole32.dll")]    private static extern int  CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
        [DllImport("oleaut32.dll")] private static extern int  SafeArrayGetUBound(IntPtr array, uint dimension, out int bound);
        [DllImport("oleaut32.dll")] private static extern int  SafeArrayAccessData(IntPtr array, out IntPtr data);
        [DllImport("oleaut32.dll")] private static extern int  SafeArrayUnaccessData(IntPtr array);
        [DllImport("oleaut32.dll")] private static extern int  SafeArrayDestroy(IntPtr array);
        [DllImport("user32.dll")]   private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]   private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }
}
