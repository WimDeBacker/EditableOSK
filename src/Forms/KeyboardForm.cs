using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    /// <summary>
    /// The main on-screen keyboard window.
    ///
    /// <para>
    /// This form is the heart of the application. It displays a grid of keyboard
    /// buttons, handles all user interaction (clicking keys, editing the layout,
    /// saving/loading files), and coordinates with <see cref="WordPredictor"/> for
    /// word prediction and <see cref="SendKeysHelper"/> for injecting keystrokes into
    /// the focused application.
    /// </para>
    ///
    /// <para>Key design decisions:</para>
    /// <list type="bullet">
    ///   <item><b>No focus stealing</b> — <c>WS_EX_NOACTIVATE</c> and
    ///   <c>NoActivateButton</c> ensure clicking the keyboard never takes focus away
    ///   from the application the user is typing into.</item>
    ///   <item><b>Two modes</b> — Normal (typing) and Edit (layout editing; the gear
    ///   button is moved there by dragging it).</item>
    ///   <item><b>All state in memory</b> — the layout is auto-saved to XML after every
    ///   edit so no data is lost if the app closes unexpectedly.</item>
    /// </list>
    /// </summary>
    public class KeyboardForm : Form
    {
        // ── Win32 ────────────────────────────────────────────────────
        // These constants let us call Windows API functions that WinForms
        // does not expose directly.
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_COMPOSITED = 0x02000000;
        private static readonly IntPtr HWND_TOPMOST   = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint uFlags);

        // Used to toggle WS_EX_NOACTIVATE at runtime so Edit mode can receive
        // keyboard focus while Normal mode never steals focus from the target app.
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        private const int GWL_EXSTYLE = -20;

        /// <summary>
        /// Adds or removes <c>WS_EX_NOACTIVATE</c> from the window's extended style.
        /// <para>
        /// In Normal mode the flag is present so clicking keys never steals focus from
        /// the target application.  In Edit mode it is removed so the form can be
        /// activated normally and receive keyboard input for grid/toolbar navigation.
        /// </para>
        /// </summary>
        private void SetNoActivate(bool enable)
        {
            if (!IsHandleCreated) return;
            int style = GetWindowLong(Handle, GWL_EXSTYLE);
            if (enable)
                style |=  WS_EX_NOACTIVATE;
            else
                style &= ~WS_EX_NOACTIVATE;
            SetWindowLong(Handle, GWL_EXSTYLE, style);
        }

        /// <summary>
        /// Tells Windows to keep this window above all other windows (or removes
        /// that guarantee) depending on the <see cref="PersonalSettings.AlwaysOnTop"/> setting of the person.
        /// Uses <c>SetWindowPos</c> with <c>SWP_NOACTIVATE</c> so the call does not
        /// steal focus.
        /// </summary>
        private void ForceTopMost()
        {
            if (!IsHandleCreated) return;
            // Not while a window of the keyboard is open over it (a dialog, a file dialog started from it): raising the keyboard then puts
            // it above that window, which is left behind it and cannot be used. It is raised again when the window has closed.
            // A disabled keyboard is under a modal window that is not necessarily a visible owned form yet (it is being created) or at all
            // (a file dialog or message box owned by handle only): also not raised then.
            if (!Enabled || OwnedForms.Any(f => f.Visible)) return;
            var target = _personal.AlwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST;
            SetWindowPos(Handle, target, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>
        /// The window that must own whatever is opened now (a file dialog, a message box): the keyboard, or the innermost dialog of the keyboard that
        /// is open (a dialog opened from a dialog has to be owned by that dialog, as the keyboard under it is disabled). A window without an owner
        /// opens behind this always-on-top, never-active window and cannot be used (Priority 0 in todo.md): every window the keyboard opens takes
        /// this as its owner.
        /// </summary>
        internal IWin32Window DialogOwner()
        {
            Form f = this;
            while (true)
            {
                var next = f.OwnedForms.LastOrDefault(o => o.Visible && !o.IsDisposed);
                if (next == null) return f;
                f = next;
            }
        }

        protected override CreateParams CreateParams
        {
            // WS_EX_NOACTIVATE: clicking keyboard never steals focus from target app.
            // WS_EX_TOOLWINDOW removed — it caused a small non-standard title bar and
            // suppressed minimize/maximize buttons. The taskbar button stays (ShowInTaskbar = true).
            // WS_EX_COMPOSITED (all controls painted in one go: no flicker while the window is resized by its border) only with a title bar.
            // Without one Windows does not paint the part that is added when the window grows (a wider keyboard, the toolbars of Edit mode):
            // one looked through the keyboard there. Such a window has no border to resize it by, so nothing is lost.
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE;
                if (FormBorderStyle != FormBorderStyle.None) cp.ExStyle |= WS_EX_COMPOSITED;
                return cp;
            }
        }

        // ── State ────────────────────────────────────────────────────
        private GridLayout          _layout;
        private readonly Dictionary<GridCell, Button> _buttons = new();
        internal VisualTheme  _theme  = new VisualTheme();
        internal WindowState  _window = new WindowState();
        internal LayoutMeta   _meta   = new LayoutMeta();
        /// <summary>
        /// The person's settings (todo P12): sticky modifiers, hold to edit, the timing aid, always on top, the title bar, remember typed words,
        /// and the person's corner labels and transparency, which go before the keyboard's. The same for every keyboard; the copies in _meta and
        /// _window are not used. Read again with <see cref="RefreshPersonal"/> after UserSettings.SetPersonal.
        /// </summary>
        internal PersonalSettings _personal = UserSettings.Personal;

        private void RefreshPersonal() => _personal = UserSettings.Personal;

        private enum Mode { Normal, Edit }

        // Gear button appearance per mode
        // Normal-mode colors come from the standard group (StdKeyColor / StdFontColor)
        // so editing the standard group also updates the gear's look.
        private static readonly Color _gearEditBg    = Color.FromArgb(200, 100, 0);   // amber
        private static readonly Color _stripEditColor = Color.FromArgb(220, 120, 0);  // orange
        private Mode _mode = Mode.Normal;
        // Set to true during a programmatic Height change in mode transitions so the
        // SizeChanged handler skips its LayoutButtons() call.  ApplyModeIndicators()
        // calls LayoutButtons() once everything (height + toolbar visibility) is correct.
        private bool _inModeTransition = false;

        // ── Drag-to-swap (Edit mode) ──────────────────────────────────
        private GridCell _dragCandidate = null;   // cell under mousedown; set before threshold
        private Point    _dragStartPt   = Point.Empty;

        // Sentinel object used as drag data when the gear button itself is being repositioned.
        private sealed class GearDragToken { }
        private static readonly GearDragToken _gearDragSentinel = new GearDragToken();

        // ── Format clipboard (Edit mode) ─────────────────────────────
        private KeyProps _copiedFormatting = null;  // null = nothing copied yet
        private bool     _fmtPaintMode    = false;  // true = format-painter active; next click applies fmt
        private KeyProps _copiedKey        = null;  // full key copy (content + formatting)
        private bool     _keyPaintMode    = false;  // true = key-painter active; next click pastes key

        // ── Undo / Redo ───────────────────────────────────────────────
        // LinkedList is used instead of Stack so we can drop the oldest entry in O(1)
        // via RemoveLast() — Stack.ToArray+rebuild would be O(n) every 50 edits.
        // Convention: newest snapshot is always at the front (First); oldest at the back (Last).
        private readonly UndoHistory<(GridLayout Layout, VisualTheme Theme, WindowState Window, LayoutMeta Meta)> _history = new();

        private Button _gearBtn;
        private System.Windows.Forms.Timer _holdTimer;  // fires after 1 s when HoldToEdit is on

        // ── Slow Keys ─────────────────────────────────────────────────
        private System.Windows.Forms.Timer _slowTimer;  // 50 ms tick — advances slow-key progress
        private GridCell _slowCell;                      // cell currently being held for slow-key
        private Button   _slowBtn;                       // button being held (for progress repaint)
        private int      _slowElapsed;                   // ms elapsed since key was pressed

        // ── Dwell Click ───────────────────────────────────────────────
        private System.Windows.Forms.Timer _dwellTimer;  // 50 ms tick — advances dwell progress
        private GridCell _dwellCell;                      // cell currently being dwelled over
        private Button   _dwellBtn;                       // button being dwelled (for repaint)
        private int      _dwellElapsed;                   // ms elapsed since hover started
        private Panel  _editStrip;   // thin colored bar along bottom — signals edit/quickedit mode
        private Panel  _toolbar;     // toolbar row 1: file ops + mode buttons (Edit+QuickEdit)
        private Panel  _toolbarEdit; // toolbar row 2: key/grid actions (Edit only)
        private ToolbarButton _btnEdit;       // toolbar: switch to Edit mode
        private ToolbarButton _btnExitEdit;   // toolbar: return to Normal mode
        private ToolbarButton _btnPersonal;     // toolbar: open Personal settings
        private ToolbarButton _btnEditKeyboard; // toolbar: open Keyboard settings
        private ToolbarButton _btnNew;        // toolbar: new keyboard wizard
        private ToolbarButton _btnLoad;       // toolbar: load layout file
        private ToolbarButton _btnUndo;       // toolbar: undo last edit
        private ToolbarButton _btnRedo;       // toolbar: redo last undone edit
        private Label         _lblFilename;   // toolbar: current file name

        // ── Selection (Edit mode) ─────────────────────────────────────
        private GridCell      _selectedCell = null;
        // The cell whose button had the selection ring at the end of the last
        // RefreshAllButtons(). The ring is painted in OnButtonPaint from _selectedCell, so
        // when the selection moves, the old and new buttons must be invalidated explicitly —
        // see the ring-change check at the end of RefreshAllButtons.
        private GridCell      _ringCell = null;

        // ── Keyboard navigation in Edit mode ──────────────────────────
        // 2-D map [row, col] → the GridCell whose bounds cover that grid square.
        // Rebuilt in RebuildCellMap() whenever the layout structure changes.
        private GridCell[,]   _cellMap = null;
        // The ToolbarButton that currently holds the visual keyboard-focus ring inside
        // _toolbarEdit.  null = toolbar is not in keyboard-navigation mode.
        private ToolbarButton _focusedToolbarBtn = null;

        private ToolbarButton _btnKeyEdit;    // toolbar2: open key editor
        private ToolbarButton _btnKeyRemove;  // toolbar2: clear key
        private ToolbarButton _btnCopyFmt;    // toolbar2: copy formatting + enter paint mode
        private ToolbarButton _btnCopyKey;    // toolbar2: copy full key + enter key-paint mode
        private Panel         _lblSelectedKey;// toolbar2: selected key chip (owner-drawn)

        // ── Grid action buttons (toolbar2, Edit only) ─────────────────
        private ToolbarButton _btnAddRowAbove, _btnAddRowBelow;
        private ToolbarButton _btnAddColLeft,  _btnAddColRight;
        private ToolbarButton _btnRemoveRow,   _btnRemoveCol;
        private ToolbarButton _btnMergeRight,  _btnMergeDown;
        private ToolbarButton _btnSplitCell;

        private ToolTip          _toolTip;          // shared tooltip for all toolbar buttons
        private string _currentFilePath  = null;
        /// <summary>
        /// Full path of the database file most recently handed off to
        /// <see cref="WordDatabase.Load"/>.  Used to skip redundant reloads
        /// when the user applies settings changes that don't affect the database.
        /// </summary>
        private string _lastLoadedDbPath = null;

        /// <summary>Test seam: a keyboard window built by the tests does not load a word database (it is shared by the whole process).</summary>
        internal static bool WordDatabaseDisabledForTest;

        // Periodically flushes learned word-prediction frequencies (see
        // WordDatabase.RecordWord) to disk so at most ~30 s of learning can be
        // lost to a crash; a final save also runs on FormClosing.
        private System.Windows.Forms.Timer _wpSaveTimer;

        // ── Word prediction ──────────────────────────────────────────
        private readonly WordPredictor _predictor = new WordPredictor(7);

        private const int Pad = 8, Gap = 4;

        // Latched modifier cells
        private readonly HashSet<GridCell> _latchedMods = new HashSet<GridCell>();
        // Sticky modifiers: first click = latched (clears after next key),
        // second click = locked (stays until clicked again).
        private readonly HashSet<GridCell> _lockedMods  = new HashSet<GridCell>();

        // ── WinEvent hook — tracks last focused external window ───────
        // Used by SendKeysHelper to restore focus before sending.
        // WINEVENT_SKIPOWNPROCESS ensures our own window is ignored.
        private delegate void WinEventDelegate(IntPtr hook, uint evt, IntPtr hwnd,
            int obj, int child, uint thread, uint time);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eMin, uint eMax,
            IntPtr mod, WinEventDelegate proc, uint pid, uint tid, uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr h);
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT   = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        private WinEventDelegate _hookDelegate;  // keep alive — GC must not collect
        private IntPtr           _hookHandle = IntPtr.Zero;

        /// <summary>
        /// Installs a system-wide hook that fires whenever any window in any
        /// application gains focus.  We use this to track the last external window
        /// so <see cref="SendKeysHelper"/> knows where to direct keystrokes.
        /// <para>
        /// <c>WINEVENT_SKIPOWNPROCESS</c> ensures our own form never appears as the
        /// target, which would send keystrokes to ourselves.
        /// </para>
        /// </summary>
        private void RegisterFocusHook()
        {
            _hookDelegate = (hook, evt, hwnd, obj, child, thread, time) =>
            {
                if (hwnd != IntPtr.Zero)
                    SendKeysHelper.SetTargetWindow(hwnd);
            };
            _hookHandle = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _hookDelegate, 0, 0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }

        // ── Password fields (todo Priority 16) ────────────────────────

        private FocusedFieldWatcher _fieldWatcher;

        private void StartFieldWatcher()
        {
            if (_fieldWatcher != null || SendKeysHelper.TestMode || WordDatabaseDisabledForTest) return;      // not in the tests and the gallery
            _fieldWatcher = new FocusedFieldWatcher(kind =>
            {
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => TakeField(kind))); } catch (InvalidOperationException) { }
            });
            _predictor.SetField(FieldKind.Pending);               // nothing is learned before the first answer
            _fieldWatcher.Start();
        }

        private void TakeField(FieldKind kind)
        {
            bool was = _predictor.InPassword;
            _predictor.SetField(kind);
            if (_predictor.InPassword != was) PasswordLockButton()?.Invalidate();      // the emptied prediction keys follow from PredictionsChanged
        }

        /// <summary>Where the lock of a password field is shown: the first prediction key, which is empty then, or else the gear button.</summary>
        private Button PasswordLockButton()
        {
            var cell = _layout.Cells
                .Where(c => c.Props.Send != null && c.Props.Send.StartsWith("wp:", StringComparison.Ordinal) && int.TryParse(c.Props.Send.Substring(3), out _)
                            && _buttons.TryGetValue(c, out var b) && b.Visible)
                .OrderBy(c => int.Parse(c.Props.Send.Substring(3))).FirstOrDefault();
            return cell != null ? _buttons[cell] : _gearBtn;
        }

        /// <summary>The lock: with the word on a prediction key when there is room, small in the corner of the gear button.</summary>
        private void DrawPasswordLock(Graphics g, Button btn, Color color)
        {
            bool gear = ReferenceEquals(btn, _gearBtn);
            float h = gear ? Math.Max(12f, btn.Height * 0.34f) : Math.Clamp(btn.Height * 0.45f, 12f, 40f), w = h * 0.8f;
            const int gap = 6;
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
            string word = Lang.T("wp: password field");
            int textW = gear ? 0 : TextRenderer.MeasureText(g, word, btn.Font, new Size(int.MaxValue, int.MaxValue), flags).Width;
            bool withWord = !gear && w + gap + textW + 8 <= btn.Width;
            float x = gear ? btn.Width - w - 3 : (btn.Width - w - (withWord ? gap + textW : 0)) / 2f;
            float y = gear ? btn.Height - h - 3 : (btn.Height - h) / 2f;

            var state = g.Save();
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (gear) using (var back = new SolidBrush(btn.BackColor)) g.FillRectangle(back, x - 2, y - 2, w + 4, h + 4);      // free of the gear
            using (var pen = new Pen(color, Math.Max(1.5f, h * 0.11f)))
            {
                float bow = w * 0.58f, left = x + (w - bow) / 2, top = y + pen.Width / 2;
                g.DrawArc(pen, left, top, bow, bow, 180, 180);
                g.DrawLine(pen, left, top + bow / 2, left, y + h * 0.5f);
                g.DrawLine(pen, left + bow, top + bow / 2, left + bow, y + h * 0.5f);
            }
            using (var body = new SolidBrush(color)) g.FillRectangle(body, x, y + h * 0.45f, w, h * 0.55f);
            g.Restore(state);
            if (withWord) TextRenderer.DrawText(g, word, btn.Font, new Rectangle((int)(x + w) + gap, 0, textW + 2, btn.Height), color, flags);
        }

        /// <summary>Returns true if the given cell represents a modifier key (Shift, Ctrl, etc.).</summary>
        private bool IsModifier(GridCell cell) =>
            cell != null && KeyLayout.ModifierLabels.Contains(cell.Props.Label);

        /// <summary>
        /// Returns true if any currently latched modifier has the given label.
        /// Used to check whether Shift, Ctrl, Alt, or AltGr is currently active.
        /// </summary>
        private bool AnyModifier(string label)
        {
            foreach (var cell in _latchedMods)
                if (cell.Props.Label == label) return true;
            return false;
        }

        /// <summary>True when Shift or Caps Lock is currently latched.</summary>
        private bool ShiftActive => AnyModifier("Shift") || AnyModifier("Caps");
        /// <summary>True when AltGr is currently latched.</summary>
        private bool AltGrActive => AnyModifier("AltGr");

        /// <summary>
        /// Latches all Shift keys so the next letter is typed as a capital.
        /// Called by the word predictor at the start of a new sentence.
        /// </summary>
        private void LatchShiftForSentence()
        {
            foreach (var cell in _layout.Cells)
                if (cell.Props.Label == "Shift" && !_latchedMods.Contains(cell))
                    _latchedMods.Add(cell);
            RefreshAllButtons();
            ApplyWPTags();
        }

        /// <summary>
        /// Removes any non-locked Shift latches. Called by the predictor after a
        /// capital letter has been committed so the keyboard returns to lower case.
        /// </summary>
        private void UnlatchShift()
        {
            bool removed = _latchedMods.RemoveWhere(c =>
                c.Props.Label == "Shift" && !_lockedMods.Contains(c)) > 0;
            if (removed) RefreshAllButtons();
            ApplyWPTags();
        }

        // ── Constructor ──────────────────────────────────────────────

        /// <summary>
        /// Creates and initialises the keyboard window.
        /// <para>
        /// In order:
        /// <list type="number">
        ///   <item>Sets window chrome properties (taskbar button, always on top, no focus stealing).</item>
        ///   <item>Loads the English translation and the word-prediction database if present.</item>
        ///   <item>Wires the predictor events (predictions changed → refresh buttons, shift latch → capitalise, inject send → type).</item>
        ///   <item>Builds the default QWERTY layout, gear button, edit strip, and toolbars.</item>
        ///   <item>Calls <see cref="TryAutoLoad"/> to restore the last-used layout from disk.</item>
        ///   <item>Registers window-resize and close handlers for auto-save and cleanup.</item>
        ///   <item>Installs the system-wide focus hook via <see cref="RegisterFocusHook"/>.</item>
        /// </list>
        /// </para>
        /// </summary>
        public KeyboardForm() : this(null) { }

        /// <param name="startupLayout">A layout file to open instead of the last used one (a double-click on a .kbl), or null.</param>
        public KeyboardForm(string startupLayout)
        {
            Text            = "On-Screen Keyboard";
            string _icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icons", "onscreenkeyboard.ico");
            if (File.Exists(_icoPath)) Icon = new Icon(_icoPath);
            BackColor       = _theme.BackgroundColor;
            Opacity         = _personal.OpacityFor(_theme.Opacity);
            TopMost         = true;
            // A taskbar button, like the Windows on-screen keyboard has: a minimized keyboard stays visible and one click restores it
            // (WS_EX_NOACTIVATE does not keep a window off the taskbar; only WS_EX_TOOLWINDOW does, and that is not used).
            ShowInTaskbar   = true;
            MinimumSize     = new Size(OnScreenKeyboard.WindowState.MinWidth, OnScreenKeyboard.WindowState.MinHeight);
            Size            = new Size(1050, 290);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox     = false;
            StartPosition   = FormStartPosition.Manual;                          // see PlaceKeyboard
            Location        = Screen.FromPoint(Cursor.Position).WorkingArea.Location;   // the screen a keyboard that was never placed opens on
            Font            = new Font("Arial", 9f, FontStyle.Bold);
            KeyPreview      = true;

            // The language of the screens is the user's own (UserSettings), not the keyboard's: the keyboard's language (_meta.Language) is
            // that of the layout and of its word prediction.
            Lang.Load(UserSettings.InterfaceLanguage);
            GroupNames.KeyboardLanguage = () => _meta.Language;
            // Word database is loaded after TryAutoLoad() sets _meta.Language.
            // See LoadWordDatabase() below.
            _predictor.PredictionsChanged += () => { if (IsHandleCreated) BeginInvoke((Action)ApplyWPTags); };
            _predictor.ShiftLatchChanged  += latch => { if (latch) LatchShiftForSentence(); else UnlatchShift(); };
            _predictor.InjectSend         += s => SendKeysHelper.Send(s);
            // When background database load finishes, refresh WP cells on the UI thread.
            WordDatabase.Loaded += OnWordDatabaseLoaded;
            SendKeysHelper.SetUiControl(this);

            _layout = KeyLayout.BuildDefaultQwerty();
            BuildGearButton();
            BuildEditStrip();
            BuildToolbar();
            ApplyToolbarTheme();
            // Timer for deferred single-click in Edit mode
            RebuildAllButtons();

            void onLangChanged() { UserSettings.InterfaceLanguage = Lang.CurrentCode; RefreshToolbarButtonLabels(); }
            Lang.LanguageChanged += onLangChanged;

            // Batches learned word/word-pair frequencies to disk every 30 s
            // instead of writing on every keystroke. SaveIfDirty is itself a
            // fast no-op when nothing changed or no database is loaded; it
            // always targets the overlay file paired with whatever base
            // database is currently loaded (see WordDatabase.DeriveOverlayPath).
            _wpSaveTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            _wpSaveTimer.Tick += (s, e) => WordDatabase.SaveIfDirty();
            _wpSaveTimer.Start();

            // The very first start of this user (no settings yet, and no file to open): the window asks for the key arrangement and the
            // language of the suggestions once it is on screen.
            bool firstRun = startupLayout == null && !File.Exists(SettingsManager.DefaultPath);
            TryAutoLoad();
            if (firstRun) Shown += (s, e) => BeginInvoke((Action)RunFirstRunSetup);
            if (startupLayout != null)
            {
                // A valid file is loaded now (no flash of the previous layout); an invalid one reports its error once the window is up.
                if (CanLoadLayout(startupLayout)) ApplyLoadedSettings(startupLayout);
                else Shown += (s, e) => BeginInvoke((Action)(() => ApplyLoadedSettings(startupLayout)));
            }
            PlaceKeyboard(Size);
            // Layout files handed over by a double-click while this keyboard is running (see LayoutLaunch).
            Shown += (s, e) => LayoutLaunch.Listen(path =>
            {
                try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => OpenLayoutFromOutside(path))); } catch { }
            });

            // The person moved or resized the window: this is the place of the open keyboard from now on (before AutoSave: a copy it makes
            // takes the place along). Only what they do themselves counts, not where the program puts a window to keep it on the screen.
            Rectangle before = Rectangle.Empty;
            ResizeBegin += (s, e) => before = Bounds;
            ResizeEnd   += (s, e) =>
            {
                if (Bounds != before && WindowState == FormWindowState.Normal) UserSettings.SetPosition(PositionKey, new Point(Left, Top + _toolbarShift));
                _window.WindowWidth  = Width;
                _window.WindowHeight = Height - ToolbarHeightForMode(_mode);
                AutoSave();
            };
            SizeChanged += (s, e) => { if (!_inModeTransition) LayoutButtons(); };
            SizeChanged += (s, e) => { if (WindowState == FormWindowState.Minimized) _scanner?.Stop(); };   // see OnSwitch
            Shown       += (s, e) => { PlaceKeyboard(Size); LayoutButtons(); ForceTopMost(); _gearBtn.BringToFront(); _predictor.OnSentenceStart(); UpdateScanning(); StartFieldWatcher(); };
            // Not while a dialog is open over it (ShowDialog disables its owner): putting the keyboard at the top of the
            // always-on-top windows then lifts it above that dialog, which opens or stays behind the keyboard.
            Activated   += (s, e) => { if (Enabled) ForceTopMost(); };
            KeyDown     += OnFormKeyDown;
            RegisterFocusHook();
            FormClosing += (s, e) =>
            {
                Lang.LanguageChanged -= onLangChanged;
                WordDatabase.Loaded  -= OnWordDatabaseLoaded;
                if (_hookHandle != IntPtr.Zero) { UnhookWinEvent(_hookHandle); _hookHandle = IntPtr.Zero; }
                _fieldWatcher?.Dispose();
                _toolTip?.Dispose();
                _slowTimer?.Stop();  _slowTimer?.Dispose();
                _dwellTimer?.Stop(); _dwellTimer?.Dispose();
                _scanTimer?.Stop();  _scanTimer?.Dispose();  _scanTimer = null;
                _gamepad?.Dispose(); _gamepad = null;
                _scanInput?.Uninstall(); _scanInput = null;
                _wpSaveTimer?.Stop(); _wpSaveTimer?.Dispose();
                // Final flush so learning from the last (up to) 30 s isn't lost.
                // Synchronous: the app is closing anyway, and the overlay file
                // only ever holds learned deltas, never a full corpus copy.
                // Wrapped: WriteSaveData can throw on I/O failure (locked file,
                // full disk), and an uncaught exception here would abort the
                // rest of this handler — skipping the window-size save, the
                // layout AutoSave, and the font/button disposal loops below.
                // Best-effort, same as SaveIfDirty's own catch: losing the last
                // ~30 s of learned words is acceptable, losing the layout/window
                // state and leaking GDI handles on every failed shutdown is not.
                if (!_resetting)    // a reset has saved or discarded them itself, and the files are gone
                    try { WordDatabase.SaveNow(); } catch (Exception ex) { Program.LogError("closing: saving the learned words", ex); }   // best effort, but not silent
                _window.WindowWidth  = Width;
                _window.WindowHeight = Height - ToolbarHeightForMode(_mode);
                AutoSave();
                _lastGearFont?.Dispose();
                foreach (var f in _fontCache.Values) f.Dispose();
                _fontCache.Clear();
                foreach (var f in _cornerFontCache.Values) f.Dispose();
                _cornerFontCache.Clear();
                // Dispose all remaining buttons (and their regions)
                foreach (var btn in _buttons.Values) { btn.Region?.Dispose(); btn.Dispose(); }
                _buttons.Clear();
            };
        }

        // ── Drag-to-move (used when title bar is hidden) ───────────────
        // Standard Windows technique: send WM_NCLBUTTONDOWN/HTCAPTION so the
        // OS moves the window exactly as if the user clicked the title bar.
        // This does not conflict with button Click events and works on all
        // controls regardless of mouse capture.

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION        = 2;

        /// <summary>
        /// Shows or hides the Windows title bar based on <see cref="PersonalSettings.HideTitlebar"/> (the person's).
        /// When hidden, <see cref="ForwardMouseEvents"/> lets the user drag the window by
        /// clicking on the toolbar or empty key areas.
        /// </summary>
        private void ApplyTitlebarState()
        {
            bool hide = _personal.HideTitlebar;
            FormBorderStyle = hide ? FormBorderStyle.None : FormBorderStyle.Sizable;
            // Both MaximizeBox and MinimizeBox must be true for the minimize
            // button to appear in the title bar. We allow maximize here —
            // the user can drag the keyboard back to their preferred size.
            MaximizeBox = !hide;
            MinimizeBox = !hide;
            ForceTopMost();
        }

        /// <summary>
        /// Creates the small gear (⚙) button that floats over the keyboard grid.
        /// <para>
        /// The gear button has three distinct behaviours depending on context:
        /// <list type="bullet">
        ///   <item><b>Left-click</b> — toggles Edit mode (or, when HoldToEdit is on, is
        ///   handled by a 1-second hold timer instead).</item>
        ///   <item><b>Right-click</b> — shows the gear context menu (currently: move gear).</item>
        ///   <item><b>Drag in Edit mode</b> — repositions the gear overlay to a different cell.</item>
        ///   <item><b>Drag in Normal mode</b> — drags the entire window.</item>
        /// </list>
        /// </para>
        /// <para>
        /// Note: the button is NOT added to <c>Controls</c> here. It is added at the end of
        /// <see cref="RebuildAllButtons"/> so it is always the last (topmost) control.
        /// </para>
        /// </summary>
        private void BuildGearButton()
        {
            _gearBtn = new NoActivateButton
            {
                Text      = "",              // owner-drawn via OnButtonPaint
                FlatStyle = FlatStyle.Flat,
                TabStop   = false,
                Margin    = new Padding(0),
                BackColor = StdKeyColor,
                // Use the cache so this Font is tracked and disposed with the rest.
                // LayoutButtons() will immediately replace it with the correct size.
                Font      = GetGearFont(10),
            };
            _gearBtn.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 120);
            _gearBtn.FlatAppearance.BorderSize  = 1;
            _gearBtn.AllowDrop = true;
            // Tag encodes the glyph and foreground colour for OnButtonPaint,
            // exactly like regular key buttons.
            _gearBtn.Tag   = ("⚙", "", "", StdFontColor, false, 0);
            _gearBtn.Paint += OnButtonPaint;

            // Left-click toggles edit mode (immediate), unless HoldToEdit is on —
            // in that case the Click event is suppressed and the timer handles it.
            _gearBtn.Click      += (s, e) =>
            {
                if (_personal.HoldToEdit) return;   // handled by _holdTimer instead
                SetMode(_mode == Mode.Edit ? Mode.Normal : Mode.Edit);
            };

            // Hold-to-edit timer: fires after 1 second when HoldToEdit setting is on.
            _holdTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _holdTimer.Tick += (s, e) =>
            {
                _holdTimer.Stop();
                _gearBtn.BackColor = _mode == Mode.Edit ? _gearEditBg : StdKeyColor; // restore colour
                SetMode(_mode == Mode.Edit ? Mode.Normal : Mode.Edit);
            };

            // Slow-keys timer: 50 ms tick counts up to SlowKeysMs threshold,
            // draws a bottom-bar progress indicator, then fires the key action.
            _slowTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _slowTimer.Tick += (s, e) =>
            {
                _slowElapsed += 50;
                _slowBtn?.Invalidate();
                if (_slowElapsed >= _personal.SlowKeysMs)
                {
                    var cell = _slowCell;
                    CancelSlowKey();
                    if (cell != null) OnKeyClick(cell);
                }
            };

            // Dwell timer: 50 ms tick counts up to DwellMs threshold,
            // draws a pie-arc progress overlay, then fires the key action.
            _dwellTimer = new System.Windows.Forms.Timer { Interval = 50 };
            _dwellTimer.Tick += (s, e) =>
            {
                _dwellElapsed += 50;
                _dwellBtn?.Invalidate();
                if (_dwellElapsed >= _personal.DwellMs)
                {
                    var cell = _dwellCell;
                    CancelDwell();
                    if (cell != null) OnKeyClick(cell);
                }
            };

            // Dual-mode drag handler:
            //   Edit mode  → drag the gear button to a new cell (DoDragDrop with GearDragToken)
            //   Other modes → drag the whole window (WM_NCLBUTTONDOWN on HTCAPTION)
            bool   gearArming  = false;
            Point  gearDownScr = Point.Empty;

            _gearBtn.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                gearArming  = true;
                gearDownScr = _gearBtn.PointToScreen(e.Location);
                if (_personal.HoldToEdit)
                {
                    // Visual feedback: darken button while the user holds it down.
                    _gearBtn.BackColor = Color.FromArgb(80, 80, 110);
                    _holdTimer.Start();
                }
            };
            _gearBtn.MouseMove += (s, e) =>
            {
                if (!gearArming || e.Button != MouseButtons.Left) { gearArming = false; return; }
                var cur = _gearBtn.PointToScreen(e.Location);
                if (Math.Abs(cur.X - gearDownScr.X) < 4 &&
                    Math.Abs(cur.Y - gearDownScr.Y) < 4) return;
                gearArming = false;
                _holdTimer.Stop();                              // cancel hold if user dragged
                _gearBtn.BackColor = _mode == Mode.Edit ? _gearEditBg : StdKeyColor;
                if (_mode == Mode.Edit)
                {
                    // Reposition gear by dragging — dropped cell becomes new gear home.
                    _gearBtn.DoDragDrop(_gearDragSentinel, DragDropEffects.Move);
                }
                else
                {
                    // Move the whole window (same as ForwardMouseEvents behaviour).
                    ReleaseCapture();
                    SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
                }
            };
            _gearBtn.MouseUp += (s, e) =>
            {
                gearArming = false;
                if (_holdTimer.Enabled)                        // released before 1 s — cancel
                {
                    _holdTimer.Stop();
                    _gearBtn.BackColor = _mode == Mode.Edit ? _gearEditBg : StdKeyColor;
                }
            };

            // NOTE: _gearBtn is NOT added to Controls here.
            // It is re-added at the end of RebuildAllButtons so it is always
            // the last control added — guaranteeing it sits on top in z-order.
        }

        /// <summary>
        /// Creates the thin coloured bar docked to the bottom of the window.
        /// It is hidden in Normal mode and shown in Edit mode as a
        /// visual indicator that the keyboard is not in its typing state.
        /// </summary>
        private void BuildEditStrip()
        {
            _editStrip = new Panel
            {
                Dock      = DockStyle.Bottom,
                Height    = 5,
                Visible   = false,
                BackColor = Color.Orange,
            };
            Controls.Add(_editStrip);
        }

        /// <summary>
        /// Creates the two toolbar panels that appear when Edit mode is active.
        /// <list type="bullet">
        ///   <item><c>_toolbar</c> (row 1) — file operations and mode-switch buttons.</item>
        ///   <item><c>_toolbarEdit</c> (row 2) — key/grid editing actions, visible only in Edit mode.</item>
        /// </list>
        /// Both panels use <c>DockStyle.None</c> and are positioned manually by
        /// <see cref="LayoutButtons"/> to guarantee a fixed top-to-bottom order.
        /// </summary>
        private void BuildToolbar()
        {
            _toolTip = new ToolTip { ShowAlways = true, AutoPopDelay = 6000, InitialDelay = 400, ReshowDelay = 200 };

            _toolbar = new Panel
            {
                Height    = 54,
                Dock      = DockStyle.None,   // positioned manually in LayoutButtons
                BackColor = Fluent.DarkBg,
                Visible   = false,
            };
            ForwardMouseEvents(_toolbar);
            BuildToolbarButtons();

            _toolbarEdit = new Panel
            {
                Height    = 54,
                Dock      = DockStyle.None,   // positioned manually in LayoutButtons
                BackColor = Fluent.DarkBg2,
                Visible   = false,
            };
            ForwardMouseEvents(_toolbarEdit);
            BuildToolbarEditButtons();

            // Both panels use DockStyle.None — LayoutButtons() positions them explicitly:
            //   _toolbar    at y=0                      (row 1: file/mode buttons)
            //   _toolbarEdit at y=_toolbar.Height       (row 2: key/grid actions)
            // This avoids the WinForms DockStyle.Top stacking-order ambiguity entirely.
            Controls.Add(_toolbar);
            Controls.Add(_toolbarEdit);
        }

        /// <summary>
        /// Splits a translated label at the first space so the emoji sits on its
        /// own line above the text: "✏ Edit" → "✏\nEdit".
        /// Labels without a space are returned unchanged.
        /// </summary>
        private static string TwoLine(string s)
        {
            int sp = s.IndexOf(' ');
            return sp < 0 ? s : s.Substring(0, sp) + "\n" + s.Substring(sp + 1);
        }

        /// <summary>
        /// Creates all buttons for toolbar row 1 (Load, Save, Undo, Redo, Edit, Keyboard, Exit)
        /// and the filename label, wires their click handlers, and subscribes to the panel's
        /// Resize event so buttons stay correctly positioned when the window is resized.
        /// </summary>
        private void BuildToolbarButtons()
        {
            ToolbarButton MakeBtn(string svgFile, string label)
            {
                var ico = SvgIconLoader.Load(svgFile, Color.White, 24);
                var b = new ToolbarButton { SvgFile = svgFile, IconImage = ico, Text = label };
                _toolbar.Controls.Add(b);
                return b;
            }

            _btnNew          = MakeBtn("file.svg",             Lang.T("tb: New"));
            _btnLoad         = MakeBtn("load.svg",            Lang.T("tb: Load"));
            // No Save: every change is saved at once (a ready-made or read-only keyboard becomes a copy in the person's folder); owner 2026-12-20.
            _btnUndo         = MakeBtn("undo.svg",            Lang.T("tb: Undo"));
            _btnRedo         = MakeBtn("redo.svg",            Lang.T("tb: Redo"));
            _btnEdit         = MakeBtn("editKey.svg",         Lang.T("tb: Edit"));
            _btnPersonal     = MakeBtn("personalSettings.svg",Lang.T("tb: Personal"));
            _btnEditKeyboard = MakeBtn("keyboardSettings.svg",Lang.T("tb: Keyboard"));
            _btnExitEdit     = MakeBtn("stopEditing.svg",     Lang.T("tb: Exit"));

            _lblFilename = new Label
            {
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(160, 170, 200),
                BackColor = Color.Transparent,
                Font      = new Font("Segoe UI", 11f),
                AutoSize  = false,
            };
            _toolbar.Controls.Add(_lblFilename);

            _btnNew.Click          += (s, e) => OpenNewWizard();
            _btnLoad.Click         += (s, e) => LoadSettings();
            _btnUndo.Click         += (s, e) => Undo();
            _btnRedo.Click         += (s, e) => Redo();
            _btnEdit.Click         += (s, e) => SetMode(Mode.Edit);
            _btnPersonal.Click     += (s, e) => OpenPersonalSettings();
            _btnEditKeyboard.Click += (s, e) => OpenKeyboardEditor();
            _btnExitEdit.Click     += (s, e) => SetMode(Mode.Normal);

            _toolbar.Resize += (s, e) => PositionToolbarControls();
        }

        // ── Toolbar layout (Edit mode) ──────────────────────────────
        // The keyboard can be narrow (a numeric one is under 500 px). Row 2 is split in two lines when it does not fit on one: the key actions
        // with the selected key, and the rows and columns under it. When the words do not fit either, the buttons show their icon only; the
        // name stays in the tooltip and for a screen reader.
        internal const int ToolbarWordsWidth = 500, ToolbarOneLineWidth = 800;
        private const int ToolbarLine = 54, ToolbarNextLine = 50;

        /// <summary>The height of the Edit toolbars for a window with this client width.</summary>
        internal static int ToolbarHeightFor(int clientWidth) => ToolbarLine + EditToolbarHeightFor(clientWidth);
        private static int EditToolbarHeightFor(int clientWidth) => clientWidth >= ToolbarOneLineWidth ? ToolbarLine : ToolbarLine + ToolbarNextLine;

        private static int IconButtonWidth(int clientWidth) => Math.Min(Touch.Target, (clientWidth - 4) / 9);      // nine on a line: a little under 44 only below 400 px

        private static void SetIconOnly(Panel bar, bool iconOnly)
        {
            foreach (var b in bar.Controls.OfType<ToolbarButton>())
                if (b.IconOnly != iconOnly) { b.IconOnly = iconOnly; b.Invalidate(); }
        }

        /// <summary>
        /// Lays out the row-1 toolbar buttons and filename label within the toolbar panel: New / Load / Undo / Redo at the left, Personal /
        /// Keyboard / Exit at the right, the filename label in the space between them.
        /// </summary>
        private void PositionToolbarControls()
        {
            const int h = 48, y = 3, gap = 2;
            int W = _toolbar.ClientSize.Width;
            if (W < 50) return;
            bool words = W >= ToolbarWordsWidth;
            int icon = IconButtonWidth(W);
            SetIconOnly(_toolbar, !words);

            int lx = 2;
            foreach (var (b, w) in new[] { (_btnNew, 56), (_btnLoad, 60), (_btnUndo, 64), (_btnRedo, 64) })
            { int bw = words ? w : icon; b.SetBounds(lx, y, bw, h); lx += bw + gap; }

            // From the right edge inward. The Edit button is not in it: this bar is only there in Edit mode.
            int rx = W - 2 + gap;
            foreach (var (b, w) in new[] { (_btnExitEdit, 65), (_btnEditKeyboard, 84), (_btnPersonal, 78) })
            { int bw = words ? w : icon; rx -= gap + bw; b.SetBounds(rx, y, bw, h); }

            int lblX = lx + 4;
            _lblFilename.SetBounds(lblX, y, Math.Max(0, rx - gap - lblX), h);
        }

        /// <summary>
        /// Creates all buttons for toolbar row 2 (key actions on the left, grid actions on the
        /// right, selected-key info label in the middle), wires their click handlers, and
        /// sets initial tooltip text.
        /// </summary>
        private void BuildToolbarEditButtons()
        {
            ToolbarButton MakeBtn(string svgFile, string label)
            {
                var ico = SvgIconLoader.Load(svgFile, Color.White, 24);
                var b = new ToolbarButton { SvgFile = svgFile, IconImage = ico, Text = label };
                _toolbarEdit.Controls.Add(b);
                return b;
            }

            // ── Key action buttons (left) ──────────────────────────────
            _btnKeyEdit   = MakeBtn("editKey.svg",        Lang.T("tb: Edit key"));
            _btnKeyRemove = MakeBtn("removeKey.svg",      Lang.T("tb: Remove"));
            _btnCopyFmt   = MakeBtn("copyFormatting.svg", Lang.T("tb: Copy fmt"));
            _btnCopyKey   = MakeBtn("copy.svg",           Lang.T("tb: Copy key"));

            // ── Selected key chip (middle, flexible) ───────────────────
            // Owner-drawn panel that paints the selected key as a styled
            // mini chip so the user immediately understands which key is active.
            var chip = new KeyChipPanel { BackColor = Color.Transparent };
            chip.Paint += OnSelectedKeyPaint;
            _lblSelectedKey = chip;
            _toolbarEdit.Controls.Add(_lblSelectedKey);

            // ── Grid action buttons (right) ────────────────────────────
            // Combined icons: two MDL2 glyphs side-by-side in the icon area.
            // + direction = insert;  trash alone = delete (different per row/col label);
            // merge + direction arrow = merge that way;  split stays single.
            _btnAddRowAbove = MakeBtn("insertRowAbove .svg", Lang.T("tb: Row ↑"));
            _btnAddRowBelow = MakeBtn("insertRowBelow.svg",  Lang.T("tb: Row ↓"));
            _btnAddColLeft  = MakeBtn("insertColLeft.svg",   Lang.T("tb: Col ←"));
            _btnAddColRight = MakeBtn("insertColRight.svg",  Lang.T("tb: Col →"));
            _btnRemoveRow   = MakeBtn("deleteRow.svg",       Lang.T("tb: Del ─"));
            _btnRemoveCol   = MakeBtn("deleteColumn.svg",    Lang.T("tb: Del │"));
            _btnMergeRight  = MakeBtn("mergeRight .svg",     Lang.T("tb: Merge →"));
            _btnMergeDown   = MakeBtn("mergeDown .svg",      Lang.T("tb: Merge ↓"));
            _btnSplitCell   = MakeBtn("splitCell.svg",       Lang.T("tb: Split"));

            // ── Wire key action handlers ───────────────────────────────
            _btnKeyEdit.Click += (s, e) =>
            {
                if (_selectedCell != null) OpenEditor(_selectedCell);
            };
            _btnKeyRemove.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                var cell = _selectedCell;
                if (cell.ColSpan > 1 || cell.RowSpan > 1)
                {
                    FillFreedSpanCells(cell, 1, 1);
                    cell.ColSpan = 1; cell.RowSpan = 1;
                }
                cell.Props = new KeyProps("", "");
                _latchedMods.Remove(cell); _lockedMods.Remove(cell);
                _selectedCell = null;
                NormaliseWPSlots();
                LayoutButtons(); RefreshAllButtons(skipFontCalc: true); SyncPredictorSlotCount(); AutoSave();
            };
            _btnCopyFmt.Click += (s, e) =>
            {
                if (_fmtPaintMode)
                {
                    // Second click cancels paint mode
                    _fmtPaintMode = false;
                    UpdatePaintModeCursors();
                    RefreshToolbarEditState();
                    return;
                }
                if (_selectedCell == null) return;
                var p = _selectedCell.Props;
                _copiedFormatting = new KeyProps("", "")
                {
                    FontName = p.FontName, FontSize = p.FontSize,
                    FontColor = p.FontColor, KeyColor = p.KeyColor,
                    BorderColor = p.BorderColor, BorderThickness = p.BorderThickness,
                    GroupName = p.GroupName,
                };
                _fmtPaintMode = true;
                UpdatePaintModeCursors();
                RefreshToolbarEditState();
            };
            _btnCopyKey.Click += (s, e) =>
            {
                if (_keyPaintMode)
                {
                    _keyPaintMode = false;
                    UpdateKeyPaintModeCursors();
                    RefreshToolbarEditState();
                    return;
                }
                if (_selectedCell == null) return;
                _copiedKey = _selectedCell.Props.Clone();
                _keyPaintMode = true;
                UpdateKeyPaintModeCursors();
                RefreshToolbarEditState();
            };

            // ── Wire grid action handlers ──────────────────────────────
            _btnAddRowAbove.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                _layout.InsertRow(_selectedCell.Row, true,  _theme); RebuildAllButtons(); AutoSave();
            };
            _btnAddRowBelow.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                _layout.InsertRow(_selectedCell.Row, false, _theme); RebuildAllButtons(); AutoSave();
            };
            _btnAddColLeft.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                _layout.InsertCol(_selectedCell.Col, true,  _theme); RebuildAllButtons(); AutoSave();
            };
            _btnAddColRight.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                _layout.InsertCol(_selectedCell.Col, false, _theme); RebuildAllButtons(); AutoSave();
            };
            _btnRemoveRow.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                if (_layout.RemoveRow(_selectedCell.Row)) { _selectedCell = null; RebuildAllButtons(); AutoSave(); }
            };
            _btnRemoveCol.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                if (_layout.RemoveCol(_selectedCell.Col)) { _selectedCell = null; RebuildAllButtons(); AutoSave(); }
            };
            _btnMergeRight.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                if (_layout.MergeRight(_selectedCell.Row, _selectedCell.Col)) { RebuildAllButtons(); AutoSave(); }
            };
            _btnMergeDown.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                if (_layout.MergeDown(_selectedCell.Row, _selectedCell.Col)) { RebuildAllButtons(); AutoSave(); }
            };
            _btnSplitCell.Click += (s, e) =>
            {
                if (_selectedCell == null) return;
                PushUndo();
                _layout.SplitCell(_selectedCell.Row, _selectedCell.Col, _theme);
                _selectedCell = null; RebuildAllButtons(); AutoSave();
            };

            _toolbarEdit.Resize += (s, e) => PositionToolbarEditControls();

            // Set initial tooltip text (also called on every language change)
            RefreshToolbarTooltips();
        }

        /// <summary>
        /// Lays out the row-2 toolbar buttons and the selected-key chip: the key actions at the left, the rows and columns at the right with the
        /// chip between them, or on a line of their own when the bar is narrow (see <see cref="ToolbarOneLineWidth"/>).
        /// </summary>
        private void PositionToolbarEditControls()
        {
            const int h = 48, y = 3, gap = 2;
            int W = _toolbarEdit.ClientSize.Width;
            if (W < 100) return;
            bool words = W >= ToolbarWordsWidth, oneLine = W >= ToolbarOneLineWidth;
            int icon = IconButtonWidth(W);
            SetIconOnly(_toolbarEdit, !words);

            int lx = 2;
            foreach (var (b, w) in new[] { (_btnKeyEdit, 62), (_btnKeyRemove, 52), (_btnCopyFmt, 58), (_btnCopyKey, 58) })
            { int bw = words ? w : icon; b.SetBounds(lx, y, bw, h); lx += bw + gap; }

            var grid = new[] { (_btnAddRowAbove, 48), (_btnAddRowBelow, 48), (_btnAddColLeft, 48), (_btnAddColRight, 48), (_btnRemoveRow, 52), (_btnRemoveCol, 52),
                               (_btnMergeRight, 52), (_btnMergeDown, 52), (_btnSplitCell, 54) };
            int gridGap = !words && 9 * (icon + gap) > W ? 0 : gap;
            int gridWidth = grid.Sum(g => (words ? g.Item2 : icon) + gridGap) - gridGap;
            int right = oneLine ? W - 2 - gridWidth : W - 2;          // where the chip ends
            int gx = oneLine ? right : 2, gy = oneLine ? y : y + ToolbarNextLine;
            foreach (var (b, w) in grid)
            { int bw = words ? w : icon; b.SetBounds(gx, gy, bw, h); gx += bw + gridGap; }

            int chipX = lx + 4;
            _lblSelectedKey.SetBounds(chipX, y, Math.Max(0, right - 4 - chipX), h);
        }

        /// <summary>
        /// Re-reads all toolbar button labels and tooltips from the translation system
        /// and forces a repaint. Called whenever the UI language is changed at runtime.
        /// </summary>
        private void RefreshToolbarButtonLabels()
        {
            // Row 1 button labels
            if (_btnNew          != null) _btnNew.Text          = Lang.T("tb: New");
            if (_btnLoad         != null) _btnLoad.Text         = Lang.T("tb: Load");
            if (_btnUndo         != null) _btnUndo.Text         = Lang.T("tb: Undo");
            if (_btnRedo         != null) _btnRedo.Text         = Lang.T("tb: Redo");
            if (_btnEdit         != null) _btnEdit.Text         = Lang.T("tb: Edit");
            if (_btnPersonal     != null) _btnPersonal.Text     = Lang.T("tb: Personal");
            if (_btnEditKeyboard != null) _btnEditKeyboard.Text = Lang.T("tb: Keyboard");
            if (_btnExitEdit     != null) _btnExitEdit.Text     = Lang.T("tb: Exit");

            // Row 2 — key actions
            if (_btnKeyEdit   != null) _btnKeyEdit.Text   = Lang.T("tb: Edit key");
            if (_btnKeyRemove != null) _btnKeyRemove.Text = Lang.T("tb: Remove");
            if (_btnCopyFmt   != null) _btnCopyFmt.Text   = Lang.T("tb: Copy fmt");
            if (_btnCopyKey   != null) _btnCopyKey.Text   = Lang.T("tb: Copy key");

            // Row 2 — grid actions
            if (_btnAddRowAbove != null) _btnAddRowAbove.Text = Lang.T("tb: Row ↑");
            if (_btnAddRowBelow != null) _btnAddRowBelow.Text = Lang.T("tb: Row ↓");
            if (_btnAddColLeft  != null) _btnAddColLeft.Text  = Lang.T("tb: Col ←");
            if (_btnAddColRight != null) _btnAddColRight.Text = Lang.T("tb: Col →");
            if (_btnRemoveRow   != null) _btnRemoveRow.Text   = Lang.T("tb: Del ─");
            if (_btnRemoveCol   != null) _btnRemoveCol.Text   = Lang.T("tb: Del │");
            if (_btnMergeRight  != null) _btnMergeRight.Text  = Lang.T("tb: Merge →");
            if (_btnMergeDown   != null) _btnMergeDown.Text   = Lang.T("tb: Merge ↓");
            if (_btnSplitCell   != null) _btnSplitCell.Text   = Lang.T("tb: Split");

            // Force repaint so new labels are visible immediately
            _toolbar?.Invalidate(true);
            _toolbarEdit?.Invalidate(true);

            // Tooltips
            RefreshToolbarTooltips();
        }

        /// <summary>
        /// Assigns translated tooltip strings to every toolbar button.
        /// Also called from <see cref="RefreshToolbarButtonLabels"/> so tooltips stay in
        /// sync when the language changes.
        /// </summary>
        private void RefreshToolbarTooltips()
        {
            if (_toolTip == null || _btnEdit == null) return;

            // Row 1
            _toolTip.SetToolTip(_btnNew,       Lang.T("tip: New"));
            _toolTip.SetToolTip(_btnLoad,      Lang.T("tip: Load"));
            _toolTip.SetToolTip(_btnUndo,      Lang.T("tip: Undo"));
            _toolTip.SetToolTip(_btnRedo,      Lang.T("tip: Redo"));
            _toolTip.SetToolTip(_btnEdit,         Lang.T("tip: Edit mode"));
            _toolTip.SetToolTip(_btnPersonal,     Lang.T("tip: Personal settings"));
            _toolTip.SetToolTip(_btnEditKeyboard, Lang.T("tip: Edit Keyboard"));
            _toolTip.SetToolTip(_btnExitEdit,     Lang.T("tip: Exit edit mode"));

            if (_btnKeyEdit == null) return;

            // Row 2 — key actions
            _toolTip.SetToolTip(_btnKeyEdit,   Lang.T("tip: Edit key"));
            _toolTip.SetToolTip(_btnKeyRemove, Lang.T("tip: Remove key"));
            _toolTip.SetToolTip(_btnCopyFmt,   Lang.T("tip: Copy formatting"));
            _toolTip.SetToolTip(_btnCopyKey,   Lang.T("tip: Copy key"));

            // Row 2 — grid actions
            _toolTip.SetToolTip(_btnAddRowAbove, Lang.T("tip: Insert row above"));
            _toolTip.SetToolTip(_btnAddRowBelow, Lang.T("tip: Insert row below"));
            _toolTip.SetToolTip(_btnAddColLeft,  Lang.T("tip: Insert column left"));
            _toolTip.SetToolTip(_btnAddColRight, Lang.T("tip: Insert column right"));
            _toolTip.SetToolTip(_btnRemoveRow,   Lang.T("tip: Remove row"));
            _toolTip.SetToolTip(_btnRemoveCol,   Lang.T("tip: Remove column"));
            _toolTip.SetToolTip(_btnMergeRight,  Lang.T("tip: Merge right"));
            _toolTip.SetToolTip(_btnMergeDown,   Lang.T("tip: Merge down"));
            _toolTip.SetToolTip(_btnSplitCell,   Lang.T("tip: Split cell"));
        }

        // ── Rebuild all buttons ──────────────────────────────────────

        /// <summary>
        /// Discards all existing key buttons and creates fresh ones from the current layout.
        /// <para>
        /// This is the "nuclear option" — call it after loading a new layout or making
        /// structural changes (row/column insert/delete, span changes). For lighter updates
        /// (colour or label changes only) use <see cref="RefreshAllButtons"/> instead.
        /// </para>
        /// <para>
        /// The gear button is always added last so it stays on top in z-order regardless
        /// of how many key buttons exist.
        /// </para>
        /// </summary>
        private void RebuildAllButtons()
        {
            CancelSlowKey();
            CancelDwell();
            // Renumber WP slots to 0, 1, 2, … on every rebuild so hand-edited XML
            // with duplicate or out-of-order slots is silently corrected at load time.
            NormaliseWPSlots();

            // Warn (debug log) when more than 10 WP cells exist after renumbering.
            // Slots ≥ 10 are silently ignored by the predictor and HandleKeyPress.
            int wpCount = _layout.Cells.Count(c =>
                c.Props.Send != null &&
                c.Props.Send.StartsWith("wp:", StringComparison.Ordinal) &&
                int.TryParse(c.Props.Send.Substring(3), out _));
            if (wpCount > 10)
                System.Diagnostics.Debug.WriteLine(
                    $"[WP] Layout contains {wpCount} word-prediction cells; " +
                    $"only the first 10 (slots 0–9) will function. " +
                    $"The remaining {wpCount - 10} cell(s) are non-functional.");

            SuspendLayout();
            foreach (var btn in _buttons.Values) { Controls.Remove(btn); btn.Dispose(); }
            _buttons.Clear();
            // Clear font caches when rebuilding — old layout may have used different fonts/sizes.
            foreach (var f in _fontCache.Values) f.Dispose();
            _fontCache.Clear();
            foreach (var f in _cornerFontCache.Values) f.Dispose();
            _cornerFontCache.Clear();
            // Rebuild the O(1) group dictionary for the (possibly new) layout.
            RebuildGroupDict();
            _latchedMods.RemoveWhere(c => !_layout.Cells.Contains(c));
            _lockedMods.RemoveWhere(c  => !_layout.Cells.Contains(c));

            bool shifted = ShiftActive, altGr = AltGrActive;
            foreach (var cell in _layout.Cells)
            {
                var btn = CreateButton(cell, shifted, altGr);
                _buttons[cell] = btn;
                Controls.Add(btn);
            }
            // Re-add gear button LAST so it is always on top in z-order.
            // Removing and re-adding is more reliable than BringToFront when
            // controls are added/removed dynamically.
            Controls.Remove(_gearBtn);
            Controls.Add(_gearBtn);
            ResumeLayout();
            if (IsHandleCreated) LayoutButtons();

            // Rebuild the 2-D grid-navigation map to match the (possibly new) cell structure.
            RebuildCellMap();

            // Tell the predictor how many slots this layout actually uses so it
            // generates enough predictions (max slot index + 1, capped at 10).
            SyncPredictorSlotCount();
            _scanner?.SetRows(BuildScanRows());
        }

        /// <summary>
        /// Scans the current layout for wp: keys and updates the predictor's
        /// slot count to match.  Call after any change that may add or remove
        /// word-prediction keys (rebuild, load, or key-editor save).
        /// </summary>
        private void SyncPredictorSlotCount()
        {
            int maxWpSlot = -1;
            foreach (var cell in _layout.Cells)
                if (cell.Props.Send != null &&
                    cell.Props.Send.StartsWith("wp:") &&
                    int.TryParse(cell.Props.Send.Substring(3), out int s) &&
                    s > maxWpSlot)
                    maxWpSlot = s;
            if (maxWpSlot >= 0)
                _predictor.SetSlotCount(maxWpSlot + 1);
        }

        /// <summary>
        /// Re-numbers wp: cells so slots are contiguous (0, 1, 2, …).
        /// Call after any edit that may remove or reorder word-prediction keys.
        /// </summary>
        private void NormaliseWPSlots()
        {
            var wpCells = _layout.Cells
                .Where(c => c.Props.Send != null &&
                            c.Props.Send.StartsWith("wp:", StringComparison.Ordinal) &&
                            int.TryParse(c.Props.Send.Substring(3), out _))
                .OrderBy(c => c.Row).ThenBy(c => c.Col)
                .ToList();
            for (int i = 0; i < wpCells.Count; i++)
                wpCells[i].Props.Send = "wp:" + i;
        }

        /// <summary>
        /// Creates a single keyboard button for the given <paramref name="cell"/> and
        /// wires all mouse event handlers needed for Normal and Edit mode.
        /// <para>
        /// Uses <see cref="NoActivateButton"/> so clicking the key never steals focus from
        /// the application the user is typing into.
        /// </para>
        /// <para>
        /// Drag-to-swap: in Edit mode, dragging beyond the system drag threshold starts a
        /// <c>DoDragDrop</c> operation that passes the source <see cref="GridCell"/> as data.
        /// The corresponding <c>DragDrop</c> handler on the target button calls
        /// <see cref="SwapCells"/>.
        /// </para>
        /// </summary>
        /// <param name="cell">The grid cell this button represents.</param>
        /// <param name="shifted">Whether Shift is currently active (affects the displayed label).</param>
        /// <param name="altGr">Whether AltGr is currently active.</param>
        private Button CreateButton(GridCell cell, bool shifted, bool altGr)
        {
            var p   = cell.Props;
            // NoActivateButton overrides WM_MOUSEACTIVATE → MA_NOACTIVATE so
            // clicking a key never steals focus from the target application.
            var btn = new NoActivateButton
            {
                Text      = "",  // cleared by UpdateCornerTag; we owner-draw via OnButtonPaint
                FlatStyle = FlatStyle.Flat, TabStop = false, Margin = new Padding(0),
                AutoSize  = false,
                AllowDrop = true,  // needed for drag-to-swap in Edit mode
            };
            btn.FlatAppearance.BorderSize = 1;
            ApplyPropsToButton(btn, p, false);
            ApplyEmptyKeyStyle(btn, p);

            btn.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (_mode == Mode.Edit)
                {
                    _selectedCell = cell;
                    if (_focusedToolbarBtn != null)
                    {
                        _focusedToolbarBtn.HasNavFocus = false;
                        _focusedToolbarBtn.Invalidate();
                        _focusedToolbarBtn = null;
                    }
                    UpdateSelectedKeyLabel();

                    if (_fmtPaintMode)
                    {
                        ApplyFormatPainter(cell);
                        _fmtPaintMode = false;
                        UpdatePaintModeCursors();
                        RefreshToolbarEditState();
                        LayoutButtons(); RefreshAllButtons(skipFontCalc: true);
                        return;
                    }
                    if (_keyPaintMode)
                    {
                        if (_copiedKey != null)
                        {
                            // Guard: pasting a WP cell onto a non-WP cell when all 10 slots are taken
                            bool copiedIsWP = _copiedKey.Send != null &&
                                              _copiedKey.Send.StartsWith("wp:", StringComparison.Ordinal);
                            bool targetIsWP = cell.Props.Send != null &&
                                              cell.Props.Send.StartsWith("wp:", StringComparison.Ordinal);
                            if (copiedIsWP && !targetIsWP)
                            {
                                int wpCount = _layout.Cells.Count(c =>
                                    c != cell &&
                                    c.Props.Send != null &&
                                    c.Props.Send.StartsWith("wp:", StringComparison.Ordinal));
                                if (wpCount >= 10)
                                {
                                    MessageBox.Show(
                                        DialogOwner(),
                                        Lang.T("WP paste full msg"),
                                        Lang.T("WP paste full title"),
                                        MessageBoxButtons.OK,
                                        MessageBoxIcon.Warning);
                                    _keyPaintMode = false;
                                    UpdateKeyPaintModeCursors();
                                    RefreshToolbarEditState();
                                    return;
                                }
                            }
                            PushUndo();
                            cell.Props = _copiedKey.Clone();
                            _latchedMods.Remove(cell); _lockedMods.Remove(cell);
                            NormaliseWPSlots();
                            SyncPredictorSlotCount(); AutoSave();
                        }
                        _keyPaintMode = false;
                        UpdateKeyPaintModeCursors();
                        RefreshToolbarEditState();
                        LayoutButtons(); RefreshAllButtons(skipFontCalc: true);
                        return;
                    }

                    RefreshAllButtons();        // redraws selection border
                    RefreshToolbarEditState();  // updates enabled states

                    if (e.Clicks == 2)
                    {
                        _dragCandidate = null;
                        OpenEditor(cell);
                    }
                    else
                    {
                        // Record as drag candidate; actual drag starts on MouseMove
                        // once the system drag threshold is crossed.
                        _dragCandidate = cell;
                        _dragStartPt   = btn.PointToScreen(e.Location);
                    }
                }
                else
                {
                    if (SlowKeysActive)
                    {
                        _slowCell    = cell;
                        _slowBtn     = btn;
                        _slowElapsed = 0;
                        _slowTimer.Start();
                    }
                    else
                    {
                        OnKeyClick(cell);
                    }
                }
            };

            btn.MouseMove += (s, e) =>
            {
                if (_mode != Mode.Edit) return;
                if (e.Button != MouseButtons.Left) return;
                if (_dragCandidate == null) return;

                // Only start drag once mouse has moved beyond the system threshold
                var cur = btn.PointToScreen(e.Location);
                var sz  = SystemInformation.DragSize;
                if (Math.Abs(cur.X - _dragStartPt.X) < sz.Width &&
                    Math.Abs(cur.Y - _dragStartPt.Y) < sz.Height) return;

                var src = _dragCandidate;
                _dragCandidate = null;

                // DoDragDrop blocks until drop or cancel; pass the source GridCell as data
                btn.DoDragDrop(src, DragDropEffects.Move);
            };

            btn.MouseUp += (s, e) =>
            {
                _dragCandidate = null;
                if (_slowCell == cell) CancelSlowKey();
            };

            btn.MouseEnter += (s, e) =>
            {
                if (_mode != Mode.Normal || !DwellActive) return;
                _dwellCell    = cell;
                _dwellBtn     = btn;
                _dwellElapsed = 0;
                _dwellTimer.Start();
            };
            btn.MouseLeave += (s, e) =>
            {
                if (_dwellCell == cell) CancelDwell();
            };

            // ── Drop target events ────────────────────────────────────
            btn.DragEnter += (s, e) =>
            {
                if (_mode != Mode.Edit) { e.Effect = DragDropEffects.None; return; }

                bool isGear = e.Data.GetDataPresent(typeof(GearDragToken));
                bool isKey  = e.Data.GetDataPresent(typeof(GridCell));

                if (!isGear && !isKey) { e.Effect = DragDropEffects.None; return; }
                if (isKey)
                {
                    var src = (GridCell)e.Data.GetData(typeof(GridCell));
                    if (src == cell) { e.Effect = DragDropEffects.None; return; }
                }

                e.Effect = DragDropEffects.Move;
                // Highlight the drop target with a bright border
                btn.FlatAppearance.BorderColor = Color.Gold;
                btn.FlatAppearance.BorderSize  = 3;
                btn.Invalidate();
            };

            btn.DragLeave += (s, e) =>
            {
                // Restore the button's normal appearance
                ApplyPropsToButton(btn, cell.Props, _latchedMods.Contains(cell), _lockedMods.Contains(cell));
                ApplyEmptyKeyStyle(btn, cell.Props);
                btn.Invalidate();
            };

            btn.DragDrop += (s, e) =>
            {
                // Restore border first (DragLeave does not fire when drop succeeds)
                ApplyPropsToButton(btn, cell.Props, false);
                ApplyEmptyKeyStyle(btn, cell.Props);

                if (_mode != Mode.Edit) return;

                // Gear-reposition drop: move gear to this cell, stay in Edit mode.
                if (e.Data.GetDataPresent(typeof(GearDragToken)))
                {
                    _meta.GearRow = cell.Row;
                    _meta.GearCol = cell.Col;
                    LayoutButtons();       // reposition gear overlay immediately
                    RefreshAllButtons(skipFontCalc: true);
                    AutoSave();
                    return;
                }

                if (!e.Data.GetDataPresent(typeof(GridCell))) return;
                var src = (GridCell)e.Data.GetData(typeof(GridCell));
                if (src == null || src == cell) return;

                SwapCells(src, cell);
            };

            btn.Paint += OnButtonPaint;
            return btn;
        }

        /// <summary>
        /// <summary>
        /// Removes any cells (and their buttons) that fall inside <paramref name="cell"/>'s
        /// current span, excluding the cell itself.
        /// Call this AFTER setting the new (larger) span values so the correct area is swept.
        /// This is the mirror of <see cref="FillFreedSpanCells"/>: where that method creates
        /// cells when a span shrinks, this one removes them when a span grows.
        /// </summary>
        private void AbsorbCoveredCells(GridCell cell)
        {
            var toRemove = new List<GridCell>();
            foreach (var other in _layout.Cells)
            {
                if (other == cell) continue;
                if (other.Row >= cell.Row && other.Row < cell.Row + cell.RowSpan &&
                    other.Col >= cell.Col && other.Col < cell.Col + cell.ColSpan)
                    toRemove.Add(other);
            }
            foreach (var r in toRemove)
            {
                _layout.Cells.Remove(r);
                if (_buttons.TryGetValue(r, out var oldBtn))
                {
                    Controls.Remove(oldBtn);
                    oldBtn.Dispose();
                    _buttons.Remove(r);
                }
                _latchedMods.Remove(r);
                _lockedMods.Remove(r);
            }
        }

        /// <summary>
        /// Fills any grid positions that fall inside <paramref name="cell"/>'s current span
        /// but would be outside a new span of <paramref name="newColSpan"/> × <paramref name="newRowSpan"/>
        /// with fresh empty GridCells + buttons.  Call this BEFORE shrinking the span.
        /// </summary>
        private void FillFreedSpanCells(GridCell cell, int newColSpan, int newRowSpan)
        {
            bool shifted = ShiftActive, altGr = AltGrActive;

            for (int dr = 0; dr < cell.RowSpan; dr++)
            {
                for (int dc = 0; dc < cell.ColSpan; dc++)
                {
                    if (dr == 0 && dc == 0) continue;           // top-left stays with the cell
                    if (dr < newRowSpan && dc < newColSpan) continue; // still inside new span

                    int nr = cell.Row + dr;
                    int nc = cell.Col + dc;
                    if (nr >= _layout.Rows || nc >= _layout.Cols) continue;

                    // Don't double-create if a cell already exists at this position
                    bool exists = false;
                    foreach (var c in _layout.Cells)
                        if (c.Row == nr && c.Col == nc) { exists = true; break; }
                    if (exists) continue;

                    var emptyCell = new GridCell(nr, nc, new KeyProps("", ""), 1, 1);
                    _layout.Cells.Add(emptyCell);

                    var newBtn = CreateButton(emptyCell, shifted, altGr);
                    _buttons[emptyCell] = newBtn;
                    Controls.Add(newBtn);
                    Controls.SetChildIndex(_gearBtn, 0); // keep gear on top
                }
            }
        }

        /// <summary>
        /// Swaps the content of two grid cells.
        /// If the source has a span larger than 1×1 it is first shrunk to 1×1.
        /// Clears all modifier latch/lock state since a modifier key may have moved.
        /// </summary>
        private void SwapCells(GridCell src, GridCell tgt)
        {
            PushUndo();
            // Resize source to 1×1 before swapping if it currently spans multiple cells.
            // The extra positions that were covered by the span become independent empty
            // cells; create a GridCell + Button for each so they remain reachable.
            if (src.ColSpan > 1 || src.RowSpan > 1)
            {
                FillFreedSpanCells(src, 1, 1);
                src.ColSpan = 1;
                src.RowSpan = 1;
            }

            // Swap Props
            var tmpProps  = src.Props;
            src.Props     = tgt.Props;
            tgt.Props     = tmpProps;

            // Swap spans (source is already 1×1; target keeps its original span)
            (src.ColSpan, tgt.ColSpan) = (tgt.ColSpan, src.ColSpan);
            (src.RowSpan, tgt.RowSpan) = (tgt.RowSpan, src.RowSpan);

            // src has inherited tgt's original span and may now overlap empty cells
            // that FillFreedSpanCells previously created. Remove them.
            AbsorbCoveredCells(src);

            // A modifier key may have moved to a different cell — clear all state
            _latchedMods.Clear();
            _lockedMods.Clear();

            LayoutButtons();
            RefreshAllButtons(skipFontCalc: true);
            AutoSave();
        }

        /// <summary>
        /// Attaches drag-to-move to any child control using the WM_NCLBUTTONDOWN
        /// technique. A 4px movement threshold separates drags from clicks, so
        /// button Click events still fire normally on short presses.
        /// Works whether the title bar is shown or hidden.
        /// </summary>
        private void ForwardMouseEvents(Control ctrl)
        {
            bool   arming  = false;
            Point  downScr = Point.Empty;

            ctrl.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                arming  = true;
                downScr = ctrl.PointToScreen(e.Location);
            };
            ctrl.MouseMove += (s, e) =>
            {
                if (!arming) return;
                var cur = ctrl.PointToScreen(e.Location);
                if (Math.Abs(cur.X - downScr.X) < 4 &&
                    Math.Abs(cur.Y - downScr.Y) < 4) return;
                // Movement threshold exceeded — initiate system window move.
                arming = false;
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            };
            ctrl.MouseUp += (s, e) => { arming = false; };
        }

        /// <summary>
        /// Empty keys (no Label and no Send): invisible/disabled in Normal mode,
        /// visible gray placeholder in Edit mode.
        /// </summary>
        private bool IsEmptyKey(KeyProps p) =>
            string.IsNullOrEmpty(p.Label) && string.IsNullOrEmpty(p.Send);

        private void ApplyEmptyKeyStyle(Button btn, KeyProps p)
        {
            if (!IsEmptyKey(p)) return;
            if (_mode == Mode.Edit)
            {
                btn.Visible   = true;   // restore visibility — btn may have been hidden in Normal mode
                btn.Enabled   = true;
                btn.BackColor = Color.FromArgb(55, 55, 75);
                btn.ForeColor = Color.FromArgb(110, 110, 130);
                btn.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 100);
                btn.FlatAppearance.BorderSize  = 1;
                btn.Text = "";
            }
            else
            {
                // Make the blank cell button fully invisible — the gear button
                // is added on top of it as the last control in Controls, but
                // a disabled FlatStyle button still paints itself and can
                // obscure whatever is beneath it on some Windows themes.
                btn.Visible = false;
            }
        }

        // ── Layout ───────────────────────────────────────────────────
        // The gear button is a floating overlay, not part of the grid.
        // It is positioned over the designated "gear cell" (default: row 0, last column).
        // That cell is kept blank in the XML (Label="" Send="") so it acts
        // as a reserved slot — invisible in normal mode, the gear sits on top.
        /// <summary>
        /// Computes and assigns pixel bounds to every key button and the gear overlay.
        /// <para>
        /// The available space (window minus toolbar height and padding) is divided equally
        /// among all grid columns and rows. Multi-cell spans receive proportionally larger bounds.
        /// This method is called on every resize, mode change, and after structural edits.
        /// </para>
        /// </summary>
        private void LayoutButtons()
        {
            int rows = _layout.Rows, cols = _layout.Cols;
            if (rows == 0 || cols == 0) return;
            if (ClientSize.Width < 50 || ClientSize.Height < 50) return;

            // Position toolbar panels explicitly (DockStyle.None) so the row order is
            // always deterministic: _toolbar (row 1) at y=0, _toolbarEdit (row 2) below it.
            int th = 0;
            int W  = ClientSize.Width;
            if (_toolbar != null && _toolbar.Visible)
            {
                _toolbar.SetBounds(0, 0, W, _toolbar.Height);
                th += _toolbar.Height;
                PositionToolbarControls();
            }
            if (_toolbarEdit != null && _toolbarEdit.Visible)
            {
                _toolbarEdit.SetBounds(0, th, W, EditToolbarHeightFor(W));
                th += _toolbarEdit.Height;
                PositionToolbarEditControls();
            }

            // No extra column reserved — gear overlays the top-right grid cell
            int usableW = ClientSize.Width  - Pad * 2 - Gap * (cols - 1);
            int usableH = ClientSize.Height - th - Pad * 2 - Gap * (rows - 1);
            float cellW = Math.Max(8f, (float)usableW / cols);
            float cellH = Math.Max(8f, (float)usableH / rows);

            bool shifted = ShiftActive, altGr = AltGrActive;
            var placed = new HashSet<GridCell>();

            SuspendLayout();
            try
            {
                foreach (var cell in _layout.Cells)
                {
                    if (!_buttons.TryGetValue(cell, out var btn)) continue;
                    if (placed.Contains(cell)) continue;
                    placed.Add(cell);

                    int x = Pad + (int)(cell.Col * (cellW + Gap));
                    int y = th + Pad + (int)(cell.Row * (cellH + Gap));
                    int w = Math.Max(8, (int)(cell.ColSpan * cellW + (cell.ColSpan - 1) * Gap));
                    int h = Math.Max(8, (int)(cell.RowSpan * cellH + (cell.RowSpan - 1) * Gap));

                    // Capture current size BEFORE SetBounds so we can skip the
                    // Region rebuild when the button dimensions haven't changed.
                    // Disposing + recreating a Region is a GDI syscall; doing it
                    // for all ~40 buttons on every resize tick was the main cause
                    // of the slowdown introduced by the GDI-leak fix.
                    int prevW = btn.Width, prevH = btn.Height;
                    btn.SetBounds(x, y, w, h);
                    if (w > 8 && h > 8 && (prevW != w || prevH != h || btn.Region == null))
                    {
                        // Dispose the old Region before replacing — WinForms does not
                        // automatically free it, so leaving it causes a GDI object leak.
                        var oldRegion = btn.Region;
                        btn.Region = Fluent.RoundedRegion(w, h, 4);
                        oldRegion?.Dispose();
                    }
                    // WP buttons are handled entirely by ApplyWPTags() at the end of this
                    // method — it sets both the font and the tag from the current prediction.
                    // Calling SetButtonFont here would reset btn.Font to the wrong size
                    // (calculated for the "woord 1" placeholder label), and would set the
                    // tag to isWP=false via UpdateCornerTag. If ApplyWPTags then hits its
                    // size cache, the wrong font/tag persists until the next cache miss,
                    // causing "woord 1" to flash during slow resize.
                    bool cellIsWP = cell.Props.Send != null &&
                                    cell.Props.Send.StartsWith("wp:", StringComparison.Ordinal);
                    if (!cellIsWP)
                    {
                        SetButtonFont(btn, cell.Props, h, w, shifted, altGr);
                        ApplyEmptyKeyStyle(btn, cell.Props);
                    }
                }
            }
            finally { ResumeLayout(false); }

            // Gear button: overlays the designated gear cell (default: row 0, last column)
            var (gRow, gCol) = GearCell(cols);
            int gearX = Pad + (int)(gCol * (cellW + Gap));
            int gearY = th + Pad + (int)(gRow * (cellH + Gap));
            int gearW = Math.Max(8, (int)(cellW));
            int gearH = Math.Max(8, (int)(cellH));
            _gearBtn.SetBounds(gearX, gearY, gearW, gearH);
            int gfs = Math.Max(7, Math.Min(16, (int)(gearH * 0.42)));
            _gearBtn.Font = GetGearFont(gfs);
            // Override WP key tags with predictions (after all UpdateCornerTag calls)
            ApplyWPTags();
            // Final guarantee: gear is always the topmost control.
            _gearBtn.BringToFront();
        }

        /// <summary>
        /// Picks the right font size for a key button and applies it.
        /// <para>
        /// Priority: per-key font size → group font size → auto-calculated size.
        /// Auto-calculation uses the button height as a starting point, applies a correction
        /// factor for upper-case letters, then measures the actual label width with
        /// <see cref="TextRenderer.MeasureText"/> and scales down if it would overflow.
        /// This avoids per-font empirical fudge factors — it works correctly for any font.
        /// </para>
        /// </summary>
        /// <param name="btn">The button whose font is being set.</param>
        /// <param name="p">The key's properties (font name, size, label).</param>
        /// <param name="btnH">Current button height in pixels.</param>
        /// <param name="btnW">Current button width in pixels.</param>
        /// <param name="shifted">Whether Shift is active (affects which label to measure).</param>
        /// <param name="altGr">Whether AltGr is active.</param>
        private void SetButtonFont(Button btn, KeyProps p, int btnH, int btnW,
                                   bool shifted, bool altGr)
        {
            string label = p.GetDisplayLabel(shifted, altGr);
            if (string.IsNullOrEmpty(label)) label = p.Label ?? "";

            var grpFont = FindGroup(p.GroupName);
            string fn   = ResolveFontName(p.FontName, grpFont?.FontName);

            int fs;
            if (p.FontSize > 0)
                fs = p.FontSize;
            else if (grpFont?.FontSize > 0)
                fs = grpFont.FontSize;
            else
            {
                // Step 1: height-based upper bound
                const float charH   = 1.35f;   // em + internal leading factor
                const int   vMargin =  8;       // button vertical padding (px)
                const int   hMargin = 14;       // button horizontal padding (px) — generous for any font

                float maxFsByHeight = (btnH - vMargin) / charH;
                float baseFs = Math.Min(btnH * 0.36f, maxFsByHeight);

                // Large symbol keys (⌫ ↵) may use more vertical room
                bool big = KeyLayout.LargeSymbolLabels.Contains(p.Label)
                        || KeyLayout.LargeSymbolLabels.Contains(p.ShiftLabel ?? "");
                if (big) baseFs = Math.Min(baseFs * 1.25f, maxFsByHeight);

                fs = Math.Max(6, (int)baseFs);

                // Step 2: measure the actual rendered label at that size and scale
                // down proportionally if it overflows the button width.
                // This works correctly for any font (Verdana, Arial, etc.) and any
                // label length — no per-font empirical constants needed.
                if (btnW > 0 && label.Length > 0 && fs > 6)
                {
                    try
                    {
                        using var probe = new Font(fn, fs, FontStyle.Bold);
                        int measuredW = TextRenderer.MeasureText(
                            label, probe,
                            new Size(int.MaxValue, int.MaxValue),
                            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                        int avail = btnW - hMargin;
                        if (measuredW > avail && measuredW > 0)
                            fs = Math.Max(6, (int)(fs * avail / (float)measuredW));
                    }
                    catch { }
                }
            }

            try { btn.Font = GetButtonFont(fn, fs); }
            catch { btn.Font = GetButtonFont("Arial", fs); }
            // WP buttons get their tag set by ApplyWPTags (called at the end of
            // LayoutButtons). Calling UpdateCornerTag here would overwrite the tag
            // with the static placeholder label ("woord 1"), which then flashes on
            // screen during resize before ApplyWPTags restores the real prediction.
            bool isWP = p.Send != null &&
                        p.Send.StartsWith("wp:", StringComparison.Ordinal);
            if (!isWP)
                UpdateCornerTag(btn, p, shifted, altGr);
        }

        /// <summary>
        /// Stores the main label, corner labels (Shift top-right, AltGr top-left), and font
        /// colour into the button's <c>Tag</c> property so <see cref="OnButtonPaint"/> can
        /// draw them without recalculating on every paint event.
        /// <para>
        /// Skips <c>Invalidate()</c> when nothing has changed to avoid redundant GDI paint
        /// passes — this matters because ~40 buttons are refreshed per LayoutButtons call.
        /// </para>
        /// </summary>
        private void UpdateCornerTag(Button btn, KeyProps p, bool shifted, bool altGr)
        {
            bool isMod = KeyLayout.ModifierLabels.Contains(p.Label);
            string sl = (!shifted && !altGr && !isMod) ? (p.ShiftLabel  ?? "") : "";
            string al = (!altGr             && !isMod) ? (p.AltGrLabel  ?? "") : "";
            // Use the raw label — Graphics.DrawString does NOT interpret & as an
            // accelerator (only WinForms text rendering does). BtnText's &&-escaping
            // is only needed when assigning to btn.Text, which we always set to "".
            string ml = p.GetDisplayLabel(shifted, altGr) ?? "";
            var grpTag = FindGroup(p.GroupName);
            Color fc = ResolveColor(p.FontColor, grpTag?.FontColor ?? Color.Empty, StdFontColor);

            // Skip Invalidate when nothing visible changed — avoids redundant GDI paint
            // passes on the ~40 buttons whose labels/colours are unchanged (e.g. selection
            // border moves, mode indicator updates, paired LayoutButtons+RefreshAllButtons).
            // The 5th element (isWP) is ignored for the equality check because UpdateCornerTag
            // is never called on WP buttons in the normal code path.
            if (btn.Tag is (string oml, string osl, string oal, Color ofc, bool _, int _) &&
                oml == ml && osl == sl && oal == al && ofc == fc)
                return;

            btn.Tag = (ml, sl, al, fc, false, 0);   // isWP=false, typedLen=0 for normal keys
            // Clear the button's own text so WinForms draws nothing — we paint it.
            if (btn.Text != "") btn.Text = "";
            btn.Invalidate();
        }

        // ── Owner-draw: main label + corner labels ───────────────────
        // TextRenderer.DrawText is used throughout because it does not
        // interpret "&" as a hotkey prefix unless explicitly asked — unlike
        // Graphics.DrawString which requires a StringFormat with HotkeyPrefix.None.
        // TextFormatFlags.NoPrefix suppresses all "&" interpretation entirely.

        /// <summary>
        /// Custom paint handler for every key button.  WinForms' default text rendering
        /// cannot draw corner labels, so we set <c>btn.Text = ""</c> and paint everything
        /// ourselves here.
        /// <para>
        /// Draws three strings per key:
        /// <list type="bullet">
        ///   <item><b>Main label</b> — centred (or right-aligned for word-prediction keys).</item>
        ///   <item><b>Shift label</b> — small, top-right corner, 60% opacity.</item>
        ///   <item><b>AltGr label</b> — small, top-left corner, 50% opacity.</item>
        /// </list>
        /// For word-prediction keys it also draws an underline beneath the part of the
        /// word the user has already typed so they can see how the prediction relates to
        /// their input.
        /// </para>
        /// </summary>
        /// <summary>
        /// The edit-mode selection ring of a key: a 2 px band on the very edge of the key and a 2 px band of the opposite colour just
        /// inside it (pixels 0-1 and 2-3). The outer band is black or white, whichever contrasts more with the keyboard's background
        /// (<paramref name="background"/>: it is what lies right outside the key, and a white ring cannot be seen on a white or pale
        /// background); the inner band is the other one, so whatever colour the key has, one of the two shows on it. Every layer is
        /// exactly as wide on all four sides (see <see cref="Fluent.DrawSquareRing"/>).
        /// </summary>
        internal static void DrawSelectionRing(Graphics g, int w, int h, Color background)
        {
            Color outer = ColorChip.LabelColorFor(background);
            Color inner = outer == Color.White ? Color.Black : Color.White;
            Fluent.DrawSquareRing(g, w, h, inset: 0, penWidth: 2, outer);
            Fluent.DrawSquareRing(g, w, h, inset: 2, penWidth: 2, Color.FromArgb(200, inner));
        }

        /// <summary>The small Shift label (top right) and AltGr label (top left) of a key, in the key's font colour at reduced opacity.</summary>
        internal static void DrawCornerLabels(Graphics g, Size size, string shiftLabel, string altGrLabel, Font cornerFont, Color fontColor)
        {
            const int margin = 2;
            if (!string.IsNullOrEmpty(shiftLabel))
            {
                var szS = TextRenderer.MeasureText(g, shiftLabel, cornerFont, size, TextFormatFlags.NoPrefix);
                var rectS = new Rectangle(size.Width - szS.Width - margin, margin, szS.Width, szS.Height);
                TextRenderer.DrawText(g, shiftLabel, cornerFont, rectS, Color.FromArgb(160, fontColor),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
            if (!string.IsNullOrEmpty(altGrLabel) && altGrLabel != shiftLabel)
            {
                var szA = TextRenderer.MeasureText(g, altGrLabel, cornerFont, size, TextFormatFlags.NoPrefix);
                var rectA = new Rectangle(margin, margin, szA.Width, szA.Height);
                TextRenderer.DrawText(g, altGrLabel, cornerFont, rectA, Color.FromArgb(130, fontColor),
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            }
        }

        private void OnButtonPaint(object sender, PaintEventArgs e)
        {
            if (sender is not Button btn) return;

            // ── Selection ring ────────────────────────────────────────
            // Checked before the tag guard so WP keys (whose Tag may be null until
            // ApplyWPTags fires) still get the ring painted.
            // Drawn first here so text content renders on top of the inner dark frame.
            bool isSelectedKey = _mode == Mode.Edit
                && _selectedCell != null
                && _buttons.TryGetValue(_selectedCell, out var _chkSelBtn)
                && ReferenceEquals(_chkSelBtn, btn);
            if (isSelectedKey)
            {
                DrawSelectionRing(e.Graphics, btn.Width, btn.Height, BackColor);      // BackColor: the keyboard's background, as seen between the keys
            }

            if (_predictor.InPassword && _mode == Mode.Normal && ReferenceEquals(PasswordLockButton(), btn) && !ReferenceEquals(btn, _gearBtn))
            {
                DrawPasswordLock(e.Graphics, btn, btn.Tag is ValueTuple<string, string, string, Color, bool, int> look ? look.Item4 : StdFontColor);
                return;
            }

            if (btn.Tag is not (string ml, string sl, string al, Color fc, bool isWP, int typedLen)) return;

            // ── Main label ────────────────────────────────────────────
            if (!string.IsNullOrEmpty(ml))
            {
                // WP keys: full-width rect — text is right-aligned so the left margin is
                // wasted space; the "…" may bleed into the left edge, which is acceptable.
                // Regular keys: keep a small inset so EndEllipsis has room to work.
                var mainRect = isWP
                    ? new Rectangle(0, 2, btn.Width,     btn.Height - 4)
                    : new Rectangle(2, 2, btn.Width - 4, btn.Height - 4);
                TextFormatFlags mainFlags;
                if (isWP)
                {
                    // Word-prediction keys: right-aligned; text is already tail-truncated
                    // by ApplyWPTags so no EndEllipsis needed.
                    mainFlags = TextFormatFlags.Right            |
                                TextFormatFlags.VerticalCenter   |
                                TextFormatFlags.SingleLine       |
                                TextFormatFlags.NoPrefix;
                }
                else
                {
                    mainFlags = TextFormatFlags.HorizontalCenter |
                                TextFormatFlags.VerticalCenter   |
                                TextFormatFlags.SingleLine       |
                                TextFormatFlags.EndEllipsis      |
                                TextFormatFlags.NoPrefix;         // NoPrefix: & is never a hotkey
                }
                TextRenderer.DrawText(e.Graphics, ml, btn.Font, mainRect, fc, mainFlags);

                // ── Underline for the still-visible typed prefix (WP keys only) ───────
                if (isWP && typedLen > 0)
                {
                    int typedStart = (ml.Length > 0 && ml[0] == '…') ? 1 : 0;
                    if (typedStart + typedLen <= ml.Length)
                    {
                        var   mf      = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                        var   inf     = new Size(int.MaxValue, int.MaxValue);
                        string afterTyped    = ml.Substring(typedStart + typedLen);
                        string typedAndAfter = ml.Substring(typedStart);   // typedPart + afterTyped

                        // Compute typedW as the DIFFERENCE of two measurements so the
                        // per-call MeasureText overhead (~8 px) cancels out, giving an
                        // accurate line length.  afterW uses a single call; a small
                        // absolute offset there only shifts the line, not its length.
                        int afterW      = Math.Max(0, TextRenderer.MeasureText(afterTyped,    btn.Font, inf, mf).Width - 8);
                        int combinedW   = Math.Max(0, TextRenderer.MeasureText(typedAndAfter, btn.Font, inf, mf).Width - 8);
                        int typedW      = Math.Max(0, combinedW - afterW);

                        // Text is right-aligned in mainRect — work backwards from right edge
                        int ulRight = mainRect.Right  - afterW;
                        int ulLeft  = ulRight - typedW;

                        // Underline at text baseline: vertically centred text, baseline ≈ centre + ½ fontH
                        int ulY = mainRect.Top + (mainRect.Height + btn.Font.Height) / 2;

                        using var pen = new Pen(Color.FromArgb(210, fc), 1f);
                        e.Graphics.DrawLine(pen, ulLeft, ulY, ulRight, ulY);
                    }
                }
            }

            // ── Corner labels (shift top-right, AltGr top-left) ──────
            // Skipped when the layout hides them (an option for people who find so many signs overstimulating).
            // GetCornerFont caches the result — no allocation per paint call.
            if (_personal.CornerLabelsFor(_meta.ShowCornerLabels))
                DrawCornerLabels(e.Graphics, btn.Size, sl, al, GetCornerFont(btn.Font), fc);

            // ── Slow-key / dwell progress (bottom-up fill) ───────────
            // Both features share the same visual: a semi-transparent fill that
            // rises from the bottom of the key to the top as progress advances.
            // The fill colour is the key's own font colour at ~35 % opacity so it
            // contrasts with any key background while leaving the label readable.
            float progressFill = 0f;
            if (_personal.ShowTimingAnimation)
            {
                if (ReferenceEquals(_slowBtn, btn) && _personal.SlowKeysMs > 0 && _slowElapsed > 0)
                    progressFill = Math.Clamp((float)_slowElapsed / _personal.SlowKeysMs, 0f, 1f);
                else if (ReferenceEquals(_dwellBtn, btn) && _personal.DwellMs > 0 && _dwellElapsed > 0)
                    progressFill = Math.Clamp((float)_dwellElapsed / _personal.DwellMs, 0f, 1f);
            }

            if (progressFill > 0f)
            {
                int fillH = (int)(btn.Height * progressFill);
                int fillY = btn.Height - fillH;
                using var fillBrush = new SolidBrush(Color.FromArgb(90, fc));
                e.Graphics.FillRectangle(fillBrush, 0, fillY, btn.Width, fillH);
            }

            if (ReferenceEquals(btn, _gearBtn) && _predictor.InPassword && _mode == Mode.Normal && ReferenceEquals(PasswordLockButton(), btn))
                DrawPasswordLock(e.Graphics, btn, fc);

            DrawScanHighlight(e.Graphics, btn);

        }

        // ── Font cache ────────────────────────────────────────────────
        // Creating a new Font object on every paint or resize call is expensive and
        // causes memory pressure. These caches ensure each (name, size) combination is
        // only allocated once and reused.

        /// <summary>
        /// Returns a cached <see cref="Font"/> for the gear button at the given size.
        /// Keeps only one font at a time since the gear button always uses the same family.
        /// </summary>
        private Font _lastGearFont; private int _lastGearFontSize = -1;
        private Font GetGearFont(int size)
        {
            if (_lastGearFont == null || _lastGearFontSize != size)
            { _lastGearFont?.Dispose(); _lastGearFont = new Font("Segoe UI", size); _lastGearFontSize = size; }
            return _lastGearFont;
        }
        private readonly Dictionary<(string,int),Font> _fontCache = new();
        // Corner-label fonts are cached here to avoid allocating a new Font on every paint call.
        private readonly Dictionary<(string,int),Font> _cornerFontCache = new();
        // Fonts for the selected-key chip on the edit toolbar.
        // _chipFont      — small (9 pt): prefix labels ("Shift:") and send arrows.
        // _chipLabelFont — larger (12 pt): the key label drawn inside the chip itself.
        private static readonly Font _chipFont      = new Font("Segoe UI", 11f);
        private static readonly Font _chipLabelFont = new Font("Segoe UI", 12f);
        // Group lookup dictionary — rebuilt whenever _layout.Groups changes.
        // O(1) lookup replaces the O(n) List.Find used previously.
        private Dictionary<string, KeyGroup> _groupDict = new();


        /// <summary>
        /// Returns a cached bold <see cref="Font"/> for key buttons at the given family name
        /// and point size. Falls back to Arial if the requested family cannot be loaded.
        /// </summary>
        /// <summary>
        /// Rebuilds the O(1) group-lookup dictionary from the current layout's group list.
        /// Call whenever <c>_layout.Groups</c> is replaced or modified.
        /// </summary>
        private void RebuildGroupDict()
        {
            _groupDict = new Dictionary<string, KeyGroup>(_layout.Groups.Count, StringComparer.Ordinal);
            foreach (var g in _layout.Groups)
                if (!string.IsNullOrEmpty(g.Name))
                    _groupDict[g.Name] = g;
        }

        /// <summary>
        /// Builds the 2-D [row, col] → <see cref="GridCell"/> lookup table used by
        /// keyboard navigation in Edit mode.  Every grid square points to the cell
        /// whose top-left corner covers it; merged cells (ColSpan or RowSpan &gt; 1)
        /// fill all the squares they span with a reference to the same cell.
        /// Called at the end of <see cref="RebuildAllButtons"/> so it always matches
        /// the current layout structure.
        /// </summary>
        private void RebuildCellMap()
        {
            _cellMap = new GridCell[_layout.Rows, _layout.Cols];
            foreach (var cell in _layout.Cells)
                for (int r = cell.Row; r < cell.Row + cell.RowSpan; r++)
                    for (int c = cell.Col; c < cell.Col + cell.ColSpan; c++)
                        _cellMap[r, c] = cell;
        }

        /// <summary>
        /// Moves <see cref="_selectedCell"/> one step in the direction indicated by
        /// <paramref name="key"/> (Up, Down, Left, or Right).
        /// <para>
        /// Skips over span squares that belong to the same merged cell and stops at
        /// the grid boundary without wrapping.  If nothing is selected yet, the
        /// top-left cell is chosen as the starting point.
        /// </para>
        /// </summary>
        private void MoveSelection(Keys key)
        {
            if (_cellMap == null) return;

            // Nothing selected yet — jump to the top-left cell.
            if (_selectedCell == null)
            {
                _selectedCell = _cellMap[0, 0];
                if (_selectedCell == null) return;
                UpdateSelectedKeyLabel();
                RefreshToolbarEditState();
                RefreshAllButtons(skipFontCalc: true);
                return;
            }

            int dr = (key == Keys.Down)  ?  1 : (key == Keys.Up)    ? -1 : 0;
            int dc = (key == Keys.Right) ?  1 : (key == Keys.Left)  ? -1 : 0;

            // Step one square at a time from the current cell's anchor until we land
            // on a *different* cell or reach the grid boundary.
            int nr = _selectedCell.Row + dr;
            int nc = _selectedCell.Col + dc;
            GridCell next = null;
            while (nr >= 0 && nr < _layout.Rows && nc >= 0 && nc < _layout.Cols)
            {
                var candidate = _cellMap[nr, nc];
                if (candidate != null && candidate != _selectedCell) { next = candidate; break; }
                nr += dr;
                nc += dc;
            }

            if (next == null) return;   // boundary — stay put

            _selectedCell = next;
            UpdateSelectedKeyLabel();
            RefreshToolbarEditState();
            RefreshAllButtons(skipFontCalc: true);

            // Keep the button visible when the key grid is scrollable.
            if (_buttons.TryGetValue(_selectedCell, out var btn))
                ScrollControlIntoView(btn);
        }

        /// <summary>
        /// Returns the visible, enabled <see cref="ToolbarButton"/> controls in
        /// <c>_toolbarEdit</c> (row 2 — key/grid actions) ordered left-to-right.
        /// </summary>
        private List<ToolbarButton> GetToolbarEditButtons() =>
            _toolbarEdit.Controls.OfType<ToolbarButton>()
                .Where(b => b.Visible && b.Enabled)
                .OrderBy(b => b.Top).ThenBy(b => b.Left)      // two lines on a narrow keyboard
                .ToList();

        /// <summary>
        /// Returns the visible, enabled <see cref="ToolbarButton"/> controls in
        /// <c>_toolbar</c> (row 1 — Load, Save, Undo, Redo, …) ordered left-to-right.
        /// </summary>
        private List<ToolbarButton> GetToolbar1Buttons() =>
            _toolbar.Controls.OfType<ToolbarButton>()
                .Where(b => b.Visible && b.Enabled)
                .OrderBy(b => b.Left)
                .ToList();

        /// <summary>
        /// Returns a cached <see cref="Font"/> for corner labels at the given base font's
        /// family and at 55% of its point size.  Avoids allocating a new Font on every
        /// <see cref="OnButtonPaint"/> call (which fires for every key on every repaint).
        /// </summary>
        private Font GetCornerFont(Font baseFont)
        {
            // Round to integer to avoid nearly-identical float keys in the dictionary.
            int cornerSize = Math.Max(6, (int)(baseFont.Size * 0.55f));
            var key = (baseFont.FontFamily.Name, cornerSize);
            if (!_cornerFontCache.TryGetValue(key, out var f))
                _cornerFontCache[key] = f = new Font(baseFont.FontFamily, cornerSize);
            return f;
        }

        private Font GetButtonFont(string name, int size)
        {
            var key = (name ?? "Arial", size);
            if (!_fontCache.TryGetValue(key, out var f))
            {
                try { f = new Font(key.Item1, size, FontStyle.Bold); }
                catch { f = new Font("Arial", size, FontStyle.Bold); }
                _fontCache[key] = f;
            }
            return f;
        }

        // ── Refresh ───────────────────────────────────────────────────

        /// <summary>
        /// Refreshes every key button's colours, labels, and (optionally) font sizes.
        /// <para>
        /// Use <paramref name="skipFontCalc"/><c> = true</c> when <see cref="LayoutButtons"/>
        /// was just called — fonts were already computed there, so skipping the
        /// <see cref="TextRenderer"/> measurement pass avoids doing it twice.
        /// </para>
        /// </summary>
        /// <param name="skipFontCalc">
        /// When <c>true</c>, only colours and labels are updated (faster).
        /// When <c>false</c> (default), font sizes are also recalculated.
        /// </param>
        private void RefreshAllButtons(bool skipFontCalc = false)
        {
            bool shifted = ShiftActive, altGr = AltGrActive;
            SuspendLayout();
            try
            {
                foreach (var (cell, btn) in _buttons)
                {
                    var p = cell.Props;
                    bool isWP = p.Send != null &&
                                p.Send.StartsWith("wp:", StringComparison.Ordinal);
                    bool latched = _latchedMods.Contains(cell);
                    ApplyPropsToButton(btn, p, latched, _lockedMods.Contains(cell));
                    if (skipFontCalc)
                    {
                        // Font already set by the preceding LayoutButtons() call;
                        // just refresh the tag/label without re-measuring text.
                        // WP buttons are skipped — LayoutButtons() already ran ApplyWPTags().
                        if (!isWP)
                            UpdateCornerTag(btn, p, shifted, altGr);
                    }
                    else
                    {
                        // SetButtonFont calculates size AND calls UpdateCornerTag internally.
                        SetButtonFont(btn, p, btn.Height, btn.Width, shifted, altGr);
                    }
                    ApplyEmptyKeyStyle(btn, p);
                    // Selection highlight — the ring is painted entirely in OnButtonPaint
                    // (a dark→white→dark sandwich ring, visible on any key colour).
                    // Set BorderSize = 0 so WinForms doesn't overdraw our ring.
                    if (_mode == Mode.Edit && cell == _selectedCell)
                        btn.FlatAppearance.BorderSize = 0;

                    // WP buttons need an explicit Invalidate() when skipFontCalc is
                    // true: UpdateCornerTag AND ApplyWPTags are both skipped in that
                    // path, so there is no other repaint trigger.  Without this the
                    // selection ring can get stuck (BorderSize was already 0, setter
                    // detects no change, skips its internal Invalidate).
                    if (_mode == Mode.Edit && isWP && skipFontCalc)
                        btn.Invalidate();
                }
            }
            finally { ResumeLayout(false); }

            // The selection ring is painted in OnButtonPaint from _selectedCell, but nothing
            // above repaints a button just because the selection moved: the loop only
            // repaints as a side effect of a property changing, and the ring path sets
            // BorderSize to 0. A key whose own border thickness is 0 therefore sets 0 -> 0 on
            // deselect (no change, no repaint) and the old ring stays drawn; likewise a ring
            // may not appear when moving onto such a key. Invalidate the two affected
            // buttons explicitly whenever the ring actually moves.
            var ringCell = _mode == Mode.Edit ? _selectedCell : null;
            if (!ReferenceEquals(ringCell, _ringCell))
            {
                InvalidateCellButton(_ringCell);
                InvalidateCellButton(ringCell);
                _ringCell = ringCell;
            }

            // When skipFontCalc is true, LayoutButtons() already ran ApplyWPTags() —
            // no need to run it a second time.
            if (!skipFontCalc) ApplyWPTags();
        }

        /// <summary>Repaints the button for <paramref name="cell"/>, if it has one.</summary>
        private void InvalidateCellButton(GridCell cell)
        {
            if (cell != null && _buttons.TryGetValue(cell, out var btn))
                btn.Invalidate();
        }

        /// <summary>Returns the gear button's grid row and column.</summary>
        private (int row, int col) GearCell(int cols)
        {
            int rows = _layout?.Rows ?? 1;
            int row = Math.Clamp(_meta.GearRow, 0, rows - 1);
            int col = _meta.GearCol < 0 ? cols - 1 : Math.Min(_meta.GearCol, cols - 1);
            return (row, col);
        }

        /// <summary>Resolve per-key properties against global defaults.</summary>
        private int ResolveThickness(int keyThickness) =>
            keyThickness == -1 ? StdBorderThickness : keyThickness;
        private int ResolveThickness(int keyThickness, int groupThickness) =>
            keyThickness  != -1 ? keyThickness  :
            groupThickness != -1 ? groupThickness :
            StdBorderThickness;
        private Color ResolveColor(Color keyColor, Color globalColor) =>
            keyColor.IsEmpty ? globalColor : keyColor;
        private Color ResolveColor(Color keyColor, Color groupColor, Color globalColor) =>
            !keyColor.IsEmpty  ? keyColor  :
            !groupColor.IsEmpty ? groupColor :
            globalColor;
        private string ResolveFontName(string keyFont, string groupFont = null) =>
            !string.IsNullOrEmpty(keyFont)  ? keyFont  :
            !string.IsNullOrEmpty(groupFont) ? groupFont :
            StdFontName;

        /// <summary>O(1) group lookup using the pre-built dictionary.</summary>
        private KeyGroup FindGroup(string groupName) =>
            string.IsNullOrEmpty(groupName) ? null :
            _groupDict.TryGetValue(groupName, out var g) ? g : null;

        /// <summary>Returns the standard group, or null if somehow absent.</summary>
        private KeyGroup StandardGroup =>
            _groupDict.TryGetValue(SettingsManager.StandardGroupName, out var g) ? g : null;

        // Resolved fallback values from the standard group, with _theme as last resort.
        // These are the final step in the resolution chain: key → group → standard group.
        private Color  StdFontColor       => ResolveColor(StandardGroup?.FontColor   ?? Color.Empty, _theme.FontColor);
        private Color  StdKeyColor        => ResolveColor(StandardGroup?.KeyColor    ?? Color.Empty, _theme.KeyColor);
        private Color  StdBorderColor     => ResolveColor(StandardGroup?.BorderColor ?? Color.Empty, _theme.BorderColor);
        private int    StdBorderThickness => StandardGroup is { BorderThickness: >= 0 } sg ? sg.BorderThickness : _theme.BorderThickness;
        private string StdFontName        => !string.IsNullOrEmpty(StandardGroup?.FontName) ? StandardGroup.FontName : _theme.FontName;
        private int    StdFontSize        => StandardGroup is { FontSize: > 0 } sg ? sg.FontSize : _theme.FontSize;

        /// <summary>
        /// Sets a button's background colour, foreground colour, and border colour/thickness
        /// by resolving the key's per-key properties against its group properties and the
        /// global theme.
        /// <para>
        /// Three visual states:
        /// <list type="bullet">
        ///   <item><b>Locked modifier</b> — strong amber; stays until clicked again.</item>
        ///   <item><b>Latched modifier</b> — moderate highlight; clears after the next regular key.</item>
        ///   <item><b>Normal</b> — colours from key/group/theme inheritance chain.</item>
        /// </list>
        /// </para>
        /// </summary>
        private void ApplyPropsToButton(Button btn, KeyProps p, bool latched, bool locked = false)
        {
            // Non-empty keys are always visible; a key may have transitioned from
            // empty (hidden in Normal mode) to having content, so restore explicitly.
            if (!IsEmptyKey(p)) btn.Visible = true;

            var grp = FindGroup(p.GroupName);
            Color gKc = grp?.KeyColor     ?? Color.Empty;
            Color gFc = grp?.FontColor    ?? Color.Empty;
            Color gBc = grp?.BorderColor  ?? Color.Empty;
            int   gBt = grp?.BorderThickness ?? -1;

            if (locked)
            {
                // Locked: strong amber — stays until clicked again
                btn.BackColor = Color.FromArgb(220, 140, 0);
                btn.ForeColor = Color.FromArgb(30, 30, 30);
                btn.FlatAppearance.BorderColor = Color.FromArgb(255, 200, 0);
                btn.FlatAppearance.BorderSize  = Math.Max(3, ResolveThickness(p.BorderThickness, gBt));
            }
            else if (latched)
            {
                // Latched: moderate highlight — clears after next key
                Color rKc = ResolveColor(p.KeyColor, gKc, StdKeyColor);
                Color rFc = ResolveColor(p.FontColor, gFc, StdFontColor);
                btn.BackColor = AdjustBrightness(rKc, IsLight(rKc) ? -60 : 60);
                btn.ForeColor = AdjustBrightness(rFc, IsLight(rFc) ? -40 : 40);
                btn.FlatAppearance.BorderColor = IsLight(rKc)
                    ? Color.FromArgb(220,180,40) : Color.FromArgb(255,220,80);
                btn.FlatAppearance.BorderSize = Math.Max(2, ResolveThickness(p.BorderThickness, gBt));
            }
            else
            {
                btn.BackColor = ResolveColor(p.KeyColor,  gKc, StdKeyColor);
                btn.ForeColor = ResolveColor(p.FontColor, gFc, StdFontColor);
                btn.FlatAppearance.BorderColor = ResolveColor(p.BorderColor, gBc, StdBorderColor);
                btn.FlatAppearance.BorderSize  = ResolveThickness(p.BorderThickness, gBt);
            }
        }

        /// <summary>Returns true if the colour is perceptually light (luminance &gt; 50%).</summary>
        private static bool IsLight(Color c) => (c.R*299+c.G*587+c.B*114)/1000 > 128;

        /// <summary>Shifts each RGB channel by <paramref name="d"/>, clamped to [0,255].</summary>
        private static Color AdjustBrightness(Color c, int d) =>
            Color.FromArgb(Math.Clamp(c.R+d,0,255),Math.Clamp(c.G+d,0,255),Math.Clamp(c.B+d,0,255));

        /// <summary>
        /// Escapes a string for use as a WinForms button label: doubles every "&amp;" so
        /// it is rendered as a literal ampersand rather than treated as an accelerator prefix.
        /// </summary>
        private static string BtnText(string s) => (s ?? "").Replace("&","&&");

        // ── Key click ─────────────────────────────────────────────────

        /// <summary>
        /// Dispatches a key-button click to the appropriate handler based on the current mode.
        /// In Edit mode, clicks are handled by <see cref="CreateButton"/>'s MouseDown handler
        /// (selection / format painter) and never reach this method.
        /// </summary>
        private void OnKeyClick(GridCell cell)
        {
            switch (_mode)
            {
                case Mode.Normal: HandleNormalClick(cell); break;
            }
        }

        /// <summary>
        /// Whether a press of this key with these modifiers types text, so that the language rules may change what is around it (the space
        /// after a suggestion, capitals, French spaces). Ctrl and Alt make it a shortcut. AltGr types text on a key that has an AltGr
        /// character (<paramref name="altGrChar"/>, then a latched Alt is not sent either); on any other key it is sent as Alt.
        /// </summary>
        internal static bool IsTypedText(KeyProps props, bool ctrl, bool alt, bool altGr, out bool altGrChar)
        {
            altGrChar = altGr && !string.IsNullOrEmpty(props.AltGrSend);
            return !ctrl && (altGrChar || (!alt && !altGr));
        }

        /// <summary>
        /// Handles a key press in Normal mode.
        /// <list type="bullet">
        ///   <item>Modifier keys (Shift, Ctrl, etc.) are toggled via <see cref="ToggleModifier"/>.</item>
        ///   <item>Word-prediction keys (Send = "wp:N") trigger <see cref="WordPredictor.OnWPClick"/>.</item>
        ///   <item>Layout-switch keys (Send starts with "layout:") load a different layout file.</item>
        ///   <item>All other keys resolve the correct send string (normal / shift / altgr),
        ///   clear active modifiers, and call <see cref="SendKeysHelper.Send"/>.</item>
        /// </list>
        /// </summary>
        private void HandleNormalClick(GridCell cell)
        {
            if (IsModifier(cell)) { ToggleModifier(cell); return; }

            // ── Word prediction key ───────────────────────────────────
            if (cell.Props.Send != null &&
                cell.Props.Send.StartsWith("wp:", StringComparison.Ordinal) &&
                int.TryParse(cell.Props.Send.Substring(3), out int wpSlot) &&
                wpSlot >= 0 && wpSlot < 10)
            {
                var wpResult = _predictor?.OnWPClick(wpSlot);
                if (wpResult != null)
                {
                    for (int i = 0; i < wpResult.Backspaces; i++)
                        SendKeysHelper.Send("{BACKSPACE}");
                    SendKeysHelper.Send(wpResult.Word + wpResult.Suffix);
                }
                return;
            }

            bool shift = AnyModifier("Shift"), ctrl = AnyModifier("Ctrl"),
                 alt   = AnyModifier("Alt"),   altGr= AnyModifier("AltGr");

            // Resolve raw send value (no SendKeys modifier prefixes) to detect layout: keys
            string rawChar;
            if (altGr && !string.IsNullOrEmpty(cell.Props.AltGrSend))
                rawChar = cell.Props.AltGrSend;
            else if (shift && !string.IsNullOrEmpty(cell.Props.ShiftSend))
                rawChar = cell.Props.ShiftSend;
            else
                rawChar = cell.Props.Send;

            // ── Layout switch ─────────────────────────────────────────
            if (rawChar != null && rawChar.StartsWith("layout:", StringComparison.Ordinal))
            {
                ClearModifiers();
                string filePath = ResolveLayoutPath(rawChar.Substring(7).Trim());
                if (!File.Exists(filePath ?? ""))
                {
                    FlashKeyError(cell);
                    return;
                }
                SetMode(Mode.Normal);
                ApplyLoadedSettings(filePath, fromLayoutKey: true);
                return;
            }

            string ComposeSend()
            {
                if (altGr && !string.IsNullOrEmpty(cell.Props.AltGrSend))
                    return SendKeysHelper.ApplyModifiers(cell.Props.AltGrSend, false, ctrl, false);
                if (shift && !string.IsNullOrEmpty(cell.Props.ShiftSend))
                    return SendKeysHelper.ApplyModifiers(cell.Props.ShiftSend, false, ctrl, alt || altGr);
                return SendKeysHelper.ApplyModifiers(cell.Props.Send, shift, ctrl, alt || altGr);
            }
            string send = ComposeSend();

            // The rules of the language (todo 5.7): the space after a chosen suggestion goes before punctuation (not before an opening character),
            // the automatic space after a point is taken back inside an ellipsis, a number or an abbreviation, the French (no-break) space comes
            // before ; : ! ?, a lone English "i" becomes "I", Dutch IJ. What has to be sent around the key is asked before the key is sent.
            var prep = KeyPrep.None;
            if (_predictor != null && IsTypedText(cell.Props, ctrl, alt, altGr, out bool altGrChar) && !string.IsNullOrEmpty(rawChar))
            {
                // Without the Shift the program latched for a capital, the key would type its base character: a point is a point.
                // Not for an AltGr character: Shift does not change it, and the rules must not be those of the base character.
                string unshifted = !altGrChar && _predictor.ShiftShouldBeLatched && shift && !string.IsNullOrEmpty(cell.Props.Send) ? cell.Props.Send : null;
                prep = _predictor.PrepareKey(rawChar, unshifted);
                if (prep.UseUnshifted)
                {
                    UnlatchShift();
                    shift   = AnyModifier("Shift");
                    rawChar = cell.Props.Send;
                    send    = ComposeSend();
                }
                if (prep.ForceUpper && rawChar.Length == 1) { rawChar = rawChar.ToUpperInvariant(); send = rawChar; }
            }

            ClearModifiers();

            for (int i = 0; i < prep.Backspaces; i++) SendKeysHelper.Send("{BACKSPACE}");
            if (prep.Before.Length > 0) SendKeysHelper.Send(prep.Before);

            if (!string.IsNullOrEmpty(send)) SendKeysHelper.Send(send);

            // Track AFTER sending. The predictor will NOT send another backspace
            // for punctuation because we already handled it above — suppress it
            // by temporarily clearing the flag via a pre-notify.
            _predictor?.OnKeySent(rawChar, shift || AnyModifier("Caps"));
            _fieldWatcher?.CheckSoon();                          // for programs that do not report a change of focus
        }

        // ── Word prediction methods ──────────────────────────────────

        /// <summary>
        /// Gives the predictor the sentence and spacing rules of the language of the keyboard (<see cref="LanguageRules"/>, todo 5.7), and the
        /// French spacing of the person (<see cref="UserSettings.FrenchSpacingFor"/>; none for other languages).
        /// </summary>
        private void ApplyLanguageRules()
        {
            if (_predictor == null) return;
            _predictor.AutoTypography       = UserSettings.AutoTypography;          // the person's two switches (user.xml)
            _predictor.SpaceAfterPrediction = UserSettings.SpaceAfterPrediction;
            _predictor.Rules = LanguageRules.For(_meta?.Language);
            _predictor.FrenchSpacing = _predictor.Rules.Language == "fr" ? UserSettings.FrenchSpacingFor(_meta.Language) : FrenchSpacing.Off;
        }

        /// <summary>
        /// <summary>
        /// Selects and loads the word-frequency database that best matches the
        /// current layout's <see cref="LayoutMeta.Language"/> and optional
        /// <see cref="LayoutMeta.WordDatabase"/> override.
        ///
        /// <para>Priority order:</para>
        /// <list type="number">
        ///   <item>Explicit filename in <c>_meta.WordDatabase</c> — if the file
        ///   exists next to the exe, it is loaded directly.</item>
        ///   <item>First base (non-personal) <c>.wfq</c> file whose
        ///   <c>language</c> attribute matches <c>_meta.Language</c>.</item>
        ///   <item>Any available base database, regardless of language.</item>
        /// </list>
        ///
        /// <para>Silently does nothing if no database can be found — the
        /// keyboard continues without word prediction.</para>
        ///
        /// <para>
        /// The actual parse runs on a background thread so the keyboard opens
        /// immediately.  Word-prediction cells show blank while loading and
        /// fill in when <see cref="OnWordDatabaseLoaded"/> fires.
        /// </para>
        /// </summary>
        private void LoadWordDatabase()
        {
            ApplyLanguageRules();      // wherever the language of the keyboard can change, the database is chosen again: so are the rules
            if (WordDatabaseDisabledForTest) return;
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string path   = null;

            // Priority 1: explicit filename override stored in the layout file.
            if (!string.IsNullOrEmpty(_meta.WordDatabase))
            {
                string explicitPath = Path.Combine(appDir, _meta.WordDatabase);
                if (File.Exists(explicitPath)) path = explicitPath;
            }

            if (path == null)
            {
                // Priority 2 & 3: auto-select via LanguageRegistry.
                var registry = new LanguageRegistry(appDir);

                if (!string.IsNullOrEmpty(_meta.Language))
                {
                    var match = registry.GetForLanguage(_meta.Language).FirstOrDefault();
                    if (match != null) path = match.FilePath;
                }

                if (path == null)
                {
                    var any = registry.All.FirstOrDefault();
                    if (any != null) path = any.FilePath;
                }
            }

            if (path == null) return;   // no database found — word prediction stays off

            // Keep the learning engine in sync with the layout's setting even
            // when the reload below is skipped (e.g. only theme/window settings
            // changed via Apply). Cheap — just a bool — and independent of
            // whichever database ends up loaded.
            WordDatabase.LearningEnabled = _personal.WordLearningEnabled;

            // Skip redundant reload: if the same file is already loaded (or loading),
            // starting a new Task would blank WP cells for no reason (finding #7).
            if (path == _lastLoadedDbPath) return;
            _lastLoadedDbPath = path;

            // Run the parse on a background thread so the keyboard opens immediately.
            // OnWordDatabaseLoaded() is invoked via WordDatabase.Loaded when done.
            // The guard above is set before the result is known, so a failed load must
            // release it again — otherwise a single transient failure (base file locked by
            // an antivirus scan at startup, half-written file) would block every retry for
            // this path until the app restarts, leaving prediction off with no way back.
            System.Threading.Tasks.Task.Run(() =>
            {
                bool failed;
                try   { WordDatabase.Load(path); failed = !WordDatabase.IsLoaded && WordDatabase.LoadError != null; }
                catch { failed = true; }
                ReleaseLoadGuardOnFailure(ref _lastLoadedDbPath, path, failed);
            });
        }

        /// <summary>
        /// Clears <paramref name="lastLoadedPath"/> if it still equals <paramref name="path"/>
        /// and the load failed, so the next <c>LoadWordDatabase()</c> call retries instead of
        /// being skipped as "already loaded". Atomic compare-and-swap: this runs on a
        /// background thread while the UI thread may already have moved on to another path,
        /// in which case the newer value must be left alone.
        /// </summary>
        internal static void ReleaseLoadGuardOnFailure(ref string lastLoadedPath, string path, bool loadFailed)
        {
            if (loadFailed)
                System.Threading.Interlocked.CompareExchange(ref lastLoadedPath, null, path);
        }

        /// <summary>
        /// Called by <see cref="WordDatabase.Loaded"/> from the background thread
        /// when a database finishes loading.  Marshals back to the UI thread,
        /// recomputes predictions (the initial <see cref="WordPredictor.OnSentenceStart"/>
        /// call at startup usually runs before this background load finishes and
        /// therefore caches empty predictions — this is what makes them "catch up"
        /// without waiting for the next keystroke), and refreshes the word-prediction
        /// cells.
        /// </summary>
        private void OnWordDatabaseLoaded()
        {
            if (!IsHandleCreated || IsDisposed) return;
            // Wrap BeginInvoke: the form can be disposed between the guard above
            // and the actual call if the UI thread is tearing down concurrently
            // (finding #1).
            try { BeginInvoke((Action)(() => { _predictor.RefreshNow(); ApplyWPTags(); })); }
            catch (InvalidOperationException) { }
        }

        /// <summary>
        /// Push the current _wpPredictions onto the button Tags.
        /// Called after every UpdateCornerTag pass so predictions are never
        /// overwritten by the static placeholder labels.
        /// </summary>
        private void ApplyWPTags()
        {
            if (WordDatabase.IsLoaded)
            {
                try
                {
                    ApplyWPTagsCore();
                }
                catch
                {
                    // Never let a prediction-rendering error crash the keyboard.
                    // The buttons simply keep showing their last state.
                }
            }
            RefreshScanRows();
        }

        /// <summary>
        /// Scanning visits a suggestion key only when it holds a word, so its rows are made again whenever the suggestions have been put
        /// on the keys: also for suggestions that arrive later (after a key press, a mouse click or the loading of the word database).
        /// </summary>
        private void RefreshScanRows()
        {
            if (_scanner == null) return;
            _scanner.SetRows(BuildScanRows());
            RefreshScanHighlight();                   // without the step sound: the buttons themselves may be new
        }

        private void ApplyWPTagsCore()
        {
            foreach (var cell in _layout.Cells)
            {
                if (cell.Props.Send == null) continue;
                if (!cell.Props.Send.StartsWith("wp:")) continue;
                if (!int.TryParse(cell.Props.Send.Substring(3), out int slot)) continue;
                if (slot < 0 || slot >= 10) continue;
                if (!_buttons.TryGetValue(cell, out var btn)) continue;

                string pred = (_predictor != null && slot < _predictor.Predictions.Count) ? _predictor.Predictions[slot] : "";

                // NOTE: _wpSizeCache was removed.  The cache assumed the button's tag
                // and font were still correct from the previous pass, but several code
                // paths can touch those between calls (SetButtonFont, UpdateCornerTag,
                // form resize events) and the cache would then mask the corruption,
                // leaving "woord 1" visible until the next cache miss.  The inner
                // tag-equality check below already prevents redundant Invalidate()
                // calls, so the outer cache was only skipping MeasureText — not worth
                // the fragility for the small number of WP buttons involved.

                var grpWP = FindGroup(cell.Props.GroupName);
                Color fc = ResolveColor(cell.Props.FontColor, grpWP?.FontColor ?? Color.Empty, StdFontColor);

                // ── Font: 80 % of auto-sized height, idempotent (from btn.Height) ─────
                const float charH   = 1.35f;
                const int   vMargin = 8;
                int baseFs = Math.Max(6, (int)Math.Min(btn.Height * 0.36f,
                                                       (btn.Height - vMargin) / charH));
                int    wpFs = Math.Max(6, (int)(baseFs * 0.80f));
                string fn   = btn.Font.FontFamily.Name;
                Font wpFont = GetButtonFont(fn, wpFs);

                // ── Measure helper: subtract TextRenderer's ~8 px overhead ───────────
                var   mf  = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
                var   inf = new Size(int.MaxValue, int.MaxValue);
                int MeasureW(string t, Font f) =>
                    Math.Max(0, TextRenderer.MeasureText(t, f, inf, mf).Width - 8);

                // ── How many prefix characters may be stripped ───────────────────────
                // The typed buffer is the MAXIMUM strip, not the minimum.
                // If the prediction doesn't start with the buffer (e.g. proper nouns),
                // no stripping is possible.
                string typed     = _predictor?.WordBuffer ?? "";
                int    maxStrip  = (typed.Length > 0 &&
                                    pred.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                                   ? typed.Length : 0;

                // ── Display strategy ──────────────────────────────────────────────────
                // Phase 1: at 80 % font, try strip = 0, 1, 2 … maxStrip.
                //   strip = 0 → full word (no "…")
                //   strip > 0 → "…" + pred.Substring(strip)
                // Take the first (least aggressive) candidate that fits.
                string display    = null;
                Font   displayFont = wpFont;
                int    usedStrip  = 0;

                for (int strip = 0; strip <= maxStrip; strip++)
                {
                    string candidate = strip == 0 ? pred : "…" + pred.Substring(strip);
                    if (MeasureW(candidate, wpFont) <= btn.Width)
                    {
                        display   = candidate;
                        usedStrip = strip;
                        break;
                    }
                }

                // Phase 2: nothing fit at 80 % → auto-shrink font for the most-stripped
                // candidate ("…" + full suffix, or full word when no prefix was typed).
                if (display == null)
                {
                    string textToFit = maxStrip > 0 ? "…" + pred.Substring(maxStrip) : pred;
                    int fitW = MeasureW(textToFit, wpFont);
                    // Proportional first estimate, then fine-tune down 1 pt at a time
                    int  shrFs   = fitW > 0 ? Math.Max(6, (int)(wpFs * (float)btn.Width / fitW)) : 6;
                    Font shrFont = GetButtonFont(fn, shrFs);
                    while (shrFs > 6 && MeasureW(textToFit, shrFont) > btn.Width)
                    { shrFs--;  shrFont = GetButtonFont(fn, shrFs); }
                    // Last resort: TailFit if even 6 pt is still too wide
                    display     = MeasureW(textToFit, shrFont) <= btn.Width
                                  ? textToFit
                                  : TailFit(textToFit, shrFont, btn.Width);
                    displayFont = shrFont;
                    usedStrip   = maxStrip;   // all prefix chars stripped in phase 2
                }

                // Typed chars still visible = prefix length minus how many were stripped
                int visibleTypedLen = Math.Max(0, typed.Length - usedStrip);

                btn.Font = displayFont;
                string label = display;
                var newTag = (label, "", "", fc, true, visibleTypedLen);   // isWP=true
                if (btn.Tag is (string ol, string _, string _, Color ofc, bool owp, int otl) &&
                    owp && ol == label && ofc == fc && otl == visibleTypedLen)
                    continue;   // nothing changed — skip Invalidate
                btn.Tag = newTag;
                btn.Invalidate();
            }
        }

        /// <summary>
        /// Returns the longest suffix of <paramref name="text"/> that fits within
        /// <paramref name="availPx"/> pixels, prepending "…" when the full string is too wide.
        /// Called by ApplyWPTags so measurement happens once per prediction update,
        /// not on every paint.
        /// </summary>
        private static string TailFit(string text, Font font, int availPx)
        {
            if (string.IsNullOrEmpty(text) || availPx <= 0 || font == null)
                return text ?? "";

            var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var inf   = new Size(int.MaxValue, int.MaxValue);

            // TextRenderer.MeasureText with Size(MaxValue,MaxValue) adds ~8 px of internal
            // horizontal padding to every result.  Subtract it so the budget comparison
            // reflects actual rendered text width rather than the padded measurement.
            const int pad = 8;

            if (TextRenderer.MeasureText(text, font, inf, flags).Width - pad <= availPx)
                return text;    // fits without truncation

            const string ell  = "…";
            int           ellW = TextRenderer.MeasureText(ell, font, inf, flags).Width - pad;
            int           budget = availPx - ellW;

            for (int i = 1; i < text.Length; i++)
            {
                string suffix = text.Substring(i);
                if (TextRenderer.MeasureText(suffix, font, inf, flags).Width - pad <= budget)
                    return ell + suffix;
            }
            return ell;
        }

        /// <summary>
        /// Toggles a modifier key's latched/locked state.
        /// <para>
        /// With <b>StickyModifiers off</b>: one click latches (active for next key),
        /// another click un-latches.
        /// </para>
        /// <para>
        /// With <b>StickyModifiers on</b>: click 1 = latched, click 2 = locked (stays
        /// active until clicked a third time). This matches the Windows Sticky Keys behaviour.
        /// </para>
        /// <para>
        /// All keys with the same label (e.g. both Shift keys) are toggled together so
        /// either Shift key activates the modifier.
        /// </para>
        /// </summary>
        private void ToggleModifier(GridCell cell)
        {
            // When shift is manually toggled with empty buffer:
            // turning ON  → capitalise predictions (sentence start)
            // turning OFF → reset sentence-start state
            if (cell.Props.Label == "Shift" &&
                string.IsNullOrEmpty(_predictor?.WordBuffer))
            {
                bool turningOn = !_latchedMods.Contains(cell) && !_lockedMods.Contains(cell);
                _predictor?.SetNextWordUpper(turningOn);
            }

            // The rule (Off → Latched → Off, or with sticky modifiers Off → Latched → Locked → Off) lives in ModifierLatch so it can be tested.
            // Caps is a lock only: one tap on, the next tap off (with sticky modifiers it used to need three taps to switch off).
            var next = ModifierLatch.Toggle(StateOf(cell), _personal.StickyModifiers, lockOnly: cell.Props.Label == "Caps");
            foreach (var c in _layout.Cells)
                if (c.Props.Label == cell.Props.Label)
                    SetState(c, next);
            RefreshAllButtons();
        }

        /// <summary>The latch state of a modifier key: locked if it is in the locked set, else latched if it is in the latched set.</summary>
        private ModifierState StateOf(GridCell c) =>
            _lockedMods.Contains(c) ? ModifierState.Locked : _latchedMods.Contains(c) ? ModifierState.Latched : ModifierState.Off;

        /// <summary>Stores a latch state in the two sets (a locked key is in both: the latched set is what Caps Lock and the display read).</summary>
        private void SetState(GridCell c, ModifierState s)
        {
            switch (s)
            {
                case ModifierState.Off:     _latchedMods.Remove(c); _lockedMods.Remove(c); break;
                case ModifierState.Latched: _latchedMods.Add(c);    _lockedMods.Remove(c); break;
                default:                    _latchedMods.Add(c);    _lockedMods.Add(c);    break;
            }
        }

        /// <summary>
        /// Clears all one-shot latched modifiers after a regular key is pressed.
        /// Locked modifiers (click-2 state, and Caps Lock, which is a lock from its first tap) are intentionally preserved.
        /// </summary>
        private void ClearModifiers()
        {
            // Remove one-shot latched mods; a locked mod (Caps included) stays
            _latchedMods.RemoveWhere(c => ModifierLatch.AfterKey(StateOf(c)) == ModifierState.Off);
            RefreshAllButtons();
        }



        /// <summary>
        /// The keyboard takes over stylegroups that a dialog changed. Every key names its group, so the keys (and a copied formatting) follow
        /// the groups that were renamed or deleted. The caller pushed the undo step before.
        /// </summary>
        private void TakeGroups(List<KeyGroup> groups, IEnumerable<GroupRenames> changes)
        {
            foreach (var change in changes)
            {
                foreach (var c in _layout.Cells) c.Props.GroupName = change.Map(c.Props.GroupName);
                if (_copiedFormatting != null) _copiedFormatting.GroupName = change.Map(_copiedFormatting.GroupName);
            }
            _layout.Groups = groups;
            RebuildGroupDict();              // it still maps the names to the old objects
        }

        /// <summary>
        /// Opens the <see cref="KeyEditorForm"/> dialog for the given cell.
        /// If the user confirms, applies the resulting properties and any span change to the
        /// layout, filling or absorbing neighbouring cells as needed.
        /// </summary>
        private void OpenEditor(GridCell cell)
        {
            // Collect WP slots used by other keys so the editor can warn about duplicates
            var usedWpSlots = new HashSet<int>();
            foreach (var c in _layout.Cells)
            {
                if (c == cell) continue;  // exclude the key being edited
                if (c.Props.Send != null &&
                    c.Props.Send.StartsWith("wp:") &&
                    int.TryParse(c.Props.Send.Substring(3), out int s))
                    usedWpSlots.Add(s);
            }

            using var dlg = new KeyEditorForm(
                cell.Props, this,
                colSpan:      cell.ColSpan,
                rowSpan:      cell.RowSpan,
                maxCols:      _layout.Cols,
                maxRows:      _layout.Rows,
                usedWpSlots:  usedWpSlots,
                groups:       _layout.Groups,
                layoutDir:    _currentFilePath != null
                              ? System.IO.Path.GetDirectoryName(_currentFilePath) : null,
                otherKeyGroups: _layout.Cells.Where(c => c != cell).Select(c => c.Props.GroupName));
            // Cancel changes nothing, the stylegroups edited from the dialog included: it works on copies of them.
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            PushUndo();                                                       // before the groups are taken over: Undo brings those back too
            if (dlg.ResultGroupsChanged) TakeGroups(dlg.ResultGroups, dlg.GroupChanges);
            cell.Props = dlg.Result;
            NormaliseWPSlots();

            int oldColSpan = cell.ColSpan;
            int oldRowSpan = cell.RowSpan;

            if (dlg.ResultColSpan < oldColSpan || dlg.ResultRowSpan < oldRowSpan)
            {
                // Span shrank: create empty cells for freed positions BEFORE applying.
                FillFreedSpanCells(cell, dlg.ResultColSpan, dlg.ResultRowSpan);
            }

            cell.ColSpan = dlg.ResultColSpan;
            cell.RowSpan = dlg.ResultRowSpan;

            if (dlg.ResultColSpan > oldColSpan || dlg.ResultRowSpan > oldRowSpan)
            {
                // Span grew: remove any cells now covered by the expanded span AFTER applying.
                AbsorbCoveredCells(cell);
            }

            if (dlg.ResultGroupsChanged)
            {
                LayoutButtons();
                RefreshAllButtons(skipFontCalc: true);
            }
            else if (_buttons.TryGetValue(cell, out var btn))
            {
                ApplyPropsToButton(btn, cell.Props, false);
                UpdateCornerTag(btn, cell.Props, ShiftActive, AltGrActive);
                LayoutButtons();
            }
            else
            {
                LayoutButtons();
            }
            SyncPredictorSlotCount();
            AutoSave();
        }

        /// <summary>
        /// Returns the combined pixel height of all toolbar panels that are visible in
        /// <paramref name="mode"/>. Used to compute the window-height delta when switching
        /// between modes so the key-grid size stays constant (the window grows or shrinks to
        /// absorb the newly shown or hidden toolbar area).
        /// </summary>
        /// <remarks>
        /// Mirrors the <c>th</c> calculation in <see cref="LayoutButtons"/>:
        /// <list type="bullet">
        ///   <item><see cref="Mode.Edit"/>: <c>_toolbar</c> (row 1) + <c>_toolbarEdit</c> (row 2)</item>
        ///   <item><see cref="Mode.Normal"/>: 0 (no toolbars visible)</item>
        /// </list>
        /// </remarks>
        private int ToolbarHeightForMode(Mode mode) => ToolbarHeightForMode(mode, Width);

        /// <summary>…for a window of this width (a narrow one has one line more, see <see cref="ToolbarHeightFor"/>).</summary>
        private int ToolbarHeightForMode(Mode mode, int windowWidth) =>
            mode != Mode.Edit || _toolbar == null || _toolbarEdit == null ? 0 : ToolbarHeightFor(windowWidth - (Width - ClientSize.Width));

        /// <summary>
        /// Transitions to a new application mode, updating all visual indicators and
        /// toolbar visibility, then reflowing the button layout.
        /// The window height is adjusted by the toolbar-height delta so that key sizes
        /// remain constant across mode switches.
        /// <para>
        /// <see cref="_inModeTransition"/> suppresses the <c>SizeChanged</c>-triggered
        /// <see cref="LayoutButtons"/> call during the programmatic <see cref="Form.Height"/>
        /// change, so that only one layout pass runs — the one inside
        /// <see cref="ApplyModeIndicators"/> — by which point both the new height and the
        /// new toolbar visibility are already set.  This prevents any intermediate visual
        /// state from being painted.
        /// </para>
        /// </summary>
        private void CancelSlowKey()
        {
            _slowTimer.Stop();
            var prev = _slowBtn;
            _slowCell    = null;
            _slowBtn     = null;
            _slowElapsed = 0;
            prev?.Invalidate();
        }

        private void CancelDwell()
        {
            _dwellTimer.Stop();
            var prev = _dwellBtn;
            _dwellCell    = null;
            _dwellBtn     = null;
            _dwellElapsed = 0;
            prev?.Invalidate();
        }

        // ── Scanning ──────────────────────────────────────────────────
        // A person with one or two switches steps through the rows and keys; see Scanner (the rules), ScanInput (the switch keys) and
        // scanning_research.md. The settings are the user's (UserSettings.Scan). Scanning is exclusive with slow keys and dwell click, and it
        // runs in Normal mode only. Esc pauses the scan (the select key starts it again); the mouse and the gear button keep working.
        private Scanner      _scanner;
        private ScanInput    _scanInput;
        private GamepadPoller _gamepad;                             // only while a gamepad button is used as a switch
        private System.Windows.Forms.Timer _scanTimer;
        private readonly System.Diagnostics.Stopwatch _scanWatch = new();
        private long         _scanLastMs;
        private readonly Dictionary<Button, int> _scanPaint = new();   // button → 0: a key of the highlighted row, 1: the key itself, 2: the row while the back step is highlighted
        private ScanSettings _scanSettings;                            // the settings the running scanner and hook were made with

        /// <summary>Scanning is switched on in the user settings.</summary>
        internal bool ScanningOn => UserSettings.Scan.Enabled;
        internal bool ScanningRunning => _scanInput != null && (_scanInput.Installed || ScanInput.HookDisabledForTest);
        internal Scanner CurrentScanner => _scanner;

        // The timing aids that scanning replaces.
        private bool SlowKeysActive => _personal.SlowKeysMs > 0 && !ScanningOn;
        private bool DwellActive    => _personal.DwellMs    > 0 && !ScanningOn;

        /// <summary>Starts, restarts or stops scanning to match the settings, the mode and Esc. Call after any of those changed.</summary>
        internal void UpdateScanning()
        {
            bool arm = ScanningOn && _mode == Mode.Normal && IsHandleCreated;
            if (!arm)
            {
                _scanTimer?.Stop(); _scanWatch.Reset();
                _gamepad?.Dispose(); _gamepad = null;
                _scanInput?.Uninstall(); _scanInput = null;
                if (_scanner != null) { _scanner.Changed -= OnScanChanged; _scanner.Selected -= OnScanSelected; _scanner = null; }
                RefreshScanHighlight();
                return;
            }

            // Already scanning with these settings (a layout key sets the mode again): the scan, the hook and what is held stay as they
            // are. A new hook would not know of a switch that is down and would take its repeat for a new press.
            if (_scanner != null && _scanSettings.SameAs(UserSettings.Scan)) { RefreshScanRows(); return; }

            if (_scanner != null) { _scanner.Changed -= OnScanChanged; _scanner.Selected -= OnScanSelected; }
            _gamepad?.Dispose(); _gamepad = null;
            _scanInput?.Uninstall();
            var settings = _scanSettings = UserSettings.Scan.Clone();
            _scanner = new Scanner(settings);
            _scanner.Changed  += OnScanChanged;
            _scanner.Selected += OnScanSelected;
            _scanner.SetRows(BuildScanRows());
            // The hook only queues the work: the window handles it on its own thread, outside the hook's time limit.
            _scanInput = new ScanInput(() => settings,
                // The select switch let go: after the long press showed its ring this restarts or steps back (the ring is what the person saw).
                press:  () => BeginInvoke((Action)(() => OnSwitch(() => _scanner?.ReleaseSelect()))),
                step:   () => BeginInvoke((Action)(() => OnSwitch(() => _scanner?.Step()))),
                escape: () => BeginInvoke((Action)PauseScanning),
                running: () => _scanner != null && _scanner.Level != ScanLevel.Idle,
                back:   () => BeginInvoke((Action)(() => OnSwitch(() => _scanner?.BackSwitchPressed()))),
                hold:   down => BeginInvoke((Action)(() => _scanner?.SetHolding(down))));
            _scanInput.Install();
            // A controller is looked at only when one of its buttons is a switch (a switch is a key or a button). Its buttons go through the
            // same decisions as the keys; the poller runs on this thread, so the results are handled at once.
            if (Gamepad.IsButton(settings.SelectKey) || (settings.TwoSwitch && Gamepad.IsButton(settings.StepKey)) || (settings.BackSwitch && Gamepad.IsButton(settings.BackKey)))
            {
                var input = _scanInput;
                _gamepad = new GamepadPoller((code, down) => input.Handle(code, down, false));
                _gamepad.Start();
            }

            _scanTimer ??= new System.Windows.Forms.Timer { Interval = 50 };
            _scanTimer.Tick -= OnScanTimer;
            _scanTimer.Tick += OnScanTimer;
            _scanWatch.Restart(); _scanLastMs = 0;
            _scanTimer.Start();
            RefreshScanHighlight();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        private const int SW_SHOWNOACTIVATE = 4;

        /// <summary>
        /// A switch was pressed. While the keyboard is minimised the press only brings it back: nothing may be scanned or typed that
        /// cannot be seen, and a person who has only a switch must still be able to get the keyboard back. It comes back without taking
        /// the focus, so what is typed next still goes to the program the person is in.
        /// </summary>
        private void OnSwitch(Action act)
        {
            if (IsDisposed) return;
            if (WindowState != FormWindowState.Minimized) { act(); return; }
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            ForceTopMost();
        }

        private void OnScanTimer(object sender, EventArgs e)
        {
            long now = _scanWatch.ElapsedMilliseconds;
            int  ms  = (int)(now - _scanLastMs);
            _scanLastMs = now;
            if (ms > 0) _scanner?.Tick(Math.Min(ms, 250));      // a stall of the window (sleep, a busy PC) must not make the highlight race
        }

        /// <summary>
        /// Esc: the scan pauses (nothing is highlighted). The switch stays ready: the person who scans starts again with the select key, alone.
        /// Esc itself is taken only while a scan runs, so it works as a normal key the rest of the time.
        /// </summary>
        private void PauseScanning()
        {
            ScanSounds.PlayStep();
            _scanner?.Stop();
        }

        private void OnScanChanged()
        {
            RefreshScanHighlight();
            if (_scanner != null && _scanner.Level != ScanLevel.Idle && UserSettings.Scan.SoundOnStep) ScanSounds.PlayStep();
        }

        private void OnScanSelected(GridCell cell)
        {
            if (UserSettings.Scan.SoundOnSelect) ScanSounds.PlaySelect();
            OnKeyClick(cell);                         // the same path as a click: modifiers, word prediction, layout keys
            RefreshScanRows();                        // the keys may have changed (suggestions, another layout)
            // After a selection the scan goes on from the first row, also when the key brought another keyboard: while its buttons are
            // rebuilt there can be a moment without any key, which stops the scan.
            if (_scanner?.Level == ScanLevel.Idle) _scanner.Start();
        }

        /// <summary>The keys that scanning visits: not empty, shown, not the gear button, and for suggestion keys only when they hold a word.</summary>
        private List<List<GridCell>> BuildScanRows()
        {
            var (gr, gc) = GearCell(_layout.Cols);
            return Scanner.BuildRows(_layout.Cells.Where(c =>
            {
                if (IsEmptyKey(c.Props)) return false;
                if (gr >= c.Row && gr < c.Row + c.RowSpan && gc >= c.Col && gc < c.Col + c.ColSpan) return false;
                if (!_buttons.TryGetValue(c, out var b) || !b.Visible) return false;
                bool wp = c.Props.Send != null && c.Props.Send.StartsWith("wp:", StringComparison.Ordinal);
                return !wp || (b.Tag is ValueTuple<string, string, string, Color, bool, int> t && !string.IsNullOrEmpty(t.Item1));
            }));
        }

        /// <summary>Repaints the keys whose highlight changed.</summary>
        private void RefreshScanHighlight()
        {
            var old = _scanPaint.Keys.ToList();
            _scanPaint.Clear();
            if (_scanner != null && _scanner.Level != ScanLevel.Idle)
            {
                var key = _scanner.CurrentKey;
                bool back = _scanner.OnBack || _scanner.BackPreview;
                foreach (var c in _scanner.CurrentRow)
                    if (_buttons.TryGetValue(c, out var b)) _scanPaint[b] = back ? 2 : key != null && ReferenceEquals(c, key) ? 1 : 0;
            }
            foreach (var b in old.Union(_scanPaint.Keys)) if (!b.IsDisposed) b.Invalidate();
        }

        private void DrawScanHighlight(Graphics g, Button btn)
        {
            if (!_scanPaint.TryGetValue(btn, out int kind)) return;
            // Only a ring: the key keeps its own colours. The row, the key and the back step have rings of their own colours (the person's
            // choice); the back step is also dashed, so it is not told apart by colour alone.
            var s = UserSettings.Scan;
            var color = kind == 1 ? s.KeyColor : kind == 2 ? s.BackColor : s.RowColor;
            int t = kind == 0 ? 5 : 8;
            using (var ring = new Pen(color, t))
            {
                if (kind == 2) ring.DashStyle = DashStyle.Dash;
                g.DrawRectangle(ring, t / 2f, t / 2f, btn.Width - t, btn.Height - t);
            }
            // A thin line of black or white just inside the ring, so the ring shows against any key colour.
            using (var thin = new Pen(ColorChip.LabelColorFor(color), 1))
                g.DrawRectangle(thin, t, t, btn.Width - 2 * t - 1, btn.Height - 2 * t - 1);
        }

        private void SetMode(Mode newMode)
        {
            CancelSlowKey();
            CancelDwell();
            if (newMode != Mode.Edit) { _selectedCell = null; UpdateSelectedKeyLabel(); }
            if (newMode != Mode.Edit && _fmtPaintMode)  { _fmtPaintMode  = false; UpdatePaintModeCursors();    }
            if (newMode != Mode.Edit && _keyPaintMode)  { _keyPaintMode  = false; UpdateKeyPaintModeCursors(); }

            // Entering edit mode: release Shift (both latched and locked) so the layout
            // is always shown in its default unshifted state when the user starts editing.
            if (newMode == Mode.Edit)
            {
                _latchedMods.RemoveWhere(c => c.Props.Label == "Shift");
                _lockedMods .RemoveWhere(c => c.Props.Label == "Shift");
            }

            // Grow / shrink the window first, suppressing the intermediate SizeChanged
            // layout so the single LayoutButtons() call inside ApplyModeIndicators sees
            // the correct Height and the correct toolbar visibility simultaneously.
            int heightDelta = ToolbarHeightForMode(newMode) - ToolbarHeightForMode(_mode);
            var keyboard = new Rectangle(Left, Top + _toolbarShift, Width, Height - ToolbarHeightForMode(_mode));
            _mode = newMode;
            _inModeTransition = true;
            try
            {
                if (heightDelta != 0 && WindowState == FormWindowState.Normal) Bounds = WithToolbars(keyboard);
                else if (heightDelta != 0) Height += heightDelta;
            }
            finally { _inModeTransition = false; }
            ApplyModeIndicators();          // sets toolbar visibility + LayoutButtons()
            RefreshAllButtons(skipFontCalc: true);
            UpdateScanning();
        }

        /// <summary>
        /// Updates all visual indicators that reflect the current mode: edit strip colour,
        /// toolbar visibility, gear button glyph and colour, and the enabled state of toolbar
        /// buttons. Always ends with <see cref="LayoutButtons"/> to reflow the key grid.
        /// </summary>
        private void ApplyModeIndicators()
        {
            bool inEdit = _mode == Mode.Edit;

            switch (_mode)
            {
                case Mode.Edit:
                    _editStrip.BackColor = _stripEditColor;
                    _editStrip.Visible   = true;
                    _toolbar.Visible     = true;
                    _gearBtn.BackColor   = _gearEditBg;
                    // Use the same stopEditing icon as the toolbar exit button (20 px, white tint).
                    // Set Tag to empty text so OnButtonPaint draws nothing — WinForms renders the image.
                    _gearBtn.Image       = SvgIconLoader.Load("stopEditing.svg", Color.White, 30);
                    _gearBtn.Tag         = ("", "", "", Color.White, false, 0);
                    _gearBtn.Invalidate();
                    break;
                default:
                    _editStrip.Visible   = false;
                    _toolbar.Visible     = false;
                    _gearBtn.BackColor   = StdKeyColor;
                    _gearBtn.Image       = null;
                    _gearBtn.Tag         = ("⚙", "", "", StdFontColor, false, 0);
                    _gearBtn.Invalidate();
                    break;
            }

            // Row 2 toolbar: only in Edit mode
            if (_toolbarEdit != null)
                _toolbarEdit.Visible = inEdit;

            // Hide Edit button when already in Edit mode
            _btnEdit    .Visible = _mode != Mode.Edit;
            _btnEdit    .Invalidate();
            _btnExitEdit.Invalidate();

            RefreshToolbarEditState();
            RefreshUndoRedoState();
            LayoutButtons();   // reflow keys to match toolbar visibility

            if (_mode == Mode.Edit)
            {
                // Entering Edit mode — remove WS_EX_NOACTIVATE so the form can receive
                // keyboard focus, then activate it.  The style is restored when leaving
                // Edit mode so Normal-mode clicks never steal focus from the target app.
                SetNoActivate(false);
                if (IsHandleCreated) Activate();
            }
            else
            {
                // Leaving Edit mode — restore WS_EX_NOACTIVATE and clear nav state.
                SetNoActivate(true);
                if (_focusedToolbarBtn != null)
                {
                    _focusedToolbarBtn.HasNavFocus = false;
                    _focusedToolbarBtn.Invalidate();
                    _focusedToolbarBtn = null;
                }
            }
        }

        // ── Destructive-action helpers ────────────────────────────────

        /// <summary>True when a key has any per-key style override (font, color, border).</summary>
        private static bool HasCustomFormatting(KeyProps p) =>
            !string.IsNullOrEmpty(p.FontName) || p.FontSize > 0 ||
            !p.FontColor.IsEmpty || !p.KeyColor.IsEmpty ||
            !p.BorderColor.IsEmpty || p.BorderThickness != -1;

        /// <summary>Finds the single cell whose top-left corner is at (row, col).</summary>
        private GridCell FindCellAt(int row, int col) =>
            _layout.Cells.Find(c => c.Row == row && c.Col == col);

        /// <summary>
        /// Shows a Yes/No warning dialog. "No" is the default button so an
        /// accidental Enter press does not confirm the destructive action.
        /// Returns true only when the user explicitly chooses Yes.
        /// </summary>

        // ── Toolbar state helpers ─────────────────────────────────────

        /// <summary>
        /// Updates the name label in the toolbar: the keyboard's title (in the language of the screens, else the keyboard's own language, else
        /// English); a keyboard without a title shows its file name, or "default" when no file has been explicitly loaded. The file name is
        /// no use as a name: a layout from the program folder is saved as settings.xml once it is changed.
        /// </summary>
        private void UpdateFilenameLabel()
        {
            if (_lblFilename == null) return;
            string name = KeyboardName(_meta, _currentFilePath);
            _lblFilename.Text = name;
        }

        /// <summary>The name to show for a keyboard: its title, else the file name, else "default".</summary>
        internal static string KeyboardName(LayoutMeta meta, string filePath)
        {
            string title = GroupNames.Lookup(meta.Titles, Lang.CurrentCode) ?? GroupNames.Lookup(meta.Titles, meta.Language) ?? GroupNames.Lookup(meta.Titles, "en") ?? "";
            if (title.Trim().Length > 0) return title.Trim();
            return filePath != null ? Path.GetFileName(filePath) : "default";
        }

        /// <summary>
        /// Updates the selected-key info label in the edit toolbar to show the current
        /// cell's label and send value. Shows "—" when nothing is selected.
        /// </summary>
        /// <summary>
        /// Triggers a repaint of the selected-key chip on the edit toolbar.
        /// The <see cref="OnSelectedKeyPaint"/> handler reads <see cref="_selectedCell"/>
        /// directly at paint time, so no text state needs to be set here.
        /// </summary>
        private void UpdateSelectedKeyLabel()
        {
            _lblSelectedKey?.Invalidate();
        }

        /// <summary>
        /// Owner-draw handler for the selected-key chip panel on the edit toolbar.
        /// Renders the currently selected cell as a styled mini keyboard key chip,
        /// making it visually clear which key is being edited.
        ///
        /// <para>When a Shift label is defined the normal chip and the Shift chip are
        /// placed <b>side by side</b> (left half / right half) so both chips use the
        /// full toolbar height and can be rendered at a larger font size.</para>
        /// </summary>
        private void OnSelectedKeyPaint(object sender, PaintEventArgs e)
        {
            var pnl = (Panel)sender;
            var g   = e.Graphics;
            int W   = pnl.Width;
            int H   = pnl.Height;
            bool light = ToolbarButton.IsLightTheme;

            // Fill with the same background as the edit toolbar panel.
            Color panelBg = light ? Fluent.BgCard : Fluent.DarkBg2;
            g.Clear(panelBg);

            g.SmoothingMode     = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Text color for prefix labels ("Shift:") and send arrows.
            // Must contrast clearly against both toolbar backgrounds:
            //   Dark toolbar (DarkBg2 ≈ #2C2C2C): use near-white so text pops.
            //   Light toolbar (BgCard ≈ #F3F3F3): use near-black for maximum legibility.
            Color fgSecondary = light ? Fluent.TextPrimary : Color.FromArgb(225, 232, 245);

            if (_selectedCell == null)
            {
                // No key selected — show an em dash centered in the panel.
                TextRenderer.DrawText(g, "—", _chipLabelFont, new Rectangle(0, 0, W, H),
                    fgSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                return;
            }

            var p   = _selectedCell.Props;
            var grp = FindGroup(p.GroupName);

            // Resolve key colors through cell → group → standard group fallback chain.
            Color keyBg  = ResolveColor(p.KeyColor,    grp?.KeyColor    ?? Color.Empty, StdKeyColor);
            Color keyFg  = ResolveColor(p.FontColor,   grp?.FontColor   ?? Color.Empty, StdFontColor);
            Color keyBdr = ResolveColor(p.BorderColor, grp?.BorderColor ?? Color.Empty, StdBorderColor);

            // Keep both raw and stripped send values:
            //   raw     — used for the visibility decision (rawSend ≠ label triggers the arrow).
            //   display — outer { } stripped so "{(}" shows as "(" and "{Enter}" shows as "Enter".
            string label          = p.Label      ?? "";
            string rawSend        = p.Send        ?? "";
            string sendDisplay    = StripSendBraces(rawSend);
            string shiftLbl       = p.ShiftLabel  ?? "";
            string rawShiftSnd    = p.ShiftSend   ?? "";
            string shiftSndDisp   = StripSendBraces(rawShiftSnd);
            string altGrLbl       = p.AltGrLabel  ?? "";
            string rawAltGrSnd    = p.AltGrSend   ?? "";
            string altGrSndDisp   = StripSendBraces(rawAltGrSnd);

            bool hasShift = !string.IsNullOrEmpty(shiftLbl);
            bool hasAltGr = !string.IsNullOrEmpty(altGrLbl);

            // Lay out as 1, 2, or 3 equal-width sections side by side so every chip
            // gets the full toolbar height regardless of how many variants exist.
            int sections = 1 + (hasShift ? 1 : 0) + (hasAltGr ? 1 : 0);
            int secW     = W / sections;
            int sx       = 0;

            DrawChipSection(g, sx, secW, H, "",       label,    sendDisplay,  rawSend,     keyBg, keyFg, keyBdr, fgSecondary);
            sx += secW;

            if (hasShift)
            {
                DrawChipSection(g, sx, secW, H, "Shift:",  shiftLbl,  shiftSndDisp, rawShiftSnd,  keyBg, keyFg, keyBdr, fgSecondary);
                sx += secW;
            }

            if (hasAltGr)
            {
                DrawChipSection(g, sx, secW, H, "AltGr:", altGrLbl, altGrSndDisp, rawAltGrSnd, keyBg, keyFg, keyBdr, fgSecondary);
            }
        }

        /// <summary>
        /// Draws one horizontal section of the selected-key chip area.
        /// The section occupies a rectangle starting at <paramref name="x"/> with
        /// the full toolbar <paramref name="H"/> and a width of <paramref name="sectionW"/>.
        ///
        /// <para>Layout (all centered within the section):
        /// <c>[prefix]  [chip]  →  sendVal</c></para>
        ///
        /// <para>The "→ send" part is omitted only when the raw send value is empty or
        /// is byte-for-byte identical to the raw label (e.g. label="a", send="a").
        /// A send like <c>{(}</c> with label <c>(</c> IS shown because the raw strings
        /// differ — it is displayed as "→ (" after brace-stripping.</para>
        /// </summary>
        private void DrawChipSection(
            Graphics g, int x, int sectionW, int H,
            string prefix, string keyLabel, string sendVal, string rawSendVal,
            Color keyBg, Color keyFg, Color keyBdr, Color textFg)
        {
            const int chipPadH = 10;  // horizontal padding inside the chip rounded-rect
            const int chipPadV = 6;   // vertical margin above and below the chip
            const int chipR    = 4;   // corner radius for the mini chip
            const int arrowGap = 8;   // gap between chip right edge and the "→ send" text

            var mf  = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var mfV = mf | TextFormatFlags.VerticalCenter;

            // ── Measure prefix ("Shift:") ─────────────────────────────
            int prefixW = 0;
            if (!string.IsNullOrEmpty(prefix))
                prefixW = TextRenderer.MeasureText(prefix + " ", _chipFont,
                              new Size(200, H), mf).Width;

            // ── Measure chip label (uses the larger chip font) ────────
            string chipText = string.IsNullOrEmpty(keyLabel) ? " " : keyLabel;
            int chipLabelW  = TextRenderer.MeasureText(chipText, _chipLabelFont,
                                  new Size(400, H), mf).Width;
            int chipW = chipLabelW + chipPadH * 2;
            int chipH = H - chipPadV * 2;         // chip uses most of the toolbar height

            // ── Measure "→ send" ──────────────────────────────────────
            // Show send whenever it is non-empty — no equality suppression.
            // The user wants to see what every key sends, even when the send text
            // matches the label (e.g. label "a", send "a" → still shows "→ a").
            bool showSend = !string.IsNullOrEmpty(rawSendVal);
            string displaySend = showSend ? $"→  {sendVal}" : "";
            int sendW = showSend
                ? TextRenderer.MeasureText(displaySend, _chipFont, new Size(500, H), mf).Width
                : 0;

            // ── Center the whole block inside this section ────────────
            int totalW  = prefixW + chipW + (showSend ? arrowGap + sendW : 0);
            int startX  = x + Math.Max(4, (sectionW - totalW) / 2);
            int chipX   = startX + prefixW;
            int chipY   = (H - chipH) / 2;

            // ── Prefix label ──────────────────────────────────────────
            if (!string.IsNullOrEmpty(prefix))
                TextRenderer.DrawText(g, prefix, _chipFont,
                    new Rectangle(startX, 0, prefixW, H), textFg, mfV);

            // ── Chip: filled rounded rect ─────────────────────────────
            // Fill and outline run through pixel centres (see Fluent.CrispBorderRect): one identical pixel on every side.
            var crisp = Fluent.CrispBorderRect(chipW, chipH);
            var chipRect = new RectangleF(chipX + crisp.X, chipY + crisp.Y, crisp.Width, crisp.Height);
            using var chipPath = Fluent.RoundedRectF(chipRect, chipR);
            using (var br = new SolidBrush(keyBg))
                g.FillPath(br, chipPath);
            using (var pen = new Pen(keyBdr))
                g.DrawPath(pen, chipPath);

            // ── Chip label ────────────────────────────────────────────
            if (!string.IsNullOrEmpty(keyLabel))
                TextRenderer.DrawText(g, keyLabel, _chipLabelFont,
                    new Rectangle(chipX, chipY, chipW, chipH), keyFg,
                    TextFormatFlags.NoPrefix | TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            // ── Send arrow + value ────────────────────────────────────
            if (showSend)
                TextRenderer.DrawText(g, displaySend, _chipFont,
                    new Rectangle(chipX + chipW + arrowGap, 0, sendW + 4, H), textFg, mfV);
        }

        /// <summary>
        /// Strips the outer curly-brace wrapper that SendKeys uses to escape
        /// special characters, so the display is human-readable.
        /// Examples: <c>{(}</c> → <c>(</c>, <c>{Enter}</c> → <c>Enter</c>.
        /// Strings without braces are returned unchanged.
        /// </summary>
        internal static string StripSendBraces(string s)
        {
            if (s.Length >= 3 && s[0] == '{' && s[s.Length - 1] == '}')
                s = s.Substring(1, s.Length - 2);
            // Whitespace-only sends (e.g. a plain space " ") are invisible when drawn.
            // Replace with the open-box symbol ␣ so the user can see what is sent.
            if (s.Length > 0 && string.IsNullOrWhiteSpace(s))
                return "␣";
            return s;
        }

        /// <summary>
        /// Updates the enabled state of all toolbar2 buttons based on whether
        /// a cell is selected and what its span is.
        /// </summary>
        private void RefreshToolbarEditState()
        {
            if (_btnKeyEdit == null) return;

            bool hasSel    = _selectedCell != null && _mode == Mode.Edit;
            bool canMergeR = hasSel && _selectedCell.ColSpan == 1;
            bool canMergeD = hasSel && _selectedCell.RowSpan == 1;
            bool canSplit  = hasSel && (_selectedCell.ColSpan > 1 || _selectedCell.RowSpan > 1);
            bool hasFmt    = _copiedFormatting != null;
            bool hasKey    = _copiedKey        != null;

            void SetBtn(ToolbarButton b, bool enabled, bool active = false)
            {
                b.Enabled  = enabled;
                b.IsActive = active;
                b.Invalidate();
            }

            SetBtn(_btnKeyEdit,     hasSel);
            SetBtn(_btnKeyRemove,   hasSel);
            SetBtn(_btnCopyFmt,     hasSel || _fmtPaintMode, _fmtPaintMode);
            SetBtn(_btnCopyKey,     hasSel || _keyPaintMode, _keyPaintMode);
            SetBtn(_btnAddRowAbove, hasSel);
            SetBtn(_btnAddRowBelow, hasSel);
            SetBtn(_btnAddColLeft,  hasSel);
            SetBtn(_btnAddColRight, hasSel);
            SetBtn(_btnRemoveRow,   hasSel);
            SetBtn(_btnRemoveCol,   hasSel);
            SetBtn(_btnMergeRight,  canMergeR);
            SetBtn(_btnMergeDown,   canMergeD);
            SetBtn(_btnSplitCell,   canSplit);
        }

        /// <summary>
        /// Applies the previously copied formatting (font, colours, border, group) to the
        /// given cell. Does not affect the key's content (label, send strings).
        /// </summary>
        private void ApplyFormatPainter(GridCell cell)
        {
            if (_copiedFormatting == null) return;
            PushUndo();
            var p = cell.Props;
            p.FontName        = _copiedFormatting.FontName;
            p.FontSize        = _copiedFormatting.FontSize;
            p.FontColor       = _copiedFormatting.FontColor;
            p.KeyColor        = _copiedFormatting.KeyColor;
            p.BorderColor     = _copiedFormatting.BorderColor;
            p.BorderThickness = _copiedFormatting.BorderThickness;
            p.GroupName       = _copiedFormatting.GroupName;
            AutoSave();
        }

        /// <summary>
        /// Sets the mouse cursor to a hand icon for all key buttons when format-paint mode
        /// is active, or restores the default cursor when it is cancelled.
        /// </summary>
        private void UpdatePaintModeCursors()
        {
            var cur = _fmtPaintMode ? Cursors.Hand : Cursors.Default;
            foreach (var btn in _buttons.Values) btn.Cursor = cur;
        }

        /// <summary>
        /// Sets the mouse cursor to a hand icon for all key buttons when key-paint mode
        /// is active, or restores the default cursor when it is cancelled.
        /// </summary>
        private void UpdateKeyPaintModeCursors()
        {
            var cur = _keyPaintMode ? Cursors.Hand : Cursors.Default;
            foreach (var btn in _buttons.Values) btn.Cursor = cur;
        }

        /// <summary>
        /// Handles keyboard shortcuts for the keyboard form itself (not for typing through).
        /// Currently: Escape cancels format-paint mode, key-paint mode, and gear-placement mode.
        /// </summary>

        /// <summary>
        /// Central keyboard handler for Edit-mode navigation.
        /// <para>
        /// <c>ProcessDialogKey</c> runs before <c>KeyDown</c> is raised — even for keys
        /// like Tab, Enter, and arrows that WinForms would otherwise use for focus
        /// traversal.  Handling everything here guarantees reliable interception
        /// regardless of which control (if any) currently holds Windows focus.
        /// </para>
        /// <para>
        /// Escape for paint/gear modes is left in <see cref="OnFormKeyDown"/> because
        /// those modes are active in Normal/Placement mode where we do NOT intercept keys.
        /// </para>
        /// </summary>
        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (_mode == Mode.Edit)
            {
                var key = keyData & Keys.KeyCode;

                // ── Toolbar navigation (when a toolbar button has the nav ring) ──────
                if (_focusedToolbarBtn != null)
                {
                    if (key == Keys.Left || key == Keys.Right)
                    {
                        // Navigate within whichever toolbar row is currently active.
                        var btns = _toolbarEdit.Controls.Contains(_focusedToolbarBtn)
                            ? GetToolbarEditButtons()
                            : GetToolbar1Buttons();
                        if (btns.Count > 0)
                        {
                            int cur = btns.IndexOf(_focusedToolbarBtn);
                            if (cur < 0) cur = 0;
                            _focusedToolbarBtn.HasNavFocus = false;
                            _focusedToolbarBtn.Invalidate();
                            int next = key == Keys.Right
                                ? (cur + 1) % btns.Count
                                : (cur - 1 + btns.Count) % btns.Count;
                            _focusedToolbarBtn = btns[next];
                            _focusedToolbarBtn.HasNavFocus = true;
                            _focusedToolbarBtn.Invalidate();
                        }
                        return true;
                    }
                    if (key == Keys.Return || key == Keys.Space)
                    {
                        _focusedToolbarBtn.PerformClick();
                        return true;
                    }
                    if (key == Keys.Escape)
                    {
                        // Leave toolbar → return to key-grid mode.
                        _focusedToolbarBtn.HasNavFocus = false;
                        _focusedToolbarBtn.Invalidate();
                        _focusedToolbarBtn = null;
                        return true;
                    }
                    // Up/Down: suppress so they don't move OS focus while in toolbar mode.
                    if (key == Keys.Up || key == Keys.Down) return true;
                    // Tab: fall through to the three-stop Tab cycle below.
                }

                // ── Key-grid navigation and global Edit shortcuts ────────────────────
                if (key == Keys.Tab)
                {
                    // Three-stop cycle: key grid → toolbar row 2 → toolbar row 1 → key grid.
                    if (_focusedToolbarBtn == null)
                    {
                        // Key grid → row 2 (edit/grid actions).
                        var btns = GetToolbarEditButtons();
                        if (btns.Count > 0)
                        {
                            _focusedToolbarBtn = btns[0];
                            _focusedToolbarBtn.HasNavFocus = true;
                            _focusedToolbarBtn.Invalidate();
                        }
                    }
                    else if (_toolbarEdit.Controls.Contains(_focusedToolbarBtn))
                    {
                        // Row 2 → row 1 (file/mode actions).
                        _focusedToolbarBtn.HasNavFocus = false;
                        _focusedToolbarBtn.Invalidate();
                        _focusedToolbarBtn = null;
                        var btns = GetToolbar1Buttons();
                        if (btns.Count > 0)
                        {
                            _focusedToolbarBtn = btns[0];
                            _focusedToolbarBtn.HasNavFocus = true;
                            _focusedToolbarBtn.Invalidate();
                        }
                    }
                    else
                    {
                        // Row 1 → back to key grid.
                        _focusedToolbarBtn.HasNavFocus = false;
                        _focusedToolbarBtn.Invalidate();
                        _focusedToolbarBtn = null;
                    }
                    return true;   // consumed — never let Tab escape to another window
                }
                if (key == Keys.Left || key == Keys.Right ||
                    key == Keys.Up   || key == Keys.Down)
                {
                    MoveSelection(key);
                    return true;
                }
                if (key == Keys.Return || key == Keys.F2)
                {
                    if (_selectedCell != null) OpenEditor(_selectedCell);
                    return true;
                }
                if (key == Keys.Delete)
                {
                    _btnKeyRemove.PerformClick();
                    return true;
                }
            }
            return base.ProcessDialogKey(keyData);
        }

        /// <summary>
        /// Handles keyboard shortcuts for the keyboard form itself (not for typing through).
        /// Edit-mode navigation is handled in <see cref="ProcessDialogKey"/> which runs
        /// earlier in the message pipeline. This handler covers only the Escape shortcuts
        /// that apply in paint modes and gear-placement mode.
        /// </summary>
        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if ((_fmtPaintMode || _keyPaintMode) && e.KeyCode == Keys.Escape)
            {
                _fmtPaintMode = false; UpdatePaintModeCursors();
                _keyPaintMode = false; UpdateKeyPaintModeCursors();
                RefreshToolbarEditState();
                e.Handled = true;
                return;
            }
        }

        // ── Keyboard editor ───────────────────────────────────────────

        /// <summary>
        /// Opens Keyboard settings (<see cref="KeyboardEditorForm"/>): the settings that belong to the open keyboard and travel in its file.
        /// <para>
        /// Its Appearance section has everything about the look of the whole keyboard: a ready-made style, the background and the stylegroups
        /// (Manage Stylegroups). It works on copies, so Cancel changes nothing and Undo brings everything back in one step.
        /// </para>
        /// </summary>
        private void OpenKeyboardEditor()
        {
            // Save As, Load and Save as text are no callbacks: the dialog applies the edits and closes with a FileAction, which is carried out
            // below, AFTER the results were copied into _theme / _window / _meta. So Load loses no edit and needs no question (owner 2026-12-20).
            // The person's settings are in a window of their own (OpenPersonalSettings).
            using var dlg = new KeyboardEditorForm(_theme, _window, _meta, this, groups: _layout.Groups, keyGroups: _layout.Cells.Select(c => c.Props.GroupName));
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            PushUndo();

            // Copy new values into the existing objects (keeps _theme/_window/_meta as stable
            // references so any code that captured them — e.g. KeyEditorForm._ownerGlobal —
            // always sees the latest values without needing a fresh reference).
            // Groups carry the real style data; the keys follow groups that were deleted.
            TakeGroups(dlg.ResultGroups, dlg.GroupChanges);
            _theme .CopyFrom(dlg.ResultTheme);
            _window.CopyFrom(dlg.ResultWindow);
            _meta  .CopyFrom(dlg.ResultMeta);
            UpdateFilenameLabel();           // the title may have been changed
            foreach (var b in _buttons.Values) b.Invalidate();   // e.g. the corner labels were switched on or off: nothing else changes, so nothing else would repaint
            ApplyTitlebarState();
            ForceTopMost();  // re-apply always-on-top setting immediately
            BackColor = _theme.BackgroundColor; Opacity = _personal.OpacityFor(_theme.Opacity);
            ApplyToolbarTheme();
            LoadWordDatabase();   // re-load if WordDatabase selection changed
            RefreshAllButtons();
            ApplyWPTags();
            AutoSave();
            // The person pressed Save As, Load or Save as text in the dialog: carried out now, with the values that were just applied.
            if (dlg.FileAction == KeyboardFileAction.SaveAs)          SaveSettings(true);
            else if (dlg.FileAction == KeyboardFileAction.Load)       LoadSettings();
            else if (dlg.FileAction == KeyboardFileAction.ExportText) ExportAsText();
        }

        /// <summary>
        /// Opens Personal settings (<see cref="PersonalSettingsForm"/>): the same for every keyboard, stored in user.xml. A change there is no step
        /// of Undo and never makes a copy of a ready-made keyboard: it belongs to no keyboard.
        /// </summary>
        private void OpenPersonalSettings()
        {
            using var dlg = new PersonalSettingsForm(_personal, _meta, _theme.Opacity);
            if (dlg.ShowDialog(this) != DialogResult.OK)
            {
                if (dlg.ResetRequested) ResetProgram();
                return;
            }
            ApplyPersonal(dlg);
        }

        /// <summary>Stores what was chosen in Personal settings and shows it at once.</summary>
        private void ApplyPersonal(PersonalSettingsForm dlg)
        {
            UserSettings.SetPersonal(dlg.ResultPersonal);
            RefreshPersonal();
            UpdateFilenameLabel();           // the language of the screens may have been changed
            // Scanning itself starts when Edit mode is left.
            if (!dlg.ResultScan.SameAs(UserSettings.Scan)) { UserSettings.SetScan(dlg.ResultScan); UpdateScanning(); }
            // The French spacing (todo 5.7.5); LoadWordDatabase below hands it to the predictor.
            if (dlg.ResultFrenchSpacingOn is bool frenchOn && (UserSettings.FrenchSpacingFor(_meta.Language) != FrenchSpacing.Off) != frenchOn)
                UserSettings.SetFrenchSpacing(frenchOn, _meta.Language);
            if (dlg.ResultAppTheme != UserSettings.Theme) UserSettings.SetTheme(dlg.ResultAppTheme);
            // The two typing switches: automatic capitals / spaces / language rules, and the space after a suggestion.
            if (dlg.ResultAutoTypography != UserSettings.AutoTypography)             UserSettings.SetAutoTypography(dlg.ResultAutoTypography);
            if (dlg.ResultSpaceAfterPrediction != UserSettings.SpaceAfterPrediction) UserSettings.SetSpaceAfterPrediction(dlg.ResultSpaceAfterPrediction);
            // Start with Windows: only written when the box was changed.
            if (dlg.ResultStartWithWindows != StartWithWindows.IsOn && !StartWithWindows.Set(dlg.ResultStartWithWindows))
                TouchMessage.Info(this, Lang.T("startup: title"), Lang.T("startup: failed msg"));
            foreach (var b in _buttons.Values) b.Invalidate();   // the corner labels: nothing else changes, so nothing else would repaint
            ApplyTitlebarState();
            ForceTopMost();
            Opacity = _personal.OpacityFor(_theme.Opacity);
            ApplyToolbarTheme();
            LoadWordDatabase();   // hands the learning switch and the typing rules to the engine
            RefreshAllButtons();
            ApplyWPTags();
        }

        /// <summary>Writes the keyboard as plain text (see <see cref="LayoutText"/>): asks where; the keys only, not the colours or settings.</summary>
        private void ExportAsText()
        {
            string start = _currentFilePath != null ? Path.ChangeExtension(Path.GetFileName(_currentFilePath), ".txt") : "keyboard.txt";
            using var dlg = new SaveFileDialog
            {
                Title = Lang.StripMnemonic(Lang.T("Export as text…")), Filter = "Text (*.txt)|*.txt|All files (*.*)|*.*", DefaultExt = "txt",
                InitialDirectory = UserData.DocumentsFolder, FileName = start,
            };
            if (dlg.ShowDialog(DialogOwner()) != DialogResult.OK) return;
            try { File.WriteAllText(dlg.FileName, LayoutText.Export(_layout, _meta.GearRow, _meta.GearCol), new System.Text.UTF8Encoding(false)); }
            catch (Exception ex) { MessageBox.Show(DialogOwner(), $"{Lang.T("Save failed")}\n{ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // ── Save / Load ───────────────────────────────────────────────

        /// <summary>
        /// Saves the current layout to an XML file.
        /// <para>
        /// When <paramref name="saveAs"/> is <c>true</c>, always shows a Save dialog even if
        /// a file path is already known. After saving, also saves a copy to the default
        /// auto-save path so settings persist across restarts even if the user's file is on
        /// a different drive.
        /// </para>
        /// <para>
        /// The save is blocked when the layout is structurally invalid (overlapping or missing
        /// cells) to prevent writing a file that cannot be loaded back.
        /// </para>
        /// </summary>
        private void SaveSettings(bool saveAs)
        {
            // Guard: refuse to save a structurally broken layout so the file on disk
            // always stays loadable.  AutoSave bypasses this check deliberately —
            // it preserves the in-memory state even when invalid so data is never lost.
            if (!_layout.IsValid())
            {
                MessageBox.Show(DialogOwner(), Lang.T("Save invalid msg"),
                    Lang.T("Save invalid title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string path = _currentFilePath ?? SettingsManager.DefaultPath;
            // Not writable (a layout installed with the program) or no file yet: ask where to save, in the folder for the person's own
            // keyboards (Documents\EditableOSK). A file of the person's own is offered where it is.
            bool readOnlyHere = _currentFilePath != null && !UserData.MayWriteLayout(_currentFilePath);
            // The program's own settings file is no file of the person's (after a restart a changed ready-made keyboard is open from it):
            // Save asks too, so the keyboard ends up in a file that can be found.
            if (saveAs || _currentFilePath == null || readOnlyHere || IsSettingsFile(_currentFilePath))
            {
                bool ownFile = !readOnlyHere && _currentFilePath != null && !IsSettingsFile(_currentFilePath);
                using var dlg = new SaveFileDialog
                { Title="Save",Filter="Keyboard layouts (*.kbl)|*.kbl|All files (*.*)|*.*",
                  DefaultExt="kbl",FileName=ownFile ? path : Path.Combine(UserData.EnsureKeyboardsFolder(), OfferedFileName()) };
                if (dlg.ShowDialog(DialogOwner()) != DialogResult.OK) return;
                path = dlg.FileName;
            }
            // Only the copy of a ready-made keyboard in the person's folder is marked as one (todo 11.5): saved under another name or
            // elsewhere, it is a keyboard of its own.
            if (!string.IsNullOrEmpty(_meta.Origin) && !SamePath(path, UserData.OwnCopyPath(_meta.Origin))) _meta.Origin = "";
            try
            {
                _meta.LastFile = path;
                SettingsManager.SaveSettings(_layout, _theme, _window, _meta, path);
                UserSettings.CopyPosition(PositionKey, path);
                _currentFilePath = path;
                RememberIfElsewhere(path);
                UpdateFilenameLabel();
                if (path != SettingsManager.DefaultPath)
                    SettingsManager.SaveSettings(_layout, _theme, _window, _meta, SettingsManager.DefaultPath);
            }
            catch (Exception ex)
            {
                MessageBox.Show(DialogOwner(), $"{Lang.T("Save failed")}\n{ex.Message}",
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>True when <paramref name="path"/> is the program's own settings file (<c>settings.xml</c> in the data folder).</summary>
        private static bool IsSettingsFile(string path) => SamePath(path, SettingsManager.DefaultPath);

        /// <summary>True when the two paths name the same file (full paths, case ignored); false when either is not a valid path.</summary>
        private static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>The file name Save As offers: that of the open keyboard (a ready-made one keeps its name), else "keyboard.kbl".</summary>
        private string OfferedFileName() =>
            _currentFilePath != null && !IsSettingsFile(_currentFilePath) ? Path.GetFileName(_currentFilePath) : "keyboard.kbl";

        /// <summary>
        /// Opens the New Keyboard Wizard.  On success the created file is loaded
        /// immediately via <see cref="ApplyLoadedSettings"/>, just like a regular file load.
        /// </summary>
        private void OpenNewWizard()
        {
            using var wiz = new NewKeyboardWizard();
            if (wiz.ShowDialog(this) == System.Windows.Forms.DialogResult.OK &&
                !string.IsNullOrEmpty(wiz.CreatedFilePath))
            {
                ApplyLoadedSettings(wiz.CreatedFilePath);
            }
        }

        /// <summary>
        /// Shows an Open dialog and loads the selected layout file via
        /// <see cref="ApplyLoadedSettings"/>.
        /// </summary>
        private bool LoadSettings()
        {
            // First the list: the person's own keyboards (their folder, then those opened from elsewhere), then the ready-made keyboards of the
            // program (in its folder, where nobody looks), with their titles; "Other file…" goes on to the ordinary file dialog.
            // That one starts in the folder of the open keyboard when it is a file of the person's own, else in the folder for their own keyboards.
            bool ownFile = _currentFilePath != null && UserData.MayWriteLayout(_currentFilePath) && !IsSettingsFile(_currentFilePath);
            string chosen = LayoutPickerDialog.Pick(DialogOwner(), _currentFilePath,
                ownFile ? Path.GetDirectoryName(_currentFilePath) : UserData.EnsureKeyboardsFolder(),
                ownFile ? Path.GetFileName(_currentFilePath) : "");
            if (chosen == null) return false;      // cancelled: nothing was loaded
            ApplyLoadedSettings(chosen);
            return true;
        }

        /// <summary>
        /// The first start (<see cref="FirstRunDialog"/>): asks for the language of the screens, the key arrangement (QWERTY or AZERTY), the
        /// language of the keyboard (the word database and the names of the groups follow it) and the style (one of the standard styles of the
        /// wizard), then opens the ready-made layout of that arrangement with those choices. A language is offered only when the program has it.
        /// Closing the window without choosing keeps the built-in keyboard. Nothing is asked when no ready-made layout is installed.
        /// </summary>
        private void RunFirstRunSetup()
        {
            if (IsDisposed) return;
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            var databases = new LanguageRegistry(appDir).All
                .Where(d => !string.IsNullOrEmpty(d.Language))
                .GroupBy(d => d.Language.ToLowerInvariant())
                .Select(g => (Code: g.Key, File: g.First().FilePath))
                .ToList();

            var screens   = Lang.GetAvailable();
            // The languages of the word databases, then the other languages the program is translated into (a keyboard in those has no database
            // of its own yet: "(auto)" falls back to another one, but its group names and layout are in its language).
            var languages = databases.Select(d => (d.Code, FirstRunDialog.LanguageName(d.Code))).ToList();
            foreach (var l in screens)
                if (!languages.Any(x => string.Equals(x.Code, l.Code, StringComparison.OrdinalIgnoreCase))) languages.Add((l.Code, l.Name));
            // What the person types on and in, not what the screens of Windows say: the keyboard layout in use decides the arrangement, the input
            // language the language of the keyboard (the region of Windows is the fallback).
            var culture   = FirstRunDialog.TypingCulture();
            string arrangement = FirstRunDialog.DetectKeyboardArrangement() ?? FirstRunDialog.GuessArrangement(culture);
            using var dlg = new FirstRunDialog(languages, arrangement, FirstRunDialog.GuessLanguage(culture, languages),
                                               screens, UserSettings.InterfaceLanguage, defaultStyle: "dark");
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            string layoutFile = Path.Combine(appDir, dlg.Arrangement + ".kbl");
            if (!File.Exists(layoutFile)) return;
            if (!string.Equals(dlg.ScreenLanguage, Lang.CurrentCode, StringComparison.OrdinalIgnoreCase))
                Lang.Load(dlg.ScreenLanguage);                              // remembered by the language-changed handler (UserSettings)
            ApplyLoadedSettings(layoutFile);
            // The choices made here replace those of the ready-made layout. The word database stays on "(auto)": it then follows the language
            // of the keyboard, also when that is changed later (a database named here would make the language of the keyboard do nothing).
            _meta.Language     = dlg.Language;
            _meta.WordDatabase = "";
            var preset = NewKeyboardWizard.Presets.FirstOrDefault(p => p.Id == dlg.StyleId);
            if (preset != null)
            {
                NewKeyboardWizard.ApplyPreset(preset, _theme, _layout.Groups);
                RebuildGroupDict();
                BackColor = _theme.BackgroundColor;
            }
            LoadWordDatabase();
            RebuildAllButtons();
            AutoSave();
        }

        /// <summary>True when <paramref name="path"/> loads as a valid layout (nothing is applied).</summary>
        private static bool CanLoadLayout(string path)
        {
            try
            {
                var g = SettingsManager.LoadSettings(new VisualTheme(), new WindowState(), new LayoutMeta(), path);
                return g != null && g.IsValid();
            }
            catch { return false; }
        }

        /// <summary>
        /// Opens a layout another process handed over (double-click on a .kbl while the keyboard runs): brings the keyboard
        /// back from the taskbar, leaves Edit mode (like a layout: key) and loads the file. Ignored while a dialog of this keyboard is open.
        /// </summary>
        private void OpenLayoutFromOutside(string path)
        {
            if (IsDisposed || !Enabled) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            SetMode(Mode.Normal);
            ApplyLoadedSettings(path);
            ForceTopMost();
        }

        /// <summary>
        /// Called at startup. Reads the default auto-save file to find the path of the last
        /// explicitly opened layout, then loads that file if it still exists.
        /// <para>
        /// Falls back to the auto-save file itself when the last-used file cannot be found.
        /// Does nothing if no auto-save file exists (first run).
        /// </para>
        /// </summary>
        private void TryAutoLoad()
        {
            string settingsPath = SettingsManager.DefaultPath;
            string pathToLoad   = settingsPath;
            var peekWindow = new WindowState();
            if (File.Exists(settingsPath))
            {
                try
                {
                    var peekTheme = new VisualTheme();
                    var peekMeta = new LayoutMeta();
                    SettingsManager.LoadSettings(peekTheme, peekWindow, peekMeta, settingsPath);
                    string last = peekMeta.LastFile ?? "";
                    if (!string.IsNullOrEmpty(last) && !SamePath(last, settingsPath) && File.Exists(last))
                        pathToLoad = last;
                    // Once (todo P12): an earlier version kept the person's settings in the keyboard. settings.xml holds them as the person last
                    // had them (also for a ready-made keyboard, whose own file was never written): they become the person's settings.
                    if (UserSettings.TakeOverPersonal(peekMeta, peekWindow)) RefreshPersonal();
                }
                catch { }
                // A keyboard that is only in settings.xml (from an earlier version): moved to the person's folder once (todo 11.7).
                if (SamePath(pathToLoad, settingsPath)) pathToLoad = MoveOutOfSettings(settingsPath) ?? settingsPath;
            }
            if (!File.Exists(pathToLoad)) return;
            try
            {
                var loaded = SettingsManager.LoadSettings(_theme, _window, _meta, pathToLoad);
                if (loaded == null || !loaded.IsValid()) return;
                _layout = loaded; _latchedMods.Clear(); _lockedMods.Clear();
                _currentFilePath = pathToLoad;
                // A protected keyboard (ready-made or read-only) keeps the window the person gave it: that is only in settings.xml (its own
                // file is never written).
                if (IsProtected(pathToLoad) && peekWindow.WindowWidth > 0 && peekWindow.WindowHeight > 0) _window.CopyFrom(peekWindow);
                UpdateFilenameLabel();
                BackColor = _theme.BackgroundColor; Opacity = _personal.OpacityFor(_theme.Opacity);
                ApplyTitlebarState();
                ApplyToolbarTheme();
                LoadWordDatabase();
                RebuildAllButtons();
                Size = new Size(_window.WindowWidth, _window.WindowHeight);
                RememberReadyMade();
                WarnIfFontsMissing(_theme, _layout);
            }
            catch { }
        }

        // ── Undo / Redo ───────────────────────────────────────────────

        /// <summary>
        /// Captures the current layout + global settings onto the undo stack and
        /// clears the redo stack. Call this immediately before any destructive edit.
        /// The history is capped (see <see cref="UndoHistory{T}.MaxDepth"/>); the oldest entry is discarded when full.
        /// </summary>
        private void PushUndo()
        {
            _history.Push(CaptureSnapshot());
            RefreshUndoRedoState();
        }

        /// <summary>Deep copy of everything an undo step has to restore.</summary>
        private (GridLayout Layout, VisualTheme Theme, WindowState Window, LayoutMeta Meta) CaptureSnapshot()
            => (_layout.Clone(), _theme.Clone(), _window.Clone(), _meta.Clone());

        /// <summary>
        /// Pops the most recent snapshot from the undo stack, saves the current state to the
        /// redo stack, and restores the popped snapshot.
        /// </summary>
        private void Undo()
        {
            if (!_history.CanUndo) return;
            _history.TryUndo(CaptureSnapshot(), out var restored);
            ApplySnapshot(restored.Layout, restored.Theme, restored.Window, restored.Meta);
            // RefreshUndoRedoState() is called inside ApplySnapshot via RebuildAllButtons chain,
            // but call it again here to be safe after the stack mutates.
            RefreshUndoRedoState();
        }

        /// <summary>
        /// Pops the most recent redo snapshot, saves the current state to the undo stack,
        /// and restores the popped snapshot.
        /// </summary>
        private void Redo()
        {
            if (!_history.CanRedo) return;
            _history.TryRedo(CaptureSnapshot(), out var restored);
            ApplySnapshot(restored.Layout, restored.Theme, restored.Window, restored.Meta);
            RefreshUndoRedoState();
        }

        /// <summary>Updates the enabled/colour state of the Undo and Redo toolbar buttons.</summary>
        private void RefreshUndoRedoState()
        {
            if (_btnUndo == null) return;
            _btnUndo.Enabled = _history.CanUndo; _btnUndo.Invalidate();
            _btnRedo.Enabled = _history.CanRedo; _btnRedo.Invalidate();
        }

        /// <summary>
        /// Restores layout + settings from a snapshot, then rebuilds the UI.
        /// Called by Undo() and Redo().
        /// </summary>
        private void ApplySnapshot(GridLayout layout, VisualTheme theme, WindowState window, LayoutMeta meta)
        {
            _layout = layout;
            _theme  = theme;
            _window = window;
            _meta   = meta;
            // Reset edit state
            _selectedCell = null;
            UpdateSelectedKeyLabel();
            _latchedMods.Clear();
            _lockedMods.Clear();
            // Re-apply visual state derived from settings
            BackColor = _theme.BackgroundColor;
            Opacity   = _personal.OpacityFor(_theme.Opacity);
            ApplyTitlebarState();
            ForceTopMost();
            RebuildAllButtons();
            RefreshUndoRedoState();
            AutoSave();
        }

        /// <summary>
        /// Silently saves the current layout to the default auto-save path (and to the
        /// current file if one is open). Errors are swallowed — auto-save should never
        /// interrupt the user.
        /// </summary>
        /// <summary>
        /// Returns <c>true</c> when the toolbar should currently use the light palette.
        /// Resolves <see cref="ToolbarTheme.System"/> by reading the Windows
        /// "Apps use light theme" registry value.
        /// </summary>
        private static bool EffectiveLightTheme(ToolbarTheme setting)
        {
            if (setting == ToolbarTheme.Light)  return true;
            if (setting == ToolbarTheme.Dark)   return false;
            // System: check registry
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
            }
            catch { return false; }
        }

        /// <summary>
        /// Applies the toolbar colour palette of the person's theme (<see cref="UserSettings.Theme"/>).
        /// Updates the toolbar panel background colour, sets the global
        /// <see cref="ToolbarButton.IsLightTheme"/> flag, and re-renders all SVG icon bitmaps
        /// in the correct tint colour before invalidating every toolbar button.
        /// </summary>
        private void ApplyToolbarTheme()
        {
            bool light = EffectiveLightTheme(UserSettings.Theme);
            ToolbarButton.IsLightTheme = light;

            Color panelBg = light ? Fluent.BgPage : Fluent.DarkBg;
            if (_toolbar     != null) _toolbar.BackColor     = panelBg;
            if (_toolbarEdit != null) _toolbarEdit.BackColor = light ? Fluent.BgCard : Fluent.DarkBg2;

            // Reload SVG icons with the correct tint for the new theme.
            Color iconTint = light ? Fluent.TextPrimary : Color.White;
            foreach (Control c in (_toolbar?.Controls ?? new Control.ControlCollection(null)))
                if (c is ToolbarButton tb && !string.IsNullOrEmpty(tb.SvgFile))
                    tb.IconImage = SvgIconLoader.Load(tb.SvgFile, iconTint, 24);
            foreach (Control c in (_toolbarEdit?.Controls ?? new Control.ControlCollection(null)))
                if (c is ToolbarButton tb && !string.IsNullOrEmpty(tb.SvgFile))
                    tb.IconImage = SvgIconLoader.Load(tb.SvgFile, iconTint, 24);

            // Update filename label contrast: dark theme uses a bright tinted color
            // so the text remains readable against the dark toolbar; light theme uses
            // the standard secondary text color for a clean look on the light panel.
            if (_lblFilename != null)
                _lblFilename.ForeColor = light
                    ? Fluent.TextSecondary
                    : Color.FromArgb(190, 200, 225);

            // Repaint all toolbar buttons and the key chip panel.
            _toolbar?.Invalidate(true);
            _toolbarEdit?.Invalidate(true);
            _lblSelectedKey?.Invalidate();
        }

        // Set while the program is being reset (ResetProgram): from then on nothing may be written to the data folder any more.
        private bool _resetting;

        /// <summary>
        /// Personal settings › Info › Reset: asks what to do (<see cref="ResetDialog"/>: also the learned words? save the keyboard first?), removes
        /// the settings (see <see cref="ProgramReset"/>) and starts the program again, which then asks the first-start questions.
        /// </summary>
        private void ResetProgram()
        {
            using var dlg = new ResetDialog(
                keyboardOnlyInSettings: !ProgramReset.IsInOwnFile(_currentFilePath, SettingsManager.DefaultPath, UserData.MayWriteLayout),
                saveAs: () =>
                {
                    SaveSettings(true);
                    return ProgramReset.IsInOwnFile(_currentFilePath, SettingsManager.DefaultPath, UserData.MayWriteLayout);
                });
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            bool forgetWords = dlg.ForgetLearnedWords;
            _resetting = true;                         // from here on neither AutoSave nor the close handler writes anything
            _wpSaveTimer?.Stop();
            if (forgetWords) WordDatabase.StopWriting();
            else
            {
                try { WordDatabase.SaveNow(); } catch (Exception ex) { Program.LogError("reset: saving the learned words", ex); }
                WordDatabase.StopWriting();            // kept words are saved above; nothing may touch the files again
            }

            var failed = ProgramReset.DeleteData(UserData.Directory, forgetWords);
            if (failed.Count > 0)
            {
                _resetting = false;
                WordDatabase.ResumeWriting();
                _wpSaveTimer?.Start();
                TouchMessage.Info(this, Lang.T("reset: title"),
                    string.Format(Lang.T("reset: failed msg"), string.Join("\n", failed.Select(f => Path.GetFileName(f)))));
                return;
            }

            if (!ProgramReset.Relaunch()) TouchMessage.Info(this, Lang.T("reset: title"), Lang.T("reset: restart failed msg"));
            Close();
        }

        private void AutoSave()
        {
            if (_resetting) return;
            bool unchangedReadyMade = CopyReadyMadeIfChanged();
            string path = _currentFilePath ?? SettingsManager.DefaultPath;
            // A layout in a folder this user cannot write to (a layout installed with the program, in Program Files): the changes go
            // to the user's own settings file, which the next start opens, and the original stays as it was.
            if (!UserData.MayWriteLayout(path)) path = SettingsManager.DefaultPath;
            try
            {
                // An unchanged protected keyboard (ready-made or read-only): the next start opens that file again (its window size is taken from settings.xml), so
                // a change after the restart still makes the person's copy (todo 11.7). Only what is in no other file names settings.xml.
                _meta.LastFile = unchangedReadyMade ? _currentFilePath : path;
                // A valid layout goes to the file and to the default file; a transiently invalid one (mid resize / merge)
                // goes to a recovery file next to it, never over a good file the next start would reject.
                SettingsManager.AutoSave(_layout, _theme, _window, _meta, path, SettingsManager.DefaultPath);
            }
            catch { }
        }

        // ── A changed ready-made keyboard becomes the person's own file (todo 11.5, keyboard_storage.md 4.2) ──────────────────────────
        // The ready-made keyboards in the program's folder are never written. Before, their changes went to settings.xml only, and were lost
        // as soon as another keyboard was opened (also by a layout key). Now the first change copies the keyboard to the folder for the
        // person's own keyboards, under the same file name (so the layout keys still find their companions: next to the open file first),
        // with <Info Origin="…"> naming the original; from then on the copy is the open file. Opening the ready-made keyboard again opens the
        // original, and its next change makes another copy under a free name ("name (2).kbl"): nothing is ever overwritten or deleted
        // (owner's decision 2026-12-20).

        /// <summary>The keyboard as it was when the open ready-made keyboard was loaded (see <see cref="Fingerprint"/>); null for any other file.</summary>
        private string _readyMadePrint;

        /// <summary>
        /// The keyboard as text, without what is no change of the keyboard itself: the size and place of the window (moving or resizing a
        /// ready-made keyboard makes no copy) and the name of the last file.
        /// </summary>
        private string Fingerprint() => Fingerprint(_layout, _theme, _meta);

        private static string Fingerprint(GridLayout layout, VisualTheme theme, LayoutMeta source)
        {
            var meta = source.Clone();
            meta.LastFile = ""; meta.Origin = "";
            return SettingsManager.ToXml(layout, theme, new WindowState(), meta);
        }

        /// <summary>The fingerprint of a keyboard file as it loads; null when it cannot be loaded.</summary>
        private static string FingerprintOfFile(string path)
        {
            try
            {
                var theme = new VisualTheme(); var meta = new LayoutMeta();
                var layout = SettingsManager.LoadSettings(theme, new WindowState(), meta, path);
                return layout != null && layout.IsValid() ? Fingerprint(layout, theme, meta) : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// One-time move (todo 11.7, keyboard_storage.md 4.4): the keyboard of an earlier version that lives only in settings.xml (a changed
        /// ready-made keyboard, or one never saved) becomes a file in the person's folder, so it is found again and no longer lost when another
        /// keyboard is opened. A ready-made keyboard is recognised by its titles: unchanged, it is simply opened again; changed, it becomes its
        /// copy with <c>Origin</c>: its own file name, or a free one ("azerty (2).kbl") when the folder already has a different file of that
        /// name, which is kept. Any other keyboard is saved as "keyboard.kbl" (or a free name like it). An existing file is never overwritten.
        /// Returns the file to open; null when there is nothing to move or the move fails (settings.xml is opened, as before).
        /// </summary>
        internal static string MoveOutOfSettings(string settingsPath)
        {
            try
            {
                var theme = new VisualTheme(); var window = new WindowState(); var meta = new LayoutMeta();
                var layout = SettingsManager.LoadSettings(theme, window, meta, settingsPath);
                if (layout == null || !layout.IsValid()) return null;
                string print = Fingerprint(layout, theme, meta);

                // Which ready-made keyboard it came from: the one with the same titles (copied along when it was opened).
                string readyMade = null;
                if (meta.Titles.Count > 0)
                    foreach (var r in LayoutInfo.FromFolder(UserData.ReadyMadeFolder, "en"))
                    {
                        var info = SettingsManager.ReadInfo(r.Path);
                        if (info == null) continue;
                        var titles = info.Value.Titles;
                        if (titles.Count == meta.Titles.Count && titles.All(kv => meta.Titles.TryGetValue(kv.Key, out var t) && t == kv.Value)) { readyMade = r.Path; break; }
                    }
                if (readyMade != null && FingerprintOfFile(readyMade) == print) return readyMade;      // not changed: open the ready-made keyboard

                string folder = UserData.EnsureKeyboardsFolder();
                string name = readyMade != null ? Path.GetFileName(readyMade) : "keyboard.kbl";
                string target = Path.Combine(folder, name);
                if (File.Exists(target) && FingerprintOfFile(target) == print) return target;     // already there (moved before)
                target = FreeCopyPath(target);                                                     // a file of that name is kept: a free name
                meta.Origin = readyMade != null ? name : "";
                meta.LastFile = target;
                SettingsManager.SaveSettings(layout, theme, window, meta, target);
                SettingsManager.SaveSettings(layout, theme, window, meta, settingsPath);           // the next start opens the new file
                return target;
            }
            catch (Exception ex)
            {
                Program.LogError("moving the keyboard out of settings.xml", ex);
                return null;
            }
        }

        /// <summary>Remembers the loaded keyboard when it is a protected one, to tell its first change (call once it is fully applied).</summary>
        private void RememberReadyMade() => _readyMadePrint = IsProtected(_currentFilePath) ? Fingerprint() : null;

        /// <summary>
        /// True for a keyboard file the program does not write: a ready-made one (the program's folder) or one in a folder it cannot write
        /// to (a protected network folder, a locked USB stick). Its first change makes a copy in the person's folder (owner 2026-12-20: with
        /// no Save button, a change must never stay in settings.xml only).
        /// </summary>
        private static bool IsProtected(string path) =>
            !string.IsNullOrEmpty(path) && !IsSettingsFile(path) && File.Exists(path) && !UserData.MayWriteLayout(path);

        /// <summary>
        /// Remembers a keyboard opened from a folder other than the person's own and the program's, for the list of Open a keyboard (todo 11.6).
        /// </summary>
        private static void RememberIfElsewhere(string path)
        {
            if (string.IsNullOrEmpty(path) || IsSettingsFile(path) || UserData.IsReadyMade(path) || UserData.IsInFolder(path, UserData.KeyboardsFolder)) return;
            UserSettings.AddRecentKeyboard(path);
        }

        /// <summary>
        /// The file for a new copy of the ready-made keyboard <paramref name="readyMade"/>: its own name in the person's folder, or the first free
        /// "name (2).kbl", "name (3).kbl" … when that is taken. An existing file is never overwritten (owner's decision 2026-12-20).
        /// </summary>
        internal static string FreeCopyPath(string readyMade)
        {
            string first = UserData.OwnCopyPath(readyMade);
            if (!File.Exists(first)) return first;
            string folder = Path.GetDirectoryName(first), stem = Path.GetFileNameWithoutExtension(first);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(folder, $"{stem} ({i}).kbl");
                if (!File.Exists(p)) return p;
            }
        }

        /// <summary>
        /// Called by every <see cref="AutoSave"/>: when the open keyboard is a ready-made one and it differs from what was loaded, it is
        /// written to the person's folder and goes on as that file: under its own name, or a free one when an earlier copy has it (see
        /// <see cref="FreeCopyPath"/>; an existing file is never replaced).
        /// </summary>
        /// <returns>True when the open keyboard is a ready-made one that is still as it was loaded (nothing was copied).</returns>
        private bool CopyReadyMadeIfChanged()
        {
            if (_readyMadePrint == null || !IsProtected(_currentFilePath) || !_layout.IsValid()) return false;
            if (Fingerprint() == _readyMadePrint) return true;
            string original = _currentFilePath, copy = null;
            try
            {
                UserData.EnsureKeyboardsFolder();
                copy = FreeCopyPath(original);
                // Only a copy of a ready-made keyboard is marked as one; a copy of a read-only file elsewhere is a keyboard of its own.
                _meta.Origin = UserData.IsReadyMade(original) ? Path.GetFileName(original) : "";
                _meta.LastFile = copy;
                SettingsManager.SaveSettings(_layout, _theme, _window, _meta, copy);
                UserSettings.CopyPosition(original, copy);
                _currentFilePath = copy;
                _readyMadePrint = null;
                UpdateFilenameLabel();
            }
            catch (Exception ex)
            {
                _meta.Origin = "";            // stays the ready-made keyboard: AutoSave puts the change in settings.xml, as before
                Program.LogError("copying the changed keyboard " + Path.GetFileName(original) + " to " + copy, ex);
            }
            return false;           // changed: copied, or (failed) kept in settings.xml, which then names itself as the last file
        }

        /// <summary>
        /// Resolves a (possibly relative) path from a layout: key.
        /// Tries: (1) absolute as-is, (2) relative to current layout dir, (3) relative to app dir.
        /// </summary>
        private string ResolveLayoutPath(string path) =>
            UserData.ResolveLayoutLink(path, _currentFilePath != null ? Path.GetDirectoryName(_currentFilePath) : null);

        /// <summary>
        /// Briefly flashes a key button red (or white if the key is already red-ish)
        /// to signal that a layout: path could not be resolved.
        /// </summary>
        private void FlashKeyError(GridCell cell)
        {
            if (!_buttons.TryGetValue(cell, out var btn)) return;
            var original  = btn.BackColor;
            bool isRedish = original.R > 150 && original.G < 80 && original.B < 80;
            var flash     = isRedish ? Color.White : Color.FromArgb(220, 50, 50);
            btn.BackColor = flash;
            var t = new System.Windows.Forms.Timer { Interval = 400 };
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); btn.BackColor = original; };
            t.Start();
        }

        /// <summary>
        /// Gives the window this size and puts it where the open keyboard belongs: the place the person gave it, else the bottom of the screen
        /// the window is on now; always fully on the screen. See <see cref="WindowPlacement"/>.
        /// </summary>
        private void PlaceKeyboard(Size size)
        {
            if (WindowState != FormWindowState.Normal) { Size = size; return; }      // minimized: its bounds are not on any screen
            Bounds = WithToolbars(WindowPlacement.Place(size, UserSettings.PositionOf(PositionKey), Screen.AllScreens.Select(s => s.WorkingArea),
                                                        Screen.FromRectangle(Bounds).WorkingArea, WindowPlacement.InvisibleBorder(this)));
        }

        // How far the window was moved up in Edit mode to make room for the toolbars (0 when they fitted): undone on leaving Edit mode, and not
        // part of the place that is remembered.
        private int _toolbarShift;

        /// <summary>
        /// The window for a keyboard with these bounds in the current mode: in Edit mode higher by the toolbars, and moved up when it would
        /// hang off the bottom of the screen (a keyboard just above the taskbar: its keys then stay where they are and the toolbars come above them).
        /// </summary>
        private Rectangle WithToolbars(Rectangle keyboard)
        {
            _toolbarShift = 0;
            int th = ToolbarHeightForMode(_mode, keyboard.Width);
            if (th == 0) return keyboard;
            var window = new Rectangle(keyboard.X, keyboard.Y, keyboard.Width, keyboard.Height + th);
            var fitted = WindowPlacement.Fit(window, WindowPlacement.Room(Screen.FromRectangle(keyboard).WorkingArea, WindowPlacement.InvisibleBorder(this)));
            _toolbarShift = window.Y - fitted.Y;
            return fitted;
        }

        /// <summary>The file the place of the open keyboard is remembered under; the settings file for a keyboard without a file of its own.</summary>
        private string PositionKey => _currentFilePath ?? SettingsManager.DefaultPath;

        /// <summary>
        /// Loads a layout file and applies it to the keyboard.
        /// Shows an error dialog if the file cannot be read or is not a valid layout.
        /// On success, rebuilds all buttons and resizes the window to match saved dimensions.
        /// The undo / redo steps and the selected key belong to the previous keyboard and are dropped (a failed load keeps them):
        /// undoing after a load would otherwise write the previous keyboard into the newly opened file.
        /// </summary>
        private void ApplyLoadedSettings(string path, bool fromLayoutKey = false)
        {
            GridLayout loaded = null; Exception loadEx = null;
            try { loaded = SettingsManager.LoadSettings(_theme, _window, _meta, path); }
            catch (Exception ex) { loadEx = ex; }

            if (loadEx != null)
            { ShowFileError(Path.GetFileName(path), $"{Lang.T("Invalid file detail")}\n{loadEx.Message}"); return; }
            if (loaded == null || !loaded.IsValid())
            { ShowFileError(Path.GetFileName(path), null); return; }

            _layout = loaded; _latchedMods.Clear(); _lockedMods.Clear();
            _currentFilePath = path;
            RememberIfElsewhere(path);
            _history.Clear();
            _selectedCell = null;
            UpdateSelectedKeyLabel();
            RefreshToolbarEditState();
            RefreshUndoRedoState();
            UpdateFilenameLabel();
            BackColor = _theme.BackgroundColor; Opacity = _personal.OpacityFor(_theme.Opacity);
            ApplyTitlebarState();
            LoadWordDatabase();
            RebuildAllButtons();
            // The latched keys were cleared above, the Shift for the capital with them. A keyboard that is opened starts a new sentence (with
            // its capital); a layout key (a layer: numbers, signs) goes on with the sentence the person is in: only the Shift is put back.
            if (fromLayoutKey) { if (_predictor.ShiftShouldBeLatched) LatchShiftForSentence(); }
            else _predictor.OnSentenceStart();
            PlaceKeyboard(new Size(_window.WindowWidth, _window.WindowHeight));
            RememberReadyMade();
            AutoSave();
            WarnIfFontsMissing(_theme, _layout, fromLayoutKey);
        }

        /// <summary>
        /// Returns the distinct, non-empty font names referenced by <paramref name="theme"/> or
        /// <paramref name="layout"/> (global theme, every group, every key) that are not
        /// installed on this machine, sorted for a stable display order. Separated from
        /// <see cref="WarnIfFontsMissing"/> so the detection logic can be unit-tested without
        /// triggering the modal warning dialog.
        /// </summary>
        internal static List<string> GetMissingFonts(VisualTheme theme, GridLayout layout)
        {
            var missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Check(string name)
            {
                if (!string.IsNullOrEmpty(name) && !Fluent.IsFontAvailable(name))
                    missing.Add(name);
            }
            Check(theme.FontName);
            foreach (var g in layout.Groups) Check(g.FontName);
            foreach (var c in layout.Cells) Check(c.Props.FontName);
            return missing.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>
        /// Checks every font name referenced by the just-loaded theme/layout against the fonts
        /// actually installed on this machine, and — if any are missing — shows a warning
        /// naming them. Without this, a layout authored with a font that isn't installed here
        /// renders with a silently substituted font (see KeyboardForm.CreateButton's own Arial
        /// fallback) with no indication anything's different from what the file's author
        /// intended.
        /// </summary>
        private void WarnIfFontsMissing(VisualTheme theme, GridLayout layout, bool fromLayoutKey = false)
        {
            var missing = GetMissingFonts(theme, layout);
            if (!ShouldWarnAboutFonts(_fontWarnedFiles, _currentFilePath, fromLayoutKey, missing.Count)) return;

            string msg   = string.Format(Lang.T("font missing msg"), string.Join(", ", missing));
            string title = Lang.T("font missing title");
            // The keyboard is an always-on-top window that never takes the focus: a box without an owner can open behind it. With the
            // keyboard as its owner it stays in front.
            void Show() { if (!IsDisposed) MessageBox.Show(DialogOwner(), msg, title, MessageBoxButtons.OK, MessageBoxIcon.Warning); }

            if (IsHandleCreated && Visible) { Show(); return; }
            // At start-up the layout is loaded before the window is on screen: wait until it is (and until its first layout pass is done).
            EventHandler shown = null;
            shown = (s, e) => { Shown -= shown; BeginInvoke((Action)Show); };
            Shown += shown;
        }

        /// <summary>The files for which the missing-font warning has been shown (one warning per file).</summary>
        private readonly HashSet<string> _fontWarnedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Whether to warn about missing fonts: only when some are missing, only once for each file, and never for a file that was
        /// loaded by pressing a <c>layout:</c> key (a box that appears while the user is typing would be in the way; the font is
        /// substituted as before, and opening the file from the Load dialog still warns). Marks the file as warned when it says yes.
        /// </summary>
        internal static bool ShouldWarnAboutFonts(HashSet<string> warnedFiles, string file, bool fromLayoutKey, int missingCount)
        {
            if (missingCount == 0 || fromLayoutKey) return false;
            return warnedFiles.Add(file ?? "");
        }

        /// <summary>
        /// Shows a translated error dialog explaining that a file could not be opened.
        /// Optionally appends a technical detail string (exception message) for diagnostics.
        /// </summary>
        private void ShowFileError(string fileName, string detail)
        {
            string msg = Lang.T("Invalid file msg");
            if (!string.IsNullOrEmpty(detail)) msg += $"\n\n{detail}";
            MessageBox.Show(DialogOwner(), msg, $"{Lang.T("Invalid file title")} — {fileName}",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
