// LanguageRules.cs — the sentence and spacing rules of the language of a keyboard (todo 5.7), chosen by the language tag of the layout
// (LayoutMeta.Language, with a region: "nl", "fr-BE"). Only data and small questions about it live here; the word predictor (which sees every
// key that is typed) applies them.
//
//   • abbreviations: a point after one does not end the sentence (no automatic capital): "bv.", "Mr.", "p.ex.", "ecc.", "p.ej."
//   • opening characters: « „ “ ‘ ¿ ¡ ( [ { are followed by the word without a space and do not end or start a sentence
//   • French: a (no-break) space before ; : ! ? and inside « », a setting that depends on the region (fr-CA: only before ":"; fr-CH: off)
//
// Keyboard-language rules that make little difference (curly quotes, decimal separators, the typographic apostrophe) stay under I.4 in todo.md.

using System;
using System.Collections.Generic;
using System.Linq;

namespace OnScreenKeyboard
{
    /// <summary>How the French space before ; : ! ? and inside « » is used.</summary>
    internal enum FrenchSpacing { Off, ColonOnly, All }

    internal sealed class LanguageRules
    {
        /// <summary>The characters after which the next word follows without a space: opening quotes and brackets and the Spanish inverted marks.</summary>
        internal const string OpeningChars = "«„“‘¿¡([{";

        internal const char NarrowNoBreakSpace = ' ';
        internal const char NoBreakSpace       = ' ';

        /// <summary>No rules at all: what the predictor does for a layout without a language (and what it did before the rules existed).</summary>
        internal static readonly LanguageRules None = new LanguageRules("");

        /// <summary>The language tag as given ("fr-BE"), the language alone ("fr", lower case) and the region ("BE", upper case or "").</summary>
        internal string Tag { get; }
        internal string Language { get; }
        internal string Region { get; }

        private readonly string[] _abbreviations;

        private LanguageRules(string tag)
        {
            Tag = tag ?? "";
            var parts = Tag.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            Language = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";
            Region   = parts.Length > 1 ? parts[^1].ToUpperInvariant() : "";
            _abbreviations = AbbreviationsOf(Language);
        }

        private static readonly Dictionary<string, LanguageRules> Cache = new Dictionary<string, LanguageRules>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The rules of a language tag; an empty or unknown tag gives rules without abbreviations (the other rules are the same everywhere).</summary>
        internal static LanguageRules For(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return None;
            lock (Cache)
            {
                if (!Cache.TryGetValue(tag, out var r)) Cache[tag] = r = new LanguageRules(tag.Trim());
                return r;
            }
        }

        // ── Abbreviations (lower case, with the final point) ─────────────
        // Only those that are written with a point and followed by a word that is not a sentence start. A list per language; the
        // dotted ones ("o.a.", "e.g.") are also what the predictor looks at while they are being typed.

        private static string[] AbbreviationsOf(string language) => language switch
        {
            "nl" => new[] { "bv.", "b.v.", "bijv.", "enz.", "o.a.", "d.w.z.", "m.b.t.", "t.o.v.", "a.u.b.", "i.p.v.", "n.a.v.", "m.a.w.", "t.a.v.", "e.d.", "o.m.",
                            "ca.", "etc.", "dhr.", "mevr.", "mw.", "mr.", "dr.", "drs.", "ir.", "prof.", "blz.", "nr.", "vs.", "nl.", "resp.", "evt.", "tel." },
            "en" => new[] { "mr.", "mrs.", "ms.", "dr.", "prof.", "sr.", "jr.", "st.", "vs.", "etc.", "e.g.", "i.e.", "approx.", "no.", "inc.", "ltd.", "co.", "fig.",
                            "a.m.", "p.m.", "u.s.", "u.k.", "mt.", "ave.", "dept.", "est." },
            "fr" => new[] { "m.", "mme.", "mlle.", "mm.", "dr.", "pr.", "p.ex.", "c.-à-d.", "etc.", "cf.", "env.", "n°.", "no.", "p.", "pp.", "av.", "bd.", "st.", "ste.", "vol.", "éd.", "tel." },
            "it" => new[] { "ecc.", "sig.", "sigg.", "sig.ra", "dott.", "dr.", "prof.", "ing.", "avv.", "es.", "p.es.", "cfr.", "pag.", "pagg.", "n.", "tel.", "ca.", "fig.", "art.", "vs.", "s.p.a." },
            "es" => new[] { "p.ej.", "sr.", "sra.", "srta.", "srs.", "dr.", "dra.", "prof.", "etc.", "pág.", "págs.", "núm.", "tel.", "ud.", "uds.", "av.", "avda.", "c.p.", "ej.", "aprox.", "vs.", "cap.", "art." },
            _    => Array.Empty<string>(),
        };

