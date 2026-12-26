// WordPredictor.cs — testable word-prediction state machine
//
// Extracted from KeyboardForm so the prediction logic can be unit-tested
// without a WinForms form. KeyboardForm delegates all tracking to this class.
//
// Public surface:
//   OnKeySent(send, shifted)  — call after every key is sent
//   OnWPClick(slot)           — call when a WP prediction key is clicked;
//                               returns the word to send (or null)
//   OnSentenceStart()         — call on startup / after layout load
//   Predictions[slot]         — current predicted words (read-only)
//   NextWordUpper             — true when next word should be capitalised
//   ShiftShouldBeLatchad      — true when the UI should show Shift as active
//   LastActionWasPrediction   — true when a trailing space needs to be removed

using System;
using System.Collections.Generic;

namespace OnScreenKeyboard
{
    /// <summary>
    /// Holds the result of a word-prediction key click.
    /// It tells the caller exactly what to send to the target application:
    /// first erase the partly-typed prefix with backspaces, then send the
    /// completed word, then append a trailing space.
    /// </summary>
    /// <remarks>
    /// The caller (KeyboardForm) uses <see cref="ToString"/> to build the
    /// full SendKeys string, or accesses the three parts individually to
    /// send them in separate steps.
    /// </remarks>
    public class WPClickResult
    {
        /// <summary>
        /// Number of backspace characters to send before the word.
        /// This erases the prefix the user already typed manually
        /// so it can be replaced by the fully-completed predicted word.
        /// </summary>
        public int    Backspaces { get; }

        /// <summary>
        /// The completed (and possibly capitalised) word to send.
        /// </summary>
        public string Word       { get; }

        /// <summary>
        /// A single space " " that is always appended after the word.
        /// Having an explicit property makes it easy to skip the suffix
        /// if the caller needs to handle spacing differently.
        /// </summary>
        public string Suffix     { get; }

        /// <summary>
        /// Creates a new click result with all three parts.
        /// </summary>
        /// <param name="backspaces">How many backspaces to emit first.</param>
        /// <param name="word">The word to insert.</param>
        /// <param name="suffix">The text to append after the word (usually a space).</param>
        public WPClickResult(int backspaces, string word, string suffix)
        { Backspaces = backspaces; Word = word; Suffix = suffix; }

        /// <summary>
        /// Combines all three parts into one string ready for SendKeys.
        /// The backspace characters (\b) erase the prefix, then the word
        /// and trailing space are written.
        /// </summary>
        public override string ToString() =>
            new string('\b', Backspaces) + Word + Suffix;
    }

    /// <summary>
    /// What the caller has to do around a key the rules of the language (todo 5.7) want handled: first <see cref="Backspaces"/> backspaces
    /// (a space the program or the person put before, or the letter that is corrected), then <see cref="Before"/> (text that comes before the key,
    /// such as the French narrow no-break space), then the key itself. <see cref="UseUnshifted"/>: send the key as if the Shift the program
    /// latched for a capital was not there (a point typed again after a point is a point, not the Shift character of that key).
    /// <see cref="ForceUpper"/>: send the capital of a letter (the J of Dutch IJ).
    /// </summary>
    public readonly struct KeyPrep
    {
        public int    Backspaces   { get; }
        public string Before       { get; }
        public bool   UseUnshifted { get; }
        public bool   ForceUpper   { get; }
        public KeyPrep(int backspaces, string before, bool useUnshifted, bool forceUpper)
        { Backspaces = backspaces; Before = before ?? ""; UseUnshifted = useUnshifted; ForceUpper = forceUpper; }
        public static KeyPrep None => new KeyPrep(0, "", false, false);
        public bool IsNone => Backspaces == 0 && Before.Length == 0 && !UseUnshifted && !ForceUpper;
    }

    /// <summary>
    /// Tracks typing state and generates word predictions after every keystroke.
    /// <para>
    /// The predictor acts like a small state machine. As keys are sent it
    /// maintains:
    /// <list type="bullet">
    ///   <item>The letters typed so far for the current word (<c>_wordBuffer</c>).</item>
    ///   <item>The last fully completed word (<c>_lastCompletedWord</c>), used to
    ///         look up likely next words.</item>
    ///   <item>Whether the next word should start with a capital letter
    ///         (<c>_nextWordUpper</c>), which happens at sentence boundaries.</item>
    /// </list>
    /// </para>
    /// <para>
    /// After each state change the predictor asks <see cref="WordDatabase"/> for
    /// fresh suggestions and fires <see cref="PredictionsChanged"/> so the UI can
    /// update its prediction buttons.
    /// </para>
    /// </summary>
    public class WordPredictor
    {
        // ── State ────────────────────────────────────────────────────

        // Letters typed so far for the word currently being built.
        // Reset to "" whenever a word is completed or deleted.
        private string   _wordBuffer            = "";

        // The most recently completed word.  Used by WordDatabase to find
        // words that typically follow it (bigram-style predictions).
        private string   _lastCompletedWord     = "";

        // When true the next word's first letter should be upper-case.
        // Set at sentence boundaries (after . ! ? or ENTER) and cleared
        // as soon as the first character of the new word is typed.
        private bool     _nextWordUpper           = false;

        // When true the Shift key in the UI should appear pressed/active.
        // Mirrors _nextWordUpper for real sentence starts, but is also
        // set/cleared independently when the user manually toggles Shift.
        private bool     _shiftLatched            = false;

        // Tracks whether the first word of the current sentence has been
        // finished.  Needed to distinguish "first word" from "second word"
        // so that capitalisation is only applied to the opening word.
        private bool     _sentenceFirstWordDone   = false;

