// LearnedWordsTests.cs — removing a learned word (todo Priority 10): Edit Keyboard › Word prediction › Learned words….
//
//   • the list: every word the program added itself, and every base word the person used, most used first
//   • a new word goes completely (with its own pairs and the learned pairs that lead to it); a base word only gets its use back to 0
//   • the predictions change at once, the saved file no longer has it, and typing it again learns it from the start
//   • the dialog (through the WordPredictionBackend seam) and the button in Edit Keyboard

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_LearnedWords()
        {
            Section("Learned words — list and remove a word word prediction learned (todo Priority 10)");

            string dir = Path.Combine(Path.GetTempPath(), "osk_learned_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string basePath = Path.Combine(dir, "t.wfq");
            string overlay  = WordDatabase.GetOverlayPath(basePath);
            const string head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n";
            try
            {
                File.WriteAllText(basePath, head + "<WordDatabase version=\"1\" language=\"nl\">" +
                    "<Word value=\"de\" frequency=\"700\"><Next value=\"man\" frequency=\"5\"/></Word>" +
                    "<Word value=\"ben\" frequency=\"627\"/><Word value=\"boom\" frequency=\"40\"/><Word value=\"man\" frequency=\"50\"/>" +
                    "</WordDatabase>");
                File.WriteAllText(overlay, head + "<WordDatabaseOverlay version=\"1\" language=\"nl\">" +
                    "<Candidates><Candidate value=\"kapstok\" count=\"1\"/></Candidates>" +
                    "<PersonalUse value=\"ben\" count=\"2\"/>" +
                    "<NewWord value=\"bv\" frequency=\"3\" personalUse=\"3\"><Next value=\"man\" frequency=\"1\" personalUse=\"1\"/></NewWord>" +
                    "<NewWord value=\"wasbeer\" frequency=\"1\" personalUse=\"0\"/>" +
                    "<PairUse word=\"de\" next=\"man\" count=\"2\"/>" +
                    "<NewPair word=\"de\" next=\"bv\" frequency=\"1\" personalUse=\"4\"/>" +
                    "</WordDatabaseOverlay>");
                WordDatabase.LearningEnabled = true;
                WordDatabase.Load(basePath);
                Assert(WordDatabase.IsLoadedFor(basePath), "the test database loads");

                // ── The list ──
                var learned = WordDatabase.GetLearnedWords();
                Assert(learned.Select(l => (l.Word, l.Count, l.IsNew)).SequenceEqual(new[] { ("bv", 3, true), ("ben", 2, false), ("wasbeer", 0, true) }),
                    $"the learned words, most used first: new words (also one with no use) and used base words; unused base words and candidates are not listed ({string.Join(", ", learned)})");
                Assert(WordDatabase.GetPredictions(null, "b", false, 3).First() == "bv", "before: the learned bv comes before ben (the owner's example)");
                Assert(WordDatabase.GetPredictions("de", "", false, 5).Contains("bv"), "before: bv is suggested after de (a learned pair)");

                // ── A new word goes completely ──
                Assert(WordDatabase.ForgetWord("bv"), "a learned new word can be removed");
                Assert(!WordDatabase.GetLearnedWords().Any(l => l.Word == "bv"), "…it is no longer listed");
                var afterB = WordDatabase.GetPredictions(null, "b", false, 3);
                Assert(afterB.First() == "ben" && !afterB.Contains("bv"), $"…ben comes first again and bv is not suggested ({string.Join(", ", afterB)})");
                var afterDe = WordDatabase.GetPredictions("de", "", false, 5);
                Assert(!afterDe.Contains("bv") && afterDe.Contains("man"), $"…not after de either; the base pair de → man stays ({string.Join(", ", afterDe)})");
                Assert(!WordDatabase.ForgetWord("bv"), "removing it a second time does nothing");

                // ── A base word: only its use goes ──
                Assert(WordDatabase.ForgetWord("ben"), "a used base word can be removed");
                Assert(!WordDatabase.GetLearnedWords().Any(l => l.Word == "ben"), "…it is no longer listed");
                Assert(WordDatabase.GetPredictions(null, "b", false, 3).Contains("ben"), "…but it stays in the word list and is still suggested");
                Assert(!WordDatabase.ForgetWord("boom") && !WordDatabase.ForgetWord("onbekend") && !WordDatabase.ForgetWord("") && !WordDatabase.ForgetWord("kapstok"),
                    "an unused base word, an unknown word, an empty string and a candidate are not learned words: nothing happens");
                Assert(WordDatabase.IsDirty, "a removal is a change to save");

                // ── Saved: the file no longer has them ──
                WordDatabase.SaveNow();
                var root = XDocument.Load(overlay).Root;
                Assert(!root.Elements("NewWord").Any(e => (string)e.Attribute("value") == "bv"), "the saved file has no bv");
                Assert(!root.Elements("NewPair").Any(e => (string)e.Attribute("next") == "bv"), "…and no learned pair leading to it");
                Assert(!root.Elements("PersonalUse").Any(e => (string)e.Attribute("value") == "ben"), "…and no use of ben");
                Assert(root.Elements("PairUse").Any(e => (string)e.Attribute("word") == "de" && (string)e.Attribute("next") == "man" && (int)e.Attribute("count") == 2) &&
                       root.Descendants("Candidate").Any(e => (string)e.Attribute("value") == "kapstok") &&
                       root.Elements("NewWord").Any(e => (string)e.Attribute("value") == "wasbeer"),
                    "everything else learned stays (a pair's use, the candidates, the other new word)");
                WordDatabase.Load(basePath);
                Assert(WordDatabase.GetLearnedWords().Select(l => l.Word).SequenceEqual(new[] { "wasbeer" }), "loaded again: the removed words stay removed");

                // ── Typed again: learned from the start ──
                WordDatabase.RecordWord(null, "bv");
                Assert(WordDatabase.GetCandidates().Any(c => c.Word == "bv" && c.Count == 1) && !WordDatabase.GetLearnedWords().Any(l => l.Word == "bv"),
                    "typing bv again makes it a candidate seen once, not a learned word");

                // ── Single letters are never learned (owner, 2026-12-20: "o" of "o.a." showed up in the list) ──
                for (int i = 0; i < 4; i++) { WordDatabase.RecordWord("de", "o"); WordDatabase.RecordWord(null, "x"); WordDatabase.RecordWord("o", "man"); }
                Assert(!WordDatabase.GetLearnedWords().Any(l => l.Word.Length == 1) && !WordDatabase.GetCandidates().Any(c => c.Word.Length == 1),
                    "a single letter typed four times is no learned word and no candidate");
                Assert(!WordDatabase.GetPredictions("de", "", false, 10).Contains("o"), "…and no learned pair leads to it");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            // A learned file of an older version that holds single letters: read without them, and saved without them.
            dir = Path.Combine(Path.GetTempPath(), "osk_learned_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            basePath = Path.Combine(dir, "t.wfq");
            overlay  = WordDatabase.GetOverlayPath(basePath);
            try
            {
                File.WriteAllText(basePath, head + "<WordDatabase version=\"1\" language=\"nl\">" +
                    "<Word value=\"de\" frequency=\"700\"/><Word value=\"o\" frequency=\"30\"/><Word value=\"man\" frequency=\"50\"/></WordDatabase>");
                File.WriteAllText(overlay, head + "<WordDatabaseOverlay version=\"1\" language=\"nl\">" +
                    "<Candidates><Candidate value=\"q\" count=\"2\"/><Candidate value=\"kapstok\" count=\"1\"/></Candidates>" +
                    "<PersonalUse value=\"o\" count=\"5\"/><PersonalUse value=\"man\" count=\"2\"/>" +
                    "<NewWord value=\"a\" frequency=\"4\" personalUse=\"4\"><Next value=\"man\" frequency=\"1\" personalUse=\"1\"/></NewWord>" +
                    "<NewWord value=\"wasbeer\" frequency=\"3\" personalUse=\"3\"><Next value=\"b\" frequency=\"1\" personalUse=\"2\"/></NewWord>" +
                    "<NewPair word=\"de\" next=\"z\" frequency=\"1\" personalUse=\"3\"/>" +
                    "</WordDatabaseOverlay>");
                WordDatabase.Load(basePath);
                var learned = WordDatabase.GetLearnedWords();
                Assert(learned.Select(l => l.Word).OrderBy(w => w).SequenceEqual(new[] { "man", "wasbeer" }) && WordDatabase.GetCandidates().Select(c => c.Word).SequenceEqual(new[] { "kapstok" }),
                    $"an older learned file: its single letters are left out, the rest is read ({string.Join(", ", learned)})");
                Assert(WordDatabase.GetPredictions(null, "o", false, 3).Contains("o"), "a single letter of the base list is still suggested (only its learned use is gone)");
                Assert(!WordDatabase.GetPredictions("de", "", false, 10).Contains("z") && !WordDatabase.GetPredictions("wasbeer", "", false, 10).Contains("b"),
                    "learned pairs leading to a single letter are left out too");
                WordDatabase.SaveNow();
                string saved = File.ReadAllText(overlay);
                Assert(!System.Text.RegularExpressions.Regex.IsMatch(saved, "(value|next)=\"\\w\""), "saved again: the file holds no single letter");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }

            // ── The dialog ──
            {
                var words = new List<(string Word, int Count, bool IsNew)> { ("bv", 3, true), ("ben", 2, false), ("wasbeer", 1, true) };
                var forgotten = new List<string>();
                var be = FakeBackend();
                be.LearnedWords = () => words.ToList();
                be.Forget = w => { forgotten.Add(w); return words.RemoveAll(x => x.Word == w) > 0; };
                using var d = new LearnedWordsDialog(be);
                var list = Priv<TouchList>(d, "_list");
                var detail = Priv<System.Windows.Forms.Label>(d, "_detail");
                var remove = Priv<FluentButton>(d, "_btnRemove");
                void Remove() => typeof(LearnedWordsDialog).GetMethod("RemoveSelected", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(d, null);
                Assert(list.Items.Count == 3 && (string)list.Items[0] == "bv (3)" && list.SelectedIndex == 0 && remove.Enabled,
                    "the dialog lists the words with their use, the first is selected and Remove is on");
                Assert(detail.Text == Lang.T("learned: new word"), "a new word: the line under the list says Remove forgets it completely");
                list.SelectedIndex = 1;
                Assert(detail.Text == Lang.T("learned: base word"), "a base word: the line says its use goes back to 0");
                Remove();
                Assert(forgotten.SequenceEqual(new[] { "ben" }) && d.Removed == 1, "Remove forgets the selected word");
                Assert(list.Items.Count == 2 && (string)list.Items[1] == "wasbeer (1)" && list.SelectedIndex == 1, "the list is filled again and the next row is selected, so Remove can be pressed again");
                Remove(); Remove();
                Assert(d.Removed == 3 && list.Items.Count == 0 && !remove.Enabled && detail.Text == "" && list.EmptyText == Lang.T("learned: none"),
                    "the last word removed: an empty list that says so, Remove is off");
            }

            // ── The button in Personal settings ──
            {
                var be = FakeBackend();
                var words = new List<(string Word, int Count, bool IsNew)> { ("bv", 3, true) };
                be.LearnedWords = () => words.ToList();
                be.Forget = w => words.RemoveAll(x => x.Word == w) > 0;
                int candidateReads = 0;
                be.Candidates = () => { candidateReads++; return new List<(string, int)>(); };
                using var f = PersonalEditor(backend: be);
                var btn = Priv<FluentButton>(f, "_btnWPLearned");
                Assert(btn != null && btn.Enabled && btn.Text.Replace("&", "") == Lang.T("wp: Learned words…"), "Word prediction has Learned words…, on when a database is loaded");
                int before = candidateReads;
                f.LearnedWordsShow = dlg => typeof(LearnedWordsDialog).GetMethod("RemoveSelected", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(dlg, null);
                f.ShowLearnedWords();
                Assert(words.Count == 0 && candidateReads > before, "a word removed in the window: the tab shows its data again afterwards");
            }
            {
                var be = FakeBackend(); be.IsLoaded = () => false;
                using var f = PersonalEditor(backend: be);
                Assert(!Priv<FluentButton>(f, "_btnWPLearned").Enabled, "no database loaded: Learned words… is off");
            }
        }
    }
}