        /// <summary>True when <paramref name="token"/> (the word with its final point, as typed: "Bv.", "o.a.") is an abbreviation of this language.</summary>
        internal bool IsAbbreviation(string token) =>
            !string.IsNullOrEmpty(token) && _abbreviations.Contains(token, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// True when <paramref name="typed"/> ("o.a": the letters and points typed so far) is the beginning of a dotted abbreviation of this
        /// language that is longer than what was typed ("o.a."): after "o." a letter that goes on with "o.a." means the point was not the end of
        /// a sentence.
        /// </summary>
        internal bool ContinuesAbbreviation(string typed)
        {
            if (string.IsNullOrEmpty(typed) || typed.IndexOf('.') < 0) return false;
            foreach (string a in _abbreviations)
                if (a.Length > typed.Length && a.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        // ── Opening characters ───────────────────────────────────────────

        internal static bool IsOpening(char c) => OpeningChars.IndexOf(c) >= 0;

        // ── French typography ────────────────────────────────────────────

        /// <summary>The French spacing that is on by default for a language tag: all of it for fr, fr-FR, fr-BE; only before ":" in fr-CA; off in fr-CH and in every other language.</summary>
        internal static FrenchSpacing DefaultFrenchSpacing(string tag)
        {
            var r = For(tag);
            if (r.Language != "fr") return FrenchSpacing.Off;
            return r.Region switch { "CH" => FrenchSpacing.Off, "CA" => FrenchSpacing.ColonOnly, _ => FrenchSpacing.All };
        }

        /// <summary>
        /// The space that goes before <paramref name="mark"/> in French, as a string (empty: none): a narrow no-break space before ; ! ?, a no-break space
        /// before : and before the closing guillemet ». Nothing for the other marks, or when the setting does not cover the mark.
        /// </summary>
        internal static string FrenchSpaceBefore(char mark, FrenchSpacing setting)
        {
            switch (mark)
            {
                case ';': case '!': case '?': return setting == FrenchSpacing.All ? NarrowNoBreakSpace.ToString() : "";
                case ':':                     return setting != FrenchSpacing.Off ? NoBreakSpace.ToString() : "";
                case '»':                     return setting == FrenchSpacing.All ? NoBreakSpace.ToString() : "";
                default:                      return "";
            }
        }

        // ── Words that are always written in a way the word lists do not show ──

        /// <summary>Dutch: the short forms ’s ’t ’k ’n ’m (of des, het, ik, een, mij) that can start a sentence; the capital goes on the next word.</summary>
        internal static bool IsDutchParticle(string letters) =>
            letters != null && letters.Length == 1 && "stknm".IndexOf(char.ToLowerInvariant(letters[0])) >= 0;

        /// <summary>True for the straight and the curly apostrophe.</summary>
        internal static bool IsApostrophe(char c) => c == '\'' || c == '’';

        /// <summary>True when the token is (the start of) a web or e-mail address: its points are part of it, not the end of a sentence.</summary>
        internal static bool IsWebOrMailAddress(string token) =>
            !string.IsNullOrEmpty(token) &&
            (token.Contains('@') || token.StartsWith("www", StringComparison.OrdinalIgnoreCase) || token.StartsWith("http", StringComparison.OrdinalIgnoreCase));
    }
}
