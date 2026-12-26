// KeyboardEditorForm.cs — Keyboard settings: the settings that belong to the open keyboard and travel in its file (spec: two_windows.md, part S;
// the first version: keyboardeditor_spec.md). The settings of the person are in PersonalSettingsForm (split 2026-12-26, todo 12.5).
//
// Same pattern as GroupEditorForm / KeyEditorForm: content-sized FluentDialogBase, a section bar with four sections
// (General, Language, Appearance, Info), 44 px controls, table layout, no hand-positioned control.
//
//   • Apply clones the source objects and overwrites only the fields it edits, so a field added to a model later is never reset.
//   • Save As / Load / Save as text apply the edits first and set FileAction; the caller copies the results and then acts.
//   • Appearance works on copies: a chosen style and Manage Stylegroups change the copy at once (the preview shows it), the keyboard with Apply.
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

        /// <summary>
        /// Full path of the word database of a keyboard: the file it names, or for none ("automatic") the one for its language, else the
        /// first there is. Null when the named file is not there, or there is none at all.
        /// </summary>
        public string BasePathFor(string file, string languageTag)
        {
            var all = Databases();
            if (!string.IsNullOrEmpty(file))
                return all.FirstOrDefault(d => string.Equals(Path.GetFileName(d.FilePath), file, StringComparison.OrdinalIgnoreCase))?.FilePath;
            string lang = (languageTag ?? "").Split('-', '_')[0];
            var match = !string.IsNullOrEmpty(languageTag)
                ? all.FirstOrDefault(d => string.Equals(d.Language, languageTag, StringComparison.OrdinalIgnoreCase))
                  ?? all.FirstOrDefault(d => string.Equals(d.Language, lang, StringComparison.OrdinalIgnoreCase)) : null;
            return (match ?? all.FirstOrDefault())?.FilePath;
        }
    }

    /// <summary>
    /// A modal dialog for the settings of the open keyboard: its file, language, word list, look, title and description.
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

        /// <summary>The stylegroups that were deleted or renamed (Manage Stylegroups, opened from here), in order: the caller lets the keys follow.</summary>
        internal List<GroupRenames> GroupChanges { get; } = new List<GroupRenames>();

        /// <summary>Set when Save or Save As closed the dialog: the caller copies the results and then saves the layout file.</summary>
        public KeyboardFileAction FileAction { get; private set; } = KeyboardFileAction.None;

        /// <summary>The style preview and the widest label need a little more than the default.</summary>
        protected override int ContentMaxWidth => 920;

        // ── Source objects: Apply clones these and overwrites what the dialog edits ──
        private VisualTheme _sourceTheme;
        private WindowState _sourceWindow;
        private LayoutMeta  _sourceMeta;
        private List<KeyGroup> _groups;          // the working copy: a chosen style and Manage Stylegroups change it at once, the keyboard gets it with Apply
        private readonly VisualTheme _theme;     // the same for the colours of the keyboard itself
        private List<string> _keyGroups;         // the group of every key of the keyboard, to say how many keys a group is used by

        private readonly WordPredictionBackend _backend;

        /// <summary>The person's settings: their corner labels and transparency go before the keyboard's, which the Appearance section then says.</summary>
        private readonly PersonalSettings _personal = UserSettings.Personal;

        // ── Controls ─────────────────────────────────────────────────
        private FluentButton      _btnSaveAsFile, _btnLoadFile, _btnExportText;
        private TouchChoiceButton _cmbKeyboardLanguage;                        // the language of the keyboard (LayoutMeta.Language), not of the screens
        private readonly List<string> _keyboardLanguages = new List<string>();  // language tags of its rows
        private TouchChoiceButton _cmbWPDatabase;
        private Label             _lblWPInfo;
        private TouchStepper      _stpOpacity;
        private ColorChip         _chipBackground;
        private TouchCheckBox     _chkCornerLabels;

        private FluentButton _btnApply, _btnCancel;

        // ── State that is not a control ──────────────────────────────
        private bool   _loading;                 // set only while the code fills controls (read by change handlers, never by Apply)
        private readonly List<string> _databaseFiles = new List<string>();     // file name per chooser row; "" = automatic
        private readonly Action _onWordDbLoaded;
        private bool _released;

        // ── Construction ─────────────────────────────────────────────

        public KeyboardEditorForm(VisualTheme theme, WindowState window, LayoutMeta meta, Form owner, List<KeyGroup> groups = null, IEnumerable<string> keyGroups = null)
            : this(theme, window, meta, owner, groups, new WordPredictionBackend(), keyGroups) { }

        internal KeyboardEditorForm(VisualTheme theme, WindowState window, LayoutMeta meta, Form owner,
                                     List<KeyGroup> groups, WordPredictionBackend backend, IEnumerable<string> keyGroups = null)
        {
            _sourceTheme = theme; _sourceWindow = window; _sourceMeta = meta;
            _groups      = groups?.Select(g => g.Clone()).ToList() ?? new List<KeyGroup>();
            _theme       = theme.Clone();
            _keyGroups   = keyGroups?.ToList();
            _backend = backend ?? new WordPredictionBackend();

            ResultTheme = theme.Clone(); ResultWindow = window.Clone(); ResultMeta = meta.Clone(); ResultGroups = _groups;

            Text = Lang.T("Keyboard settings");
            BuildUI();
            PopulateFields(_sourceTheme, _sourceWindow, _sourceMeta);
            ActiveControl = _btnLoadFile;

            // The info line follows a background database load that finishes while the dialog is open.
            _onWordDbLoaded = () =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                try { BeginInvoke((Action)(() => { if (!IsDisposed) UpdateWPInfo(); })); }
                catch (InvalidOperationException) { }
            };
            WordDatabase.Loaded += _onWordDbLoaded;
            FormClosed += (s, e) => ReleaseFormResources();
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
            BuildAppearance(AddSection(() => Lang.T("Appearance")));
            BuildInfo(AddSection(() => Lang.T("Info")));
        }

        // ── Section: Appearance — everything about the look of the whole keyboard (owner 2026-12-26) ──
        // From large to small: a ready-made style, the background, the stylegroups; then the transparency and the corner labels. What only
        // one key has is in Edit Key › Appearance.

        private TouchChoiceButton _cmbStyle;     // row 0: the current style; then the ready-made styles (those of the wizard)
        private StylePreview      _stylePreview;
        private FluentButton      _btnGroups;
        private int  _styleIndex;                // the row the working copy has the style of
        private bool _styleAdapted;              // the background or a stylegroup was changed after a ready-made style was chosen
        // The look before the first ready-made style was chosen: row 0 brings it back.
        private VisualTheme    _ownTheme;
        private List<KeyGroup> _ownGroups;
        private readonly HashSet<string> _addedByStyle = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// A style was chosen: the background, the colours and the stylegroups of the working copy change at once, so the rows below it show
        /// them and can still be adapted. The keyboard changes with Apply; keys with a colour of their own keep it.
        /// </summary>
        private void OnStyleChosen()
        {
            int i = _cmbStyle.SelectedIndex;
            if (_loading || i < 0 || i == _styleIndex) return;
            if (_styleIndex == 0)
            {
                _ownTheme  = _theme.Clone();
                _ownGroups = _groups.Select(g => g.Clone()).ToList();
            }
            if (i > 0)
            {
                var before = new HashSet<string>(_groups.Select(g => g.Name), StringComparer.Ordinal);
                NewKeyboardWizard.ApplyPreset(NewKeyboardWizard.Presets[i - 1], _theme, _groups);
                _addedByStyle.UnionWith(_groups.Select(g => g.Name).Where(n => !before.Contains(n)));
            }
            else BringBackOwnStyle();
            _styleIndex   = i;
            _styleAdapted = false;
            _chipBackground.SetOwn(_theme.BackgroundColor);
            FillStyleChooser(i);
            UpdateStylePreview();
        }

        /// <summary>
        /// Undoes what the ready-made styles changed, and only that: the colours and the borders. A stylegroup that was added, deleted or
        /// given another name or font in the meantime stays as it is.
        /// </summary>
        private void BringBackOwnStyle()
        {
            _theme.BackgroundColor = _ownTheme.BackgroundColor;
            _theme.KeyColor        = _ownTheme.KeyColor;
            _theme.FontColor       = _ownTheme.FontColor;
            _theme.BorderColor     = _ownTheme.BorderColor;
            _theme.BorderThickness = _ownTheme.BorderThickness;
            _groups.RemoveAll(g => _addedByStyle.Contains(g.Name));
            _addedByStyle.Clear();
            foreach (var g in _groups)
            {
                var own = _ownGroups.Find(x => x.Name == g.Name);
                if (own == null) continue;
                g.KeyColor = own.KeyColor; g.FontColor = own.FontColor; g.BorderColor = own.BorderColor; g.BorderThickness = own.BorderThickness;
            }
        }

        /// <summary>The background or a stylegroup was changed by hand: the preview shows it, and a ready-made style is called adapted.</summary>
        private void OnStyleAdapted()
        {
            if (_styleIndex > 0 && !_styleAdapted) { _styleAdapted = true; FillStyleChooser(_styleIndex); }
            UpdateStylePreview();
        }

        private void OpenGroupEditor()
        {
            using var dlg = new GroupEditorForm(_groups, keyGroups: _keyGroups);
            if (dlg.ShowDialog(this) == DialogResult.OK) TakeGroups(dlg.ResultGroups, dlg.Changes);
            _btnGroups.Focus();
        }

        /// <summary>Takes over what Manage Stylegroups returned, in the working copy: Cancel of this window drops it too.</summary>
        internal void TakeGroups(List<KeyGroup> groups, GroupRenames changes)
        {
            bool changed = !SameLook(_groups, groups);
            _groups = groups;
            if (changes != null && changes.Any)
            {
                GroupChanges.Add(changes);
                _keyGroups = _keyGroups?.Select(changes.Map).ToList();
            }
            if (changed) OnStyleAdapted();
        }

        private static bool SameLook(List<KeyGroup> a, List<KeyGroup> b) =>
            a.Count == b.Count && a.Zip(b, (x, y) =>
                x.Name == y.Name && x.KeyColor.ToArgb() == y.KeyColor.ToArgb() && x.FontColor.ToArgb() == y.FontColor.ToArgb() &&
                x.BorderColor.ToArgb() == y.BorderColor.ToArgb() && x.BorderThickness == y.BorderThickness &&
                (x.FontName ?? "") == (y.FontName ?? "") && x.FontSize == y.FontSize).All(same => same);

        /// <summary>Fills the style chooser (the names follow the language of the screens) and selects row <paramref name="selected"/>.</summary>
        private void FillStyleChooser(int selected)
        {
            var items = new List<TouchChoice> { new TouchChoice { Text = Lang.T("style: keep current") } };
            items.AddRange(NewKeyboardWizard.Presets.Select((p, i) => new TouchChoice
            {
                Text = _styleAdapted && i + 1 == selected ? string.Format(Lang.T("style: adapted"), Lang.T("wiz: theme " + p.Id)) : Lang.T("wiz: theme " + p.Id),
            }));
            bool was = _loading; _loading = true;                  // only the texts change
            try { _cmbStyle.SetItems(items, Math.Clamp(selected, 0, items.Count - 1)); }
            finally { _loading = was; }
        }

        /// <summary>Shows the look the keyboard gets with Apply: the style, the background and the stylegroups as they are now.</summary>
        private void UpdateStylePreview() => _stylePreview?.ShowCurrent(_theme, _groups, _cmbStyle?.SelectedItem?.Text ?? "");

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
        }

        // ── Section: General ────────────────────────────────────────

        private void BuildGeneral(TableLayoutPanel t) => AddLayoutFileRows(t);

        // ── Section: Language — the language the keyboard types, and its word list ──

        /// <summary>A chooser of at most 420, narrower when there is less room (both rows of the section get the same width).</summary>
        private static TouchChoiceButton NewChooser() => new TouchChoiceButton
        {
            RowHeight = 44, AutoSize = false, Size = new Size(420, Touch.Target),
            MinimumSize = new Size(Touch.InputMinWidth * 2 / 3, Touch.Target), MaximumSize = new Size(420, Touch.Target),
        };

        private void BuildLanguage(TableLayoutPanel t)
        {
            // The language of the keyboard itself (not of the screens): it belongs to the layout and chooses the word prediction.
            _cmbKeyboardLanguage = NewChooser();
            _cmbKeyboardLanguage.SelectedIndexChanged += (s, e) =>
            {
                if (_loading) return;
                UpdateDatabaseWarning(); UpdateWPInfo();                           // the automatic word list follows the language
                SwitchInfoLanguage();                                              // the title and description shown are those in this language
            };
            SetTip(_cmbKeyboardLanguage, () => Lang.T("tip: Keyboard language"));
            AddRow(t, () => Lang.T("Keyboard language"), _cmbKeyboardLanguage, fill: false);
            _cmbKeyboardLanguage.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            _cmbWPDatabase = NewChooser();
            SetTip(_cmbWPDatabase, () => Lang.T("wp: tip database"));
            _err.SetIconPadding(_cmbWPDatabase, -54); _fontWarn.SetIconPadding(_cmbWPDatabase, -54);
            _cmbWPDatabase.SelectedIndexChanged += (s, e) => { if (!_loading) { UpdateDatabaseWarning(); UpdateWPInfo(); } };
            AddRow(t, () => Lang.T("wp: Database"), _cmbWPDatabase, fill: false);
            _cmbWPDatabase.Anchor = AnchorStyles.Left | AnchorStyles.Right;

            _lblWPInfo = HintLabel(2);
            AddWideRow(t, _lblWPInfo, fill: false);
        }

        private void BuildAppearance(TableLayoutPanel t)
        {
            _stylePreview = new StylePreview { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, Touch.Gap) };
            AddWideRow(t, _stylePreview);

            _cmbStyle = new TouchChoiceButton { RowHeight = 44 };
            _cmbStyle.SelectedIndexChanged += (s, e) => OnStyleChosen();
            SetTip(_cmbStyle, () => Lang.T("tip: Style") + " " + Lang.T("style: hint"));      // the explanation is a tooltip: the section must fit 1366 x 768
            FillStyleChooser(0);
            AddRow(t, () => Lang.T("style: ready-made"), _cmbStyle);

            _chipBackground = new ColorChip(Lang.T("Background"), Color.Black);
            _transTexts.Add((_chipBackground, () => Lang.T("Background")));
            SetTip(_chipBackground, () => Lang.T("tip: Background"));
            _chipBackground.ValueChanged += (s, e) => { _theme.BackgroundColor = _chipBackground.Value; OnStyleAdapted(); };
            AddRow(t, () => Lang.T("Background"), _chipBackground, fill: false);

            _btnGroups = MakeTouchButton(() => Lang.T("Manage Groups…"));
            SetTip(_btnGroups, () => Lang.T("tip: Manage Groups"));
            _btnGroups.Click += (s, e) => OpenGroupEditor();
            AddRow(t, () => Lang.T("style: per kind"), _btnGroups, fill: false);
            var hint = HintLabel(1);
            hint.Text = Lang.T("style: groups hint");
            _transTexts.Add((hint, () => Lang.T("style: groups hint")));
            AddInputHint(t, hint);

            // Transparency: 0 = opaque … 80 = nearly transparent (a stepper: a slider thumb is not a 44 px target).
            _stpOpacity = new TouchStepper { Minimum = 0, Maximum = 80, Increment = 5, Margin = new Padding(0, 0, Touch.Gap, 0) };
            _stpOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
            _stpOpacity.AccessibleDescription = Lang.T("tip: Opacity");
            _stpOpacity.ValueBox.AccessibleDescription = _stpOpacity.AccessibleDescription;
            SetTip(_stpOpacity.ValueBox, () => Lang.T("tip: Opacity"));
            AddRow(t, () => "&" + Lang.T("Opacity"), InlineRow(_stpOpacity, PercentLabel()), fill: false);
            if (_personal.Opacity is double own) AddPersonalHint(t, () => OpacityToStep(own) + " %");
            _chkCornerLabels = NewCheck(() => Lang.T("Show Shift and AltGr labels"));
            SetTip(_chkCornerLabels, () => Lang.T("tip: Show Shift and AltGr labels"));
            AddRow(t, () => Lang.T("style: labels"), _chkCornerLabels, fill: false);
            if (_personal.CornerLabels is bool shown) AddPersonalHint(t, () => Lang.T(shown ? "pers: show" : "pers: hide"));
        }

        /// <summary>Says that the person's own setting (Personal settings, Display) goes before the one above it, so nobody wonders why a change does nothing.</summary>
        private void AddPersonalHint(TableLayoutPanel t, Func<string> value)
        {
            string Text() => string.Format(Lang.T("pers: hint"), value());
            var hint = HintLabel(1);
            hint.Text = Text();
            _transTexts.Add((hint, Text));
            AddInputHint(t, hint);
        }

        /// <summary>The "%" beside a stepper, at the height of its number.</summary>
        internal static Label PercentLabel() => new Label
        {
            Text = "%", AutoSize = true, UseMnemonic = false, Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent,
            Margin = new Padding(0, 11, 0, 0),
        };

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
                FillKeyboardLanguages(m.Language);
                _titles = new Dictionary<string, string>(m.Titles, StringComparer.OrdinalIgnoreCase);
                _descriptions = new Dictionary<string, string>(m.Descriptions, StringComparer.OrdinalIgnoreCase);
                _infoLang = SelectedKeyboardLanguage;
                _txtTitle.Text = _titles.TryGetValue(_infoLang ?? "", out var ti) ? ti : "";
                _txtDescription.Text = _descriptions.TryGetValue(_infoLang ?? "", out var de) ? de : "";
                _stpOpacity.Value = OpacityToStep(t.Opacity);
                _chipBackground.SetOwn(t.BackgroundColor);
                UpdateStylePreview();
                _chkCornerLabels.Checked    = m.ShowCornerLabels;
                FillDatabaseChooser(m.WordDatabase);
            }
            finally { _loading = false; }
            UpdateDatabaseWarning();
            UpdateWPInfo();
        }

        internal static int OpacityToStep(double opacity) =>
            Math.Clamp((int)Math.Round((1.0 - Math.Clamp(opacity, 0.2, 1.0)) * 100), 0, 80);

        internal static double StepToOpacity(int step) => Math.Clamp((100 - step) / 100.0, 0.2, 1.0);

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
            string kind = _personal.WordLearningEnabled ? Lang.T("wp: learning on") : Lang.T("wp: learning off");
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
        }

        // ── Language change while open ──────────────────────────────

        protected override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Text = Lang.T("Keyboard settings");
            if (_cmbWPDatabase == null || _stpOpacity == null || _cmbStyle == null) return;
            bool was = _loading; _loading = true;
            try
            {
                if (_cmbWPDatabase.Items.Count > 0)
                {
                    _cmbWPDatabase.Items[0].Text = Lang.T("wp: Auto");
                    RelabelMissingDatabaseRow();
                    _cmbWPDatabase.ShowSelection();
                }
                _stpOpacity.AccessibleName = Lang.StripMnemonic(Lang.T("Opacity"));
                _cmbWPDatabase.AccessibleName = Lang.StripMnemonic(Lang.T("wp: Database"));
            }
            finally { _loading = was; }
            FillStyleChooser(_styleIndex);                              // the names of the styles follow the language of the screens
            UpdateStylePreview();
            UpdateDatabaseWarning(); UpdateWPInfo();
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

            ResultTheme = _theme.Clone();                                  // the source with the chosen style
            int srcStep = OpacityToStep(_sourceTheme.Opacity);
            if ((int)_stpOpacity.Value != srcStep)                         // an untouched value is kept as it is (0.755 stays 0.755)
                ResultTheme.Opacity = StepToOpacity((int)_stpOpacity.Value);
            ResultTheme.BackgroundColor = _chipBackground.Value;

            ResultWindow = _sourceWindow.Clone();

            ResultMeta = _sourceMeta.Clone();
            ResultMeta.ShowCornerLabels    = _chkCornerLabels.Checked;
            ResultMeta.Language            = SelectedKeyboardLanguage;
            StoreInfoTexts();
            ResultMeta.Titles       = new Dictionary<string, string>(_titles, StringComparer.OrdinalIgnoreCase);
            ResultMeta.Descriptions = new Dictionary<string, string>(_descriptions, StringComparer.OrdinalIgnoreCase);
            ResultMeta.WordDatabase        = SelectedDatabaseFile;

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