        // True only when sentence-start state was set automatically
        // (by punctuation / ENTER / OnSentenceStart).  A manual Shift
        // press does NOT set this flag, which is how we tell the difference
        // between "start of sentence" and "user wants a capital in the middle".
        private bool     _atSentenceStart         = false;

        // True immediately after a word-prediction click.
        // KeyboardForm uses this to know it must first remove the trailing
        // space that was auto-inserted after the prediction before it can
        // send the next punctuation character.
        private bool     _lastActionWasPrediction = false;

        // Captured at the moment the word currently in progress began, from
        // _atSentenceStart. Used by CompleteWord to learn sentence-start words
        // as lowercase — their leading capital is a display artefact of
        // sentence position (see GetPredictionsCore's final capitalisation
        // step), not a real proper-noun distinction, so recording it verbatim
        // would pollute WordDatabase with duplicate capitalised entries for
        // ordinary words.
        private bool     _pendingWordIsSentenceStart = false;

        // ── State for the rules of the language (todo 5.7) ───────────

        // Everything typed since the last space / Enter / mark: letters, digits and the points, commas and colons that sit inside it ("3,5",
        // "o.a", "www.site"). The marks .,: that end it are looked at with it (is it an abbreviation, a number, an address).
        private string _token = "";

        // The mark after which the program inserted a space ('\0': none) and the token that stood before it. Valid for the next key only:
        // when that key shows the mark was inside a number, an ellipsis or an abbreviation, the space is taken away again (PrepareKey).
        private char   _autoSpaceMark;
        private string _autoSpaceToken = "";
        private bool   _autoSpaceLoneI;      // …and at that mark the lone English "i" was made "I": taken back if an abbreviation goes on (i.e.)
        private bool   _autoSpaceFrench;     // …and a French space went before that mark: taken back if it turns out to be a drive letter's colon
        private bool   _frenchPending;       // PrepareKey asked for a French space before the key that is about to be sent

        // The last key was an opening character; the token being typed started right after one: "(i)" is a list marker, not the word "I".
        private bool   _justOpened;
        private bool   _tokenAfterOpening;

        // The last key was a space typed by the person (French: it is replaced by the no-break space before ; : ! ?).
        private bool   _typedSpace;

        // Nothing has been typed since the start or the last Enter.
        private bool   _atLineStart = true;

        // The point just typed continues a run of points (an ellipsis): no capital after it once the run has three points.
        private bool   _ellipsisRun;

        // How many points in a row the last key ended (0 when it was not a point). After two points the Shift is latched again as after
        // one, so that on AZERTY (the point is a Shift character there) the third point needs no Shift of its own; the third ends the
        // ellipsis and takes the Shift and the capital away.
        private int    _pointRun;

        // Dutch: the sentence began with an apostrophe (’s ’t ’k ’n ’m): the capital goes on the word after that short form.
        private bool   _particlePending;

        // True from a sentence boundary until the first letter, prediction or opening character. Unlike _atSentenceStart it survives
        // the person switching Shift off by hand (needed to type the apostrophe on the keyboard), so ’s Avonds still gets its capital.
        private bool   _sentenceJustBegan;

        // English: the lone "i" being typed is to become "I" when the word ends.
        private bool   _fixLoneI;

        // Fixed-size array for prediction slots (maximum 10).
        // The actual number of slots in use is _slotCount.
        // Unused tail slots are kept as empty strings so array bounds
        // never need to be checked on the UI side.
        private readonly string[] _predictions  = new string[10];

        // How many prediction slots the current layout actually shows.
        // Clamped to [1, 10] in the constructor and SetSlotCount.
        private int               _slotCount;

        // ── Events ────────────────────────────────────────────────────

        /// <summary>
        /// Fired every time the prediction list changes.
        /// The UI should subscribe here and redraw its word-prediction keys.
        /// </summary>
        public event Action PredictionsChanged;

        /// <summary>
        /// Fired when the Shift latch state changes.
        /// The bool argument is <c>true</c> to show Shift as active
        /// and <c>false</c> to release it.
        /// </summary>
        public event Action<bool> ShiftLatchChanged;

        /// <summary>
        /// Fired when the predictor needs to inject a character into the
        /// target application on its own (currently used to add a space
        /// after sentence-ending punctuation like '.' '!' '?').
        /// </summary>
        public event Action<string> InjectSend;

        // ── The language of the keyboard ──────────────────────────────

        /// <summary>The sentence and spacing rules of the language of the keyboard (set by the keyboard when a layout is loaded).</summary>
        internal LanguageRules Rules { get; set; } = LanguageRules.None;

        /// <summary>The French space before ; : ! ? and inside « » that is in use (Off for every language but French).</summary>
        internal FrenchSpacing FrenchSpacing { get; set; } = FrenchSpacing.Off;

        private bool _autoTypography = true;

        /// <summary>
        /// The person's choice (<see cref="UserSettings.AutoTypography"/>): the capital at the start of a sentence, the space after . , ; : ! ? …
        /// and the rules of the language. Off, the predictor only follows what is typed. Switching it off releases a Shift it had latched.
        /// </summary>
        internal bool AutoTypography
        {
            get => _autoTypography;
            set
            {
                if (_autoTypography == value) return;
                _autoTypography = value;
                if (!value) { CancelSentenceStart(); _sentenceJustBegan = false; _particlePending = false; _fixLoneI = false; _autoSpaceMark = '\0'; }
            }
        }

