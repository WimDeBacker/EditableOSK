// LayoutPickerDialog.cs — "Open a keyboard", in two parts (todo 11.6, keyboard_storage.md 4.3):
//   My keyboards: the files in the person's own folder (Documents\EditableOSK), a changed ready-made keyboard marked "changed", then the
//     keyboards they opened from other folders (newest first, user.xml);
//   Ready-made keyboards: always all those that came with the program (in its folder, Program Files, where nobody looks). Opening one
//     opens the original; its first change makes a new copy under My keyboards, so nothing is ever overwritten or deleted (owner's
//     decision 2026-12-20, which replaced the button Back to the original).
// Each with its title and a short description in the language of the screens, and a button for any other file.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    /// <summary>Where a keyboard in the list is: the person's own folder, another folder they opened it from, or the program's folder.</summary>
    internal enum LayoutPlace { Mine, Elsewhere, ReadyMade }

    /// <summary>One layout in the list: its file, its title and description for the language of the screens.</summary>
    internal sealed class LayoutInfo
    {
        public string Path, Title, Description;
        public LayoutPlace Place = LayoutPlace.ReadyMade;

        /// <summary>For a changed copy of a ready-made keyboard: the ready-made file it was made from; else null.</summary>
        public string OriginalPath;

        /// <summary>
        /// The layouts (*.kbl) in <paramref name="folder"/>, sorted by title. A title and a description are taken in the language of the screens,
        /// else in the language of the keyboard itself, else English, else (title) the file name. Files that cannot be read are left out.
        /// </summary>
        public static List<LayoutInfo> FromFolder(string folder, string screenLanguage)
        {
            var result = new List<LayoutInfo>();
            try
            {
                foreach (string file in Directory.GetFiles(folder, "*.kbl"))
                {
                    var item = FromFile(file, screenLanguage);
                    if (item != null) result.Add(item);
                }
            }
            catch { }
            return result.OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>One layout file as a row of the list; null when it cannot be read.</summary>
        public static LayoutInfo FromFile(string file, string screenLanguage)
        {
            var info = SettingsManager.ReadInfo(file);
            if (info == null) return null;
            var (titles, descriptions, language) = info.Value;
            string Pick(Dictionary<string, string> d) => GroupNames.Lookup(d, screenLanguage) ?? GroupNames.Lookup(d, language) ?? GroupNames.Lookup(d, "en") ?? "";
            string title = Pick(titles);
            return new LayoutInfo
            {
                Path = file,
                Title = title.Length > 0 ? title : System.IO.Path.GetFileNameWithoutExtension(file),
                Description = Pick(descriptions),
            };
        }

        /// <summary>
        /// The two parts of Open a keyboard. Mine: the files in <paramref name="myFolder"/> by title (a file made from a ready-made keyboard
        /// that is still there is marked as changed), then the files of <paramref name="recent"/> that are elsewhere and can still be read, in
        /// that order. Keyboards of the same title (two changed copies of one ready-made keyboard) get their file name added, so each can be
        /// told apart. Ready-made: all the files of <paramref name="readyFolder"/>.
        /// </summary>
        public static (List<LayoutInfo> Mine, List<LayoutInfo> ReadyMade) ForPicker(string myFolder, IEnumerable<string> recent, string readyFolder, string screenLanguage)
        {
            var mine = Directory.Exists(myFolder) ? FromFolder(myFolder, screenLanguage) : new List<LayoutInfo>();
            foreach (var m in mine)
            {
                m.Place = LayoutPlace.Mine;
                string origin = SettingsManager.ReadOrigin(m.Path);
                string original = origin.Length > 0 ? System.IO.Path.Combine(readyFolder, System.IO.Path.GetFileName(origin)) : null;
                if (original != null && File.Exists(original))
                {
                    m.OriginalPath = original;
                    m.Title = string.Format(Lang.T("layouts: changed"), m.Title);
                }
            }
            foreach (string p in recent ?? Enumerable.Empty<string>())
            {
                if (!File.Exists(p) || UserData.IsInFolder(p, myFolder) || UserData.IsInFolder(p, readyFolder)) continue;
                if (mine.Any(m => string.Equals(m.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
                var item = FromFile(p, screenLanguage);
                if (item == null) continue;
                item.Place = LayoutPlace.Elsewhere;
                mine.Add(item);
            }
            foreach (var same in mine.GroupBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1))
                foreach (var m in same) m.Title += " – " + System.IO.Path.GetFileNameWithoutExtension(m.Path);
            return (mine, FromFolder(readyFolder, screenLanguage));
        }
    }

    internal sealed class LayoutPickerDialog : FluentDialogBase
    {
        private readonly IReadOnlyList<LayoutInfo> _mineItems, _readyItems;
        private readonly TouchList _mine = new TouchList { Dock = DockStyle.Fill, TabIndex = 0 };
        private readonly TouchList _list = new TouchList { Dock = DockStyle.Fill, TabIndex = 1 };     // the ready-made keyboards
        private readonly Label _description;
        private readonly FluentButton _open;

        /// <summary>The file of the layout the user chose; null when the user asked for another file (<see cref="BrowseRequested"/>) or cancelled.</summary>
        public string ChosenPath { get; private set; }

        /// <summary>True when the user chose "Other file…": the caller shows the ordinary file dialog.</summary>
        public bool BrowseRequested { get; private set; }

        /// <summary>Only ready-made keyboards (the list of My keyboards stays empty).</summary>
        public LayoutPickerDialog(IReadOnlyList<LayoutInfo> readyMade) : this(new List<LayoutInfo>(), readyMade) { }

        /// <param name="current">The open keyboard: its row is selected when it is in the list.</param>
        public LayoutPickerDialog(IReadOnlyList<LayoutInfo> mine, IReadOnlyList<LayoutInfo> readyMade, string current = null)
        {
            _mineItems = mine; _readyItems = readyMade;
            Text = Lang.T("layouts: title");
            var cancel = MakeTouchButton(() => Lang.T("Cancel"));
            var browse = MakeTouchButton(() => Lang.T("layouts: other"));
            _open = MakeTouchButton(() => Lang.T("layouts: open"), FluentButton.Variant.Success);
            BuildFrame(MakeFooter(null, cancel, browse, _open), withSections: false);

            var t = AddSection(() => Lang.T("layouts: title"));
            AddWideRow(t, Wrap(new Label
            {
                Text = Lang.T("layouts: hint"), AutoSize = true, MaximumSize = new Size(Touch.LabelMaxWidth * 3, 0), UseMnemonic = false,
                Font = Fluent.FontLabel, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent,
            }), fill: false);

            AddWideRow(t, Heading(() => Lang.T("layouts: mine")), fill: false);
            AddWideRow(t, Framed(_mine, "layouts: mine", "layouts: mine none", mine));
            AddWideRow(t, Heading(() => Lang.T("layouts: ready")), fill: false);
            AddWideRow(t, Framed(_list, "layouts: ready", "layouts: none", readyMade));

            // Always three lines of room, so a long description never makes the window grow when another row is chosen.
            _description = Wrap(new Label
            {
                AutoSize = true, UseMnemonic = false, MaximumSize = new Size(Touch.LabelMaxWidth * 3, 0),
                MinimumSize = new Size(0, Fluent.FontHint.Height * 3 + 4),
                Font = Fluent.FontHint, ForeColor = Fluent.TextPrimary, BackColor = Color.Transparent,
            });
            AddWideRow(t, _description, fill: false);

            // One choice across both lists: choosing a row in one clears the other.
            _mine.SelectedIndexChanged += (s, e) => { if (_mine.SelectedIndex >= 0) _list.SelectedIndex = -1; Selected(); };
            _list.SelectedIndexChanged += (s, e) => { if (_list.SelectedIndex >= 0) _mine.SelectedIndex = -1; Selected(); };
            foreach (var l in new[] { _mine, _list })
            {
                l.DoubleClick += (s, e) => Choose();
                l.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Choose(); e.Handled = true; e.SuppressKeyPress = true; } };
            }
            _open.Click   += (s, e) => Choose();
            browse.Click  +=(s, e) => { BrowseRequested = true; DialogResult = DialogResult.OK; Close(); };
            cancel.Click  += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            // The open keyboard is selected when it is listed; else the first of My keyboards, else the first ready-made one.
            int Find(IReadOnlyList<LayoutInfo> items) => current == null ? -1
                : items.ToList().FindIndex(i => string.Equals(SafeFull(i.Path), SafeFull(current), StringComparison.OrdinalIgnoreCase));
            int inMine = Find(mine), inReady = Find(readyMade);
            if (inMine >= 0) _mine.SelectedIndex = inMine;
            else if (inReady >= 0) _list.SelectedIndex = inReady;
            else if (mine.Count > 0) _mine.SelectedIndex = 0;
            else if (readyMade.Count > 0) _list.SelectedIndex = 0;
            Selected();
            AcceptButton = _open;
            CancelButton = cancel;
            ActiveControl = _list.SelectedIndex >= 0 ? _list : _mine;
        }

        /// <summary>
        /// Lets the person choose a keyboard file: the two lists, and the ordinary file dialog after "Other file…" (or when there is nothing to
        /// list). Used by Open a keyboard and by a layout key in the Key Editor. Returns null when it was cancelled.
        /// </summary>
        /// <param name="current">The keyboard whose row is selected, or null.</param>
        /// <param name="browseFolder">The folder the file dialog starts in.</param>
        internal static string Pick(IWin32Window owner, string current, string browseFolder, string browseFile = "")
        {
            var (mine, ready) = LayoutInfo.ForPicker(UserData.KeyboardsFolder, UserSettings.RecentKeyboards, UserData.ReadyMadeFolder, Lang.CurrentCode);
            if (mine.Count + ready.Count > 0)
            {
                using var pick = new LayoutPickerDialog(mine, ready, current);
                if (pick.ShowDialog(owner) != DialogResult.OK) return null;
                if (!pick.BrowseRequested && pick.ChosenPath != null) return pick.ChosenPath;
            }
            using var dlg = new OpenFileDialog
            {
                Title = Lang.StripMnemonic(Lang.T("layouts: title")), Filter = "Keyboard layouts (*.kbl)|*.kbl|All files (*.*)|*.*",
                InitialDirectory = browseFolder, FileName = browseFile,
            };
            return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
        }

        /// <summary>A list in a 1 px frame, like the list of the Group Editor: its colour is the control boundary and shows the focus. Three rows high.</summary>
        private Panel Framed(TouchList list, string nameKey, string emptyKey, IReadOnlyList<LayoutInfo> items)
        {
            var frame = new Panel
            {
                Padding = new Padding(1), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, Touch.Gap),
                MinimumSize = new Size(0, 3 * Touch.Target + 2), Height = 3 * Touch.Target + 2, Tag = "notheme",
                BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder,
            };
            frame.Controls.Add(list);
            list.GotFocus  += (s, e) => frame.BackColor = _dark ? Fluent.DialogDarkText : Fluent.Accent;
            list.LostFocus += (s, e) => frame.BackColor = _dark ? Fluent.DialogDarkBorder : Fluent.ControlBorder;
            list.AccessibleName = Lang.T(nameKey);
            list.EmptyText = Lang.T(emptyKey);
            foreach (var i in items) list.Items.Add(i.Title);
            return frame;
        }

        private static string SafeFull(string p) { try { return Path.GetFullPath(p); } catch { return p ?? ""; } }

        /// <summary>The chosen row, in either list; null when none is chosen.</summary>
        private LayoutInfo Current =>
            _mine.SelectedIndex >= 0 && _mine.SelectedIndex < _mineItems.Count ? _mineItems[_mine.SelectedIndex]
          : _list.SelectedIndex >= 0 && _list.SelectedIndex < _readyItems.Count ? _readyItems[_list.SelectedIndex]
          : null;

        private void Selected()
        {
            var item = Current;
            string text = item?.Description ?? "";
            if (item?.OriginalPath != null) text = Join(Lang.T("layouts: changed hint"), text);
            else if (item?.Place == LayoutPlace.Elsewhere)
                text = Join(text, string.Format(Lang.T("layouts: elsewhere"), Path.GetFileName(Path.GetDirectoryName(item.Path)?.TrimEnd('\\', '/') ?? "")));
            _description.Text = text;
            _description.AccessibleName = text;
            _open.Enabled = item != null;

            static string Join(string a, string b) => string.IsNullOrEmpty(a) ? b : string.IsNullOrEmpty(b) ? a : a + " " + b;
        }

        private void Choose()
        {
            var item = Current;
            if (item == null) return;
            ChosenPath = item.Path;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
