// LanguageRulesTests.cs — todo 5.7: the sentence and spacing rules of the language of a keyboard. The predictor is driven as the keyboard drives it
// (PrepareKey before a key is sent, OnKeySent after) against a small model of the text that arrives in the other program.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        /// <summary>The text a typist produces with the predictor in the loop, as KeyboardForm.HandleNormalClick sends it.</summary>
        private sealed class TypeSim
        {
            public readonly WordPredictor P;
            public readonly StringBuilder Text = new StringBuilder();
            public bool Latched;                      // the Shift the program latches for the capital of a sentence

            internal TypeSim(string language, FrenchSpacing french = FrenchSpacing.Off)
            {
                P = new WordPredictor(3) { Rules = LanguageRules.For(language), FrenchSpacing = french };
                P.InjectSend += s => Text.Append(s);
                P.ShiftLatchChanged += l => Latched = l;
                P.OnSentenceStart();
            }

            public void Key(string raw)
            {
                string sent = raw;
                if (Latched && raw.Length == 1 && char.IsLetter(raw[0])) sent = raw.ToUpperInvariant();
                var prep = P.PrepareKey(sent, Latched ? raw : null);
                if (prep.UseUnshifted) { Latched = false; sent = raw; }
                if (prep.ForceUpper) sent = sent.ToUpperInvariant();
                Latched = false;                                           // a key uses up the one-shot Shift
                for (int i = 0; i < prep.Backspaces && Text.Length > 0; i++) Text.Length--;
                Text.Append(prep.Before);
                if (sent == "{ENTER}") Text.Append('\n'); else if (sent != "{BACKSPACE}") Text.Append(sent);
                P.OnKeySent(sent, sent != raw);
            }

            // A space typed right after . , ; : ! ? … is left out: the program has put one there (this person relies on that), so the test strings
            // can be written as ordinary text.
            public TypeSim Type(string s)
            {
                char prev = '\0';
                foreach (char c in s)
                {
                    bool autoSpaced = ".,;:!?…".IndexOf(prev) >= 0;
                    prev = c;
                    if (c == ' ' && autoSpaced) continue;
                    Key(c == '\n' ? "{ENTER}" : c.ToString());
                }
                return this;
            }
            public override string ToString() => Text.ToString();
        }

        private static void T_LanguageRules()
        {
            Section("Language rules — abbreviations do not end a sentence (5.7.2)");
            Assert(new TypeSim("nl").Type("dat is bv. een test").ToString() == "Dat is bv. een test", "nl: no capital after 'bv.'");
            Assert(new TypeSim("nl").Type("dat is mat. een test").ToString() == "Dat is mat. Een test", "nl: a point after an ordinary word still ends the sentence");
            Assert(new TypeSim("nl").Type("dit o.a. nu").ToString() == "Dit o.a. nu", "nl: the dotted 'o.a.' is typed without spaces and gives no capital");
            Assert(new TypeSim("nl").Type("ik wil enz. doen").ToString() == "Ik wil enz. doen", "nl: 'enz.'");
            Assert(new TypeSim("en").Type("see mr. smith").ToString() == "See mr. smith", "en: 'mr.' (the name after it is typed as the person wants it)");
            Assert(new TypeSim("en").Type("see e.g. this").ToString() == "See e.g. this", "en: 'e.g.'");
            Assert(new TypeSim("fr").Type("voir p.ex. ceci").ToString() == "Voir p.ex. ceci", "fr: 'p.ex.'");
            Assert(new TypeSim("it").Type("e cosi ecc. via").ToString() == "E cosi ecc. via", "it: 'ecc.'");
            Assert(new TypeSim("es").Type("ver p.ej. esto").ToString() == "Ver p.ej. esto", "es: 'p.ej.'");
            Assert(new TypeSim("").Type("dat is bv. een").ToString() == "Dat is bv. Een", "a layout without a language has no abbreviations (what it always did)");
            foreach (var lang in new[] { "nl", "en", "fr", "it", "es" })
                Assert(new TypeSim(lang).Type("let op: dit").ToString() == "Let op: dit", $"{lang}: a colon does not start a new sentence");
            var en = LanguageRules.For("en");
            Assert(en.IsAbbreviation("Mr.") && en.IsAbbreviation("E.G.") && !en.IsAbbreviation("Mr") && !en.IsAbbreviation("the."), "en: abbreviations are found whatever their case, with the point");
            Assert(LanguageRules.For("nl").ContinuesAbbreviation("o.a") && !LanguageRules.For("nl").ContinuesAbbreviation("o.x") && !LanguageRules.For("nl").ContinuesAbbreviation("o"),
                "nl: 'o.a' goes on as 'o.a.'; 'o.x' and a word without a point do not");

            Section("Language rules — opening characters (5.7.1, 5.7.3)");
            Assert(new TypeSim("es").Type("¿que tal?").ToString() == "¿Que tal? ", "es: the word after ¿ at the start of a sentence has a capital");
            Assert(new TypeSim("es").Type("dime, ¿que tal?").ToString() == "Dime, ¿que tal? ", "es: inside a sentence the word after ¿ has none");
            Assert(new TypeSim("es").Type("bien. ¡hola!").ToString() == "Bien. ¡Hola! ", "es: after a full stop ¡ keeps the capital for the next word");
            Assert(new TypeSim("nl").Type("(het is zo)").ToString() == "(Het is zo)", "an opening bracket at the start of a sentence: the capital goes to the next word");
            Assert(new TypeSim("nl").Type("dat is (het is zo)").ToString() == "Dat is (het is zo)", "an opening bracket in a sentence: no capital, no space after it");
            Assert(new TypeSim("nl").Type("hij zei „ja” en").ToString() == "Hij zei „ja” en", "„ is opening, ” closes");
            foreach (char o in LanguageRules.OpeningChars)
                Assert(new TypeSim("nl").Type(o + "hoi").ToString() == o + "Hoi", $"opening character {o}: no space, the capital for the next word");
            {
                var p = new TypeSim("nl").P;
                typeof(WordPredictor).GetField("_lastActionWasPrediction", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(p, true);
                Assert(p.PrepareKey("(").Backspaces == 0, "after a chosen suggestion and its space an opening bracket keeps the space (word (…)");
                Assert(p.PrepareKey(")").Backspaces == 1 && p.PrepareKey(".").Backspaces == 1, "after a chosen suggestion a closing mark takes the space away, as it always did");
                Assert(p.PrepareKey("}").Backspaces == 1 && p.PrepareKey("{").Backspaces == 0, "the same for the AltGr braces: } takes the space away, { keeps it");
            }
            {
                var key  = new KeyProps("à", "à", "0", "0", "}", "}");
                var bare = new KeyProps(".", ".", ":", ":");
                bool Typed(KeyProps k, bool ctrl, bool alt, bool altGr) => KeyboardForm.IsTypedText(k, ctrl, alt, altGr, out _);
                Assert(Typed(key, false, false, true) && KeyboardForm.IsTypedText(key, false, false, true, out bool ch) && ch,
                    "AltGr on a key with an AltGr character types text: the language rules apply");
                Assert(Typed(key, false, true, true), "also with Alt latched: the AltGr character is sent without it");
                Assert(!Typed(bare, false, false, true), "AltGr on a key without an AltGr character is sent as Alt: a shortcut, no rules");
                Assert(!Typed(key, true, false, true) && !Typed(bare, true, false, false) && !Typed(key, false, true, false), "Ctrl or Alt: a shortcut, no rules");
                Assert(KeyboardForm.IsTypedText(bare, false, false, false, out bool none) && !none && KeyboardForm.IsTypedText(key, false, false, false, out bool off) && !off,
                    "without AltGr the key types text, and it is not an AltGr character");
            }
            Assert(LanguageRules.IsOpening('¿') && LanguageRules.IsOpening('«') && !LanguageRules.IsOpening('»') && !LanguageRules.IsOpening(')') && !LanguageRules.IsOpening('.'),
                "the opening characters are « „ “ ‘ ¿ ¡ ( [ {, not their closing partners");

            Section("Language rules — Dutch IJ, 's and 't (5.7.4)");
            Assert(new TypeSim("nl").Type("ijsland").ToString() == "IJsland", "nl: a capital I and j is IJ");
            Assert(new TypeSim("nl").Type("ik ijs").ToString() == "Ik ijs", "nl: ij in the middle of a sentence stays as typed");
            Assert(new TypeSim("en").Type("ijsland").ToString() == "Ijsland", "other languages do not change it");
            Assert(new TypeSim("nl").Type("'s avonds").ToString() == "'s Avonds", "nl: after 's at the start of a sentence the next word has the capital");
            Assert(new TypeSim("nl").Type("’t huis").ToString() == "’t Huis", "nl: the curly apostrophe works the same");
            Assert(new TypeSim("nl").Type("'k heb").ToString() == "'k Heb", "nl: 'k");
            Assert(new TypeSim("nl").Type("'n boek").ToString() == "'n Boek", "nl: 'n");
            Assert(new TypeSim("nl").Type("dat is 's avonds").ToString() == "Dat is 's avonds", "nl: inside a sentence the next word has no capital");

            Section("Language rules — French space before ; : ! ? and inside « » (5.7.5)");
            string N = " ", B = " ";
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("ca va?").ToString() == $"Ca va{N}? ", "fr: a narrow no-break space before ?");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("ca va ?").ToString() == $"Ca va{N}? ", "fr: a space the person typed is replaced by it");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("oui; non! voila: bon").ToString() == $"Oui{N}; non{N}! Voila{B}: bon", "fr: ; and ! get the narrow space, : the ordinary no-break space");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("a 10:30").ToString() == "A 10:30", "fr: no space in a time");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("«bonjour»").ToString() == $"«{B}Bonjour{B}»", "fr: a no-break space inside « », the capital goes to the word");
            Assert(new TypeSim("fr", FrenchSpacing.ColonOnly).Type("ca va? oui: non").ToString() == $"Ca va? Oui{B}: non", "fr-CA: only before the colon");
            Assert(new TypeSim("fr", FrenchSpacing.Off).Type("ca va?").ToString() == "Ca va? ", "off: nothing is added");
            Assert(new TypeSim("nl", FrenchSpacing.Off).Type("is het zo?").ToString() == "Is het zo? ", "other languages do not have it");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("?").ToString() == "? ", "fr: no space at the start of a line");
            foreach (var address in new[] { "www.site.fr/page?", "www.site.fr/ma_page?", "https://site.fr/a?", "nom@site.fr!" })
                Assert(new TypeSim("fr", FrenchSpacing.All).Type("voir " + address).ToString() == $"Voir {address} ", $"fr: no space before the mark in {address}");
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("voir www.site.fr:").ToString() == "Voir www.site.fr: ", "fr: nor before the colon of a port");
            foreach (var lang in new[] { "fr", "nl" })
            {
                var spacing = lang == "fr" ? FrenchSpacing.All : FrenchSpacing.Off;
                Assert(new TypeSim(lang, spacing).Type("c:\\").ToString() == "C:\\", $"{lang}: no spaces around the colon of a drive path");
                Assert(new TypeSim(lang, spacing).Type("a d:/").ToString() == "A d:/", $"{lang}: also with a forward slash, inside a sentence");
            }
            Assert(new TypeSim("fr", FrenchSpacing.All).Type("il y a: oui").ToString() == $"Il y a{B}: oui", "fr: a word of one letter before a colon keeps the French space");
            Assert(LanguageRules.DefaultFrenchSpacing("fr") == FrenchSpacing.All && LanguageRules.DefaultFrenchSpacing("fr-FR") == FrenchSpacing.All
                && LanguageRules.DefaultFrenchSpacing("fr-BE") == FrenchSpacing.All && LanguageRules.DefaultFrenchSpacing("fr-CA") == FrenchSpacing.ColonOnly
                && LanguageRules.DefaultFrenchSpacing("fr-CH") == FrenchSpacing.Off && LanguageRules.DefaultFrenchSpacing("nl-BE") == FrenchSpacing.Off && LanguageRules.DefaultFrenchSpacing("") == FrenchSpacing.Off,
                "the region decides the default: fr, fr-FR, fr-BE all; fr-CA colon only; fr-CH and other languages none");
            Assert(LanguageRules.FrenchSpaceBefore('!', FrenchSpacing.All) == N && LanguageRules.FrenchSpaceBefore(':', FrenchSpacing.ColonOnly) == B
                && LanguageRules.FrenchSpaceBefore('?', FrenchSpacing.ColonOnly) == "" && LanguageRules.FrenchSpaceBefore('.', FrenchSpacing.All) == "",
                "the space before each mark");

            Section("Language rules — an ellipsis does not break the sentence (5.7.6)");
            foreach (var lang in new[] { "nl", "en", "fr", "it", "es" })
                Assert(new TypeSim(lang).Type("wacht... ik").ToString() == "Wacht... ik", $"{lang}: three points stay together, one space after them and no capital");
            Assert(new TypeSim("nl").Type("wacht.. ik").ToString() == "Wacht.. Ik", "two points: the Shift is latched again (for a third point), so a word after them gets the capital");
            {
                // AZERTY: the point is a Shift character. One Shift for the first point; the program latches it again after the first and
                // the second point, so that the whole ellipsis needs no other Shift, and takes it away after the third.
                var s = new TypeSim("nl").Type("wacht.");
                Assert(s.Latched, "after one point the Shift is latched (a new sentence)");
                s.Type(".");
                Assert(s.Latched && s.P.ShiftShouldBeLatched, "after two points the Shift is latched again, for the third point");
                s.Type(".");
                Assert(!s.Latched && !s.P.ShiftShouldBeLatched && s.ToString() == "Wacht... ", "after the third point the Shift is off and the ellipsis is together");
                s.Type(".");
                Assert(!s.Latched && s.ToString() == "Wacht.... ", "a fourth point: still no Shift, no capital");

                // QWERTY: with the latched Shift the point key would type ">"; inside the ellipsis the point is sent without the Shift.
                s = new TypeSim("en").Type("wait..");
                Assert(s.Latched && s.P.PrepareKey(">", ".").UseUnshifted, "QWERTY: the third point is sent without the Shift latched after two points");
            }
            Assert(new TypeSim("nl").Type("echt? ja").ToString() == "Echt? Ja", "a question mark still ends the sentence");
            {
                var s = new TypeSim("nl").Type("wacht...");
                Assert(!s.P.NextWordUpper, "after an ellipsis the predictor does not expect a capital");
                s = new TypeSim("nl").Type("wacht…");
                Assert(s.ToString() == "Wacht… " && !s.P.NextWordUpper, "a typed … gets its space and no capital either");
            }

            Section("Language rules — marks inside a number or an address (5.7.7)");
            Assert(new TypeSim("nl").Type("pi is 3,5 en").ToString() == "Pi is 3,5 en", "3,5: no space after the comma, a digit follows");
            Assert(new TypeSim("nl").Type("om 10:30 uur").ToString() == "Om 10:30 uur", "10:30");
            Assert(new TypeSim("nl").Type("op 12.03.2026 gaat").ToString() == "Op 12.03.2026 gaat", "12.03.2026: no spaces, no capital");
            Assert(new TypeSim("nl").Type("in 2020. we").ToString() == "In 2020. We", "a point after a number still ends the sentence when a letter follows");
            Assert(new TypeSim("nl").Type("in 2020, we").ToString() == "In 2020, we", "a comma after a number still gets its space when a letter follows");
            Assert(new TypeSim("nl").Type("zie www.site.nl nu").ToString() == "Zie www.site.nl nu", "a web address: no spaces, no capitals after its points");
            Assert(new TypeSim("nl").Type("mail naam@site.com nu").ToString() == "Mail naam@site.com nu", "an e-mail address");
            Assert(new TypeSim("nl").Type("zie https://x.nl nu").ToString() == "Zie https://x.nl nu", "https://");
            Assert(new TypeSim("nl").Type("ja. nee").ToString() == "Ja. Nee", "an ordinary sentence is as before");
            Assert(new TypeSim("nl").Type("a, b; c: d").ToString() == "A, b; c: d", "ordinary commas, semicolons and colons are as before");

            Section("Language rules — English I, Spanish dialogue dash (5.7.8, 5.7.9)");
            Assert(new TypeSim("en").Type("so i am").ToString() == "So I am", "en: a lone i becomes I at the end of the word");
            Assert(new TypeSim("en").Type("so i'm here").ToString() == "So I'm here", "en: and before the apostrophe of i'm");
            Assert(new TypeSim("en").Type("so am i. ok").ToString() == "So am I. Ok", "en: and before a point");
            Assert(new TypeSim("en").Type("so i.e. this").ToString() == "So i.e. this", "en: the point of 'i.e.' does not leave a capital I behind");
            Assert(new TypeSim("en").Type("i.e. this").ToString() == "I.e. this", "en: at the start of a sentence 'i.e.' keeps the capital of the sentence");
            Assert(new TypeSim("en").Type("so am i.. ok").ToString() == "So am I.. Ok", "en: two points after a lone i keep the I");
            Assert(new TypeSim("en").Type("so am i... ok").ToString() == "So am I... ok", "en: an ellipsis after a lone i keeps the I");
            Assert(new TypeSim("en").Type("see (i) and [i] now").ToString() == "See (i) and [i] now", "en: the list marker (i) is not changed");
            Assert(new TypeSim("en").Type("(so am i) yes").ToString() == "(So am I) yes", "en: a lone i that ends a bracketed sentence is");
            Assert(new TypeSim("en").Type("see (i think) so").ToString() == "See (I think) so", "en: and one that starts the words in brackets");
            Assert(new TypeSim("en").Type("it is in").ToString() == "It is in", "en: other words that start with or contain i are not touched");
            Assert(new TypeSim("en").Type("hi i").ToString() == "Hi i", "en: the i is only changed when its word ends");
            Assert(new TypeSim("nl").Type("so i am").ToString() == "So i am", "other languages do not change a lone i");
            Assert(new TypeSim("es").Type("hola\n—hola").ToString() == "Hola\n—Hola", "es: the word after the dialogue dash at the start of a line has a capital");
            Assert(new TypeSim("es").Type("dijo, —hola").ToString() == "Dijo, —hola", "es: a dash inside a line does not");

            Section("Language rules — the French spacing is the person's choice (user.xml)");
            string saved = UserData.DirectoryOverride;
            string dir = Path.Combine(Path.GetTempPath(), "osk_lr_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                UserData.DirectoryOverride = dir; UserSettings.Reset();
                Assert(UserSettings.FrenchSpacingFor("fr-BE") == FrenchSpacing.All && UserSettings.FrenchSpacingFor("fr-CA") == FrenchSpacing.ColonOnly, "no choice made: the region decides");
                UserSettings.SetFrenchSpacing(false, "fr-BE");
                Assert(UserSettings.FrenchSpacingFor("fr-BE") == FrenchSpacing.Off, "switched off: none, for every French tag");
                UserSettings.Reset();
                Assert(UserSettings.FrenchSpacingFor("fr-FR") == FrenchSpacing.Off, "the choice is kept in user.xml");
                UserSettings.SetFrenchSpacing(true, "fr-FR");
                Assert(UserSettings.FrenchSpacingFor("fr-CA") == FrenchSpacing.ColonOnly, "switched on again in a region that has it: back to following the region");
                UserSettings.SetFrenchSpacing(true, "fr-CH");
                UserSettings.Reset();
                Assert(UserSettings.FrenchSpacingFor("fr-CH") == FrenchSpacing.All, "switched on in fr-CH, which has none by default: all of it");
                UserSettings.SetScan(new ScanSettings { Enabled = true });
                UserSettings.Reset();
                Assert(UserSettings.FrenchSpacingFor("fr-CH") == FrenchSpacing.All && UserSettings.Scan.Enabled, "saving the scan settings does not lose the French choice");
            }
            finally { UserData.DirectoryOverride = saved; UserSettings.Reset(); try { Directory.Delete(dir, true); } catch { } }

            Section("Typing switches — automatic capitals and spaces off, no space after a suggestion (5.7.14)");
            Assert(new TypeSim("nl").Type("’s avonds").ToString() == "’s Avonds", "nl: the capital comes after ’s at the start of a sentence");
            {
                var t = new TypeSim("nl");
                t.P.SetNextWordUpper(false); t.Latched = false;           // Shift switched off by hand, to type the apostrophe
                Assert(t.Type("’s avonds").ToString() == "’s Avonds", "nl: also after Shift was switched off by hand");
            }
            {
                var t = new TypeSim("nl");
                t.P.AutoTypography = false;
                t.P.OnSentenceStart();
                foreach (char c in "ja. nee,dat\nis") t.Key(c == '\n' ? "{ENTER}" : c.ToString());      // every key, the spaces too
                Assert(!t.Latched && t.ToString() == "ja. nee,dat\nis","switched off: no capitals and no added spaces, exactly what is pressed");
                Assert(new TypeSim("en") { P = { AutoTypography = false } }.Type("so i am").ToString() == "so i am", "…and none of the language rules");
            }

            Section("Typing switches and the theme are the person's (user.xml)");
            string dir2 = Path.Combine(Path.GetTempPath(), "osk_ts_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir2);
            try
            {
                UserData.DirectoryOverride = dir2; UserSettings.Reset();
                Assert(UserSettings.AutoTypography && UserSettings.SpaceAfterPrediction && UserSettings.Theme == ToolbarTheme.Dark, "the defaults: both switches on, dark");
                UserSettings.SetAutoTypography(false); UserSettings.SetSpaceAfterPrediction(false); UserSettings.SetTheme(ToolbarTheme.Light);
                UserSettings.Reset();
                Assert(!UserSettings.AutoTypography && !UserSettings.SpaceAfterPrediction && UserSettings.Theme == ToolbarTheme.Light, "all three are kept");
            }
            finally { UserData.DirectoryOverride = saved; UserSettings.Reset(); try { Directory.Delete(dir2, true); } catch { } }

            Section("Language rules — the French box in Edit Keyboard (Language)");
            using (var f = new KeyboardEditorForm(new VisualTheme(), new WindowState(), new LayoutMeta { Language = "fr-BE" }, null))
            {
                DevGallery.Show(f);
                var chk = Priv<TouchCheckBox>(f, "_chkFrenchSpacing");
                Assert(chk.Enabled && chk.Checked, "a French keyboard: the box is enabled and on (fr-BE has it by default)");
                chk.Checked = false;
                Assert(f.ApplyForTest() && f.ResultFrenchSpacingOn == false, "unticked: the result says off");
            }
            using (var f = new KeyboardEditorForm(new VisualTheme(), new WindowState(), new LayoutMeta { Language = "nl" }, null))
            {
                DevGallery.Show(f);
                var chk = Priv<TouchCheckBox>(f, "_chkFrenchSpacing");
                Assert(!chk.Enabled && !chk.Checked, "a Dutch keyboard: the box is disabled and off");
                Assert(f.ApplyForTest() && f.ResultFrenchSpacingOn == null, "and the result says nothing about it");
            }
        }
    }
}