        /// <summary>The person's choice (<see cref="UserSettings.SpaceAfterPrediction"/>): a space follows a word chosen from the prediction keys. Independent of <see cref="AutoTypography"/>.</summary>
        internal bool SpaceAfterPrediction { get; set; } = true;

        // ── Password fields (todo Priority 16) ────────────────────────

        // Signs that are not part of ordinary words. A piece of text with one of these or a digit in it is not learned: it may be a password in
        // a field Windows did not recognise. Until the next space, Enter or automatic space.
        private const string OddSigns = "@#$%^&*+=_~|\\<>";
        private bool _oddText;

        // The last key in the password field was Enter: what comes next is a new line, as after any Enter.
        private bool _enterInPassword;

        /// <summary>What is known of the field the person types in (<see cref="SetField"/>).</summary>
        internal FieldKind Field { get; private set; } = FieldKind.Normal;

        /// <summary>The person types a password: nothing is learned, suggested or corrected.</summary>
        internal bool InPassword => Field == FieldKind.Password;

        /// <summary>
        /// The field the person types in is another one, or more is known of it. Words are learned only in a field known to be an ordinary one.
        /// A password field forgets what was being typed on the way in and on the way out: the first letters may have come before the answer.
        /// </summary>
        internal void SetField(FieldKind kind)
        {
            if (kind == Field || (kind == FieldKind.Pending && InPassword)) return;      // stays a password field until it is known not to be
            bool was = InPassword;
            Field = kind;
            if (InPassword == was) return;

            _wordBuffer = ""; _lastCompletedWord = ""; _token = ""; _autoSpaceMark = '\0'; _autoSpaceToken = "";
            _lastActionWasPrediction = false; _justOpened = false; _typedSpace = false; _frenchPending = false; _particlePending = false;
            _sentenceJustBegan = false; _fixLoneI = false; _ellipsisRun = false; _pointRun = 0; _oddText = false;
            CancelSentenceStart();
            if (was && _enterInPassword) { _atLineStart = true; SetSentenceStart(); }
            _enterInPassword = false;
            RefreshPredictions();
        }

        // ── Read-only state ───────────────────────────────────────────

        /// <summary>Current prediction words, indexed by slot number.</summary>
        public IReadOnlyList<string> Predictions     => _predictions;

        /// <summary>
        /// True when the next word that is started should begin with a
        /// capital letter (i.e. we are at a sentence boundary).
        /// </summary>
        public bool   NextWordUpper                  => _nextWordUpper;

        /// <summary>
        /// True when the UI should show the Shift key in its active state.
        /// This matches <see cref="NextWordUpper"/> for automatic sentence
        /// starts but can differ when the user toggles Shift manually.
        /// </summary>
        public bool   ShiftShouldBeLatched           => _shiftLatched;

        /// <summary>
        /// True immediately after a prediction word was chosen by clicking
        /// a WP key.  KeyboardForm reads this to decide whether to remove
        /// the trailing space before sending punctuation.
        /// </summary>
        public bool   LastActionWasPrediction        => _lastActionWasPrediction;

        /// <summary>Letters typed so far for the word currently in progress.</summary>
        public string WordBuffer                     => _wordBuffer;

        /// <summary>The most recently completed word (used for next-word lookup).</summary>
        public string LastCompletedWord              => _lastCompletedWord;

        // ── Constructor ───────────────────────────────────────────────

        /// <summary>
        /// Creates a new predictor.
        /// </summary>
        /// <param name="slotCount">
        /// Number of prediction slots the UI will display.
        /// Clamped to the range [1, 10].  Defaults to 7.
        /// </param>
        public WordPredictor(int slotCount = 7)
        {
            // Clamp to valid range so the rest of the code never has to worry
            // about out-of-range slot counts.
            _slotCount = Math.Max(1, Math.Min(10, slotCount));
        }

        /// <summary>
        /// Changes how many prediction slots are populated and immediately
        /// refreshes the predictions to match.
        /// Call this after loading a new keyboard layout that has a different
        /// number of word-prediction keys than the previous layout.
        /// </summary>
        /// <param name="slotCount">New slot count, clamped to [1, 10].</param>
        public void SetSlotCount(int slotCount)
        {
            int clamped = Math.Max(1, Math.Min(10, slotCount));
            if (clamped == _slotCount) return; // nothing changed — skip the refresh
            _slotCount = clamped;
            RefreshPredictions();
        }

        // ── API ───────────────────────────────────────────────────────

        /// <summary>
        /// Call this when the keyboard first becomes visible or when a new
        /// layout is loaded.  It puts the predictor in "sentence start" mode:
        /// Shift is latched and the first word will be capitalised automatically.
        /// </summary>
        public void OnSentenceStart()
        {
            _atLineStart = true;
            _token = "";
            if (!InPassword) SetSentenceStart();
            RefreshPredictions();
        }

        /// <summary>
        /// Recomputes predictions for the current typing state without touching
        /// sentence-start tracking. Call after the word database finishes loading
        /// in the background, so predictions become available immediately instead
        /// of waiting for the next keystroke to trigger a recompute.
        /// </summary>
        public void RefreshNow() => RefreshPredictions();

