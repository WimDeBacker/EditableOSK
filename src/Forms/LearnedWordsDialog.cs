// LearnedWordsDialog.cs — Personal settings › Word prediction › Learned words…: the words word prediction learned from the person's typing, with how
// often each was used, and Remove. A word the program added itself is forgotten completely; a word of the base list only gets its use back
// to 0 (WordDatabase.ForgetWord). Removing acts at once, like Promote and Reject of the candidates; there is nothing to apply or cancel.
// A removed word typed again is learned again from the start (decision of the owner, 2026-12-20: no list of words never to learn).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    internal sealed class LearnedWordsDialog : FluentDialogBase
    {
        private readonly WordPredictionBackend _backend;
        private readonly TouchList _list = new TouchList { Dock = DockStyle.Fill, TabIndex = 0 };
        private readonly Label _detail;
        private readonly FluentButton _btnRemove;
        private IReadOnlyList<(string Word, int Count, bool IsNew)> _words = Array.Empty<(string, int, bool)>();

        /// <summary>How many words were removed while the dialog was open (the caller refreshes what it shows when this is above 0).</summary>
        public int Removed { get; private set; }

        public LearnedWordsDialog(WordPredictionBackend backend)
        {
            _backend = backend ?? new WordPredictionBackend();
            Text = Lang.T("learned: title");
            var close = MakeTouchButton(() => Lang.T("learned: close"));
            BuildFrame(MakeFooter(null, close), withSections: false);

            var t = AddSection(() => Lang.T("learned: title"));
            AddWideRow(t, Wrap(new Label
            {
                Text = Lang.T("learned: hint"), AutoSize = true, MaximumSize = new Size(Touch.LabelMaxWidth * 3, 0), UseMnemonic = false,
                Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent,
            }), fill: false);

            // The list sits in a 1 px frame, like the list of Open a keyboard: its colour is the control boundary and shows the focus.
            var frame = new Panel
            {
                Padding = new Padding(1), Dock = DockStyle.Fill, Margin = new Padding(0, Touch.Gap, 0, Touch.Gap),
                MinimumSize = new Size(0, 6 * Touch.Target + 2), Height = 6 * Touch.Target + 2, Tag = "notheme",
                BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder,
            };
            frame.Controls.Add(_list);
            _list.GotFocus  += (s, e) => frame.BackColor = _dark ? Fluent.DialogDarkText : Fluent.Accent;
            _list.LostFocus += (s, e) => frame.BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder;
            _list.AccessibleName = Lang.T("learned: title");
            _list.EmptyText = Lang.T("learned: none");
            AddWideRow(t, frame);

            // Always two lines of room, so the window does not grow when another row is chosen.
            _detail = Wrap(new Label
            {
                AutoSize = true, UseMnemonic = false, MaximumSize = new Size(Touch.LabelMaxWidth * 3, 0),
                MinimumSize = new Size(0, Fluent.FontHint.Height * 2 + 4),
                Font = Fluent.FontHint, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent,
            });
            AddWideRow(t, _detail, fill: false);

            _btnRemove = MakeTouchButton(() => Lang.T("learned: remove"));
            SetTip(_btnRemove, () => Lang.T("learned: tip remove"));
            AddWideRow(t, ButtonRow(_btnRemove), fill: false);

            _list.SelectedIndexChanged += (s, e) => UpdateState();
            _list.KeyDown += (s, e) => { if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = true; e.SuppressKeyPress = true; } };
            _btnRemove.Click += (s, e) => RemoveSelected();
            close.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            AcceptButton = close;
            CancelButton = close;
            Fill(0);
            ActiveControl = _list;
        }

        /// <summary>Fills the list again and selects the row at <paramref name="index"/> (or the last one), so Remove can be pressed again at once.</summary>
        private void Fill(int index)
        {
            _words = _backend.LearnedWords() ?? Array.Empty<(string, int, bool)>();
            _list.Items.Clear();
            foreach (var (word, count, _) in _words) _list.Items.Add($"{word} ({count})");
            if (_words.Count > 0) _list.SelectedIndex = Math.Min(Math.Max(0, index), _words.Count - 1);
            UpdateState();
        }

        private void UpdateState()
        {
            int i = _list.SelectedIndex;
            bool selected = i >= 0 && i < _words.Count;
            _btnRemove.Enabled = selected;
            _detail.Text = !selected ? "" : _words[i].IsNew ? Lang.T("learned: new word") : Lang.T("learned: base word");
            _detail.AccessibleName = _detail.Text;
        }

        private void RemoveSelected()
        {
            int i = _list.SelectedIndex;
            if (i < 0 || i >= _words.Count) return;
            if (_backend.Forget(_words[i].Word)) Removed++;
            Fill(i);
            if (_words.Count == 0) ActiveControl = AcceptButton as Control;
        }
    }
}
