// UserSettings.cs — what belongs to the person at this PC and not to a keyboard layout: the language of the screens (menus and dialog
// windows), the theme, the typing switches, scanning, the recent keyboards and the personal settings of P12 (PersonalSettings). It is kept in %AppData%\EditableOSK\user.xml (see UserData), so one layout can be used by people who read different
// languages, and a layout carries only the language of the keyboard itself (LayoutMeta.Language: its names and its word prediction).

using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace OnScreenKeyboard
{
    internal static class UserSettings
    {
        private const string FileName = "user.xml";
        private static string _interfaceLanguage;      // null until first needed

        /// <summary>
        /// The language of the screens: the one the user chose, else the language of Windows when the program is translated into it, else
        /// English. Setting it saves it at once.
        /// </summary>
        internal static string InterfaceLanguage
        {
            get
            {
                if (_interfaceLanguage == null)
                {
                    string saved = Load();
                    _languageIsChoice = saved != null;
                    _interfaceLanguage = saved ?? Default();
                }
                return _interfaceLanguage;
            }
            set
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                _languageIsChoice = true;
                // Nothing to write when it is what is saved already; a choice that equals the default is still written once, so it stays
                // the user's choice when the language of Windows changes later.
                bool same = string.Equals(_interfaceLanguage, value, StringComparison.OrdinalIgnoreCase);
                _interfaceLanguage = value;
                if (!same || !File.Exists(PathOfFile)) Save();
            }
        }

        /// <summary>The language of Windows when the program has a translation for it, else "en".</summary>
        internal static string Default() => Default(CultureInfo.CurrentUICulture, Lang.GetAvailable().Select(l => l.Code).ToList());

        internal static string Default(CultureInfo culture, System.Collections.Generic.IReadOnlyList<string> available)
        {
            string own = culture.TwoLetterISOLanguageName;
            return available.Any(c => string.Equals(c, own, StringComparison.OrdinalIgnoreCase)) ? own : "en";
        }

        /// <summary>For the tests: forget what was read, so the next access reads the file (or the default) again.</summary>
        internal static void Reset() { _interfaceLanguage = null; _languageIsChoice = false; _scan = null; _frenchSpacing = null; _frenchSpacingRead = false; _autoTypography = null; _spaceAfterPrediction = null; _theme = null; _recent = null; _positions = null; _personal = null; _personalStored = false; }

        // ── The person's settings that keyboards of earlier versions carried (todo P12, PersonalSettings) ──────────────────────────────

        private static PersonalSettings _personal;
        private static bool _personalStored;       // true once user.xml holds them (read, taken over or set)

        /// <summary>The person's settings (a copy: change them through <see cref="SetPersonal"/>). The defaults until they are stored.</summary>
        internal static PersonalSettings Personal { get { LoadPersonalOnce(); return _personal.Clone(); } }

        /// <summary>True when user.xml holds the person's settings (after the one-time take-over or a change).</summary>
        internal static bool HasPersonal { get { LoadPersonalOnce(); return _personalStored; } }

        internal static void SetPersonal(PersonalSettings value)
        {
            LoadPersonalOnce();
            if (_personalStored && _personal.SameAs(value)) return;
            _personal = value.Clone(); _personalStored = true;
            Save();
        }

        /// <summary>
        /// Once, at the first start of a version with personal settings: the values of the keyboard that is open (as an earlier version kept them in
        /// the keyboard) become the person's, so nothing changes for them. Does nothing when user.xml already holds them. Returns true when it took them.
        /// </summary>
        internal static bool TakeOverPersonal(LayoutMeta meta, WindowState window)
        {
            if (HasPersonal || meta == null || window == null) return false;
            SetPersonal(PersonalSettings.From(meta, window));
            return true;
        }

        private static void LoadPersonalOnce()
        {
            if (_personal != null) return;
            _personal = new PersonalSettings();
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return;
                var doc = new XmlDocument();
                doc.Load(path);
                if (doc.SelectSingleNode("/UserSettings/Personal") is XmlElement e) { _personal = PersonalSettings.Read(e); _personalStored = true; }
            }
            catch { }
        }

        // ── Keyboards opened from elsewhere (todo 11.6) ─────────────────────────────────────────────────────────────────────────────
        // Open a keyboard lists the person's folder and, under it, the keyboards they opened from other folders (a USB stick, a shared
        // folder), newest first, so those are found again without the file dialog.

        /// <summary>How many keyboards from elsewhere are remembered.</summary>
        internal const int RecentMax = 10;

        private static System.Collections.Generic.List<string> _recent;

        /// <summary>The keyboards opened from elsewhere, newest first (files that are gone are still listed: the caller checks).</summary>
        internal static System.Collections.Generic.IReadOnlyList<string> RecentKeyboards => _recent ??= LoadRecent();

        /// <summary>Puts <paramref name="path"/> first in the list of keyboards from elsewhere (at most <see cref="RecentMax"/>) and saves.</summary>
        internal static void AddRecentKeyboard(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string full;
            try { full = Path.GetFullPath(path); } catch { return; }
            var list = new System.Collections.Generic.List<string>(RecentKeyboards);
            if (list.Count > 0 && string.Equals(list[0], full, StringComparison.OrdinalIgnoreCase)) return;   // already first: nothing to write
            list.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, full);
            if (list.Count > RecentMax) list.RemoveRange(RecentMax, list.Count - RecentMax);
            _recent = list;
            Save();
        }

        private static System.Collections.Generic.List<string> LoadRecent()
        {
            var list = new System.Collections.Generic.List<string>();
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return list;
                var doc = new XmlDocument();
                doc.Load(path);
                foreach (XmlNode n in doc.SelectNodes("/UserSettings/Recent/File"))
                {
                    string p = n.Attributes?["Path"]?.Value;
                    if (!string.IsNullOrWhiteSpace(p) && list.Count < RecentMax && !list.Contains(p, StringComparer.OrdinalIgnoreCase)) list.Add(p);
                }
            }
            catch { }
            return list;
        }

        // ── The place of each keyboard on the screen (todo 12.4) ─────────────────────────────────────────────────────────────────────

        /// <summary>How many keyboards the place is remembered of (the ones moved last).</summary>
        internal const int PositionsMax = 100;

        private static System.Collections.Generic.List<(string File, Point At)> _positions;      // the one moved last first

        private static System.Collections.Generic.List<(string File, Point At)> Positions => _positions ??= LoadPositions();

        /// <summary>The top left corner the person gave this keyboard, or null when they never moved it.</summary>
        internal static Point? PositionOf(string file)
        {
            int i = PositionIndex(file);
            return i < 0 ? null : Positions[i].At;
        }

        /// <summary>Remembers the place the person gave this keyboard and saves.</summary>
        internal static void SetPosition(string file, Point at)
        {
            if (string.IsNullOrWhiteSpace(file)) return;
            int i = PositionIndex(file);
            if (i >= 0 && Positions[i].At == at) return;
            if (i >= 0) Positions.RemoveAt(i);
            try { Positions.Insert(0, (Path.GetFullPath(file), at)); } catch { return; }
            if (Positions.Count > PositionsMax) Positions.RemoveRange(PositionsMax, Positions.Count - PositionsMax);
            Save();
        }

        /// <summary>A keyboard goes on under another file name (the automatic copy, Save As): it keeps the place it had.</summary>
        internal static void CopyPosition(string from, string to)
        {
            if (PositionOf(from) is Point p) SetPosition(to, p);
        }

        private static int PositionIndex(string file)
        {
            if (string.IsNullOrWhiteSpace(file)) return -1;
            try { string full = Path.GetFullPath(file); return Positions.FindIndex(p => string.Equals(p.File, full, StringComparison.OrdinalIgnoreCase)); }
            catch { return -1; }
        }

        private static System.Collections.Generic.List<(string File, Point At)> LoadPositions()
        {
            var list = new System.Collections.Generic.List<(string File, Point At)>();
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return list;
                var doc = new XmlDocument();
                doc.Load(path);
                foreach (XmlNode n in doc.SelectNodes("/UserSettings/Positions/Pos"))
                    if (n is XmlElement e && e.GetAttribute("File").Length > 0 && list.Count < PositionsMax
                        && int.TryParse(e.GetAttribute("X"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)
                        && int.TryParse(e.GetAttribute("Y"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y))
                        list.Add((e.GetAttribute("File"), new Point(x, y)));
            }
            catch { }
            return list;
        }

        private static ScanSettings _scan;
        private static bool _languageIsChoice;     // false while the language is only the default: then the file does not fix it

        /// <summary>The settings of scanning (off by default). Change them through <see cref="SetScan"/>, which also saves.</summary>
        internal static ScanSettings Scan => _scan ??= LoadScan();

        internal static void SetScan(ScanSettings value)
        {
            var v = value.Clone(); v.Clamp();
            _scan = v;
            Save();
        }

        // The French space before ; : ! ? and inside « » (todo 5.7.5) is the person's choice, because many French speakers type without it in chat:
        // null while they have not chosen (the language tag of the keyboard decides: fr-FR and fr-BE all of it, fr-CA only before ":", fr-CH none).
        private static FrenchSpacing? _frenchSpacing;
        private static bool _frenchSpacingRead;

        /// <summary>The French spacing in use for a keyboard with this language tag: the person's choice, else what the region gives.</summary>
        internal static FrenchSpacing FrenchSpacingFor(string languageTag)
        {
            if (!_frenchSpacingRead) { _frenchSpacing = LoadFrenchSpacing(); _frenchSpacingRead = true; }
            return _frenchSpacing ?? LanguageRules.DefaultFrenchSpacing(languageTag);
        }

        /// <summary>The person turns the French spacing on or off. On follows the region (null) unless the region has none (fr-CH): then all of it.</summary>
        internal static void SetFrenchSpacing(bool on, string languageTag)
        {
            _frenchSpacing = !on ? FrenchSpacing.Off
                           : LanguageRules.DefaultFrenchSpacing(languageTag) == FrenchSpacing.Off ? FrenchSpacing.All : (FrenchSpacing?)null;
            _frenchSpacingRead = true;
            Save();
        }

        private static FrenchSpacing? LoadFrenchSpacing()
        {
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return null;
                var doc = new XmlDocument();
                doc.Load(path);
                return doc.SelectSingleNode("/UserSettings")?.Attributes?["FrenchSpacing"]?.Value switch
                {
                    "off"   => FrenchSpacing.Off,
                    "colon" => FrenchSpacing.ColonOnly,
                    "all"   => FrenchSpacing.All,
                    _       => (FrenchSpacing?)null,
                };
            }
            catch { return null; }
        }

        // Two switches of the person, both on until switched off (the file only says so when they are off):
        //  - AutoTypography: the capital at the start of a sentence, the space after . , ; : ! ? …, and the rules of the language (todo 5.7).
        //    Some people find them confusing; off, the keyboard types exactly what is pressed.
        //  - SpaceAfterPrediction: the space that follows a word chosen from the prediction keys. Independent of the first.
        private static bool? _autoTypography, _spaceAfterPrediction;

        /// <summary>Automatic capitals, spaces after punctuation and language rules (on by default).</summary>
        internal static bool AutoTypography => _autoTypography ??= ReadFlag("AutoTypography");

        /// <summary>A space after a word chosen from the prediction keys (on by default).</summary>
        internal static bool SpaceAfterPrediction => _spaceAfterPrediction ??= ReadFlag("SpaceAfterPrediction");

        internal static void SetAutoTypography(bool on)       { _ = AutoTypography;       _autoTypography = on;       Save(); }
        internal static void SetSpaceAfterPrediction(bool on) { _ = SpaceAfterPrediction; _spaceAfterPrediction = on; Save(); }

        private static ToolbarTheme? _theme;

        /// <summary>Light, dark (the default) or as Windows: the toolbar and the settings screens. The person's, whatever keyboard is loaded.</summary>
        internal static ToolbarTheme Theme => _theme ??= LoadTheme();

        internal static void SetTheme(ToolbarTheme value) { _theme = value; Save(); }

        private static ToolbarTheme LoadTheme()
        {
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return ToolbarTheme.Dark;
                var doc = new XmlDocument();
                doc.Load(path);
                return Enum.TryParse(doc.SelectSingleNode("/UserSettings")?.Attributes?["Theme"]?.Value, out ToolbarTheme t) && Enum.IsDefined(t)
                    ? t : ToolbarTheme.Dark;
            }
            catch { return ToolbarTheme.Dark; }
        }

        /// <summary>The attribute of the root element as a switch: on when it is missing or not "0".</summary>
        private static bool ReadFlag(string name)
        {
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return true;
                var doc = new XmlDocument();
                doc.Load(path);
                return doc.SelectSingleNode("/UserSettings")?.Attributes?[name]?.Value != "0";
            }
            catch { return true; }
        }

        private static string PathOfFile => UserData.FileFor(FileName);

        private static ScanSettings LoadScan()
        {
            var s = new ScanSettings();
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return s;
                var doc = new XmlDocument();
                doc.Load(path);
                var e = doc.SelectSingleNode("/UserSettings/Scanning") as XmlElement;
                if (e == null) return s;
                bool B(string n, bool d) => e.HasAttribute(n) ? e.GetAttribute(n) == "1" : d;
                int  I(string n, int d)  => int.TryParse(e.GetAttribute(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : d;
                s.Enabled        = B("Enabled", false);
                s.TwoSwitch      = B("TwoSwitch", false);
                s.SelectKey      = I("SelectKey", s.SelectKey);
                s.StepKey        = I("StepKey", s.StepKey);
                s.ScanMs         = I("ScanMs", s.ScanMs);
                s.FirstExtraMs   = I("FirstExtraMs", s.FirstExtraMs);
                s.Rounds         = I("Rounds", s.Rounds);
                s.IgnoreRepeatMs = I("IgnoreRepeatMs", s.IgnoreRepeatMs);
                s.SelectOnRelease = B("SelectOnRelease", false);
                s.SoundOnStep    = B("SoundOnStep", false);
                s.SoundOnSelect  = B("SoundOnSelect", true);
                Color C(string n, Color d) =>
                    int.TryParse(e.GetAttribute(n), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v) ? Color.FromArgb(255, Color.FromArgb(v)) : d;
                s.BackStep      = B("BackStep", true);
                s.BackSwitch    = B("BackSwitch", false);
                s.BackKey       = I("BackKey", s.BackKey);
                s.BackSwitchStepsBack = B("BackSwitchStepsBack", false);
                s.BackLongPress = B("BackLongPress", false);
                s.LongPressStepsBack = B("LongPressStepsBack", false);
                s.BackHoldMs    = I("BackHoldMs", s.BackHoldMs);
                s.BackColor = C("BackColor", s.BackColor);
                s.RowColor = C("RowColor", s.RowColor);
                s.KeyColor = C("KeyColor", s.KeyColor);
                s.Clamp();
            }
            catch { return new ScanSettings(); }
            return s;
        }

        /// <summary>The saved language when there is one and the program can still load it; otherwise null.</summary>
        private static string Load()
        {
            try
            {
                string path = PathOfFile;
                if (!File.Exists(path)) return null;
                var doc = new XmlDocument();
                doc.Load(path);
                string code = doc.SelectSingleNode("/UserSettings")?.Attributes?["InterfaceLanguage"]?.Value;
                return !string.IsNullOrWhiteSpace(code) && Lang.GetAvailable().Any(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))
                    ? code : null;
            }
            catch { return null; }
        }

        private static void Save()
        {
            try
            {
                _ = InterfaceLanguage;      // read what the file says before it is rewritten (the scan settings may be saved first)
                string path = PathOfFile, tmp = path + ".tmp";
                using (var w = XmlWriter.Create(tmp, new XmlWriterSettings { Indent = true }))
                {
                    w.WriteStartDocument();
                    w.WriteStartElement("UserSettings");
                    if (_languageIsChoice) w.WriteAttributeString("InterfaceLanguage", _interfaceLanguage);
                    if (!_frenchSpacingRead) { _frenchSpacing = LoadFrenchSpacing(); _frenchSpacingRead = true; }     // what the file says, before it is rewritten
                    if (_frenchSpacing != null)
                        w.WriteAttributeString("FrenchSpacing", _frenchSpacing == FrenchSpacing.Off ? "off" : _frenchSpacing == FrenchSpacing.ColonOnly ? "colon" : "all");
                    if (Theme != ToolbarTheme.Dark) w.WriteAttributeString("Theme", Theme.ToString());
                    if (!AutoTypography)w.WriteAttributeString("AutoTypography", "0");
                    if (!SpaceAfterPrediction) w.WriteAttributeString("SpaceAfterPrediction", "0");
                    var s = Scan;
                    w.WriteStartElement("Scanning");
                    string F(bool b) => b ? "1" : "0";
                    w.WriteAttributeString("Enabled", F(s.Enabled));
                    w.WriteAttributeString("TwoSwitch", F(s.TwoSwitch));
                    w.WriteAttributeString("SelectKey", s.SelectKey.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("StepKey", s.StepKey.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("ScanMs", s.ScanMs.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("FirstExtraMs", s.FirstExtraMs.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("Rounds", s.Rounds.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("IgnoreRepeatMs", s.IgnoreRepeatMs.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("SelectOnRelease", F(s.SelectOnRelease));
                    w.WriteAttributeString("SoundOnStep", F(s.SoundOnStep));
                    w.WriteAttributeString("SoundOnSelect", F(s.SoundOnSelect));
                    w.WriteAttributeString("BackStep", F(s.BackStep));
                    w.WriteAttributeString("BackSwitch", F(s.BackSwitch));
                    w.WriteAttributeString("BackKey", s.BackKey.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("BackSwitchStepsBack", F(s.BackSwitchStepsBack));
                    w.WriteAttributeString("BackLongPress", F(s.BackLongPress));
                    w.WriteAttributeString("LongPressStepsBack", F(s.LongPressStepsBack));
                    w.WriteAttributeString("BackHoldMs", s.BackHoldMs.ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("BackColor", (s.BackColor.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture));
                    w.WriteAttributeString("RowColor", (s.RowColor.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture));
                    w.WriteAttributeString("KeyColor", (s.KeyColor.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture));
                    w.WriteEndElement();
                    LoadPersonalOnce();                // read what the file says before it is rewritten
                    if (_personalStored) _personal.Write(w);
                    var positions = Positions;         // read what the file says before it is rewritten
                    if (positions.Count > 0)
                    {
                        w.WriteStartElement("Positions");
                        foreach (var (file, at) in positions)
                        {
                            w.WriteStartElement("Pos");
                            w.WriteAttributeString("File", file);
                            w.WriteAttributeString("X", at.X.ToString(CultureInfo.InvariantCulture));
                            w.WriteAttributeString("Y", at.Y.ToString(CultureInfo.InvariantCulture));
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    var recent = RecentKeyboards;      // read what the file says before it is rewritten
                    if (recent.Count > 0)
                    {
                        w.WriteStartElement("Recent");
                        foreach (string p in recent) { w.WriteStartElement("File"); w.WriteAttributeString("Path", p); w.WriteEndElement(); }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    w.WriteEndDocument();
                }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (Exception ex) { Program.LogError("saving the user settings", ex); }
        }
    }
}