        /// <summary>
        /// Notifies the predictor that a key has just been sent to the target
        /// application.  This is the main entry point — call it after every
        /// key press so the predictor can keep its state in sync with what
        /// is actually on screen.
        /// </summary>
        /// <param name="send">
        /// The raw Send string from <c>KeyProps</c>.  This can be a single
        /// printable character (e.g. <c>"a"</c>, <c>"A"</c>, <c>" "</c>),
        /// a punctuation mark (<c>"."</c>, <c>","</c>), or a special
        /// SendKeys token (<c>"{ENTER}"</c>, <c>"{BACKSPACE}"</c>).
        /// </param>
        /// <param name="shifted">
        /// True if the Shift key was active when this key was sent.
        /// Used to detect mid-sentence capitalisation (proper nouns).
        /// </param>
        public void OnKeySent(string send, bool shifted)
        {
            if (string.IsNullOrEmpty(send)) return;
            if (InPassword) { _enterInPassword = send == "{ENTER}"; return; }

            // What was true before this key lasts for this key only.
            _autoSpaceMark = '\0'; _autoSpaceToken = ""; _autoSpaceLoneI = false; _autoSpaceFrench = false;
            bool frenchBefore = _frenchPending; _frenchPending = false;
            bool afterOpening = _justOpened; _justOpened = false;
            bool ellipsisRun = _ellipsisRun; _ellipsisRun = false;
            int pointsBefore = _pointRun;    _pointRun = 0;
            bool lineStart   = _atLineStart; _atLineStart = false;
            _typedSpace = false;

            // ── Single plain character ────────────────────────────────
            // IsPlainText returns true for normal printable characters as
            // opposed to special SendKeys tokens like {ENTER}.
            if (SendKeysHelper.IsPlainText(send) && send.Length == 1)
            {
                char c = send[0];

                // ── An apostrophe inside a word (French and Italian elision) ──
                if ((c == '\'' || c == '’') && _wordBuffer.Length > 0 && TryApostropheInWord()) return;

                // ── Punctuation / symbol ──────────────────────────────
                if (char.IsPunctuation(c) || char.IsSymbol(c))
                {
                    // KeyboardForm already emits a backspace to delete the
                    // trailing space that was inserted after the last prediction
                    // BEFORE it calls OnKeySent for punctuation (it asks PrepareKey).
                    // We must NOT inject another backspace here — just clear the flag.
                    _lastActionWasPrediction = false;

                    // If the user was in the middle of typing a word and then
                    // pressed punctuation, finish that word first.
                    bool hadWord = _wordBuffer.Length > 0;
                    bool madeI = _fixLoneI && _wordBuffer == "i";
                    if (OddSigns.IndexOf(c) >= 0) _oddText = true;
                    FinishTypedWord();

                    // An opening character (« „ “ ‘ ¿ ¡ ( [ {): the word follows without a space, and it neither ends nor starts a sentence.
                    if (LanguageRules.IsOpening(c)) { OnOpeningChar(c); return; }

                    // Dutch: a sentence that begins with ’s ’t ’k ’n ’m — the capital is for the word after it (’s Avonds).
                    if (_autoTypography && LanguageRules.IsApostrophe(c) && Rules.Language == "nl" && !hadWord && _sentenceJustBegan && !_sentenceFirstWordDone)
                    {
                        _sentenceJustBegan = false;
                        _particlePending = true;
                        _shiftLatched    = false;
                        _token           = "";
                        RefreshPredictions();
                        return;
                    }

                    // Spanish dialogue: the dash at the start of a line opens the speech, the capital is for its first word.
                    if (c == '—' && Rules.Language == "es" && lineStart && _atSentenceStart && !_sentenceFirstWordDone)
                    {
                        OnOpeningChar(c);
                        return;
                    }

                    // The characters of an address that are not sentence marks: "@" and "/" belong to the token, and inside an address the
                    // other characters it is written with too (so that a "?" further on is still known to follow an address).
                    if (c == '@' || c == '/' || ("_~%=&#".IndexOf(c) >= 0 && LanguageRules.IsWebOrMailAddress(_token)))
                    {
                        _token += c;
                        _nextWordUpper = false;
                        RefreshPredictions();
                        return;
                    }

                    string tokenAtMark = _token;      // after a chosen suggestion it is that word (OnWPClick)

                    // The point in a web or e-mail address ("www.site.nl", "name@site.com") is part of it: no space, no capital.
                    if (c == '.' && LanguageRules.IsWebOrMailAddress(tokenAtMark))
                    {
                        _token = tokenAtMark + ".";
                        _nextWordUpper = false;
                        RefreshPredictions();
                        return;
                    }

                    // Auto-space: add a space after these punctuation marks so
                    // the next word can start immediately without a manual space.
                    bool addSpace = _autoTypography &&
                                    (c == '.' || c == '!' || c == '?' ||
                                     c == ',' || c == ';' || c == ':' || c == '…');
                    if (addSpace)
                    {
                        InjectSend?.Invoke(" ");
                        _oddText = false;
                    }

                    // A point after a known abbreviation ("bv.", "o.a.") or the second and later point of an ellipsis does not end the sentence.
                    bool abbreviation = c == '.' && Rules.IsAbbreviation(tokenAtMark + ".");
                    bool ellipsis     = c == '.' && ellipsisRun;
                    if (c == '.') _pointRun = ellipsis ? pointsBefore + 1 : 1;

                    // Sentence-ending marks reset capitalisation; other marks do not. Two points count as one here (the Shift is latched
                    // again for a third point); the third and later points of an ellipsis do not end the sentence.
                    if ((c == '.' && !abbreviation && (!ellipsis || _pointRun == 2)) || c == '!' || c == '?')
                        SetSentenceStart();
                    else
                    {
                        _nextWordUpper = false; // mid-sentence punctuation — stay lower-case
                        if (c == '.' && (abbreviation || ellipsis)) { _atSentenceStart = false; _sentenceFirstWordDone = false; }
                    }

                    // A mark that may sit inside a number, an abbreviation or an ellipsis: the space just inserted is taken away again if the
                    // next key shows it did (PrepareKey).
                    if (addSpace && (c == '.' || c == ',' || c == ':'))
                    {
                        _autoSpaceMark  = c;
                        _autoSpaceToken = tokenAtMark;
                        _autoSpaceLoneI = madeI;
                        _autoSpaceFrench = frenchBefore;
                    }
                    _token = "";

                    RefreshPredictions();
                    return;
                }

                // ── A digit is part of the token (numbers, "12.03.2026") but not of the word being predicted ──
                if (char.IsDigit(c))
                {
                    if (_lastActionWasPrediction) _token = "";      // after a chosen suggestion and its space a new token begins
                    _lastActionWasPrediction = false;
                    _token += c;
                    _oddText = true;
                    return;
                }

                // ── Letter, apostrophe, or hyphen ─────────────────────
                // These are all word-building characters; add them to the buffer.
                if (char.IsLetter(c) || c == '\'' || c == '-')
                {
                    if (_lastActionWasPrediction) _token = "";      // after a chosen suggestion and its space a new token begins
                    _lastActionWasPrediction = false;
                    if (_token.Length == 0) _tokenAfterOpening = afterOpening;
                    _token += c;

                    // Check BEFORE any state changes whether the user pressed Shift
                    // in the middle of a sentence (not at a sentence start).
                    // That signals intent to type a proper noun, so we should bias
                    // predictions toward capitalised words without forcing ALL
                    // future words to be capitalised.
                    bool preferProperNoun = shifted && !_atSentenceStart && _wordBuffer.Length == 0;

                    if (_wordBuffer.Length == 0)
                    {
                        _sentenceJustBegan = false;
                        // Capture sentence-start-ness for the word about to begin.
                        // Mirrors the "else if (_nextWordUpper)" branch's condition
                        // below exactly: _atSentenceStart alone is not enough,
                        // because it is only cleared by the FIRST branch (word #2
                        // of the sentence), i.e. still true while THIS word is
                        // being typed — checking it here would misclassify word #2
                        // as a sentence-start word too.
                        _pendingWordIsSentenceStart = _nextWordUpper && !_sentenceFirstWordDone;

                        // This is the very first character of a new word.
                        if (_nextWordUpper && _sentenceFirstWordDone)
                        {
                            // We finished the first word of the sentence already
                            // (e.g. user typed "Hello" and pressed space).
                            // The second word starts mid-sentence → stop capitalising.
                            _nextWordUpper         = false;
                            _atSentenceStart       = false;
                            _sentenceFirstWordDone = false;
                        }
                        else if (_nextWordUpper)
                        {
                            // First character of the first word after a sentence
                            // boundary — release the Shift latch now (one-shot: only
                            // the first letter of the first word is forced upper-case).
                            _shiftLatched = false;
                            ShiftLatchChanged?.Invoke(false);
                        }
                        else
                        {
                            // Mid-sentence word, no forced capitalisation.
                            // Note: we do NOT set _nextWordUpper here.
                            // If the user held Shift here it is treated as a proper
                            // noun via preferProperNoun, not as a sentence start.
                            // _nextWordUpper is reserved for genuine sentence-start
                            // triggers (punctuation, ENTER, or OnSentenceStart).
                        }
                    }

                    // Store the character.  If the user held Shift and the character
                    // is lower-case (e.g. SendKeys sends "a" with shifted=true),
                    // convert it to upper-case to match what was actually inserted.
                    _wordBuffer += (shifted && char.IsLower(c)) ? char.ToUpper(c) : c;
                    RefreshPredictions(preferProperNoun);
                    return;
                }
            }

            // ── Space / Tab ───────────────────────────────────────────
            // Both finish the current word and move to the next one.
            if (send == " " || send == "{TAB}")
            {
                _lastActionWasPrediction = false;
                _typedSpace = send == " ";
                _token = "";
                bool particle = _particlePending && LanguageRules.IsDutchParticle(_wordBuffer);
                _particlePending = false;
                FinishTypedWord();
                _oddText = false;

                // Dutch ’s ’t ’k ’n ’m at the start of a sentence: the next word is the first word, with the capital.
                if (particle) { SetSentenceStart(); RefreshPredictions(); return; }

                // Mark that at least one word of the sentence is done so the
                // predictor knows the second word should NOT be capitalised.
                if (_nextWordUpper) _sentenceFirstWordDone = true;

                RefreshPredictions();
                return;
            }

            // ── Enter → new sentence ──────────────────────────────────
            // Pressing Enter finishes the current word and starts a fresh
            // sentence, so the next word will be capitalised.
            if (send == "{ENTER}")
            {
                _lastActionWasPrediction = false;
                _particlePending = false;
                _token = "";
                FinishTypedWord();
                _oddText = false;
                _atLineStart = true;
                SetSentenceStart(); // treat each new line as a new sentence
                RefreshPredictions();
                return;
            }

            // ── Backspace ─────────────────────────────────────────────
            // Remove the last character from the word buffer.
            // If the buffer becomes empty we also forget the last completed
            // word, because the user has deleted back to the previous word
            // boundary and may now continue editing it.
            if (send == "{BACKSPACE}")
            {
                _lastActionWasPrediction = false;
                _fixLoneI = false;
                if (_token.Length > 0) _token = _token[..^1];
                if (_wordBuffer.Length > 0)
                {
                    // [..^1] is C# range syntax meaning "all but the last character".
                    _wordBuffer = _wordBuffer[..^1];
                    if (_wordBuffer.Length == 0)
                        _lastCompletedWord = ""; // no prefix left — reset next-word context
                }
                RefreshPredictions();
            }
        }

