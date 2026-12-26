// PersonalSettingsForm.cs — the window with the settings of the person (todo P12, step 12.5; notes two_windows.md, part S): the same for every
// keyboard and kept in user.xml. The settings of the keyboard itself are in KeyboardEditorForm ("Keyboard settings").
//
// Sections: General, Accessibility, Display, Typing, Word prediction, Info. Same pattern as the other editors (FluentDialogBase).
//   • Nothing is stored here: Apply fills the Result… properties, the caller (KeyboardForm) stores them.
//   • The language of the screens changes live and is restored on Cancel. "Remember typed words" only takes effect on Apply.
//   • The corner labels and the transparency have two levels: "as the keyboard", or a value of the person that goes before the keyboard's.
//   • The learned words are those of the word list of the open keyboard.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    internal sealed class PersonalSettingsForm : FluentDialogBase
    {
        // ── Results ──────────────────────────────────────────────────
        /// <summary>The settings of the person after Apply; a copy of what was given until then.</summary>
        internal PersonalSettings ResultPersonal { get; private set; }

        /// <summary>The scan settings: what they were when the dialog opened, or what the scanning dialog changed.</summary>
        internal ScanSettings ResultScan { get; private set; } = UserSettings.Scan.Clone();

        /// <summary>The French spacing box: on or off for a French keyboard; null when the keyboard is not French.</summary>
        internal bool? ResultFrenchSpacingOn { get; private set; }

        /// <summary>The theme, and the two typing switches: automatic capitals, spaces and language rules; a space after a chosen suggestion.</summary>
        internal ToolbarTheme ResultAppTheme     { get; private set; } = UserSettings.Theme;
        internal bool ResultAutoTypography       { get; private set; } = UserSettings.AutoTypography;
        internal bool ResultSpaceAfterPrediction { get; private set; } = UserSettings.SpaceAfterPrediction;

        /// <summary>"Start with Windows": a setting of this Windows user, held by Windows itself (see <see cref="StartWithWindows"/>).</summary>
        internal bool ResultStartWithWindows     { get; private set; } = StartWithWindows.IsOn;

        /// <summary>
        /// Set when the person pressed Reset (Info): the dialog closed without applying anything, and the caller asks the real question
        /// (<see cref="ResetDialog"/>) and does the reset.
        /// </summary>
        internal bool ResetRequested { get; private set; }

        /// <summary>Two columns (word prediction) and the widest label need a little more than the default.</summary>
        protected override int ContentMaxWidth => 920;

        // ── What the dialog was given ────────────────────────────────
        private readonly PersonalSettings _source;
        private readonly LayoutMeta  _keyboard;          // the open keyboard: its language, word list and corner labels
        private readonly double      _keyboardOpacity;
        private readonly WordPredictionBackend _backend;

        // ── Controls ─────────────────────────────────────────────────
        private TouchChoiceButton _cmbLanguage, _cmbToolbarTheme, _cmbCornerLabels, _cmbOpacity;
        private TouchCheckBox     _chkStartWithWindows, _chkAlwaysOnTop, _chkHideTitlebar;
        private TouchStepper      _stpOpacity;
        private TouchCheckBox     _chkAutoTypography, _chkFrenchSpacing, _chkSpaceAfterPrediction;
        private TouchCheckBox     _chkStickyMods, _chkHoldToEdit, _chkTimingAnimation;
        private TouchRadioButton  _optTimingOff, _optSlowKeys, _optDwell, _optScanning;
        private TouchStepper      _stpSlowKeys, _stpDwell;
        private FluentButton      _btnScanning, _btnReset;
        private TouchCheckBox     _chkWPLearning;
        private Label             _lblWPInfo, _lblExportHint, _lblImmediateHint;
        private FluentButton      _btnWPExport, _btnWPImport, _btnWPLearned, _btnWPPromote, _btnWPReject;
        private TouchList         _lstWPCandidates;
        private Panel             _candidateFrame;
        private FluentButton      _btnApply, _btnCancel;

        // ── State that is not a control ──────────────────────────────
        private bool   _loading;                 // set only while the code fills controls (read by change handlers, never by Apply)
        private string _languageOnOpen = "";     // restored when the dialog is cancelled
        private readonly List<string> _languageCodes = new List<string>();
        private readonly Action _onWordDbLoaded;
        private bool _released;

        // The enum values in the order of the chooser rows (explicit: no index = enum coupling).
        private static readonly ToolbarTheme[] ToolbarThemeOrder = { ToolbarTheme.Dark, ToolbarTheme.Light, ToolbarTheme.System };

        // ── Construction ─────────────────────────────────────────────

        /// <param name="personal">The person's settings.</param>
        /// <param name="keyboard">The open keyboard: its language, word list and corner labels are shown or used, never changed.</param>
        /// <param name="keyboardOpacity">The opacity the open keyboard has of its own.</param>
        /// <param name="backend">The word prediction data; null: the real one.</param>
        internal PersonalSettingsForm(PersonalSettings personal, LayoutMeta keyboard, double keyboardOpacity, WordPredictionBackend backend = null)
        {
            _source = personal.Clone();
            _keyboard = keyboard;
            _keyboardOpacity = keyboardOpacity;
            _backend = backend ?? new WordPredictionBackend();
            ResultPersonal = _source.Clone();
            _languageOnOpen = Lang.CurrentCode;

            Text = Lang.T("Personal settings");
            BuildUI();
            PopulateFields();
            ActiveControl = _cmbLanguage;

            // The info line and the candidates follow a background database load that finishes while the dialog is open.
            _onWordDbLoaded = () =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                try { BeginInvoke((Action)(() => { if (!IsDisposed) { UpdateWPInfo(); PopulateCandidates(); } })); }
                catch (InvalidOperationException) { }
            };
            WordDatabase.Loaded += _onWordDbLoaded;
            FormClosed += (s, e) => { RestoreLanguageIfCancelled(); ReleaseFormResources(); };
        }

        /// <summary>Unsubscribes from the static word database event. Also run from Dispose: a form built and never shown never gets FormClosed.</summary>
        private void ReleaseFormResources()
        {
            if (_released) return;
            _released = true;
            if (_onWordDbLoaded != null) WordDatabase.Loaded -= _onWordDbLoaded;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseFormResources();
            base.Dispose(disposing);
        }

        /// <summary>Cancel does not keep a language change that was applied live while the dialog was open.</summary>
        private void RestoreLanguageIfCancelled()
        {
            if (DialogResult != DialogResult.OK && Lang.CurrentCode != _languageOnOpen) Lang.Load(_languageOnOpen);
        }

        // ── UI ───────────────────────────────────────────────────────

        private void BuildUI()
        {
            _btnCancel = MakeTouchButton(() => Lang.T("Cancel"));
            _btnApply  = MakeTouchButton(() => Lang.T("Apply"), FluentButton.Variant.Success);
            BuildFrame(MakeFooter(null, _btnCancel, _btnApply), withSections: true);
            _btnApply.Click  += (s, e) => Apply();
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = _btnApply;
            CancelButton = _btnCancel;

            BuildGeneral(AddSection(() => Lang.T("General")));
            BuildAccessibility(AddSection(() => Lang.T("Accessibility")));
            BuildDisplay(AddSection(() => Lang.T("tab: Display")));
            BuildTyping(AddSection(() => Lang.T("tab: Typing")));
            BuildWordPrediction(AddSection(() => Lang.T("wp: Word prediction")));
            BuildInfo(AddSection(() => Lang.T("Info")));
        }

        /// <summary>A chooser that is 280 wide when there is room, narrower when there is not (a long label next to it on a narrow window).</summary>
        private static TouchChoiceButton NewChooser() => new TouchChoiceButton
        {
            RowHeight = 44, AutoSize = false, Size = new Size(280, Touch.Target),
            MinimumSize = new Size(Touch.InputMinWidth * 2 / 3, Touch.Target), MaximumSize = new Size(280, Touch.Target),
        };

        // ── Section: General ────────────────────────────────────────
        private void BuildGeneral(TableLayoutPanel t)
        {
            // Language: live (the dialog and the app translate at once); restored on Cancel.
            _cmbLanguage = NewChooser();
            foreach (var (code, name) in Lang.GetAvailable()) _languageCodes.Add(code);
            _cmbLanguage.SetItems(Lang.GetAvailable().Select(l => new TouchChoice { Text = l.Name }), 0);
            _cmbLanguage.SelectedIndexChanged += (s, e) =>
            {
                if (_loading) return;
                int i = _cmbLanguage.SelectedIndex;
                if (i >= 0 && i < _languageCodes.Count) Lang.Load(_languageCodes[i]);
            };
            SetTip(_cmbLanguage, () => Lang.T("tip: Interface language"));
            AddRow(t, () => Lang.T("Interface language"), _cmbLanguage, fill: false);
            _cmbLanguage.Anchor = AnchorStyles.Left | AnchorStyles.Right;       // takes the column's width, up to its maximum

            // The theme (light or dark) is the person's, like the language of the screens: both stand together.
            _cmbToolbarTheme = NewChooser();
            _cmbToolbarTheme.SetItems(ToolbarThemeItems(), 0);
            SetTip(_cmbToolbarTheme, () => Lang.T("tip: Theme"));
            AddRow(t, () => Lang.T("Theme"), _cmbToolbarTheme, fill: false);
            _cmbToolbarTheme.Anchor = AnchorStyles.Left | AnchorStyles.Right;   // same width as the language chooser at every window width

            // Also the person's: a setting of Windows for this user, not part of a keyboard file.
            _chkStartWithWindows = NewCheck(() => Lang.T("Start with Windows"));
            SetTip(_chkStartWithWindows, () => Lang.T("tip: Start with Windows"));
            AddWideRow(t, OptionStack(_chkStartWithWindows), fill: false);
        }

        private IEnumerable<TouchChoice> ToolbarThemeItems()
        {
            yield return new TouchChoice { Text = Lang.T("Dark") };
            yield return new TouchChoice { Text = Lang.T("Light") };
            yield return new TouchChoice { Text = Lang.T("System default") };
        }

        // ── Section: Accessibility ────────────────────────────────

        private void BuildAccessibility(TableLayoutPanel t)
        {
            _chkStickyMods = NewCheck(() => Lang.T("Sticky modifiers"));
            _chkHoldToEdit = NewCheck(() => Lang.T("Hold to edit"));
            SetTip(_chkStickyMods, () => Lang.T("tip: Sticky modifiers"));
            SetTip(_chkHoldToEdit, () => Lang.T("tip: Hold to edit"));

            // Scanning: its settings are the user's, in a dialog of their own (applied with Apply, like the rest of this window).
            _btnScanning = MakeTouchButton(() => Lang.T("scan: settings"));
            _btnScanning.Anchor = AnchorStyles.Left;
            SetTip(_btnScanning, () => Lang.T("tip: scan use"));
            _btnScanning.Click += (s, e) => OpenScanning();
            _optScanning = NewRadio(() => Lang.T("Scanning"));
            SetTip(_optScanning, () => Lang.T("tip: scan use"));

            // The timing aid: a framed group of three radio buttons (exactly one is on). Column 1 holds the three radio buttons
            // and the animation check box (one width, right edges aligned), column 2 the steppers, column 3 the unit.
            _optTimingOff = NewRadio(() => Lang.T("kbd: Off"));
            _optSlowKeys  = NewRadio(() => Lang.T("Slow keys"));
            _optDwell     = NewRadio(() => Lang.T("Dwell click"));
            _stpSlowKeys  = NewTimingStepper(100, 3000, 50, 300, "Slow keys");
            _stpDwell     = NewTimingStepper(100, 5000, 100, 1000, "Dwell click");
            _chkTimingAnimation = NewCheck(() => Lang.T("Show timing animation"));
            SetTip(_optTimingOff, () => Lang.T("tip: Timing off"));
            SetTip(_optSlowKeys,  () => Lang.T("tip: Slow keys"));
            SetTip(_optDwell,     () => Lang.T("tip: Dwell click"));
            SetTip(_stpSlowKeys.ValueBox, () => Lang.T("tip: Slow keys"));
            SetTip(_stpDwell.ValueBox,    () => Lang.T("tip: Dwell click"));
            SetTip(_chkTimingAnimation, () => Lang.T("tip: Show timing animation"));
            _chkTimingAnimation.AccessibleDescription = Lang.T("tip: Show timing animation");

            // Wide: radio | stepper | unit on one line each, the steppers aligned at the right of their column. Narrow: the stepper and its
            // unit go on a line of their own under the radio button.
            var grid = new AdaptiveTable { ColumnCount = 3 };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Control Unit() => new Label { Text = "ms", AutoSize = true, Anchor = AnchorStyles.Left, UseMnemonic = false, Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(Touch.Gap, 0, 0, 0) };
            foreach (var r in new Control[] { _optTimingOff, _optSlowKeys, _optDwell, _optScanning, _chkTimingAnimation })
            { r.Dock = DockStyle.Fill; r.Margin = new Padding(0, 4, Touch.Gap, 4); }
            _optTimingOff.TabIndex = 0; _optSlowKeys.TabIndex = 1; _optDwell.TabIndex = 2; _optScanning.TabIndex = 3;
            var unitSlow = Unit(); var unitDwell = Unit();
            var sep = new Panel { Height = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2), Tag = "notheme", BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.BorderCard };
            grid.AddVariant(() =>
            {
                _stpSlowKeys.Anchor = AnchorStyles.Right; _stpDwell.Anchor = AnchorStyles.Right;
                return new[]
                {
                    new AdaptiveTable.Cell(_optTimingOff, 0, 0),
                    new AdaptiveTable.Cell(_optSlowKeys, 0, 1), new AdaptiveTable.Cell(_stpSlowKeys, 1, 1), new AdaptiveTable.Cell(unitSlow, 2, 1),
                    new AdaptiveTable.Cell(_optDwell, 0, 2),    new AdaptiveTable.Cell(_stpDwell, 1, 2),    new AdaptiveTable.Cell(unitDwell, 2, 2),
                    new AdaptiveTable.Cell(_optScanning, 0, 3), new AdaptiveTable.Cell(_btnScanning, 1, 3, 2),   // its settings: a window of their own
                    new AdaptiveTable.Cell(sep, 0, 4, 3),
                    new AdaptiveTable.Cell(_chkTimingAnimation, 0, 5),      // the radio buttons' column: one width, one right edge
                };
            });
            grid.AddVariant(() =>
            {
                _stpSlowKeys.Anchor = AnchorStyles.Left; _stpDwell.Anchor = AnchorStyles.Left;
                return new[]
                {
                    new AdaptiveTable.Cell(_optTimingOff, 0, 0, 3),
                    new AdaptiveTable.Cell(_optSlowKeys, 0, 1, 3), new AdaptiveTable.Cell(_stpSlowKeys, 0, 2), new AdaptiveTable.Cell(unitSlow, 1, 2),
                    new AdaptiveTable.Cell(_optDwell, 0, 3, 3),    new AdaptiveTable.Cell(_stpDwell, 0, 4),    new AdaptiveTable.Cell(unitDwell, 1, 4),
                    new AdaptiveTable.Cell(_optScanning, 0, 5, 3), new AdaptiveTable.Cell(_btnScanning, 0, 6, 3),
                    new AdaptiveTable.Cell(sep, 0, 7, 3),
                    new AdaptiveTable.Cell(_chkTimingAnimation, 0, 8, 3),
                };
            });

            foreach (var r in new[] { _optTimingOff, _optSlowKeys, _optDwell, _optScanning })
                r.CheckedChanged += (s, e) => { if (((TouchRadioButton)s).Checked) OnTimingModeChanged(); };

            var group = MakeGroup(() => Lang.T("kbd: Timing aid"), grid);
            AddWideRow(t, OptionStack(_chkStickyMods, _chkHoldToEdit, group), fill: false);
        }

        private void OpenScanning()
        {
            using var dlg = new ScanSettingsDialog(ResultScan);
            if (dlg.ShowDialog(this) == DialogResult.OK) ResultScan = dlg.Result;
        }

        private TouchStepper NewTimingStepper(int min, int max, int step, int value, string nameKey)
        {
            var st = new TouchStepper { Minimum = min, Maximum = max, Increment = step, Value = value, Margin = new Padding(0, 4, 0, 4) };
            st.AccessibleName = Lang.StripMnemonic(Lang.T(nameKey));
            st.AccessibleDescription = Lang.T("milliseconds");
            st.ValueBox.AccessibleDescription = st.AccessibleDescription;
            return st;
        }

        /// <summary>The aid chosen by the radio group (access control): at most one of them.</summary>
        private enum TimingMode { Off, SlowKeys, Dwell, Scanning }
        private TimingMode CurrentTimingMode =>
            _optSlowKeys.Checked ? TimingMode.SlowKeys : _optDwell.Checked ? TimingMode.Dwell : _optScanning.Checked ? TimingMode.Scanning : TimingMode.Off;

        /// <summary>The animation applies while slow keys or dwell click is on; the steppers belong to the chosen option only.</summary>
        private bool TimingAvailable() => CurrentTimingMode == TimingMode.SlowKeys || CurrentTimingMode == TimingMode.Dwell;

        private void OnTimingModeChanged()
        {
            _stpSlowKeys.Enabled = CurrentTimingMode == TimingMode.SlowKeys;
            _stpDwell.Enabled    = CurrentTimingMode == TimingMode.Dwell;
            _chkTimingAnimation.Enabled = TimingAvailable();      // its value is kept while it is disabled
        }

        // ── Section: Display ────────────────────────────────────────

        private void BuildDisplay(TableLayoutPanel t)
        {
            _chkAlwaysOnTop = NewCheck(() => Lang.T("Always on top"));
            SetTip(_chkAlwaysOnTop, () => Lang.T("tip: Always on top"));
            _chkHideTitlebar = NewCheck(() => Lang.T("Hide title bar"));
            SetTip(_chkHideTitlebar, () => Lang.T("tip: Hide title bar"));
            AddWideRow(t, OptionStack(_chkAlwaysOnTop, _chkHideTitlebar), fill: false);

            // Two levels: the keyboard has these settings too; a choice made here goes first on every keyboard.
            AddWideRow(t, Heading(() => Lang.T("pers: goes first")), fill: false);
            _cmbCornerLabels = NewChooser();
            SetTip(_cmbCornerLabels, () => Lang.T("tip: pers corner labels"));
            AddRow(t, () => Lang.T("pers: corner labels"), _cmbCornerLabels, fill: false);
            _cmbCornerLabels.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            _cmbOpacity = NewChooser();
            _cmbOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
            _cmbOpacity.Margin = new Padding(0, 0, Touch.Gap, 0);
            SetTip(_cmbOpacity, () => Lang.T("tip: pers opacity"));
            _stpOpacity = new TouchStepper { Minimum = 0, Maximum = 80, Increment = 5, Margin = new Padding(0, 0, Touch.Gap, 0) };
            NameOpacityStepper();
            SetTip(_stpOpacity.ValueBox, () => Lang.T("tip: Opacity"));
            _cmbOpacity.SelectedIndexChanged += (s, e) => _stpOpacity.Enabled = _cmbOpacity.SelectedIndex == 1;
            // Wide: chooser | stepper | % on one line. Narrow: the chooser on a line of its own, as wide as the one above it, the value under it.
            // The last column takes what is left, so a chooser that spans all three can also be narrower than its usual width.
            var percent = KeyboardEditorForm.PercentLabel();
            _stpOpacity.Anchor = AnchorStyles.Left; percent.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            var row = new AdaptiveTable { ColumnCount = 3 };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.AddVariant(() =>
            {
                _cmbOpacity.Anchor = AnchorStyles.Left; _cmbOpacity.Width = _cmbOpacity.MaximumSize.Width; _cmbOpacity.Margin = new Padding(0, 0, Touch.Gap, 0);
                return new[] { new AdaptiveTable.Cell(_cmbOpacity, 0, 0), new AdaptiveTable.Cell(_stpOpacity, 1, 0), new AdaptiveTable.Cell(percent, 2, 0) };
            });
            row.AddVariant(() =>
            {
                _cmbOpacity.Anchor = AnchorStyles.Left | AnchorStyles.Right; _cmbOpacity.Margin = new Padding(0, 0, 0, Touch.Gap / 2);
                return new[] { new AdaptiveTable.Cell(_cmbOpacity, 0, 0, 3), new AdaptiveTable.Cell(_stpOpacity, 0, 1), new AdaptiveTable.Cell(percent, 1, 1) };
            });
            AddRow(t, () => Lang.T("Opacity"), row);
        }

        private void NameOpacityStepper()
        {
            _stpOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity")) + ": " + Lang.T("pers: own value");
            _stpOpacity.AccessibleDescription = Lang.T("tip: Opacity");
            _stpOpacity.ValueBox.AccessibleDescription = _stpOpacity.AccessibleDescription;
        }

        private static IEnumerable<TouchChoice> CornerLabelItems()
        {
            yield return new TouchChoice { Text = Lang.T("pers: as the keyboard") };
            yield return new TouchChoice { Text = Lang.T("pers: show") };
            yield return new TouchChoice { Text = Lang.T("pers: hide") };
        }

        private static IEnumerable<TouchChoice> OpacityItems()
        {
            yield return new TouchChoice { Text = Lang.T("pers: as the keyboard") };
            yield return new TouchChoice { Text = Lang.T("pers: own value") };
        }

        // ── Section: Typing ─────────────────────────────────────────

        private void BuildTyping(TableLayoutPanel t)
        {
            // Automatic capitals and spaces: for those who find them confusing. The French spaces (a no-break space before ; : ! ? and inside
            // « », todo 5.7.5) are one of its rules.
            _chkAutoTypography = NewCheck(() => Lang.T("Automatic capitals and spaces"));
            SetTip(_chkAutoTypography, () => Lang.T("tip: Automatic capitals and spaces"));
            _chkFrenchSpacing = NewCheck(() => Lang.T("French spaces"));
            SetTip(_chkFrenchSpacing, () => Lang.T("tip: French spaces"));
            _chkAutoTypography.CheckedChanged += (s, e) => _chkFrenchSpacing.Enabled = FrenchKeyboard && _chkAutoTypography.Checked;     // a choice made meanwhile is kept
            // The space after a chosen suggestion, apart from the automatic capitals and spaces.
            _chkSpaceAfterPrediction = NewCheck(() => Lang.T("wp: Space after a word"));
            SetTip(_chkSpaceAfterPrediction, () => Lang.T("wp: tip space after word"));
            AddWideRow(t, OptionStack(_chkAutoTypography, _chkFrenchSpacing, _chkSpaceAfterPrediction), fill: false);
        }

        private bool FrenchKeyboard => LanguageRules.For(_keyboard.Language ?? "").Language == "fr";

        // ── Section: Word prediction ──────────────────────────────

        private void BuildWordPrediction(TableLayoutPanel section)
        {
            // Side by side in two equal halves; on a narrow window the candidates go under the settings.
            var cols = new AdaptiveTable { ColumnCount = 2 };
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var settings = BuildWordSettings();
            var candidates = BuildCandidates();
            cols.AddVariant(() => new[] { new AdaptiveTable.Cell(settings, 0, 0), new AdaptiveTable.Cell(candidates, 1, 0) });
            cols.AddVariant(() => new[] { new AdaptiveTable.Cell(settings, 0, 0, 2), new AdaptiveTable.Cell(candidates, 0, 1, 2) });
            AddWideRow(section, cols);
        }

        private Control BuildWordSettings()
        {
            var t = NewTable();
            t.Padding = new Padding(0, 0, Touch.Gap * 2, 0);
            t.Dock = DockStyle.None; t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            _chkWPLearning = NewCheck(() => "&" + Lang.T("wp: Remember typed words"));
            SetTip(_chkWPLearning, () => Lang.T("wp: tip remember"));
            _chkWPLearning.CheckedChanged += (s, e) => { UpdateWPInfo(); UpdateCandidateState(); };
            AddWideRow(t, _chkWPLearning);                       // fills the column: same right edge as the buttons under it

            _lblWPInfo = HintLabel(1);
            AddWideRow(t, _lblWPInfo, fill: false);

            // The words learned so far, to remove one that gets in the way. A window of its own: this section has no room for a second list.
            _btnWPLearned = MakeTouchButton(() => Lang.T("wp: Learned words…"));
            SetTip(_btnWPLearned, () => Lang.T("wp: tip learned words"));
            _btnWPLearned.Click += (s, e) => ShowLearnedWords();
            AddWideRow(t, _btnWPLearned);

            _btnWPExport = MakeTouchButton(() => Lang.T("wp: Export…"));
            SetTip(_btnWPExport, () => Lang.T("wp: tip export"));
            _btnWPExport.Click += (s, e) => ExportLearnedWords();
            AddWideRow(t, _btnWPExport);

            _btnWPImport = MakeTouchButton(() => Lang.T("wp: Import…"));
            SetTip(_btnWPImport, () => Lang.T("wp: tip import"));
            _btnWPImport.Click += (s, e) => ImportLearnedWords();
            AddWideRow(t, _btnWPImport);
            _lblExportHint = HintLabel(1);
            AddWideRow(t, _lblExportHint, fill: false);
            return t;
        }

        private Control BuildCandidates()
        {
            var t = NewTable();
            t.Padding = Padding.Empty;
            t.Dock = DockStyle.None; t.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            var candidatesHeading = Heading(() => Lang.T("wp: Candidates"));
            AddWideRow(t, candidatesHeading, fill: false);

            _lstWPCandidates = new TouchList { Dock = DockStyle.Fill, AccessibleName = Lang.StripMnemonic(Lang.T("wp: Candidates")), TabIndex = 0 };
            candidatesHeading.SetTargets(_lstWPCandidates);
            _candidateFrame = new Panel
            {
                Padding = new Padding(1), Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4),
                MinimumSize = new Size(0, 4 * Touch.Target + 2), Height = 4 * Touch.Target + 2, Tag = "notheme",
                BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder,
            };
            _candidateFrame.Controls.Add(_lstWPCandidates);
            _lstWPCandidates.GotFocus  += (s, e) => _candidateFrame.BackColor = _dark ? Fluent.DialogDarkText : Fluent.Accent;
            _lstWPCandidates.LostFocus += (s, e) => _candidateFrame.BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder;
            _lstWPCandidates.SelectedIndexChanged += (s, e) => UpdateCandidateState();
            SetTip(_lstWPCandidates, () => Lang.T("wp: tip candidates"));
            AddWideRow(t, _candidateFrame);

            // Promote / Reject: two equal halves under the list, so the list and the buttons end at the same edge.
            _btnWPPromote = MakeTouchButton(() => Lang.T("wp: Promote"));
            _btnWPReject  = MakeTouchButton(() => Lang.T("wp: Reject"));
            foreach (var b in new[] { _btnWPPromote, _btnWPReject }) { b.Dock = DockStyle.Fill; b.MinimumSize = new Size(0, Touch.Target); b.Margin = new Padding(0, 0, 0, 0); }
            _btnWPPromote.Margin = new Padding(0, 0, Touch.Gap / 2, 0); _btnWPReject.Margin = new Padding(Touch.Gap / 2, 0, 0, 0);
            SetTip(_btnWPPromote, () => Lang.T("wp: tip promote"));
            SetTip(_btnWPReject,  () => Lang.T("wp: tip reject"));
            _btnWPPromote.Click += (s, e) => PromoteSelected();
            _btnWPReject.Click  += (s, e) => RejectSelected();
            var halves = new AdaptiveTable { ColumnCount = 2 };
            halves.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            halves.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            halves.AddVariant(() =>
            {
                _btnWPPromote.Margin = new Padding(0, 0, Touch.Gap / 2, 0); _btnWPReject.Margin = new Padding(Touch.Gap / 2, 0, 0, 0);
                return new[] { new AdaptiveTable.Cell(_btnWPPromote, 0, 0), new AdaptiveTable.Cell(_btnWPReject, 1, 0) };
            });
            halves.AddVariant(() =>
            {
                _btnWPPromote.Margin = new Padding(0, 0, 0, Touch.Gap / 2); _btnWPReject.Margin = Padding.Empty;
                return new[] { new AdaptiveTable.Cell(_btnWPPromote, 0, 0, 2), new AdaptiveTable.Cell(_btnWPReject, 0, 1, 2) };
            });
            AddWideRow(t, halves);

            _lblImmediateHint = HintLabel(2);
            AddWideRow(t, _lblImmediateHint, fill: false);

            return t;
        }

        // ── Section: Info — the program ─────────────────────────────

        private void BuildInfo(TableLayoutPanel t)
        {
            // The version of the program (the one of the exe, see AppInfo).
            AddWideRow(t, Heading(() => Lang.T("info: Program")), fill: false);
            var version = Wrap(new Label
            {
                AutoSize = true, UseMnemonic = false, Font = Fluent.FontHint, BackColor = Color.Transparent, ForeColor = Fluent.TextPrimary,
                MaximumSize = new Size(Touch.LabelMaxWidth * 3 / 2 + 60, 0), Margin = new Padding(0, 4, 0, 4),
            });
            version.Text = string.Format(Lang.T("info: version"), AppInfo.Version);
            _transTexts.Add((version, () => string.Format(Lang.T("info: version"), AppInfo.Version)));
            AddWideRow(t, version, fill: false);

            // Reset: the program back to its first start. The question (and what is removed) is asked by the caller once this window has closed.
            AddWideRow(t, Heading(() => Lang.T("Reset")), fill: false);
            var resetHint = Wrap(new Label
            {
                AutoSize = true, UseMnemonic = false, Font = Fluent.FontHint, BackColor = Color.Transparent, ForeColor = Fluent.TextPrimary,
                MaximumSize = new Size(Touch.LabelMaxWidth * 3 / 2 + 60, 0), Margin = new Padding(0, 4, 0, 4),
            });
            resetHint.Text = Lang.T("info: reset hint");
            _transTexts.Add((resetHint, () => Lang.T("info: reset hint")));
            AddWideRow(t, resetHint, fill: false);
            _btnReset = MakeTouchButton(() => Lang.T("Reset the program…"), FluentButton.Variant.Danger);
            SetTip(_btnReset, () => Lang.T("tip: Reset the program"));
            _btnReset.Click += (s, e) => { ResetRequested = true; DialogResult = DialogResult.Cancel; Close(); };
            AddWideRow(t, ButtonRow(_btnReset), fill: false);
        }

        // ── Filling the controls ────────────────────────────────────

        /// <summary>Shows the settings in every control. Values are shown as they are (a stepper widens its range to hold one outside the usual range).</summary>
        private void PopulateFields()
        {
            var p = _source;
            _loading = true;
            try
            {
                SyncLanguageChooser();
                _cmbToolbarTheme.SetItems(ToolbarThemeItems(), Math.Max(0, Array.IndexOf(ToolbarThemeOrder, UserSettings.Theme)));
                _chkStartWithWindows.Checked = StartWithWindows.IsOn;

                _chkAlwaysOnTop.Checked  = p.AlwaysOnTop;
                _chkHideTitlebar.Checked = p.HideTitlebar;
                _cmbCornerLabels.SetItems(CornerLabelItems(), p.CornerLabels switch { null => 0, true => 1, false => 2 });
                _cmbOpacity.SetItems(OpacityItems(), p.Opacity == null ? 0 : 1);
                _stpOpacity.Value   = KeyboardEditorForm.OpacityToStep(p.OpacityFor(_keyboardOpacity));      // as the keyboard: its value, greyed
                _stpOpacity.Enabled = p.Opacity != null;

                _chkStickyMods.Checked = p.StickyModifiers;
                _chkHoldToEdit.Checked = p.HoldToEdit;
                WidenStepper(_stpSlowKeys, 100, 3000, p.SlowKeysMs);
                WidenStepper(_stpDwell, 100, 5000, p.DwellMs);
                if (ResultScan.Enabled)    _optScanning.Checked = true;                                          // scanning wins: it switches the others off
                else if (p.SlowKeysMs > 0) { _stpSlowKeys.Value = p.SlowKeysMs; _optSlowKeys.Checked = true; }   // both above 0: Slow keys (the first option)
                else if (p.DwellMs > 0)    { _stpDwell.Value = p.DwellMs;       _optDwell.Checked = true; }
                else                       _optTimingOff.Checked = true;
                _chkTimingAnimation.Checked = p.ShowTimingAnimation;
                OnTimingModeChanged();

                _chkAutoTypography.Checked       = UserSettings.AutoTypography;
                _chkSpaceAfterPrediction.Checked = UserSettings.SpaceAfterPrediction;
                // On a French keyboard the box shows what is in use (the person's choice, else the region's); otherwise it is off and disabled.
                _chkFrenchSpacing.Checked = FrenchKeyboard && UserSettings.FrenchSpacingFor(_keyboard.Language) != FrenchSpacing.Off;
                _chkFrenchSpacing.Enabled = FrenchKeyboard && _chkAutoTypography.Checked;
                _chkWPLearning.Checked    = p.WordLearningEnabled;
            }
            finally { _loading = false; }
            UpdateWPInfo();
            PopulateCandidates();
            UpdateImmediateHint();
        }

        private static void WidenStepper(TouchStepper st, int min, int max, int loaded)
        {
            // A loaded value outside the usual range is shown as it is (and stored as it is): the range grows to hold it.
            st.Minimum = loaded > 0 ? Math.Min(min, loaded) : min;
            st.Maximum = Math.Max(max, loaded);
        }

        private void SyncLanguageChooser()
        {
            int i = _languageCodes.IndexOf(Lang.CurrentCode);
            _cmbLanguage.SelectSilently(i >= 0 ? i : (_languageCodes.Count > 0 ? 0 : -1));
        }

        // ── The word list of the open keyboard ──────────────────────

        private string BasePath => _backend.BasePathFor(_keyboard.WordDatabase, _keyboard.Language);

        private DatabaseInfo BaseDatabase
        {
            get { string path = BasePath; return path == null ? null : _backend.Databases().FirstOrDefault(d => string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase)); }
        }

        private void UpdateWPInfo()
        {
            if (_lblWPInfo == null) return;
            var db = BaseDatabase;
            _lblWPInfo.Text = db == null ? Lang.T("wp: No database loaded")
                : string.Format(Lang.T("wp: list of keyboard"), string.IsNullOrEmpty(db.Language) ? "?" : db.Language.ToUpper());
            UpdateExportState();
        }

        /// <summary>Export is only possible once something has been learned: the overlay file of the chosen database exists.</summary>
        private void UpdateExportState()
        {
            if (_btnWPExport == null) return;
            string basePath = BasePath;
            bool can = basePath != null && _backend.FileExists(_backend.OverlayPath(basePath));
            _btnWPExport.Enabled = can;
            _lblExportHint.Text = can ? "" : Lang.T("wp: nothing to export");
            if (_btnWPImport != null) _btnWPImport.Enabled = basePath != null && !_backend.IsLoading();      // possible without anything learned yet
            if (_btnWPLearned != null) _btnWPLearned.Enabled = _backend.IsLoaded() && !_backend.IsLoading(); // the words of the database in memory
        }

        // ── Learned words ────────────────────────────────────────────

        /// <summary>For the tests: replaces showing the dialog (it gets the dialog, unshown, and does with it what a person would).</summary>
        internal Action<LearnedWordsDialog> LearnedWordsShow;

        /// <summary>Opens Learned words…; a removal acts at once, so afterwards the info line and the candidates are shown again.</summary>
        internal void ShowLearnedWords()
        {
            using var dlg = new LearnedWordsDialog(_backend);
            if (LearnedWordsShow != null) LearnedWordsShow(dlg); else dlg.ShowDialog(this);
            if (dlg.Removed > 0) { UpdateWPInfo(); PopulateCandidates(); }
        }

        private void ExportLearnedWords()
        {
            string basePath = BasePath;
            if (basePath == null) return;
            string overlay = _backend.OverlayPath(basePath);
            if (!_backend.FileExists(overlay)) return;
            using var dlg = new SaveFileDialog
            {
                Title = Lang.T("wp: Export learned words"), Filter = "Word database (*.wfq)|*.wfq|All files (*.*)|*.*",
                DefaultExt = "wfq", FileName = Path.GetFileName(overlay),
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try { File.Copy(overlay, dlg.FileName, overwrite: true); }
            catch (Exception ex) { TouchMessage.Info(this, Lang.T("wp: Word prediction"), $"{Lang.T("wp: Export failed")}\n{ex.Message}"); }
        }

        // ── Import of learned words ──────────────────────────────────

        /// <summary>For the tests: answers the confirmation / shows the message instead of a window.</summary>
        internal Func<string, string, bool> ImportConfirm;
        internal Action<string, string>     ImportNotice;

        private void ImportLearnedWords()
        {
            if (BasePath == null) return;
            using var dlg = new OpenFileDialog
            {
                Title = Lang.T("wp: Import learned words"), Filter = "Word database (*.wfq)|*.wfq|All files (*.*)|*.*",
                DefaultExt = "wfq", CheckFileExists = true,
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            ImportLearnedWordsFrom(dlg.FileName);
        }

        /// <summary>
        /// Merges the learned words of <paramref name="file"/> into those of the chosen database, after asking: counts are added together and
        /// nothing learned here is lost (the old file stays as .bak). A file that is not learned words, is unreadable, empty, or of another
        /// language changes nothing and says why.
        /// </summary>
        internal void ImportLearnedWordsFrom(string file)
        {
            string basePath = BasePath;
            if (basePath == null) return;
            string title = Lang.T("wp: Import learned words");
            string question = string.Format(Lang.T("wp: import confirm"), Path.GetFileName(file));
            bool yes = ImportConfirm != null ? ImportConfirm(title, question) : TouchMessage.Confirm(this, title, question);
            if (!yes) return;

            string language = _backend.Databases().FirstOrDefault(d => string.Equals(d.FilePath, basePath, StringComparison.OrdinalIgnoreCase))?.Language;
            var result = _backend.ImportLearned(basePath, language, file);
            if (!result.Ok)
            {
                string reason = result.Error switch
                {
                    "notOverlay"    => Lang.T("wp: import not valid"),
                    "empty"         => Lang.T("wp: import empty"),
                    "corrupt"       => Lang.T("wp: import corrupt"),
                    "missing"       => Lang.T("wp: import missing"),
                    "loading"       => Lang.T("wp: import loading"),
                    "targetCorrupt" => Lang.T("wp: import target corrupt"),
                    "language"      => string.Format(Lang.T("wp: import wrong language"), result.Detail, language ?? "?"),
                    _               => result.Detail ?? "",
                };
                ShowImportNotice(title, $"{Lang.T("wp: Import failed")}\n\n{reason}");
                return;
            }
            _backend.ReloadIfLoaded(basePath);            // the words count at once; the info line and the candidates follow when the load is done
            UpdateWPInfo(); PopulateCandidates();
            ShowImportNotice(title, string.Format(Lang.T("wp: Import done"), result.Words, result.Pairs, result.Candidates));
        }

        private void ShowImportNotice(string title, string text)
        {
            if (ImportNotice != null) ImportNotice(title, text); else TouchMessage.Info(this, title, text);
        }

        // ── Candidates ──────────────────────────────────────────────

        private void PopulateCandidates()
        {
            if (_lstWPCandidates == null) return;
            string previous = SelectedCandidateWord();
            _lstWPCandidates.Items.Clear();
            foreach (var (word, count) in _backend.Candidates()) _lstWPCandidates.Items.Add($"{word} ({count})");
            if (previous != null)
                for (int i = 0; i < _lstWPCandidates.Items.Count; i++)
                    if (_lstWPCandidates.Items[i].ToString().StartsWith(previous + " (", StringComparison.Ordinal)) { _lstWPCandidates.SelectedIndex = i; break; }
            UpdateCandidateState();
        }

        private void UpdateCandidateState()
        {
            if (_lstWPCandidates == null || _btnWPPromote == null) return;
            bool learning = _chkWPLearning != null && _chkWPLearning.Checked;
            bool selected = _lstWPCandidates.SelectedIndex >= 0;
            _lstWPCandidates.Enabled = learning;
            _lstWPCandidates.EmptyText = learning ? Lang.T("wp: no candidates") : Lang.T("wp: learning off hint");
            _btnWPPromote.Enabled = learning && selected;
            _btnWPReject.Enabled  = learning && selected;
        }

        private void UpdateImmediateHint() { if (_lblImmediateHint != null) _lblImmediateHint.Text = Lang.T("wp: immediate"); }

        private string SelectedCandidateWord()
        {
            if (_lstWPCandidates?.SelectedItem is not string s) return null;
            int i = s.LastIndexOf(" (", StringComparison.Ordinal);
            return i > 0 ? s.Substring(0, i) : s;
        }

        private void PromoteSelected() { string w = SelectedCandidateWord(); if (w == null) return; _backend.Promote(w); PopulateCandidates(); }
        private void RejectSelected()  { string w = SelectedCandidateWord(); if (w == null) return; _backend.Reject(w);  PopulateCandidates(); }

        // ── Language change while open ──────────────────────────────

        protected override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Text = Lang.T("Personal settings");
            if (_cmbToolbarTheme == null || _cmbOpacity == null || _lstWPCandidates == null) return;
            bool was = _loading; _loading = true;
            try
            {
                _cmbToolbarTheme.SetItems(ToolbarThemeItems(), Math.Max(0, _cmbToolbarTheme.SelectedIndex));
                _cmbCornerLabels.SetItems(CornerLabelItems(), Math.Max(0, _cmbCornerLabels.SelectedIndex));
                _cmbOpacity.SetItems(OpacityItems(), Math.Max(0, _cmbOpacity.SelectedIndex));
                _cmbOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
                NameOpacityStepper();
                _stpSlowKeys.AccessibleName = Lang.StripMnemonic(Lang.T("Slow keys")); _stpSlowKeys.AccessibleDescription = Lang.T("milliseconds");
                _stpDwell.AccessibleName = Lang.StripMnemonic(Lang.T("Dwell click"));  _stpDwell.AccessibleDescription = Lang.T("milliseconds");
                _lstWPCandidates.AccessibleName = Lang.StripMnemonic(Lang.T("wp: Candidates"));
                _chkTimingAnimation.AccessibleDescription = Lang.T("tip: Show timing animation");
            }
            finally { _loading = was; }
            SyncLanguageChooser();
            UpdateWPInfo(); UpdateCandidateState(); UpdateImmediateHint();
        }

        // ── Apply ───────────────────────────────────────────────────

        /// <summary>Fills the results and closes with OK. The person's settings are cloned and only the edited ones are overwritten.</summary>
        private bool Apply()
        {
            if (ShowFirstSectionWithError()) return false;

            var p = _source.Clone();
            p.AlwaysOnTop         = _chkAlwaysOnTop.Checked;
            p.HideTitlebar        = _chkHideTitlebar.Checked;
            p.CornerLabels        = _cmbCornerLabels.SelectedIndex switch { 1 => true, 2 => false, _ => null };
            if (_cmbOpacity.SelectedIndex != 1) p.Opacity = null;
            else if (_source.Opacity is not double own || KeyboardEditorForm.OpacityToStep(own) != (int)_stpOpacity.Value)     // an untouched value is kept as it is
                p.Opacity = KeyboardEditorForm.StepToOpacity((int)_stpOpacity.Value);
            p.StickyModifiers     = _chkStickyMods.Checked;
            p.HoldToEdit          = _chkHoldToEdit.Checked;
            p.SlowKeysMs          = CurrentTimingMode == TimingMode.SlowKeys ? (int)_stpSlowKeys.Value : 0;
            p.DwellMs             = CurrentTimingMode == TimingMode.Dwell ? (int)_stpDwell.Value : 0;
            p.ShowTimingAnimation = _chkTimingAnimation.Checked;     // kept while its check box is disabled
            p.WordLearningEnabled = _chkWPLearning.Checked;
            ResultPersonal = p;

            ResultScan = ResultScan.Clone();
            ResultScan.Enabled         = CurrentTimingMode == TimingMode.Scanning;
            ResultAppTheme             = ToolbarThemeOrder[Math.Clamp(_cmbToolbarTheme.SelectedIndex, 0, ToolbarThemeOrder.Length - 1)];
            ResultFrenchSpacingOn      = _chkFrenchSpacing.Enabled ? _chkFrenchSpacing.Checked : (bool?)null;
            ResultAutoTypography       = _chkAutoTypography.Checked;
            ResultSpaceAfterPrediction = _chkSpaceAfterPrediction.Checked;
            ResultStartWithWindows     = _chkStartWithWindows.Checked;

            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        /// <summary>For tests: Apply.</summary>
        internal bool ApplyForTest() => Apply();
    }
}