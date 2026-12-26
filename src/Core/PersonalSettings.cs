// PersonalSettings.cs — the settings that belong to the person and not to a keyboard (todo P12, notes two_windows.md part S): they stay the
// same when another keyboard is opened, also by a layout key (123 / abc). Kept in user.xml by UserSettings.
//
//   • Personal only: sticky modifiers, hold to edit, the timing aid (slow keys / dwell click, both times, the animation), always on top,
//     hide the title bar, remember typed words. Keyboard files written by earlier versions still carry them: they are read only once, as the
//     person's starting values (UserSettings.TakeOverPersonal).
//   • Two levels: the Shift / AltGr corner labels and the transparency are the keyboard's (LayoutMeta.ShowCornerLabels, VisualTheme.Opacity),
//     and a personal value, when there is one, goes before it. Null here: "as the keyboard".

using System;
using System.Globalization;
using System.Xml;

namespace OnScreenKeyboard
{
    internal sealed class PersonalSettings
    {
        internal bool   StickyModifiers     { get; set; } = true;
        internal bool   HoldToEdit          { get; set; }
        internal int    SlowKeysMs          { get; set; }
        internal int    DwellMs             { get; set; }
        internal bool   ShowTimingAnimation { get; set; } = true;
        internal bool   AlwaysOnTop         { get; set; } = true;
        internal bool   HideTitlebar        { get; set; }
        internal bool   WordLearningEnabled { get; set; } = true;

        /// <summary>The person's Shift / AltGr corner labels; null: as the keyboard.</summary>
        internal bool?   CornerLabels       { get; set; }

        /// <summary>The person's opacity (0.2 … 1.0); null: as the keyboard.</summary>
        internal double? Opacity            { get; set; }

        internal PersonalSettings Clone() => (PersonalSettings)MemberwiseClone();

        /// <summary>The corner labels in use on a keyboard that has <paramref name="keyboardValue"/>.</summary>
        internal bool CornerLabelsFor(bool keyboardValue) => CornerLabels ?? keyboardValue;

        /// <summary>The opacity in use on a keyboard that has <paramref name="keyboardValue"/>.</summary>
        internal double OpacityFor(double keyboardValue) => Opacity ?? keyboardValue;

        /// <summary>The personal-only values as a keyboard of an earlier version carried them (the one-time take-over).</summary>
        internal static PersonalSettings From(LayoutMeta meta, WindowState window) => new PersonalSettings
        {
            StickyModifiers     = meta.StickyModifiers,
            HoldToEdit          = meta.HoldToEdit,
            SlowKeysMs          = meta.SlowKeysMs,
            DwellMs             = meta.SlowKeysMs > 0 ? 0 : meta.DwellMs,
            ShowTimingAnimation = meta.ShowTimingAnimation,
            AlwaysOnTop         = window.AlwaysOnTop,
            HideTitlebar        = window.HideTitlebar,
            WordLearningEnabled = meta.WordLearningEnabled,
        };

        /// <summary>Puts the personal-only values into <paramref name="meta"/> and <paramref name="window"/> (what Edit Keyboard shows and edits).</summary>
        internal void CopyTo(LayoutMeta meta, WindowState window)
        {
            meta.StickyModifiers     = StickyModifiers;
            meta.HoldToEdit          = HoldToEdit;
            meta.SlowKeysMs          = SlowKeysMs;
            meta.DwellMs             = DwellMs;
            meta.ShowTimingAnimation = ShowTimingAnimation;
            meta.WordLearningEnabled = WordLearningEnabled;
            window.AlwaysOnTop       = AlwaysOnTop;
            window.HideTitlebar      = HideTitlebar;
        }

        /// <summary>These settings with the personal-only values of <paramref name="meta"/> and <paramref name="window"/> (the two overrides are kept).</summary>
        internal PersonalSettings With(LayoutMeta meta, WindowState window)
        {
            var p = From(meta, window);
            p.CornerLabels = CornerLabels;
            p.Opacity      = Opacity;
            return p;
        }

        internal bool SameAs(PersonalSettings o) =>
            o != null && StickyModifiers == o.StickyModifiers && HoldToEdit == o.HoldToEdit && SlowKeysMs == o.SlowKeysMs && DwellMs == o.DwellMs
            && ShowTimingAnimation == o.ShowTimingAnimation && AlwaysOnTop == o.AlwaysOnTop && HideTitlebar == o.HideTitlebar
            && WordLearningEnabled == o.WordLearningEnabled && CornerLabels == o.CornerLabels && Opacity == o.Opacity;

        // ── user.xml: <Personal …/> ──────────────────────────────────────────────────────────────────────────────────────────────────

        internal void Write(XmlWriter w)
        {
            string F(bool b) => b ? "1" : "0";
            w.WriteStartElement("Personal");
            w.WriteAttributeString("StickyModifiers", F(StickyModifiers));
            w.WriteAttributeString("HoldToEdit", F(HoldToEdit));
            w.WriteAttributeString("SlowKeysMs", SlowKeysMs.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("DwellMs", DwellMs.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("ShowTimingAnimation", F(ShowTimingAnimation));
            w.WriteAttributeString("AlwaysOnTop", F(AlwaysOnTop));
            w.WriteAttributeString("HideTitlebar", F(HideTitlebar));
            w.WriteAttributeString("WordLearningEnabled", F(WordLearningEnabled));
            if (CornerLabels is bool c) w.WriteAttributeString("CornerLabels", F(c));
            if (Opacity is double o) w.WriteAttributeString("Opacity", o.ToString("F2", CultureInfo.InvariantCulture));
            w.WriteEndElement();
        }

        internal static PersonalSettings Read(XmlElement e)
        {
            var p = new PersonalSettings();
            bool B(string n, bool d) => e.HasAttribute(n) ? e.GetAttribute(n) == "1" : d;
            int  I(string n) => int.TryParse(e.GetAttribute(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, 0, 5000) : 0;
            p.StickyModifiers     = B("StickyModifiers", true);
            p.HoldToEdit          = B("HoldToEdit", false);
            p.SlowKeysMs          = I("SlowKeysMs");
            p.DwellMs             = p.SlowKeysMs > 0 ? 0 : I("DwellMs");       // at most one of the two
            p.ShowTimingAnimation = B("ShowTimingAnimation", true);
            p.AlwaysOnTop         = B("AlwaysOnTop", true);
            p.HideTitlebar        = B("HideTitlebar", false);
            p.WordLearningEnabled = B("WordLearningEnabled", true);
            if (e.HasAttribute("CornerLabels")) p.CornerLabels = e.GetAttribute("CornerLabels") == "1";
            if (double.TryParse(e.GetAttribute("Opacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out double op)) p.Opacity = Math.Clamp(op, 0.2, 1.0);
            return p;
        }
    }
}