        /// <summary>
        /// An apostrophe was typed after letters. In a database that has elided words ("l'", "qu'", "dell'" — see
        /// <see cref="WordDatabase.IsElisionToken"/>) the letters and the apostrophe are one finished word, with no space after it: the next
        /// word is predicted from it. When the apostrophe is inside a longer word of the database ("aujourd'hui") it is added to the word
        /// being typed. Otherwise (Dutch, English, any other apostrophe) it is ordinary punctuation, as before.
        /// </summary>
        private bool TryApostropheInWord()
        {
            string withApostrophe = _wordBuffer + "'";
            if (WordDatabase.IsElisionToken(withApostrophe))
            {
                _lastActionWasPrediction = false;
                _token = withApostrophe;
                CompleteWord(withApostrophe);
                if (_nextWordUpper) _sentenceFirstWordDone = true;      // as after a space: the next word is not the first of the sentence
                RefreshPredictions();
                return true;
            }
            if (WordDatabase.HasWordStartingWith(withApostrophe))
            {
                _lastActionWasPrediction = false;
                _wordBuffer = withApostrophe;
                _token += "'";
                RefreshPredictions();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Call when the user clicks a word-prediction (WP) key at
        /// the given slot index.
        /// </summary>
        /// <param name="slot">
        /// Zero-based index into <see cref="Predictions"/>.
        /// </param>
        /// <returns>
        /// A <see cref="WPClickResult"/> describing how many backspaces to
        /// emit, which word to insert, and the trailing suffix (space).
        /// Returns <c>null</c> if the slot is out of range or empty.
        /// The caller is responsible for actually sending the keys;
        /// this method only updates internal state.
        /// </returns>
        public WPClickResult OnWPClick(int slot)
        {
            if (slot < 0 || slot >= _predictions.Length) return null;
            string predicted = _predictions[slot];
            if (string.IsNullOrEmpty(predicted)) return null;

            // The user typed a prefix (e.g. "hel") before clicking the prediction
            // "hello".  We need to erase that prefix first with backspaces.
            int backspaces = _wordBuffer.Length;

            string toSend = predicted;

            // predicted is already display-capitalised by GetPredictionsCore when
            // _atSentenceStart is true, so CompleteWord needs to know that before
            // it normalises the word for learning — capture it before the reset below.
            _pendingWordIsSentenceStart = _atSentenceStart;

            // Record the chosen word as the last completed word for next-word
            // prediction, then reset all sentence-start and shift flags because
            // the prediction click itself is a neutral, mid-sentence action.
            _oddText = false;
            CompleteWord(toSend);
            _token                   = toSend;          // a point typed next is looked at with this word (an abbreviation chosen from the list)
            _autoSpaceMark           = '\0';
            _typedSpace              = false;
            _atLineStart             = false;
            _particlePending         = false;
            _sentenceJustBegan       = false;
            _fixLoneI                = false;
            _nextWordUpper           = false;
            _atSentenceStart         = false;
            _shiftLatched            = false;
            _sentenceFirstWordDone   = false;
            // An elided word ("l'") is followed directly by the next word: no space is added, so none has to be taken away before punctuation.
            // Likewise when the person has switched the space after a suggestion off.
            bool elided = toSend.EndsWith("'", StringComparison.Ordinal);
            bool noSpace = elided || !SpaceAfterPrediction;
            _lastActionWasPrediction = !noSpace; // caller may need to remove trailing space before punctuation
            ShiftLatchChanged?.Invoke(false); // tell UI to release the Shift key

            RefreshPredictions();

            return new WPClickResult(backspaces, toSend, noSpace ? "" : " ");
        }

        /// <summary>
        /// Allows external code (e.g. the Shift key handler in KeyboardForm)
        /// to manually control whether the next word should be capitalised.
        /// This is different from <see cref="OnSentenceStart"/> because a manual
        /// Shift press is NOT treated as a true sentence boundary — it only
        /// signals the intent to type a capitalised word (e.g. a proper noun).
        /// </summary>
        /// <param name="value">
        /// <c>true</c> to request capitalisation of the next word;
        /// <c>false</c> to cancel it.
        /// </param>
        public void SetNextWordUpper(bool value)
        {
            if (InPassword) return;
            _nextWordUpper   = value;
            _atSentenceStart = false;  // manual Shift is never a true sentence start
            RefreshPredictions();
        }

        // ── Internal helpers ──────────────────────────────────────────

        /// <summary>
        /// Puts the predictor into "sentence start" state:
        /// the next word will be capitalised and the Shift latch is enabled.
        /// Called automatically after sentence-ending punctuation, ENTER,
        /// and on initial startup.
        /// </summary>
        private void SetSentenceStart()
        {
            if (!_autoTypography) { CancelSentenceStart(); _sentenceJustBegan = false; return; }     // no automatic capital
            _nextWordUpper           = true;
            _atSentenceStart         = true;  // this is a real sentence boundary
            _sentenceJustBegan       = true;
            _shiftLatched           = true;  // show Shift as active in the UI
            _sentenceFirstWordDone   = false; // no words typed in the new sentence yet
            ShiftLatchChanged?.Invoke(true);  // tell UI to light up the Shift key
        }

        // ── The rules of the language (todo 5.7) ─────────────────────────

        /// <summary>Ends the word being typed (English: a lone "i" becomes "I" first).</summary>
        private void FinishTypedWord()
        {
            if (_fixLoneI) { _fixLoneI = false; if (_wordBuffer == "i") _wordBuffer = "I"; }
            if (_wordBuffer.Length > 0) CompleteWord(_wordBuffer);
            _wordBuffer = "";
        }

        /// <summary>
        /// An opening character was typed (« „ “ ‘ ¿ ¡ ( [ { or the Spanish dialogue dash): the word follows without a space, and the sentence
        /// state stays as it was: at the start of a sentence the next word still gets its capital ("¿Qué"), inside one it does not.
        /// </summary>
        private void OnOpeningChar(char c)
        {
            _token = "";
            _justOpened = true;
            if (_autoTypography && c == '«' && FrenchSpacing != FrenchSpacing.Off) InjectSend?.Invoke(LanguageRules.NoBreakSpace.ToString());
            if (_nextWordUpper && _atSentenceStart && !_sentenceFirstWordDone)
            {
                // The key used up the Shift that was latched for the capital: latch it again for the word after the opening character.
                _shiftLatched = true;
                ShiftLatchChanged?.Invoke(true);
            }
            RefreshPredictions();
        }

        /// <summary>No capital for the next word after all (an ellipsis, a number, an abbreviation): the sentence did not end.</summary>
        private void CancelSentenceStart()
        {
            _nextWordUpper = false; _atSentenceStart = false; _sentenceFirstWordDone = false;
            if (_shiftLatched) { _shiftLatched = false; ShiftLatchChanged?.Invoke(false); }
        }

        private struct Decision
        {
            public bool Matched, Cancel, Ellipsis, FixI, ForceUpper, RetractAuto, French;
            public int Backspaces;
            public string Before;
        }

        /// <summary>
        /// Asks what has to be done around the key that is about to be sent (<paramref name="sent"/>: what it will type; call it BEFORE sending):
        /// take the automatic space away again (after a point that turns out to be inside an ellipsis, a number such as 3,5 or 12.03.2026, or an
        /// abbreviation such as o.a.), put a (no-break) space before a French ; : ! ?, correct a lone English "i", write the J of Dutch IJ as a capital.
        /// <paramref name="unshifted"/> is what the key types without the Shift the program latched for a capital (null when there is none): when
        /// only that reading matches, <see cref="KeyPrep.UseUnshifted"/> says the key is to be sent without that Shift. The state of the
        /// predictor is changed as the answer needs, so the caller must send what it asked for.
        /// </summary>
        public KeyPrep PrepareKey(string sent, string unshifted = null)
        {
            if (InPassword) return KeyPrep.None;
            var d = Evaluate(sent);
            bool unlatch = false;
            if (!d.Matched && _shiftLatched && unshifted != null && unshifted != sent)
            {
                var d2 = Evaluate(unshifted);
                if (d2.Matched) { d = d2; unlatch = true; }
            }
            else if (d.Matched && d.Cancel && _shiftLatched && unshifted != null && unshifted != sent && sent.Length == 1 && char.IsLetter(sent[0]))
                unlatch = true;                       // a letter that goes on after the point is not a capital

            _frenchPending = d.French;
            if (!d.Matched) return KeyPrep.None;
            if (d.RetractAuto) { _token = _autoSpaceToken + _autoSpaceMark; _autoSpaceMark = '\0'; _autoSpaceToken = ""; }
            if (d.Cancel)   CancelSentenceStart();
            if (d.Ellipsis) _ellipsisRun = true;
            if (d.FixI)     _fixLoneI = true;
            return new KeyPrep(d.Backspaces, d.Before ?? "", unlatch, d.ForceUpper);
        }

        private Decision Evaluate(string key)
        {
            var d = new Decision { Before = "" };
            if (string.IsNullOrEmpty(key)) return d;
            bool enter = key == "{ENTER}";
            if (!enter && !(key.Length == 1 && SendKeysHelper.IsPlainText(key))) return d;
            char c = enter ? '\n' : key[0];

            // English: a lone "i" becomes "I" when its word ends (a space, Enter or a mark; also before the apostrophe of i'm, i'll).
            // Not the list marker "(i)".
            bool marker = _tokenAfterOpening && (c == ')' || c == ']' || c == '}');
            if (_autoTypography && Rules.Language == "en" && _wordBuffer == "i" && _token == "i" && !marker && (enter || c == ' ' || (char.IsPunctuation(c) && c != '-')))
            { d.Matched = true; d.FixI = true; d.Backspaces = 1; d.Before = "I"; }
            if (enter) return d;

            // The space the program put after a mark turns out to be wrong: the mark is inside an ellipsis, a number or an abbreviation.
            if (_autoSpaceMark != '\0')
            {
                char m = _autoSpaceMark; string t = _autoSpaceToken;
                bool isHttp = t.Equals("http", StringComparison.OrdinalIgnoreCase) || t.Equals("https", StringComparison.OrdinalIgnoreCase);
                bool drive = m == ':' && (c == '\\' || c == '/') && t.Length == 1 && char.IsAsciiLetter(t[0]);         // C:\
                bool retract = drive
                    || (m == '.' && c == '.')                                                                                  // wait... (an ellipsis)
                    || (char.IsDigit(c) && (m == '.' || m == ',' || m == ':') && t.Length > 0 && char.IsDigit(t[^1]))      // 3,5   10:30   12.03.2026
                    || (m == ':' && c == '/' && isHttp)                                                                     // https://
                    || (m == '.' && char.IsLetter(c) && Rules.ContinuesAbbreviation(t + "." + c));                          // o.a.   e.g.   p.ex.
                if (retract)
                {
                    d.Matched = true; d.RetractAuto = true; d.Cancel = true; d.Backspaces += 1;
                    d.Ellipsis = m == '.' && c == '.';
                    // The point was that of an abbreviation after all (i.e.): the "I" made of its first letter goes back to "i".
                    if (_autoSpaceLoneI && m == '.' && char.IsLetter(c)) { d.Backspaces += 2; d.Before = "i."; }
                    // A drive letter's colon: the French space before it goes too.
                    if (drive && _autoSpaceFrench) { d.Backspaces += 2; d.Before = ":"; }
                }
            }

            bool isMark = char.IsPunctuation(c) || char.IsSymbol(c);

            // The space after a chosen suggestion goes before punctuation (as KeyboardForm always did); not before an opening character.
            if (!d.RetractAuto && isMark && !LanguageRules.IsOpening(c) && _lastActionWasPrediction) { d.Matched = true; d.Backspaces += 1; }

            // French: a (no-break) space before ; : ! ? and », in place of a space the person typed. Not in "10:30" or "https:", nor inside a
            // web or e-mail address.
            string fs = _autoTypography && !LanguageRules.IsWebOrMailAddress(_token) ? LanguageRules.FrenchSpaceBefore(c, FrenchSpacing) : "";
            if (fs.Length > 0 && !_atLineStart && !(c == ':' && _token.Length > 0 && (char.IsDigit(_token[^1]) || _token.Equals("http", StringComparison.OrdinalIgnoreCase) || _token.Equals("https", StringComparison.OrdinalIgnoreCase))))
            {
                d.Matched = true;
                d.French = true;
                if (_typedSpace) d.Backspaces += 1;
                d.Before += fs;
            }

            // Dutch IJ: a capital I and then j is IJ (IJsland), not Ij.
            if (_autoTypography && Rules.Language == "nl" && c == 'j' && _wordBuffer == "I") { d.Matched = true; d.ForceUpper = true; }
            return d;
        }

        /// <summary>
        /// Records a word as completed and clears the live typing buffer.
        /// The completed word is stored so it can be used for next-word
        /// (bigram) predictions on subsequent keystrokes. Also feeds the
        /// learning engine (<see cref="WordDatabase.RecordWord"/>) so frequencies
        /// and word-pair links improve as the user types — a no-op unless a
        /// personal (writable) database is currently loaded.
        /// </summary>
        /// <param name="word">The word that was just finished.</param>
        private void CompleteWord(string word)
        {
            // Sentence-start words have a display-only leading capital (see
            // _pendingWordIsSentenceStart); normalise it away before learning
            // so the database isn't polluted with duplicate capitalised entries
            // for ordinary words. LastCompletedWord itself is left untouched —
            // GetPredictionsCore already falls back to a lower-cased lookup.
            string forLearning = (_pendingWordIsSentenceStart && word.Length > 0)
                ? char.ToLower(word[0]) + word.Substring(1)
                : word;
            bool learn = Field == FieldKind.Normal && !_oddText;
            if (learn) WordDatabase.RecordWord(_lastCompletedWord, forLearning);

            _lastCompletedWord = _oddText ? "" : word;
            _wordBuffer        = "";
        }

        /// <summary>
        /// Asks <see cref="WordDatabase"/> for a fresh list of predictions
        /// based on the current state and stores the results in
        /// <see cref="_predictions"/>.  Then fires <see cref="PredictionsChanged"/>
        /// so the UI can redraw the prediction buttons.
        /// </summary>
        /// <param name="shiftActive">
        /// Pass <c>true</c> when the user held Shift while starting a word
        /// mid-sentence.  This biases predictions toward capitalised/proper-noun
        /// words without forcing sentence-start capitalisation on everything.
        /// </param>
        private void RefreshPredictions(bool shiftActive = false)
        {
            if (InPassword)
            {
                Array.Fill(_predictions, "");
                PredictionsChanged?.Invoke();
                return;
            }

            // If no word list has been loaded yet there is nothing to predict.
            if (!WordDatabase.IsLoaded) return;

            try
            {
                // Fetch up to _slotCount predictions from the database.
                // The database takes into account:
                //   - _lastCompletedWord: for bigram (word-pair) frequency
                //   - _wordBuffer:        to filter words that start with the typed prefix
                //   - _atSentenceStart:   to auto-capitalise the first word of a sentence
                //   - preferUpperCase:    to show proper nouns when Shift was pressed mid-sentence
                var preds = WordDatabase.GetPredictions(
                    _lastCompletedWord,
                    _wordBuffer,
                    _atSentenceStart,
                    _slotCount,
                    preferUpperCase: shiftActive && !_atSentenceStart);

                // Copy results into the fixed-length array.
                // Slots beyond the returned list are cleared to "" so stale
                // predictions from a previous state do not linger in the UI.
                for (int i = 0; i < _predictions.Length; i++)
                    _predictions[i] = i < preds.Count ? (preds[i] ?? "") : "";

                // Dutch IJ: a capitalised ij is IJ (IJsland, IJs), not Ij.
                if (Rules.Language == "nl")
                    for (int i = 0; i < _predictions.Length; i++)
                        if (_predictions[i].StartsWith("Ij", StringComparison.Ordinal)) _predictions[i] = "IJ" + _predictions[i].Substring(2);
            }
            catch
            {
                // An unexpected failure in the predictor must never crash the keyboard.
                // Clear all slots so the prediction buttons go blank.
                for (int i = 0; i < _predictions.Length; i++)
                    _predictions[i] = "";
            }

            PredictionsChanged?.Invoke();
        }
    }
}
