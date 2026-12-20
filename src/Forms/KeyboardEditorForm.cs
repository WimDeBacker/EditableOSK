// KeyboardEditorForm.cs — the Keyboard Editor rebuilt on the touch components (spec: keyboardeditor_spec.md).
//
// Same pattern as GroupEditorForm / KeyEditorForm: content-sized FluentDialogBase, a section bar with three sections
// (General, Accessibility, Word prediction), 44 px controls, table layout, no hand-positioned control, English and Dutch.
//
// What is different from the old dialog (see the inventory for the defects this fixes):
//   • Apply clones the source objects and overwrites only the fields it edits, so a field added to a model later is never reset.
//   • Save / Save As apply the edits first and set FileAction; the caller copies the results and then saves (the old dialog saved
//     the previous values). Load asks first and only refills the dialog when a file was really loaded.
//   • Language changes live and is restored on Cancel. "Remember typed words" only takes effect on Apply.
//   • Slow keys / Dwell click are a radio group (Off / Slow keys / Dwell click) instead of two exclusive check boxes.
//   • Controls that stand under each other share one width (OptionStack, ButtonRow).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    /// <summary>What the user asked the caller to do with the layout file after the dialog closed with OK.</summary>
    /// <summary>
    /// What the person asked for besides applying the edits: the window applies them, closes, and the keyboard does the rest. There is no
    /// Save: every change is saved at once (a ready-made or read-only keyboard becomes a copy in the person's folder); owner 2026-12-20.
    /// </summary>
    public enum KeyboardFileAction { None, SaveAs, Load, ExportText }

    /// <summary>
    /// The word-prediction data the dialog reads and changes. Every member defaults to the static <see cref="WordDatabase"/> /
    /// <see cref="LanguageRegistry"/>; tests replace them so no real database is needed.
    /// </summary>
    internal sealed class WordPredictionBackend
    {
        public Func<IReadOnlyList<(string Word, int Count)>> Candidates = () => WordDatabase.GetCandidates();
        public Func<string, bool> Promote = w => WordDatabase.PromoteCandidate(w);
        public Func<string, bool> Reject  = w => WordDatabase.RemoveCandidate(w);
        public Func<IReadOnlyList<(string Word, int Count, bool IsNew)>> LearnedWords = () => WordDatabase.GetLearnedWords();
        /// <summary>Forgets a learned word and writes the learned file at once (in the background).</summary>
        public Func<string, bool> Forget = w => { bool done = WordDatabase.ForgetWord(w); if (done) WordDatabase.SaveIfDirty(); return done; };
        public Func<IReadOnlyList<DatabaseInfo>> Databases = () => new LanguageRegistry(AppDomain.CurrentDomain.BaseDirectory).All;
        public Func<bool>   IsLoaded       = () => WordDatabase.IsLoaded;
        public Func<string> LoadedLanguage = () => WordDatabase.Language;
        public Func<int>    WordCount      = () => WordDatabase.WordCount;
        public Func<string, string> OverlayPath = p => WordDatabase.GetOverlayPath(p);
        public Func<string, bool>   FileExists  = p => File.Exists(p);
        public Func<bool>           IsLoading   = () => WordDatabase.IsLoading;
        /// <summary>Adds the learned words of a file to those of the database (base file, its language, the file to import).</summary>
        public Func<string, string, string, WordDatabase.LearnedImportResult> ImportLearned = (basePath, language, file) => WordDatabase.MergeLearned(basePath, language, file);
        /// <summary>Loads the database again when it is the one in memory, so the imported words count at once (in the background: it can be large).</summary>
        public Action<string> ReloadIfLoaded = basePath => { if (WordDatabase.IsLoadedFor(basePath)) System.Threading.Tasks.Task.Run(() => WordDatabase.Load(basePath)); };
    }

    /// <summary>
    /// A modal dialog for the settings of the whole keyboard: language, window, layout file, accessibility, word prediction.
    /// On OK the edited copies are in <see cref="ResultTheme"/>, <see cref="ResultWindow"/>, <see cref="ResultMeta"/> and
    /// <see cref="ResultGroups"/>, and <see cref="FileAction"/> says whether the caller should save the layout file next.
    /// </summary>
    public class KeyboardEditorForm : FluentDialogBase
    {
        // ── Results ──────────────────────────────────────────────────
        public VisualTheme ResultTheme  { get; private set; }
        public WindowState ResultWindow { get; private set; }
        public LayoutMeta  ResultMeta   { get; private set; }
        public List<KeyGroup> ResultGroups { get; private set; }

        /// <summary>The scan settings (the user's own, not the layout's): what they were when the dialog opened, or what the scanning dialog changed.</summary>
        internal ScanSettings ResultScan { get; private set; } = UserSettings.Scan.Clone();

        /// <summary>The French spacing box (the person's own setting, not the layout's): on or off for a French keyboard; null when the keyboard is not French.</summary>
        internal bool? ResultFrenchSpacingOn { get; private set; }

        /// <summary>The two typing switches (also the person's own, not the layout's): automatic capitals, spaces and language rules; a space after a chosen suggestion.</summary>
        internal ToolbarTheme ResultAppTheme     { get; private set; } = UserSettings.Theme;
        internal bool ResultAutoTypography       { get; private set; } = UserSettings.AutoTypography;
        internal bool ResultSpaceAfterPrediction { get; private set; } = UserSettings.SpaceAfterPrediction;

        /// <summary>"Start with Windows" (General): a setting of this Windows user, held by Windows itself (see <see cref="StartWithWindows"/>).</summary>
        internal bool ResultStartWithWindows     { get; private set; } = StartWithWindows.IsOn;

        /// <summary>Set when Save or Save As closed the dialog: the caller copies the results and then saves the layout file.</summary>
        public KeyboardFileAction FileAction { get; private set; } = KeyboardFileAction.None;

        /// <summary>
        /// Set when the person pressed Reset (Info): the dialog closed without applying anything, and the caller asks the real question
        /// (<see cref="ResetDialog"/>) and does the reset.
        /// </summary>
        public bool ResetRequested { get; private set; }

        /// <summary>Two columns (word prediction) and the widest label need a little more than the default.</summary>
        protected override int ContentMaxWidth => 920;

        // ── Source objects: Apply clones these and overwrites what the dialog edits ──
        private VisualTheme _sourceTheme;
        private WindowState _sourceWindow;
        private LayoutMeta  _sourceMeta;
        private List<KeyGroup> _groups;

        private readonly WordPredictionBackend _backend;

        // ── Controls: General ────────────────────────────────────────
        private TouchChoiceButton _cmbLanguage, _cmbToolbarTheme;
        private TouchChoiceButton _cmbKeyboardLanguage;                        // the language of the keyboard (LayoutMeta.Language), not of the screens
        private readonly List<string> _keyboardLanguages = new List<string>();  // language tags of its rows
        private TouchStepper      _stpOpacity;
        private ColorChip         _chipBackground;
        private TouchCheckBox     _chkAlwaysOnTop, _chkHideTitlebar, _chkFrenchSpacing, _chkAutoTypography, _chkSpaceAfterPrediction, _chkStartWithWindows;
        private FluentButton      _btnSaveAsFile, _btnLoadFile, _btnExportText, _btnReset;

        // ── Controls: Accessibility ──────────────────────────────────
        private TouchCheckBox    _chkStickyMods, _chkHoldToEdit, _chkTimingAnimation, _chkCornerLabels;
        private TouchRadioButton _optTimingOff, _optSlowKeys, _optDwell;
        private TouchStepper     _stpSlowKeys, _stpDwell;
        private FluentButton     _btnScanning;
        private TouchRadioButton _optScanning;

        // ── Controls: Word prediction ────────────────────────────────
        private TouchCheckBox     _chkWPLearning;
        private TouchChoiceButton _cmbWPDatabase;
        private Label             _lblWPInfo, _lblExportHint, _lblImmediateHint;
        private FluentButton      _btnWPExport, _btnWPImport, _btnWPLearned, _btnWPPromote, _btnWPReject;
        private TouchList         _lstWPCandidates;
        private Panel             _candidateFrame;

        private FluentButton _btnApply, _btnCancel;

        // ── State that is not a control ──────────────────────────────
        private bool   _loading;                 // set only while the code fills controls (read by change handlers, never by Apply)
        private string _languageOnOpen = "";     // restored when the dialog is cancelled
        private readonly List<string> _languageCodes = new List<string>();
        private readonly List<string> _databaseFiles = new List<string>();     // file name per chooser row; "" = automatic
        private readonly Action _onWordDbLoaded;
        private bool _released;

        // The enum values in the order of the chooser rows (explicit: no index = enum coupling).
        private static readonly ToolbarTheme[] ToolbarThemeOrder = { ToolbarTheme.Dark, ToolbarTheme.Light, ToolbarTheme.System };

        // ── Construction ─────────────────────────────────────────────

        public KeyboardEditorForm(VisualTheme theme, WindowState window, LayoutMeta meta, Form owner, List<KeyGroup> groups = null)
            : this(theme, window, meta, owner, groups, new WordPredictionBackend()) { }

        internal KeyboardEditorForm(VisualTheme theme, WindowState window, LayoutMeta meta, Form owner,
                                     List<KeyGroup> groups, WordPredictionBackend backend)
        {
            _sourceTheme = theme; _sourceWindow = window; _sourceMeta = meta;
            _groups      = groups?.Select(g => g.Clone()).ToList() ?? new List<KeyGroup>();
            _backend = backend ?? new WordPredictionBackend();

            ResultTheme = theme.Clone(); ResultWindow = window.Clone(); ResultMeta = meta.Clone(); ResultGroups = _groups;
            _languageOnOpen = Lang.CurrentCode;

            Text = Lang.T("Edit Keyboard");
            BuildUI();
            PopulateFields(_sourceTheme, _sourceWindow, _sourceMeta);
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
            BuildLanguage(AddSection(() => Lang.T("tab: Language")));
            BuildDisplay(AddSection(() => Lang.T("tab: Display")));
            BuildAccessibility(AddSection(() => Lang.T("Accessibility")));
            BuildWordPrediction(AddSection(() => Lang.T("wp: Word prediction")));
            BuildInfo(AddSection(() => Lang.T("Info")));
        }

        // ── Section 4: Style ────────────────────────────────────────

        private TouchChoiceButton _cmbStyle;     // row 0: keep the current style; then the standard styles of the wizard
        private StylePreview      _stylePreview;

        /// <summary>
        /// Changes the whole look of the keyboard to one of the standard styles (the ones of the New Keyboard wizard): the colours of the
        /// keyboard, its background and its groups. Applied with Apply; keys with a colour of their own keep it.
        /// </summary>
        private void BuildStyle(TableLayoutPanel t)
        {
            _cmbStyle = new TouchChoiceButton { RowHeight = 44 };
            _cmbStyle.SelectedIndexChanged += (s, e) => UpdateStylePreview();
            SetTip(_cmbStyle, () => Lang.T("tip: Style") + " " + Lang.T("style: hint"));      // the explanation is a tooltip: the section must fit 1366 x 768
            FillStyleChooser(0);
            AddRow(t, () => Lang.T("Style"), _cmbStyle);

            _stylePreview = new StylePreview { Dock = DockStyle.Fill, Margin = new Padding(0, Touch.Gap, 0, Touch.Gap) };
            AddWideRow(t, _stylePreview);
            UpdateStylePreview();
        }

        /// <summary>Fills the style chooser (the names follow the language of the screens) and selects row <paramref name="selected"/>.</summary>
        private void FillStyleChooser(int selected)
        {
            var items = new List<TouchChoice> { new TouchChoice { Text = Lang.T("style: keep current") } };
            items.AddRange(NewKeyboardWizard.Presets.Select(p => new TouchChoice { Text = Lang.T("wiz: theme " + p.Id) }));
            _cmbStyle.SetItems(items, Math.Clamp(selected, 0, items.Count - 1));
        }

        /// <summary>Shows the chosen style, or the keyboard's own when "keep" is chosen.</summary>
        private void UpdateStylePreview()
        {
            if (_stylePreview == null || _cmbStyle == null) return;
            int i = _cmbStyle.SelectedIndex;
            if (i > 0 && i <= NewKeyboardWizard.Presets.Length) _stylePreview.ShowPreset(NewKeyboardWizard.Presets[i - 1], _cmbStyle.SelectedItem?.Text ?? "");
            else _stylePreview.ShowCurrent(_sourceTheme, _groups, Lang.T("style: keep current"));
        }

        // ── Section: Information — the title and the description ─────

        /// <summary>
        /// The title and the description of the keyboard in the keyboard's language (the layout picker shows them). The texts in other
        /// languages the file has are kept as they are.
        /// </summary>
        private void BuildInfo(TableLayoutPanel t)
        {
            _txtTitle = new TouchTextBox { AccessibleName = Lang.StripMnemonic(Lang.T("Title")), MaxLength = 80 };
            _txtDescription = new TouchTextBox { AccessibleName = Lang.StripMnemonic(Lang.T("Description")), MaxLength = 300 };
            SetTip(_txtTitle, () => Lang.T("tip: Keyboard title"));
            SetTip(_txtDescription, () => Lang.T("tip: Keyboard description"));
            AddRow(t, () => Lang.T("Title"), _txtTitle);
            AddRow(t, () => Lang.T("Description"), _txtDescription);
            var hint = Wrap(new Label
            {
                AutoSize = true, UseMnemonic = false, Font = Fluent.FontHint, BackColor = Color.Transparent, ForeColor = Fluent.TextPrimary,
                MaximumSize = new Size(Touch.LabelMaxWidth * 3 / 2 + 60, 0), Margin = new Padding(0, 4, 0, 4),
            });
            hint.Text = Lang.T("info: language hint");
            _transTexts.Add((hint, () => Lang.T("info: language hint")));
            AddWideRow(t, hint, fill: false);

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

        // ── Section 1: General ──────────────────────────────────────

        private void BuildGeneral(TableLayoutPanel t)
        {
            // Language: live (the dialog and the app translate at once); restored on Cancel.
            // 280 wide when there is room, narrower when there is not (a long label next to it on a narrow window).
            _cmbLanguage = new TouchChoiceButton { RowHeight = 44, AutoSize = false, Size = new Size(280, Touch.Target), MinimumSize = new Size(Touch.InputMinWidth * 2 / 3, Touch.Target), MaximumSize = new Size(280, Touch.Target) };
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
            _cmbToolbarTheme = new TouchChoiceButton { RowHeight = 44, AutoSize = false, Size = new Size(280, Touch.Target), MinimumSize = new Size(Touch.InputMinWidth * 2 / 3, Touch.Target), MaximumSize = new Size(280, Touch.Target) };
            _cmbToolbarTheme.SetItems(ToolbarThemeItems(), 0);
            SetTip(_cmbToolbarTheme, () => Lang.T("tip: Theme"));
            AddRow(t, () => Lang.T("Theme"), _cmbToolbarTheme, fill: false);
            _cmbToolbarTheme.Anchor = AnchorStyles.Left | AnchorStyles.Right;   // same width as the language chooser at every window width

            // Also the person's: a setting of Windows for this user, not part of a keyboard file.
            _chkStartWithWindows = NewCheck(() => Lang.T("Start with Windows"));
            SetTip(_chkStartWithWindows, () => Lang.T("tip: Start with Windows"));
            AddWideRow(t, OptionStack(_chkStartWithWindows), fill: false);

            AddLayoutFileRows(t);
        }

        // ── Section: Language — what has to do with typing (not the language of the screens) ──

        private void BuildLanguage(TableLayoutPanel t)
        {
            // The language of the keyboard itself (not of the screens): it belongs to the layout and chooses the word prediction.
            _cmbKeyboardLanguage = new TouchChoiceButton { RowHeight = 44, AutoSize = false, Size = new Size(280, Touch.Target), MinimumSize = new Size(Touch.InputMinWidth * 2 / 3, Touch.Target), MaximumSize = new Size(280, Touch.Target) };
            _cmbKeyboardLanguage.SelectedIndexChanged += (s, e) =>
            {
                if (_loading) return;
                UpdateDatabaseWarning(); UpdateWPInfo(); UpdateExportState();      // the automatic word database follows the language
                SwitchInfoLanguage();                                              // the title and description shown are those in this language
                UpdateFrenchSpacing();                                             // only a French keyboard has it
            };
            SetTip(_cmbKeyboardLanguage, () => Lang.T("tip: Keyboard language"));
            AddRow(t, () => Lang.T("Keyboard language"), _cmbKeyboardLanguage, fill: false);
            _cmbKeyboardLanguage.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            // French typography (todo 5.7.5): a (no-break) space before ; : ! ? and inside « ». The person's own choice, kept apart from the layout.
            _chkFrenchSpacing = NewCheck(() => Lang.T("French spaces"));
            SetTip(_chkFrenchSpacing, () => Lang.T("tip: French spaces"));
            // Automatic capitals and spaces: the person's choice, for those who find them confusing. The French spaces are one of its rules.
            _chkAutoTypography = NewCheck(() => Lang.T("Automatic capitals and spaces"));
            SetTip(_chkAutoTypography, () => Lang.T("tip: Automatic capitals and spaces"));
            _chkAutoTypography.CheckedChanged += (s, e) =>
                _chkFrenchSpacing.Enabled = LanguageRules.For(SelectedKeyboardLanguage ?? "").Language == "fr" && _chkAutoTypography.Checked;     // a choice made meanwhile is kept
            AddWideRow(t, OptionStack(_chkAutoTypography, _chkFrenchSpacing), fill: false);
        }

        // ── Section: Display — how the keyboard looks ───────────────

        private void BuildDisplay(TableLayoutPanel t)
        {
            BuildAppearance(t);
            // The style in a table of its own: its label column is only as wide as "Style" (not as the longest label above), so the chooser
            // keeps its room on a narrow window with large text.
            var style = NewTable();
            style.Padding = Padding.Empty;
            style.Dock = DockStyle.None; style.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            BuildStyle(style);
            AddWideRow(t, style);
        }

        private void BuildAppearance(TableLayoutPanel t)
        {
            // Transparency: 0 = opaque … 80 = nearly transparent (a stepper: a slider thumb is not a 44 px target).
            _stpOpacity = new TouchStepper { Minimum = 0, Maximum = 80, Increment = 5, Margin = new Padding(0, 0, Touch.Gap, 0) };
            _stpOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
            _stpOpacity.AccessibleDescription = Lang.T("tip: Opacity");
            _stpOpacity.ValueBox.AccessibleDescription = _stpOpacity.AccessibleDescription;
            SetTip(_stpOpacity.ValueBox, () => Lang.T("tip: Opacity"));
            var percent = new Label { Text = "%", AutoSize = true, Anchor = AnchorStyles.Left, UseMnemonic = false, Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent };
            AddRow(t, () => "&" + Lang.T("Opacity"), InlineRow(_stpOpacity, percent), fill: false);

            _chipBackground = new ColorChip(Lang.T("Background"), Color.Black);
            _transTexts.Add((_chipBackground, () => Lang.T("Background")));
            SetTip(_chipBackground, () => Lang.T("tip: Background"));
            _chkHideTitlebar = NewCheck(() => Lang.T("Hide title bar"));
            SetTip(_chkHideTitlebar, () => Lang.T("tip: Hide title bar"));
            _chkCornerLabels = NewCheck(() => Lang.T("Show Shift and AltGr labels"));
            SetTip(_chkCornerLabels, () => Lang.T("tip: Show Shift and AltGr labels"));
            _chkAlwaysOnTop = NewCheck(() => Lang.T("Always on top"));
            SetTip(_chkAlwaysOnTop, () => Lang.T("tip: Always on top"));
            AddWideRow(t, OptionStack(_chipBackground, _chkAlwaysOnTop, _chkHideTitlebar, _chkCornerLabels), fill: false);
        }

        private void AddLayoutFileRows(TableLayoutPanel t)
        {
            AddWideRow(t, Heading(() => Lang.T("Layout file")), fill: false);

            // All three apply the edits and close; the keyboard then asks where to save, opens Open a keyboard, or asks where to put the text.
            // So Load loses nothing and needs no question. No Save (every change is saved at once), no Open my folder (Open a keyboard lists
            // the folder) and no button for the settings folder: owner's decisions 2026-12-20, todo 11.9 / 11.10. One common width.
            _btnSaveAsFile = MakeTouchButton(() => Lang.T("Save As…"));
            _btnLoadFile   = MakeTouchButton(() => "&" + Lang.T("Load…"));
            SetTip(_btnSaveAsFile, () => Lang.T("tip: Save settings as"));
            SetTip(_btnLoadFile,   () => Lang.T("tip: Load keyboard"));
            _btnSaveAsFile.Click += (s, e) => ApplyWith(KeyboardFileAction.SaveAs);
            _btnLoadFile.Click   += (s, e) => ApplyWith(KeyboardFileAction.Load);
            // The keyboard as plain text (the notation of the wizard's paste box): the edits are applied, then the caller asks where to put it.
            _btnExportText = MakeTouchButton(() => Lang.T("Export as text…"));
            SetTip(_btnExportText, () => Lang.T("tip: Export as text"));
            _btnExportText.Click += (s, e) => ApplyWith(KeyboardFileAction.ExportText);
            AddWideRow(t, ReflowRows.Buttons(new Control[] { _btnLoadFile, _btnSaveAsFile, _btnExportText }, 3, 1), fill: false);
        }

        private IEnumerable<TouchChoice> ToolbarThemeItems()
        {
            yield return new TouchChoice { Text = Lang.T("Dark") };
            yield return new TouchChoice { Text = Lang.T("Light") };
            yield return new TouchChoice { Text = Lang.T("System default") };
        }

        // ── Section 2: Accessibility ────────────────────────────────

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

        // ── Section 3: Word prediction ──────────────────────────────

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
            AddWideRow(t, _chkWPLearning);                       // fills the column: same right edge as the chooser and Export

            // The space after a chosen suggestion: the person's own choice, apart from the automatic capitals and spaces under General.
            _chkSpaceAfterPrediction = NewCheck(() => Lang.T("wp: Space after a word"));
            SetTip(_chkSpaceAfterPrediction, () => Lang.T("wp: tip space after word"));
            AddWideRow(t, _chkSpaceAfterPrediction);

            _cmbWPDatabase = new TouchChoiceButton { RowHeight = 44 };
            SetTip(_cmbWPDatabase, () => Lang.T("wp: tip database"));
            _err.SetIconPadding(_cmbWPDatabase, -54); _fontWarn.SetIconPadding(_cmbWPDatabase, -54);
            _cmbWPDatabase.SelectedIndexChanged += (s, e) => { if (!_loading) { UpdateDatabaseWarning(); UpdateWPInfo(); } };
            _cmbWPDatabase.AccessibleName = Lang.StripMnemonic(Lang.T("wp: Database"));
            // The label sits above the chooser (not beside it): a long translation or a long file name then gets the whole column.
            var dbLabel = new AccelLabel { Text = Lang.T("wp: Database"), AutoSize = true, Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 0) };
            _transLabels.Add((dbLabel, () => Lang.T("wp: Database")));
            dbLabel.SetTargets(_cmbWPDatabase);
            AddWideRow(t, dbLabel, fill: false);
            AddWideRow(t, _cmbWPDatabase);

            _lblWPInfo = HintLabel(2);
            AddWideRow(t, _lblWPInfo, fill: false);
            _lblExportHint = HintLabel(1);
            AddWideRow(t, _lblExportHint, fill: false);

            _btnWPExport = MakeTouchButton(() => Lang.T("wp: Export…"));
            SetTip(_btnWPExport, () => Lang.T("wp: tip export"));
            _btnWPExport.Click += (s, e) => ExportLearnedWords();
            AddWideRow(t, _btnWPExport);

            _btnWPImport = MakeTouchButton(() => Lang.T("wp: Import…"));
            SetTip(_btnWPImport, () => Lang.T("wp: tip import"));
            _btnWPImport.Click += (s, e) => ImportLearnedWords();
            AddWideRow(t, _btnWPImport);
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

            // The words learned so far, to remove one that gets in the way. A window of its own: this tab has no room for a second list.
            // In this column, not under Import: the settings column is the taller one, and +40 % text must still fit a 1366 x 768 screen.
            _btnWPLearned = MakeTouchButton(() => Lang.T("wp: Learned words…"));
            SetTip(_btnWPLearned, () => Lang.T("wp: tip learned words"));
            _btnWPLearned.Click += (s, e) => ShowLearnedWords();
            AddWideRow(t, _btnWPLearned);
            return t;
        }

        /// <summary>A hint line that is always there (empty when there is nothing to say), with its height reserved, so the window is measured with it.</summary>
        private Label HintLabel(int lines) => Wrap(new Label
        {
            AutoSize = true, UseMnemonic = false, Font = Fluent.FontHint, BackColor = Color.Transparent, ForeColor = Fluent.TextPrimary,
            MaximumSize = new Size(Touch.LabelMaxWidth * 3 / 2 + 60, 0), MinimumSize = new Size(0, Fluent.FontHint.Height * lines + 4),
            Margin = new Padding(0, 4, 0, 4),
        });

        // ── Filling the controls ────────────────────────────────────

        /// <summary>
        /// Shows a set of values in every control. Called once after construction and again after Load. Nothing in here changes the
        /// values: they are shown as they are (a stepper widens its range to hold a loaded value outside the usual one).
        /// </summary>
        private void PopulateFields(VisualTheme t, WindowState ws, LayoutMeta m)
        {
            _loading = true;
            try
            {
                SyncLanguageChooser();
                FillKeyboardLanguages(m.Language);
                _titles = new Dictionary<string, string>(m.Titles, StringComparer.OrdinalIgnoreCase);
                _descriptions = new Dictionary<string, string>(m.Descriptions, StringComparer.OrdinalIgnoreCase);
                _infoLang = SelectedKeyboardLanguage;
                _txtTitle.Text = _titles.TryGetValue(_infoLang ?? "", out var ti) ? ti : "";
                _txtDescription.Text = _descriptions.TryGetValue(_infoLang ?? "", out var de) ? de : "";
                if (_cmbStyle != null) { FillStyleChooser(0); UpdateStylePreview(); }   // a loaded file starts at "keep the current style"
                _cmbToolbarTheme.SetItems(ToolbarThemeItems(), Math.Max(0, Array.IndexOf(ToolbarThemeOrder, UserSettings.Theme)));

                _stpOpacity.Value = OpacityToStep(t.Opacity);
                _chipBackground.SetOwn(t.BackgroundColor);
                _chkAlwaysOnTop.Checked  = ws.AlwaysOnTop;
                _chkHideTitlebar.Checked = ws.HideTitlebar;

                _chkStickyMods.Checked = m.StickyModifiers;
                _chkHoldToEdit.Checked = m.HoldToEdit;
                WidenStepper(_stpSlowKeys, 100, 3000, m.SlowKeysMs);
                WidenStepper(_stpDwell, 100, 5000, m.DwellMs);
                if (ResultScan.Enabled)    _optScanning.Checked = true;                                          // scanning wins: it switches the others off
                else if (m.SlowKeysMs > 0) { _stpSlowKeys.Value = m.SlowKeysMs; _optSlowKeys.Checked = true; }   // both above 0: Slow keys (the first option)
                else if (m.DwellMs > 0)    { _stpDwell.Value = m.DwellMs;       _optDwell.Checked = true; }
                else                       _optTimingOff.Checked = true;
                _chkTimingAnimation.Checked = m.ShowTimingAnimation;
                _chkCornerLabels.Checked    = m.ShowCornerLabels;
                OnTimingModeChanged();

                _chkWPLearning.Checked = m.WordLearningEnabled;
                _chkAutoTypography.Checked       = UserSettings.AutoTypography;         // the person's own, not part of a layout file
                _chkSpaceAfterPrediction.Checked = UserSettings.SpaceAfterPrediction;
                _chkStartWithWindows.Checked     = StartWithWindows.IsOn;
                FillDatabaseChooser(m.WordDatabase);
            }
            finally { _loading = false; }
            UpdateFrenchSpacing();
            UpdateDatabaseWarning();
            UpdateWPInfo();
            PopulateCandidates();
            UpdateImmediateHint();
        }

        /// <summary>The French spacing box: on a French keyboard it shows what is in use (the person's choice, else the region's); otherwise it is off and disabled.</summary>
        private void UpdateFrenchSpacing()
        {
            if (_chkFrenchSpacing == null) return;
            string tag = SelectedKeyboardLanguage ?? "";
            bool french = LanguageRules.For(tag).Language == "fr";
            _chkFrenchSpacing.Checked = french && UserSettings.FrenchSpacingFor(tag) != FrenchSpacing.Off;
            _chkFrenchSpacing.Enabled = french && _chkAutoTypography.Checked;      // one of the automatic rules: unavailable while they are off
        }

        private static int OpacityToStep(double opacity) =>
            Math.Clamp((int)Math.Round((1.0 - Math.Clamp(opacity, 0.2, 1.0)) * 100), 0, 80);

        private static void WidenStepper(TouchStepper st, int min, int max, int loaded)
        {
            // A loaded value outside the usual range is shown as it is (and stored as it is): the range grows to hold it.
            st.Minimum = loaded > 0 ? Math.Min(min, loaded) : min;
            st.Maximum = Math.Max(max, loaded);
        }

        /// <summary>
        /// Fills the chooser of the keyboard's language: the languages of the installed word databases, those the program is translated
        /// into, and <paramref name="current"/> (a tag the layout has that is in neither list stays selectable and is never dropped).
        /// </summary>
        private void FillKeyboardLanguages(string current)
        {
            var codes = new List<string>();
            void Add(string c) { if (!string.IsNullOrWhiteSpace(c) && !codes.Contains(c, StringComparer.OrdinalIgnoreCase)) codes.Add(c); }
            foreach (var d in _backend.Databases()) Add(d.Language);
            foreach (var (code, _) in Lang.GetAvailable()) Add(code);
            Add(current);
            _keyboardLanguages.Clear();
            _keyboardLanguages.AddRange(codes);
            int sel = Math.Max(0, _keyboardLanguages.FindIndex(c => string.Equals(c, current, StringComparison.OrdinalIgnoreCase)));
            _cmbKeyboardLanguage.SetItems(_keyboardLanguages.Select(c => new TouchChoice { Text = c.Contains('-') ? c : FirstRunDialog.LanguageName(c) }), sel);
        }

        private TouchTextBox _txtTitle, _txtDescription;
        private Dictionary<string, string> _titles = new(StringComparer.OrdinalIgnoreCase), _descriptions = new(StringComparer.OrdinalIgnoreCase);
        private string _infoLang = "";                    // the language the two text boxes are the title and description in

        /// <summary>Keeps what is typed under the language it was typed in; an empty text removes that language's entry.</summary>
        private void StoreInfoTexts()
        {
            if (string.IsNullOrWhiteSpace(_infoLang)) return;
            void Put(Dictionary<string, string> d, string text) { if (text.Trim().Length > 0) d[_infoLang] = text.Trim(); else d.Remove(_infoLang); }
            Put(_titles, _txtTitle.Text); Put(_descriptions, _txtDescription.Text);
        }

        /// <summary>The keyboard's language was changed: the text boxes show the title and description in the new language.</summary>
        private void SwitchInfoLanguage()
        {
            StoreInfoTexts();
            _infoLang = SelectedKeyboardLanguage;
            _txtTitle.Text = _titles.TryGetValue(_infoLang ?? "", out var ti) ? ti : "";
            _txtDescription.Text = _descriptions.TryGetValue(_infoLang ?? "", out var de) ? de : "";
        }

        /// <summary>The language tag chosen for the keyboard; the one the layout had when nothing can be chosen.</summary>
        private string SelectedKeyboardLanguage =>
            _cmbKeyboardLanguage != null && _cmbKeyboardLanguage.SelectedIndex >= 0 && _cmbKeyboardLanguage.SelectedIndex < _keyboardLanguages.Count
                ? _keyboardLanguages[_cmbKeyboardLanguage.SelectedIndex] : _sourceMeta.Language;

        private void SyncLanguageChooser()
        {
            int i = _languageCodes.IndexOf(Lang.CurrentCode);
            _cmbLanguage.SelectSilently(i >= 0 ? i : (_languageCodes.Count > 0 ? 0 : -1));
        }

        // ── Database chooser, info line, export ─────────────────────

        private void FillDatabaseChooser(string storedName)
        {
            var infos = _backend.Databases();
            var items = new List<TouchChoice> { new TouchChoice { Text = Lang.T("wp: Auto") } };
            _databaseFiles.Clear();
            _databaseFiles.Add("");
            foreach (var db in infos)
            {
                items.Add(new TouchChoice { Text = $"[{(string.IsNullOrEmpty(db.Language) ? "?" : db.Language.ToUpper())}]  {db.DisplayName}" });
                _databaseFiles.Add(Path.GetFileName(db.FilePath));
            }
            int select = 0;
            if (!string.IsNullOrEmpty(storedName))
            {
                select = _databaseFiles.FindIndex(f => string.Equals(f, storedName, StringComparison.OrdinalIgnoreCase));
                if (select < 0)
                {
                    // A stored name that is not found stays selected as an extra row (never rewritten silently).
                    items.Insert(1, new TouchChoice { Text = $"{Lang.T("wp: (not found)")}  {storedName}" });
                    _databaseFiles.Insert(1, storedName);
                    select = 1;
                }
            }
            _cmbWPDatabase.SetItems(items, select);
        }

        private string SelectedDatabaseFile =>
            _cmbWPDatabase.SelectedIndex >= 0 && _cmbWPDatabase.SelectedIndex < _databaseFiles.Count ? _databaseFiles[_cmbWPDatabase.SelectedIndex] : "";

        private bool SelectedDatabaseMissing
        {
            get
            {
                string f = SelectedDatabaseFile;
                return !string.IsNullOrEmpty(f) && !_backend.Databases().Any(d => string.Equals(Path.GetFileName(d.FilePath), f, StringComparison.OrdinalIgnoreCase));
            }
        }

        private void UpdateDatabaseWarning()
        {
            string f = SelectedDatabaseFile;
            _fontWarn.SetError(_cmbWPDatabase, SelectedDatabaseMissing ? string.Format(Lang.T("warn: database not found"), f) : "");
        }

        private static string LangOrUnknown(string lang) => string.IsNullOrEmpty(lang) ? "?" : lang.ToUpper();

        private void UpdateWPInfo()
        {
            if (_lblWPInfo == null) return;
            string kind = _chkWPLearning.Checked ? Lang.T("wp: learning on") : Lang.T("wp: learning off");
            string file = SelectedDatabaseFile;
            if (string.IsNullOrEmpty(file))
            {
                _lblWPInfo.Text = _backend.IsLoaded()
                    ? $"{LangOrUnknown(_backend.LoadedLanguage())}  ·  {_backend.WordCount():N0} {Lang.T("wp: words")}  ·  {kind}"
                    : Lang.T("wp: No database loaded");
            }
            else
            {
                var db = _backend.Databases().FirstOrDefault(d => string.Equals(Path.GetFileName(d.FilePath), file, StringComparison.OrdinalIgnoreCase));
                _lblWPInfo.Text = db != null ? $"{LangOrUnknown(db.Language)}  ·  {kind}" : kind;
            }
            _cmbWPDatabase.AccessibleDescription = _lblWPInfo.Text;
            UpdateExportState();
        }

        /// <summary>Full path of the base database the chooser resolves to: the chosen file, or for "(auto)" the one for the current language.</summary>
        private string SelectedOrAutoBasePath()
        {
            var all = _backend.Databases();
            string file = SelectedDatabaseFile;
            if (!string.IsNullOrEmpty(file))
                return all.FirstOrDefault(d => string.Equals(Path.GetFileName(d.FilePath), file, StringComparison.OrdinalIgnoreCase))?.FilePath;
            string tag = SelectedKeyboardLanguage;
            string lang = (tag ?? "").Split('-', '_')[0];
            var match = !string.IsNullOrEmpty(tag)
                ? all.FirstOrDefault(d => string.Equals(d.Language, tag, StringComparison.OrdinalIgnoreCase))
                  ?? all.FirstOrDefault(d => string.Equals(d.Language, lang, StringComparison.OrdinalIgnoreCase)) : null;
            return (match ?? all.FirstOrDefault())?.FilePath;
        }

        /// <summary>Export is only possible once something has been learned: the overlay file of the chosen database exists.</summary>
        private void UpdateExportState()
        {
            if (_btnWPExport == null) return;
            string basePath = SelectedOrAutoBasePath();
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
            string basePath = SelectedOrAutoBasePath();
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
            if (SelectedOrAutoBasePath() == null) return;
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
            string basePath = SelectedOrAutoBasePath();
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
            Text = Lang.T("Edit Keyboard");
            if (_cmbToolbarTheme == null) return;
            bool was = _loading; _loading = true;
            try
            {
                _cmbToolbarTheme.SetItems(ToolbarThemeItems(), Math.Max(0, _cmbToolbarTheme.SelectedIndex));
                if (_cmbWPDatabase != null && _cmbWPDatabase.Items.Count > 0)
                {
                    _cmbWPDatabase.Items[0].Text = Lang.T("wp: Auto");
                    RelabelMissingDatabaseRow();
                    _cmbWPDatabase.ShowSelection();
                }
                _stpOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
                _cmbWPDatabase.AccessibleName = Lang.StripMnemonic(Lang.T("wp: Database"));
                _stpSlowKeys.AccessibleName = Lang.StripMnemonic(Lang.T("Slow keys")); _stpSlowKeys.AccessibleDescription = Lang.T("milliseconds");
                _stpDwell.AccessibleName = Lang.StripMnemonic(Lang.T("Dwell click"));  _stpDwell.AccessibleDescription = Lang.T("milliseconds");
                _lstWPCandidates.AccessibleName = Lang.StripMnemonic(Lang.T("wp: Candidates"));
                _chkTimingAnimation.AccessibleDescription = Lang.T("tip: Show timing animation");
            }
            finally { _loading = was; }
            SyncLanguageChooser();
            FillStyleChooser(_cmbStyle.SelectedIndex);                  // the names of the styles follow the language of the screens
            UpdateStylePreview();
            UpdateDatabaseWarning(); UpdateWPInfo(); UpdateCandidateState(); UpdateImmediateHint();
        }

        private void RelabelMissingDatabaseRow()
        {
            string stored = SelectedDatabaseFile;
            if (!SelectedDatabaseMissing) return;
            _cmbWPDatabase.Items[_cmbWPDatabase.SelectedIndex].Text = $"{Lang.T("wp: (not found)")}  {stored}";
        }

        // ── Apply, Save, Load ───────────────────────────────────────

        /// <summary>
        /// Builds the results and closes with OK. The source objects are cloned and only the edited fields are overwritten, so a
        /// field the dialog does not edit (language, last file, gear position, window size, key style) and any field added to a
        /// model later is never reset. <paramref name="action"/> says whether the caller should save the layout file next.
        /// </summary>
        private bool Apply() => ApplyWith(KeyboardFileAction.None);

        private bool ApplyWith(KeyboardFileAction action)
        {
            if (ShowFirstSectionWithError()) return false;

            ResultTheme = _sourceTheme.Clone();
            int srcStep = OpacityToStep(_sourceTheme.Opacity);
            if ((int)_stpOpacity.Value != srcStep)                         // an untouched value is kept as it is (0.755 stays 0.755)
                ResultTheme.Opacity = Math.Clamp((100 - (int)_stpOpacity.Value) / 100.0, 0.2, 1.0);
            ResultTheme.BackgroundColor = _chipBackground.Value;

            ResultWindow = _sourceWindow.Clone();
            ResultWindow.AlwaysOnTop  = _chkAlwaysOnTop.Checked;
            ResultWindow.HideTitlebar = _chkHideTitlebar.Checked;

            ResultMeta = _sourceMeta.Clone();
            ResultAppTheme                 = ToolbarThemeOrder[Math.Clamp(_cmbToolbarTheme.SelectedIndex, 0, ToolbarThemeOrder.Length - 1)];
            ResultMeta.StickyModifiers     = _chkStickyMods.Checked;
            ResultMeta.HoldToEdit          = _chkHoldToEdit.Checked;
            ResultMeta.SlowKeysMs          = CurrentTimingMode == TimingMode.SlowKeys ? (int)_stpSlowKeys.Value : 0;
            ResultMeta.DwellMs             = CurrentTimingMode == TimingMode.Dwell ? (int)_stpDwell.Value : 0;
            ResultScan = ResultScan.Clone();
            ResultScan.Enabled             = CurrentTimingMode == TimingMode.Scanning;
            ResultMeta.ShowTimingAnimation = _chkTimingAnimation.Checked;     // kept while its check box is disabled
            ResultMeta.ShowCornerLabels    = _chkCornerLabels.Checked;
            ResultMeta.Language            = SelectedKeyboardLanguage;
            ResultFrenchSpacingOn          = _chkFrenchSpacing.Enabled ? _chkFrenchSpacing.Checked : (bool?)null;
            ResultAutoTypography           = _chkAutoTypography.Checked;
            ResultSpaceAfterPrediction     = _chkSpaceAfterPrediction.Checked;
            ResultStartWithWindows         = _chkStartWithWindows.Checked;
            StoreInfoTexts();
            ResultMeta.Titles       = new Dictionary<string, string>(_titles, StringComparer.OrdinalIgnoreCase);
            ResultMeta.Descriptions = new Dictionary<string, string>(_descriptions, StringComparer.OrdinalIgnoreCase);
            ResultMeta.WordDatabase        = SelectedDatabaseFile;
            ResultMeta.WordLearningEnabled = _chkWPLearning.Checked;

            // A standard style chosen in the Style section: its colours replace those of the theme and the groups (the background chosen under
            // General is part of the style then).
            int style = _cmbStyle?.SelectedIndex ?? 0;
            if (style > 0 && style <= NewKeyboardWizard.Presets.Length)
                NewKeyboardWizard.ApplyPreset(NewKeyboardWizard.Presets[style - 1], ResultTheme, _groups);

            ResultGroups = _groups;
            FileAction   = action;
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        /// <summary>For tests: Apply with a file action.</summary>
        internal bool ApplyForTest(KeyboardFileAction action = KeyboardFileAction.None) => ApplyWith(action);
    }
}
