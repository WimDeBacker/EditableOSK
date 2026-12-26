// PasswordFieldTests.cs — password fields (todo Priority 16).
//
//   • FieldJudge: what counts as a password field, also after "show password"
//   • the predictor: in a password field nothing is learned, suggested or corrected; the first letters typed before the answer are forgotten
//   • text with digits or odd signs in it is never learned, whatever the field
//   • UI Automation itself: the functions called by their place in the interface, with real fields

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_PasswordField()
        {
            Section("Password fields — nothing learned, suggested or corrected (todo Priority 16)");

            // ── The rules ──
            IntPtr win = (IntPtr)1, other = (IntPtr)2;
            FieldInfo F(string id, bool password = false, bool text = true, IntPtr? w = null) => new FieldInfo(true, password, text, id, w ?? win);
            var judge = new FieldJudge();
            Assert(judge.Judge(F("name")) == FieldKind.Normal, "an ordinary field is normal");
            Assert(judge.Judge(F("pw", password: true)) == FieldKind.Password, "a password field is one");
            Assert(judge.Judge(F("eye", text: false)) == FieldKind.Normal && judge.Judge(F("pw")) == FieldKind.Password, "after the button \"show password\" the field still is a password field");
            Assert(judge.Judge(F("mail", w: other)) == FieldKind.Normal && judge.Judge(F("pw")) == FieldKind.Password, "…also after a visit to another window");
            Assert(judge.Judge(FieldInfo.NoAnswer) == FieldKind.Unknown, "no answer: unknown");
            Assert(judge.Judge(F("name")) == FieldKind.Normal && judge.Judge(F("pw")) == FieldKind.Normal, "after another text field of the window it is looked at anew");

            // ── The predictor ──
            string dir = Path.Combine(Path.GetTempPath(), "osk_password_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string basePath = Path.Combine(dir, "t.wfq");
            bool savedLearning = WordDatabase.LearningEnabled;
            try
            {
                File.WriteAllText(basePath, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<WordDatabase version=\"1\" language=\"nl\">" +
                    "<Word value=\"de\" frequency=\"700\"/><Word value=\"boom\" frequency=\"40\"/><Word value=\"man\" frequency=\"50\"/></WordDatabase>");
                WordDatabase.LearningEnabled = true;
                WordDatabase.Load(basePath);

                var p = new WordPredictor(3);
                bool latched = false; var injected = new List<string>();
                p.ShiftLatchChanged += on => latched = on;
                p.InjectSend += s => injected.Add(s);
                void Type(string text) { foreach (char c in text) p.OnKeySent(c.ToString(), false); }
                bool Seen(string word) => WordDatabase.GetCandidates().Any(c => c.Word.Contains(word, StringComparison.OrdinalIgnoreCase)) || WordDatabase.GetLearnedWords().Any(l => l.Word.Contains(word, StringComparison.OrdinalIgnoreCase));
                bool Suggests() => p.Predictions.Any(w => w != "");

                p.OnSentenceStart();
                Assert(latched && Suggests(), "before: a capital is ready and there are suggestions");
                p.SetField(FieldKind.Pending);
                Assert(latched && Suggests(), "while the answer is awaited nothing changes on the keyboard");
                Type("gehe");
                p.SetField(FieldKind.Password);
                Assert(p.WordBuffer == "" && !Suggests(), "a password field: what was typed before the answer is forgotten, no suggestions");
                Type("im. geheim ");
                Assert(!Seen("gehe") && !Seen("im") && !Suggests() && p.WordBuffer == "", "nothing typed there is learned or suggested");
                Assert(injected.Count == 0 && !latched, "no space after the point and no capital");
                Assert(p.PrepareKey("j").Backspaces == 0 && p.PrepareKey(".").Before == "", "nothing is corrected");
                p.OnSentenceStart(); p.SetNextWordUpper(true); p.RefreshNow();
                Assert(!latched && !Suggests(), "a keyboard opened there gives no capital and no suggestions either");
                p.SetField(FieldKind.Pending);
                Assert(p.InPassword, "it stays a password field until the next field is known");

                p.SetField(FieldKind.Normal);
                Assert(Suggests() && !latched, "the next field: suggestions again, no capital");
                Type("tafel ");
                Assert(Seen("tafel"), "…and words are learned again");
                p.SetField(FieldKind.Password); Type("geheim"); p.OnKeySent("{ENTER}", false); p.SetField(FieldKind.Normal);
                Assert(latched && !Seen("geheim"), "after Enter in the password field a new sentence starts, with its capital");

                p = new WordPredictor(3);
                p.SetField(FieldKind.Unknown); Type("lamp ");
                Assert(!Seen("lamp") && Suggests(), "no answer: suggestions, but nothing is learned");
                p.SetField(FieldKind.Pending); Type("stoe"); p.SetField(FieldKind.Normal); Type("l ");
                Assert(Seen("stoel"), "a word begun before the answer is learned when the field turns out to be ordinary");

                // ── Digits and odd signs ──
                p.AutoTypography = false;
                Type("kat7hond vis$bloem x@merel ");
                Assert(!Seen("kat") && !Seen("hond") && !Seen("vis") && !Seen("bloem") && !Seen("merel"), $"text with a digit or an odd sign is not learned ({string.Join(", ", WordDatabase.GetCandidates().Select(c => c.Word))})");
                Type("ezel, (geit) 3 schapen ");
                Assert(Seen("ezel") && Seen("geit") && Seen("schapen"), "ordinary marks, and a number that stands apart, do not matter");
            }
            finally
            {
                WordDatabase.LearningEnabled = savedLearning;
                try { Directory.Delete(dir, true); } catch { }
            }

            // ── UI Automation ──
            var timeouts = FocusedFieldWatcher.TimeoutsForTest();
            Assert(timeouts == (1000u, 1000u), $"UI Automation takes the timeouts ({timeouts})");
            using var form = new Form { Text = "fields", StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), Size = new Size(260, 140), TopMost = true };
            var plain = new TextBox { Top = 10, Width = 200 };
            var secret = new TextBox { Top = 50, Width = 200, UseSystemPasswordChar = true };
            form.Controls.Add(plain); form.Controls.Add(secret);
            form.Show(); form.Activate(); Application.DoEvents();
            var a = FocusedFieldWatcher.AskWindowForTest(plain.Handle); var b = FocusedFieldWatcher.AskWindowForTest(secret.Handle);
            Assert(a.Known && !a.IsPassword && a.IsText, $"an ordinary text box ({a})");
            Assert(b.Known && b.IsPassword && b.IsText, $"a password box ({b})");
            Assert(a.Id != "" && b.Id != "" && a.Id != b.Id, $"every field has a number of its own ({a.Id} / {b.Id})");

            // The watcher itself needs the focus of the screen; a person at work can keep it from the test.
            var kinds = new List<FieldKind>(); int lost = 0;
            var log = new System.Text.StringBuilder(); var clock = System.Diagnostics.Stopwatch.StartNew();
            using (var watcher = new FocusedFieldWatcher(k => { lock (kinds) { kinds.Add(k); log.Append($" {clock.ElapsedMilliseconds}:{k}"); } }, ownWindowsToo: true))
            {
                FieldKind Last() { lock (kinds) return kinds.Count == 0 ? FieldKind.Pending : kinds[^1]; }
                // Gives the field the focus and waits for the report. Another program may take the focus back at once: then once more.
                bool Report(TextBox field, FieldKind wanted)
                {
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        TakeForeground(form); field.Focus();
                        lock (kinds) log.Append($" | {clock.ElapsedMilliseconds} {(field == secret ? "secret" : "plain")}:");
                        for (var end = DateTime.UtcNow.AddSeconds(3); DateTime.UtcNow < end && GetForegroundWindow() == form.Handle; System.Threading.Thread.Sleep(0))      // no pause: Windows asks this window many things in a row
                        {
                            Application.DoEvents();
                            if (field.Focused && Last() == wanted) return true;
                        }
                        if (GetForegroundWindow() == form.Handle) return false;      // the focus was there all the time: a real failure
                        lost++;
                    }
                    return false;
                }
                TakeForeground(form); plain.Focus(); watcher.Start();
                bool first = Report(plain, FieldKind.Normal), second = Report(secret, FieldKind.Password), third = Report(plain, FieldKind.Normal);
                if (lost >= 4) { Console.WriteLine($"  (the watcher was not tested: another window keeps the focus: {WindowClass(GetForegroundWindow())})"); return; }
                Assert(first,  $"the watcher reports the ordinary field ({Last()})");
                Assert(second, $"…the password field, by the change of focus alone (in ms:{log})");
                Assert(third,  $"…and the ordinary field again ({Last()})");
                lock (kinds) kinds.Clear();
                watcher.CheckSoon();
                Assert(Report(plain, FieldKind.Normal), "after a key it looks again");
            }
        }

        private static string WindowClass(IntPtr window) { var s = new System.Text.StringBuilder(200); GetClassName(window, s, 200); return s.ToString(); }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder text, int max);

        /// <summary>Makes a window of the test the active one of the screen, also when the tests were started from another program (Windows then refuses Activate).</summary>
        private static void TakeForeground(Form form)
        {
            uint mine = GetCurrentThreadId(), theirs = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            bool joined = theirs != 0 && theirs != mine && AttachThreadInput(mine, theirs, true);
            // A mouse event without movement: Windows lets the program that gave the last input take the foreground.
            mouse_event(1, 0, 0, 0, UIntPtr.Zero);
            try { SetForegroundWindow(form.Handle); form.Activate(); }
            finally { if (joined) AttachThreadInput(mine, theirs, false); }
            for (int i = 0; i < 20 && GetForegroundWindow() != form.Handle; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(1); }
            Application.DoEvents();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]   private static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [System.Runtime.InteropServices.DllImport("user32.dll")]   private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")]   private static extern bool SetForegroundWindow(IntPtr window);
        [System.Runtime.InteropServices.DllImport("user32.dll")]   private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [System.Runtime.InteropServices.DllImport("user32.dll")]   private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    }
}
