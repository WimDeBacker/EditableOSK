using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace OnScreenKeyboard
{
    /// <summary>
    /// Provides UI text translations for the entire application (internationalisation / i18n).
    ///
    /// How it works:
    ///   1. Every piece of visible text in the UI is obtained by calling <see cref="T"/>(key)
    ///      instead of using a hard-coded string directly.
    ///   2. English text is baked in as the built-in fallback dictionary <see cref="_en"/>,
    ///      so the app works correctly with no external files at all.
    ///   3. If the user selects a different language (e.g. Dutch), <see cref="Load"/> reads
    ///      a file named "lang_nl.xml" from the application folder and stores any translated
    ///      strings in the <see cref="_overrides"/> dictionary.
    ///   4. When <see cref="T"/> is called it checks overrides first, then falls back to
    ///      the English dictionary, and finally returns the key itself. Because keys are
    ///      written as English text, the last fallback always produces readable output.
    ///
    /// The class is <c>static</c> because only one language is active at a time and every
    /// part of the app needs access to it — there is no need for multiple instances.
    /// </summary>
    public static class Lang
    {
        /// <summary>
        /// The BCP-47 language code of the currently active language, e.g. "en" or "nl".
        /// Read-only from outside this class; changed by <see cref="Load"/>.
        /// </summary>
        public static string CurrentCode { get; private set; } = "en";

        /// <summary>
        /// The human-readable name of the currently active language, e.g. "English" or "Nederlands".
        /// Shown in the language-selection menu.
        /// Read-only from outside this class; changed by <see cref="Load"/>.
        /// </summary>
        public static string CurrentName { get; private set; } = "English";

        /// <summary>
        /// Fired after <see cref="Load"/> finishes switching to a new language.
        /// Any UI form that displays translated text should subscribe to this event and
        /// refresh its labels when it fires.
        /// </summary>
        public static event Action LanguageChanged;

        // ── Built-in English strings ──────────────────────────────────────────

        /// <summary>
        /// The complete set of English UI strings, stored as a key → value dictionary.
        ///
        /// The "key" is deliberately the same as the English text (e.g. "Save" → "Save").
        /// This means that if a key is accidentally missing from this dictionary, the
        /// fall-through in <see cref="T"/> still returns readable English text instead
        /// of a cryptic identifier.
        ///
        /// <c>readonly</c> means this dictionary reference can never be replaced, though
        /// its contents can theoretically be modified. That is intentional: it is compiled
        /// into the executable so it is always available even if no XML files are present.
        /// </summary>
        private static readonly Dictionary<string, string> _en = new Dictionary<string, string>
        {
            // ── Toolbar tooltips ─────────────────────────────────────
            ["tip: New"]               = "Create a new keyboard layout with the wizard",
            ["tip: Load"]              = "Load layout file",
            ["tip: Undo"]              = "Undo last edit",
            ["tip: Redo"]              = "Redo last undone edit",
            ["tip: Edit mode"]         = "Switch to Edit mode",
            ["tip: Edit Keyboard"]     = "Keyboard settings",
            ["tip: Exit edit mode"]    = "Exit edit mode",
            ["tip: Edit key"]          = "Edit selected key",
            ["tip: Remove key"]        = "Remove selected key (make empty)",
            ["tip: Copy formatting"]   = "Copy key formatting (style only)",
            ["tip: Copy formatting"]   = "Copy formatting — then click any key to apply",
            ["tip: Copy key"]          = "Copy key (label, send, and style)",
            ["tip: Copy key"]          = "Copy key — then click any key to paste",
            ["tip: Insert row above"]  = "Insert row above selected row",
            ["tip: Insert row below"]  = "Insert row below selected row",
            ["tip: Insert column left"]  = "Insert column to the left",
            ["tip: Insert column right"] = "Insert column to the right",
            ["tip: Remove row"]        = "Remove selected row",
            ["tip: Remove column"]     = "Remove selected column",
            ["tip: Merge right"]       = "Merge selected cell with cell to the right",
            ["tip: Merge down"]        = "Merge selected cell with cell below",
            ["tip: Split cell"]        = "Split merged cell back into single cells",

            // ── Dialog control tooltips ──────────────────────────────
            ["tip: Color swatch"]          = "Click to open the colour picker",
            ["tip: Hex color"]             = "Type a hex colour (#RRGGBB)",
            ["tip: Font size"]             = "0 = auto-size to fit the key",
            ["tip: Border thickness"]      = "−1 = use the thickness of the base (all keys)  |  0 = no border",
            ["tip: Key width"]             = "Relative width  (e.g. 1 = normal,  1.5 = 50% wider)",
            ["tip: Row span"]              = "1 = normal height  |  2 = double height (last key in column only)",
            ["tip: Record"]                = "Record a keystroke or shortcut",
            ["tip: Browse layout"]         = "Browse for a layout file",
            ["tip: Mode Text"]             = "The key types text characters",
            ["tip: Mode Key"]              = "The key sends a keyboard shortcut or special key",
            ["tip: Mode Modifier"]         = "The key acts as a Shift, Ctrl, Alt or other modifier toggle",
            ["tip: Mode Word prediction"]  = "The key shows a word prediction suggestion",
            ["tip: Mode Layout"]           = "The key switches to a different keyboard layout",
            ["tip: Add group"]             = "Create a new stylegroup",
            ["tip: Delete group"]          = "Delete the selected stylegroup",
            ["tip: Import groups"]         = "Import stylegroups from another layout file",
            ["tip: Opacity"]               = "Keyboard window transparency  (0 = fully opaque,  80 = nearly transparent)",
            ["tip: Manage Groups"]         = "Open the stylegroup editor",
            ["tip: Language"]              = "Select the interface language",
            ["tip: WP slot"]               = "Word prediction slot number (0–9)",

            // ── Validation error messages ────────────────────────────
            ["err: invalid hex"]           = "Enter a valid hex colour (#RRGGBB)",
            ["err: layout file not found"] = "This layout file could not be found.",
            ["warn: font not installed"]   = "The font '{0}' is not installed on this computer.",

            // ── Accessible descriptions ──────────────────────────────
            // Preview panel — updated live in Refresh2(); screen readers announce it on focus.
            ["preview: key '{0}', key colour {1}, font colour {2}, {3} {4} pt"] =
                "Preview: key '{0}', key colour {1}, font colour {2}, {3} {4} pt",
            // Import-dialog row accessible names.
            ["import row: {0}: New — will be added"]                 = "{0}: New — will be added",
            ["import row: {0}: Conflict — choose Overwrite, Add as new, or Skip"] =
                "{0}: Conflict — choose Overwrite, Add as new, or Skip",
            ["import row: {0}: Protected — choose Update or Skip"]   = "{0}: Protected — choose Update or Skip",

            // ── Toolbar row 1 buttons ────────────────────────────────
            ["📂 Load"]               = "📂 Load",
            ["↩ Undo"]               = "↩ Undo",
            ["↪ Redo"]               = "↪ Redo",
            ["✏ Edit"]               = "✏ Edit",
            ["🖥 Keyboard"]          = "🖥 Keyboard",
            ["✖ Exit"]               = "✖ Exit",

            // ── Toolbar row 2: key actions ───────────────────────────
            ["✏ Key"]                = "✏ Key",
            ["🗑 Key"]               = "🗑 Key",
            ["🖌 Copy fmt"]           = "🖌 Copy fmt",
            ["📄 Copy key"]          = "📄 Copy key",

            // ── Toolbar row 2: grid actions ──────────────────────────
            ["⬆ Row+"]              = "⬆ Row+",
            ["⬇ Row+"]              = "⬇ Row+",
            ["⬅ Col+"]              = "⬅ Col+",
            ["➡ Col+"]              = "➡ Col+",
            ["🗑 Row"]               = "🗑 Row",
            ["🗑 Col"]               = "🗑 Col",
            ["⊞ →"]                 = "⊞ →",
            ["⊞ ↓"]                 = "⊞ ↓",
            ["⊟ Split"]             = "⊟ Split",

            // ── Gear / main menu ────────────────────────────────────
            ["💾 Save"]              = "💾 Save",
            ["💾 Save As…"]          = "💾 Save As…",
            ["📂 Load…"]             = "📂 Load…",
            ["🔲 Hide title bar"]    = "🔲 Hide title bar",

            // ── Key context menu (grid edit) ─────────────────────────
            ["✏ Edit key"]           = "✏ Edit key",

            // ── Key editor ──────────────────────────────────────────
            ["Edit Key"]             = "Edit Key",
            ["Key Content"]          = "Key Content",
            ["Label"]                = "&Label",
            ["Layout"]               = "Layo&ut",
            // Captions of the three colour chips in the Key Editor (short: the chip is a button).
            ["chip: Font"]           = "Font",
            ["chip: Key"]            = "Key",
            ["chip: Border"]         = "Border",
            ["Send"]                 = "Send",
            ["Shift label"]          = "Sh&ift label",
            ["Shift send"]           = "Shift sen&d",
            ["AltGr label"]          = "AltGr label",
            ["AltGr send"]           = "AltGr send",
            ["Width"]                = "Width",
            ["Width hint"]           = "relative  (e.g. 1, 1.5, 2)",
            ["Row span"]             = "Row span",
            ["Row span hint"]        = "1 = normal,  2 = double height (last key only)",
            ["Auto-escape"]          = "Auto-escape SendKeys special characters",
            ["Appearance"]           = "Appearance",
            ["Font"]                 = "Font",
            ["Font size"]            = "Fo&nt size",
            ["Auto"]                 = "Auto",
            ["Font color"]           = "Font colo&r",
            ["Key color"]            = "Ke&y color",
            ["Border"]               = "Border",
            ["Border color"]         = "Border color",
            ["Border thickness"]     = "Thickness (p&x)",
            ["Border hint"]          = "0 = use global default",
            ["Preview"]              = "Preview",
            ["✔ Apply"]              = "✔  Apply",
            ["✖ Cancel"]             = "✖  Cancel",
            // Clean keys (no emoji) — these are the ones code actually calls
            ["Apply"]                = "A&pply",
            ["Cancel"]               = "&Cancel",
            ["Save"]                 = "Save",
            ["Save As…"]             = "Sa&ve As…",
            ["Load…"]                = "Load…",
            ["Import"]               = "Import",
            // ── Toolbar button text labels ───────────────────────────────
            ["tb: New"]              = "New",
            ["tb: Load"]             = "Load",
            ["tb: Undo"]             = "Undo",
            ["tb: Redo"]             = "Redo",
            ["tb: Edit"]             = "Edit",
            ["tb: Keyboard"]         = "Keyboard",
            ["tb: Exit"]             = "Exit",
            ["tb: Edit key"]         = "Edit key",
            ["tb: Remove"]           = "Remove",
            ["tb: Copy fmt"]         = "Copy fmt",
            ["tb: Copy key"]         = "Copy key",
            ["tb: Row ↑"]            = "Row ↑",
            ["tb: Row ↓"]            = "Row ↓",
            ["tb: Col ←"]            = "Col ←",
            ["tb: Col →"]            = "Col →",
            ["tb: Del ─"]            = "Del ─",
            ["tb: Del │"]            = "Del │",
            ["tb: Merge →"]          = "Merge →",
            ["tb: Merge ↓"]          = "Merge ↓",
            ["tb: Split"]            = "Split",

            // ── Keyboard editor ─────────────────────────────────────
            ["Personal settings"]    = "Personal settings",
            ["Keyboard settings"]    = "Keyboard settings",
            ["tb: Personal"]         = "Personal",
            ["tip: Personal settings"] = "Personal settings: the same for every keyboard",
            ["tab: Typing"]          = "Typing",
            ["pers: goes first"]     = "Goes first on every keyboard",
            ["pers: as the keyboard"] = "As the keyboard",
            ["pers: show"]           = "Show",
            ["pers: hide"]           = "Hide",
            ["pers: own value"]      = "My own value",
            ["pers: corner labels"]  = "Shift and AltGr labels",
            ["tip: pers corner labels"] = "The small labels in the corners of the keys. \"As the keyboard\" follows the setting of each keyboard.",
            ["tip: pers opacity"]    = "\"As the keyboard\" follows the transparency of each keyboard; a value of your own holds for every keyboard.",
            ["pers: hint"]           = "Your personal setting goes first: {0}",
            ["wp: list of keyboard"] = "Word list of the open keyboard: {0}",
            ["Window"]               = "Window",
            ["Opacity"]              = "Transparency",
            ["Opacity hint"]         = "0 = opaque  —  80 = 20% opacity (minimum)",
            ["Background"]           = "Background",
            ["Paste delay"]          = "Paste delay",
            ["Paste delay hint"]     = "0 = off  —  increase (e.g. 150ms) if characters are missed in Word",
            ["Default Key Style"]    = "Default Key Style",
            ["Apply to all keys"]    = "Apply style to all keys now",

            // ── Grid edit context menu ───────────────────────────────────
            ["⬆ Add row above"]     = "Add row above",
            ["⬇ Add row below"]     = "Add row below",
            ["⬅ Add col left"]      = "Add column to the left",
            ["➡ Add col right"]     = "Add column to the right",
            ["🗑 Remove row"]        = "Remove this row",
            ["🗑 Remove col"]        = "Remove this column",
            ["🗑 Remove key"]         = "Clear this key (make empty)",
            ["📋 Copy formatting"]   = "Copy formatting",
            ["📋 Paste formatting"]  = "Paste formatting",
            ["Split cell"]           = "Split merged cell",
            ["Merge right"]          = "Merge with cell to the right",
            ["Merge down"]           = "Merge with cell below",
            ["🌐 Language"]          = "🌐 Language",

            // ── Errors ──────────────────────────────────────────────
            ["Save failed"]          = "Save failed:",
            ["Save invalid msg"]     = "The layout contains overlapping or missing cells and cannot be saved in its current state.\n\nTip: switch to Edit mode to inspect and fix the layout, then try saving again.",
            ["Save invalid title"]   = "Layout invalid — not saved",
            ["Invalid file title"]   = "Unable to Open File",
            ["Invalid file msg"]     = "The file could not be opened because it is not a valid keyboard layout file, or it was created by an incompatible version.\n\nThe keyboard layout was not changed.",
            ["Invalid file detail"]  = "Technical details:",
            ["font missing title"]   = "Font Not Installed",
            ["font missing msg"]     = "This keyboard uses the following font(s), which are not installed on this computer: {0}.\n\nA substitute font is being used instead. Search online to download and install the missing font(s) if you want the keyboard to look exactly as intended.",
            // ── New UI strings ─────────────────────────────────────────────
            ["Language"]             = "Language",
            ["Hide title bar"]       = "H&ide title bar",
            ["Always on top"]        = "&Always on top",
            ["Sticky modifiers"]     = "Stic&ky modifiers",
            ["Hold to edit"]         = "&Hold to enter edit mode",
            ["Slow keys"]            = "Slow k&eys",
            ["Dwell click"]          = "&Dwell click",
            ["tip: Slow keys"]             = "Hold a key for this many milliseconds before it registers. Prevents accidental key activations.",
            ["tip: Dwell click"]           = "Hover over a key for this many milliseconds to activate it automatically, without clicking.",
            ["Show Shift and AltGr labels"]     = "Show Shi&ft and AltGr labels",
            ["tip: Show Shift and AltGr labels"] = "Show the small Shift and AltGr labels in the corners of the keys. Uncheck for less to look at: only the main label is drawn. The keys work exactly the same.",
            ["General"]                          = "General",
            ["milliseconds"]                     = "milliseconds",
            ["kbd: Timing aid"]                  = "Access control",
            ["kbd: Off"]                         = "Off",
            ["tip: Timing off"]                  = "No access control: a key registers as soon as you press it, or click it.",
            ["tip: Sticky modifiers"]            = "Tap Shift, Ctrl or Alt twice to lock it on until you tap it a third time (like Windows Sticky Keys). Off: one tap only applies to the next key.",
            ["tip: Hold to edit"]                = "Hold a key for a moment to open its editor. A quick tap still types the key, so the editor does not open by accident.",
            ["tip: Always on top"]               = "Keep the keyboard floating above all other windows.",
            ["tip: Hide title bar"]              = "Hide the Windows title bar for a cleaner floating keyboard look.",
            ["tip: Theme"]                       = "Light or dark for the toolbar and the settings screens, or the same as Windows. The colours of the keys are chosen under Display.",
            ["Start with Windows"]               = "S&tart with Windows",
            ["tip: Start with Windows"]          = "The keyboard opens by itself when you sign in to Windows. This is your own setting, not part of a keyboard file.",
            ["startup: title"]                   = "Start with Windows",
            ["startup: failed msg"]              = "Windows did not allow this setting to be changed.",
            ["tip: Background"]                  = "Colour of the keyboard window behind the keys. Click to choose.",
            ["tip: Save settings as"]            = "Apply the changes and save the layout file under a new name.",
            ["tip: Load keyboard"]               = "Applies the changes, then lets you choose another keyboard to open.",
            ["first run: title"]                 = "Welcome",
            ["first run: intro"]                 = "Choose how the keyboard starts. The language also chooses the word suggestions. You can change all of this later in Edit mode.",
            ["first run: arrangement"]           = "Key arrangement",
            ["first run: language"]              = "Keyboard language",
            ["layouts: title"]                   = "Open a keyboard",
            ["layouts: hint"]                    = "Choose one of your keyboards or a ready-made one, or open another file.",
            ["layouts: mine"]                    = "My keyboards",
            ["layouts: mine none"]               = "None yet. A ready-made keyboard you change is kept here.",
            ["layouts: ready"]                   = "Ready-made keyboards",
            ["layouts: changed"]                 = "{0} (changed)",
            ["layouts: changed hint"]            = "Your changed copy of a ready-made keyboard.",
            ["layouts: elsewhere"]               = "From the folder {0}.",
            ["layouts: other"]                   = "Other file…",
            ["layouts: open"]                    = "Open",
            ["layouts: none"]                    = "No ready-made keyboards were found.",
            ["style: keep current"]              = "(current style)",
            ["style: hint"]                      = "It changes the background, the keys and the stylegroups. A key with a colour of its own keeps it.",
            ["tip: Style"]                       = "Choose a ready-made style. You can still adapt the background and the stylegroups afterwards.",
            ["style: ready-made"] = "Ready-made style",
            ["style: adapted"] = "{0} (adapted)",
            ["style: per kind"] = "Per kind of key",
            ["style: groups hint"] = "Colours and font per kind of key, such as vowels and digits.",
            ["style: labels"] = "Labels",
            ["Edit group…"] = "&Edit group…",
            ["key: only this"] = "Only this key",
            ["group: key has none"] = "This key has a look of its own and follows no stylegroup.",
            ["group: used by"] = "Applies to {0} keys.",
            ["group: used by one"] = "Applies to 1 key.",
            ["group: used by none"] = "No key uses this stylegroup.",
            ["group: base hint"] = "The base: what another stylegroup does not set itself comes from here.",
            ["group name: standard"]             = "All keys (base)",
            // The names a new keyboard gives the groups of the ready-made layouts (one text per language; see GroupNames.DefaultNames).
            ["group default: prediction"]        = "Word prediction",
            ["group default: function-keys"]     = "Function keys",
            ["group default: numbers"]           = "Numbers",
            ["group default: vowels"]            = "Vowels",
            ["group default: consonants"]        = "Consonants",
            ["group default: punctuation"]       = "Punctuation",
            ["group default: controls"]          = "Controls",
            ["group default: arithmetic"]        = "Arithmetic",
            ["group default: comparisons"]       = "Comparisons",
            ["group default: brackets"]          = "Brackets",
            ["group default: constants"]         = "Constants",
            ["group default: calculus"]          = "Calculus",
            ["group default: sets"]              = "Sets",
            ["group default: logic"]             = "Logic",
            ["group default: trigonometry"]      = "Trigonometry",
            ["group default: greek"]             = "Greek letters",
            ["group default: editing"]           = "Editing",
            ["group default: modifiers"]         = "Modifier keys",
            ["group default: navigation"]        = "Navigation",
            ["Name language"]                    = "Name language",
            ["tip: Name language"]               = "A stylegroup has a name in each language. Choose the language the name above is for.",
            ["Interface language"]               = "Screen language",
            ["tip: Interface language"]          = "The language of the menus and windows of the keyboard. It is yours: a keyboard file does not carry it.",
            ["Keyboard language"]                = "Keyboard language",
            ["tip: Keyboard language"]           = "The language this keyboard is for. It chooses the word prediction and the names of the stylegroups that are shown.",
            ["first run: start"]                 = "Start",
            ["Scanning…"]                        = "Scanning…",
            ["Scanning"]                         = "Scanning",
            ["scan: settings"]                   = "Settings…",
            ["tip: scan use"]                    = "A switch moves a highlight over the rows and keys of the keyboard; the key it is on is selected. Slow keys and dwell click are off while scanning is on.",
            ["scan: colors"]                     = "Highlight colours",
            ["scan: row color"]                  = "Row",
            ["scan: key color"]                  = "Key",
            ["tip: scan colors"]                 = "The ring round the keys of the row being scanned, and the ring round the key itself. Choose two colours that differ clearly.",
            ["scan: switches"]                   = "Switches",
            ["scan: one switch"]                 = "One switch",
            ["scan: two switches"]               = "Two switches",
            ["tip: scan switches"]               = "One switch: the highlight moves by itself and the switch selects. Two switches: one switch steps, the other selects.",
            ["scan: keys"]                       = "Keys / buttons",
            ["tip: scan pad"]                    = "A switch is a key of the keyboard or a button of a gamepad (an Xbox controller, another game controller, or a switch interface that shows up as one). Click, then press the key or the button. Esc cancels.",
            ["button"]                           = "button",
            ["WP all slots full"]                = "⚠ All 10 prediction slots are already in use — this key will not work",
            ["WP paste full msg"]                = "Cannot paste: this layout already has 10 word prediction keys. Remove one first, then paste.",
            ["WP paste full title"]              = "Paste cancelled",
            ["D-pad up"]                         = "D-pad up",
            ["D-pad down"]                       = "D-pad down",
            ["D-pad left"]                       = "D-pad left",
            ["D-pad right"]                      = "D-pad right",
            ["scan: select key"]                 = "Select",
            ["scan: step key"]                   = "Step",
            ["scan: press a key"]                = "Press a key or button…",
            ["scan: scan time"]                  = "Time per key (ms)",
            ["scan: first extra"]                = "Extra time on the first (ms)",
            ["scan: rounds"]                     = "Rounds before stopping",
            ["scan: ignore repeat"]              = "Ignore repeated presses (ms)",
            ["scan: tab timing"]                 = "Timing",
            ["scan: tab back"]                   = "Back",
            ["scan: tab feedback"]               = "Feedback",
            ["scan: back step"]                  = "Back step after the last key",
            ["tip: scan back step"]              = "After the last key of a row the highlight goes to a dashed ring round the whole row. Selecting it goes back to the rows.",
            ["scan: back switch"]                = "Back with switch",
            ["tip: scan back switch"]            = "A switch of its own, pressed at any moment, does one of two things. Restarts scanning: goes back a level (at the rows: to the first row). Steps back: the scan goes the other way round, right to left (and upwards at the rows); another press turns it round again. It does not have to be the same as the long press.",
            ["scan: back key"]                   = "Back key / button",
            ["scan: long press"]                 = "Long press",
            ["scan: long off"]                   = "Off",
            ["scan: long restarts"]              = "Restarts scanning",
            ["scan: long steps back"]            = "Steps back",
            ["tip: scan long press"]             = "Holding the select switch (the hold time below) does one of two things. Restarts scanning: goes back a level (at the rows: to the first row). Steps back: the scan goes the other way round, right to left (and upwards at the rows); from the first item it jumps to the last, through the back step when that is on. Another long press turns it round again. A short press selects when the switch is let go.",
            ["scan: hold"]                       = "Hold time (ms)",
            ["scan: back hint"]                  = "Going back leaves the keys of a row for the rows; at the rows it jumps to the first row. The back step, back with switch and the long press can all be on.",
            ["scan: back color"]                 = "Back",
            ["scan: on release"]                 = "Select on release",
            ["tip: scan on release"]             = "The select switch acts when it is let go, not when it is pressed. A press that is held or not meant does nothing until it is released.",
            ["tip: scan on release forced"]      = "On because the long press is on: the select switch then always acts when it is let go.",
            ["scan: sound"]                      = "Sound",
            ["scan: sound none"]                 = "None",
            ["scan: sound step"]                 = "Step",
            ["scan: sound select"]               = "Select",
            ["scan: sound both"]                 = "Both",
            ["scan: hint"]                       = "Esc pauses scanning. Press the select key to start again.",
            ["scan: key taken"]                  = "That key is the other switch. Choose a different key.",
            ["scan: no modifier"]                = "Shift, Ctrl and Alt cannot be a switch. Choose a different key.",
            ["Space"]                            = "Space",
            ["wp: nothing to export"]            = "Export becomes available after words have been learned.",
            ["wp: no candidates"]                = "No candidates yet.",
            ["wp: learning off hint"]            = "Candidates are collected while \"Remember typed words\" is on.",
            ["wp: immediate"]                    = "Promote and Reject take effect at once; Cancel does not undo them.",
            ["wp: (not found)"]                  = "(not found)",
            ["warn: database not found"]         = "The database file '{0}' was not found. It stays selected until another one is chosen.",
            ["Show timing animation"]      = "Sho&w timing animation",
            ["tip: Show timing animation"] = "Show a visual fill animation on keys while slow keys or dwell click is counting down. Uncheck if you find the animation distracting.",
            ["wp: Word prediction"]   = "Word prediction",
            ["wp: Database"]          = "Word list",
            ["wp: Auto"]              = "(auto)",
            ["wp: words"]             = "words",
            ["wp: No database loaded"] = "No word list loaded",
            ["wp: Export…"]           = "Export…",
            ["wp: Export failed"]     = "Export failed:",
            ["wp: tip database"]      = "Choose the word list for this keyboard.",
            ["wp: tip export"]        = "Export the learned words to another location (backup or transfer to another PC).",
            ["wp: Remember typed words"] = "Remember typed words",
            ["wp: Space after a word"] = "Space after a chosen word",
            ["wp: tip space after word"] = "Type a space after a word chosen with the prediction keys. Independent of the automatic capitals and spaces. Switch it off to add the space yourself.",
            ["wp: tip remember"]      ="Learn the words and word-pairs you type, so words you use often are suggested sooner. Nothing is learned in a password field, if Windows recognises it as one. Turn off at any time for privacy.",
            ["wp: password field"]   = "Password",
            ["wp: learning on"]       = "remembering words",
            ["wp: learning off"]      = "not remembering words",
            ["wp: Export learned words"] = "Export learned words",
            ["wp: Import…"]           = "Import…",
            ["wp: Import learned words"] = "Import learned words",
            ["wp: tip import"]        = "Add the learned words from a file made with Export to the words learned on this PC. Nothing learned here is removed; the counts are added together.",
            ["wp: import confirm"]    = "Add the learned words from \"{0}\" to the words learned on this PC? The counts are added together. The file as it is now is kept as a backup (.bak).",
            ["wp: Import done"]       = "Added: {0} words, {1} word pairs and {2} candidates.",
            ["wp: Import failed"]     = "Importing did not work. Nothing was changed.",
            ["wp: import not valid"]  = "This is not a file with learned words (made with Export).",
            ["wp: import empty"]      = "This file contains no learned words.",
            ["wp: import corrupt"]    = "The file could not be read.",
            ["wp: import missing"]    = "The file could not be found.",
            ["wp: import loading"]    = "The word database is still loading. Try again in a moment.",
            ["wp: import wrong language"] = "These words were learned for the language \"{0}\", but this database is for \"{1}\".",
            ["wp: import target corrupt"] = "The learned words on this PC could not be read, so nothing was added.",
            ["wp: Learned words…"]    = "Learned words…",
            ["wp: tip learned words"] = "Show the words learned from your typing, and remove a word that gets in the way.",
            ["learned: title"]        = "Learned words",
            ["learned: hint"]         = "The words word prediction learned from your typing, and how often you used them. Remove acts at once.",
            ["learned: none"]         = "No learned words yet.",
            ["learned: remove"]       = "Remove",
            ["learned: tip remove"]   = "Forget the selected word. If you type it again, it is learned again from the start.",
            ["learned: new word"]     = "Added by the program: Remove forgets it completely.",
            ["learned: base word"]    = "In the word list: Remove sets its use back to 0.",
            ["learned: close"]        = "Close",
            ["wp: Candidates"]        = "Candidates",
            ["wp: Promote"]           = "Promote",
            ["wp: Reject"]            = "Reject",
            ["wp: tip candidates"]    = "Unknown words seen while typing, not yet added to the word list. A word is added automatically once it has been typed more than twice.",
            ["wp: tip promote"]       = "Add the selected candidate to the word list now, without waiting for it to be typed again.",
            ["wp: tip reject"]        = "Discard the selected candidate. It will start being counted from zero if typed again.",
            ["Theme"]                = "T&heme",
            ["Dark"]                 = "Dark",
            ["Light"]                = "Light",
            ["System default"]       = "System default",
            ["Accessibility"]        = "Accessibility",
            ["Layout file"]          = "Layout file",
            ["Key width"]            = "K&ey width",
            ["Key width hint"]       = "1 = one key wide,  2 = two keys wide,  ...",
            ["Key height"]           = "Key &height",
            ["Key height hint"]      = "1 = one key tall,  2 = two keys tall,  ...",
            ["-1 = global default  |  0 = no border  |  1-10 = px"]
                                     = "-1 = global default  |  0 = no border  |  1-10 = px",
            ["Send mode"]            = "Send mode",
            ["Text"]                 = "Text",
            ["Key/Shortcut"]         = "&Key/Shortcut",
            ["Modifier"]             = "M&odifier",
            ["🗂 Layout"]                = "🗂 Layout",
            ["📂 Browse (Send)"]         = "📂 Browse (Send)",
            ["📂 Browse (Shift-send)"]   = "📂 Browse (Shift-send)",
            ["📂 Browse (AltGr-send)"]   = "📂 Browse (AltGr-send)",
            ["🎹 Record key / shortcut"]          = "🎹 Record key / shortcut",
            ["⏺ Press your key or shortcut now…"] = "⏺ Press your key or shortcut now…",
            ["Perform the key combination you want on the keyboard."] = "Perform the key combination you want on the keyboard.",
            ["Stop recording"]                    = "Stop recording",
            ["tip: Stop recording"]               = "Stop recording (nothing is changed)",
            ["Cancelled"]                         = "Cancelled",
            ["Recorded — edit if needed"]    = "Recorded — edit if needed",
            ["Press 🎹 to record, or type directly"]    = "Press 🎹 to record, or type directly",
            ["Press 🎹 to re-record, or edit directly"] = "Press 🎹 to re-record, or edit directly",

            // ── Group editor ─────────────────────────────────────────────
            ["Key Groups"]              = "Key Stylegroups",
            ["Manage Groups…"]          = "&Stylegroups…",
            ["Group"]                   = "Stylegroup",
            ["(no group)"]              = "(no stylegroup)",
            ["title: leave group"]      = "Take the key out of its stylegroup?",
            ["ask: leave group"]        = "This key follows stylegroup ‘{0}’. Changing it takes the key out of the stylegroup: it keeps its own look and no longer follows the stylegroup.",
            ["Manage Groups"]           = "Manage Stylegroups",
            ["Groups"]                  = "Stylegroups",
            ["Style"]                   = "Style",
            ["+ Add group"]             = "+ &Add",
            ["− Delete group"]          = "− &Delete",
            ["Name"]                    = "Na&me",
            ["(inherit)"]               = "(inherit)",
            ["0 = auto / inherit"]      = "0 = auto / inherit",
            ["(inherit standard)"]      = "(as the base)",
            ["Inherit from standard"]   = "Inherit from the base",
            ["Inherit"]                 = "Inherit",
            ["inherited"]               = "inherited",
            ["-1 = inherit standard"]   = "-1 = as the base",
            ["Clear (inherit standard)"]= "Clear (as the base)",
            ["(none / auto)"]           = "(none / auto)",
            ["Clear"]                   = "Clear",
            ["Delete Group"]            = "Delete Stylegroup",
            ["Delete group msg"]        = "Delete stylegroup \"{0}\"?\n\nIts keys no longer have a stylegroup and look like the base (all keys).",
            ["New Group"]               = "New Stylegroup",
            ["Name 'standard' is reserved."] = "Name 'standard' is reserved.",
            ["A group with this name already exists."] = "A stylegroup with this name already exists.",
            ["Update standard group style"]  = "Update the base (all keys)",
            ["Import Groups"]           = "Import Stylegroups",
            ["Select a layout file to import groups from"] = "Select a layout file to import stylegroups from",
            ["No groups found in the selected file."] = "No stylegroups found in the selected file.",
            ["{0} groups found — choose action for each conflict:"] = "{0} stylegroups found — choose action for each conflict:",
            ["{0} groups found — all new, no conflicts."] = "{0} stylegroups found — all new, no conflicts.",
            ["Protected"]               = "Protected",

            // ── New Keyboard Wizard ───────────────────────────────────────
            ["New Keyboard"]                    = "New Keyboard",
            ["wiz: p1 title"]                   = "How do you want to start?",
            ["wiz: p1 sub"]                     = "Choose the starting point for your new keyboard layout.",
            ["wiz: p2 title"]                   = "Grid & key labels",
            ["wiz: p4 title"]                   = "Theme",
            ["wiz: p4 sub"]                     = "Choose a colour theme for the keyboard.",
            ["wiz: p5 title"]                   = "Save as",
            ["wiz: p5 sub"]                     = "Choose a file name and folder, then click Create.",
            ["wiz: Blank grid"]                 = "Blank grid — I will fill in keys in the editor",
            ["wiz: Paste labels"]               = "Type or paste key labels",
            ["wiz: Copy from file"]             = "Copy from an existing layout file",
            ["wiz: Layout file"]                = "Layout file",
            ["wiz: Key labels"]                 = "Key labels",
            ["wiz: Rows"]                       = "Rows",
            ["wiz: Columns"]                    = "Columns",
            ["wiz: Preview"]                    = "Preview",
            ["wiz: Language"]                   = "Keyboard language",
            ["Info"]                            = "Info",
            ["Export as text…"]                 = "Save as text…",
            ["tip: Export as text"]             = "Saves the keys of this keyboard as a plain text file: one row per line, one key per word. You can edit it by hand and paste it into the New Keyboard wizard. Colours, groups and settings are not in it.",
            ["info: language hint"]             = "These texts are in the keyboard's language (Language › Keyboard language). Choose another language there to write the texts in it as well.",
            ["info: Program"]                   = "Program",
            ["info: version"]                   = "Editable On-Screen Keyboard, version {0}",
            ["Reset"]                           = "Reset",
            ["info: reset hint"]                = "Puts the program back as it was at its very first start: you are asked for the language, the keys and the style again. Keyboard files you saved yourself are not touched.",
            ["Reset the program…"]              = "Reset the program…",
            ["tip: Reset the program"]          = "Asks first what to remove, then removes the settings and the keyboard in use and starts the program again as if it was started for the first time.",
            ["reset: title"]                    = "Reset the program",
            ["reset: intro"]                    = "This removes all settings: the language of the screens, scanning, the window and the keyboard you use now with its settings. The program then starts again as if it was started for the first time.",
            ["reset: kept"]                     = "Keyboard files you saved yourself (.kbl) are not touched.",
            ["reset: unsaved"]                  = "The keyboard you use now is not in a file of its own, only in the settings of the program. A reset removes it. Save it as a file first if you want to keep it.",
            ["reset: forget words"]             = "Also forget the words that word prediction has learned",
            ["reset: words hint"]               = "Off: the learned words are kept and used again after the restart.",
            ["reset: button"]                   = "Reset and restart",
            ["reset: failed msg"]               = "These files could not be removed (they may be in use):\n{0}\n\nThe program has not been restarted.",
            ["reset: restart failed msg"]       = "The settings have been removed, but the program could not start itself again. It closes now; start it again yourself.",
            ["tab: Language"]                   = "Language",
            ["tab: Display"]                    = "Display",
            ["Automatic capitals and spaces"]   ="Automatic capitals and spaces",
            ["tip: Automatic capitals and spaces"] = "A capital at the start of a sentence, a space after . , ; : ! ? and the typing rules of the language (numbers, abbreviations, apostrophes, French spaces). Switch it off if you prefer the keyboard to type exactly what you press.",
            ["French spaces"]                   ="French spaces before ; : ! ? and in « »",
            ["tip: French spaces"]              = "French typography: a no-break space is typed before : and inside « », and a narrow one before ; ! ? (not in fr-CA, where only the colon has one, nor in fr-CH). Switch it off if you prefer to type without. Only for a French keyboard.",
            ["Title"]                           = "Title",
            ["Description"]                     = "Description",
            ["tip: Keyboard title"]             = "The name of this keyboard in the language chosen above. The list of keyboards shows it. Empty: the keyboard has no name.",
            ["tip: Keyboard description"]       = "One or two sentences about this keyboard, in the language chosen above. The list of keyboards shows it under the name.",
            ["wiz: Theme file"]                 = "Theme file",
            ["wiz: From file…"]                 = "From file…",
            ["wiz: File name"]                  = "File name",
            ["wiz: Folder"]                     = "Folder",
            ["wiz: default filename"]           = "new keyboard",
            ["wiz: Step {0} of {1}"]            = "Step {0} of {1}",
            ["Next →"]                          = "Next →",
            ["← Back"]                          = "← Back",
            ["Create"]                          = "Create",
            ["Yes"]                             = "Yes",
            ["No"]                              = "No",
            // Theme preset display names
            ["wiz: theme dark"]                 = "Dark",
            ["wiz: theme light"]                = "Light",
            ["wiz: theme hc"]                   = "High Contrast",
            ["wiz: theme colorful"]             = "Colorful",
            // Tooltips
            ["wiz: tip Blank grid"]             = "An empty grid; you fill in the keys in the editor.",
            ["wiz: tip Paste labels"]           = "One row per line, words separated by spaces.",
            ["wiz: tip Copy from file"]         = "Starts from the keys of an existing layout file.",
            ["wiz: tip paste"]                  = "One row per line, words separated by spaces or tabs.\nSpecial keys go in square brackets, such as [Enter] or [Shift]; the ? button lists them all.\n\"quoted phrase\"  →  one key with that label\n_  →  blank spacer\nOne letter (a or A)  →  the small letter, and the capital with Shift; [A]  →  a capital on the key itself\n[wp]  →  word prediction;  [ctrl+c]  →  a shortcut;  q*2  →  two cells wide;  e[shift:É]  →  Shift output",
            ["wiz: tip folder"]                 = "Folder where the new layout file will be saved.",
            // Special keys help
            ["wiz: Special keys help"]          = "All special keys",
            ["wiz: Close"]                      = "Close",
            ["wiz: keys title"]                 = "Special keys in the key labels",
            ["wiz: keys tab how"]               = "How it works",
            ["wiz: keys tab keys"]              = "Keys",
            ["wiz: keys tab notations"]         = "Notations",
            ["wiz: how 1"]                      = "One row per line, one key per word. Any word is a key with that text.",
            ["wiz: how 2"]                      = "A special key goes in square brackets, in any case: [enter].",
            ["wiz: how 3"]                      = "Quotes join words into one key: \"thank you\". An underscore _ is an empty key.",
            ["wiz: how 4"]                      = "Extras go right behind the key, without a space: e[shift:É], q*2.",
            ["wiz: how 5"]                      = "One letter is the small letter, with the capital on Shift; [A] is a capital as it is.",
            ["wiz: keys group examples"]        = "Examples",
            ["wiz: ex letter"]                  = "a, and A with Shift",
            ["wiz: ex capital"]                 = "A (no Shift variant)",
            ["wiz: ex phrase"]                  = "thank you",
            ["wiz: ex shortcut"]                = "Ctrl+C",
            ["wiz: ex wp"]                      = "Word 1, Word 2",
            ["wiz: ex layer"]                   = "e, and É with Shift",
            ["wiz: ex size"]                    = "Space, 4 cells wide",
            ["wiz: ex layout"]                  = "123, opens x.kbl",
            ["wiz: keys group typing"]          = "Typing keys",
            ["wiz: keys group nav"]             = "Moving and editing",
            ["wiz: keys group mod"]             = "Modifier keys",
            ["wiz: keys group other"]           = "Other keys",
            ["wiz: keys group dead"]            = "Dead keys (accents)",
            ["wiz: keys group more"]            = "Notations",
            ["wiz: more wp"]                    = "word prediction",
            ["wiz: more shortcut"]              = "shortcuts",
            ["wiz: more layout"]                = "opens a layout",
            ["wiz: more key layout"]            = "label, opens a layout",
            ["wiz: more key"]                   = "label, output",
            ["wiz: more layers"]                = "Shift, AltGr",
            ["wiz: more size"]                  = "wide, wide and tall",
            ["wiz: more letter"]                = "small, capital on Shift",
            ["wiz: more capital"]               = "capital as it is",
            ["wiz: paste hint 2"]               = "Special keys: [Enter] [Backspace] [Tab] [Space] [Up] [Down] [Left] [Right]",
            ["wiz: paste hint 3"]               = "\"quoted phrase\" is one key; _ is a blank key.",
            // Select dialogs
            // Errors
            ["wiz: copy info"]                  = "Keys will be copied from: {0}",
            ["wiz: preview description"]        = "{0} rows, {1} columns; the last column of the first row holds the gear key.",
            ["wiz: p2 sub blank"]               = "Set how many rows and columns the keyboard has. The last column is added for the settings button.",
            ["wiz: p2 sub paste"]               = "One row per line, one key per word.",
            ["wiz: p2 sub copy"]                = "The keys come from the layout file you chose.",
            ["wiz: Starting point"]             = "Starting point",
            ["wiz: Sample keys"]                = "Sample keys",
            ["wiz: Summary"]                    = "Summary",
            ["wiz: Browse"]                     = "Browse",
            ["wiz: paste size"]                 = "{0} rows, {1} columns (the settings button is at the end of the first row)",
            ["wiz: paste nothing"]              = "No keys yet",
            ["wiz: sum copy"]                   = "Keys: copied from {0}",
            ["wiz: sum window"]                 = "Window: always on top, title bar shown",
            ["wiz: err bad name"]               = "The file name contains a character that is not allowed.",
            ["wiz: replace title"]              = "Replace file?",
            ["wiz: replace text"]               = "A file named {0} already exists in this folder. Replace it?",
            ["wiz: err no copy file"]           = "Please select a layout file to copy from.",
            ["wiz: err empty paste"]            = "Please paste at least one key before continuing.",
            ["wiz: err no theme file"]          = "Please select a layout file to copy the theme from.",
            ["wiz: err no name"]                = "Please enter a file name.",
            ["wiz: err bad folder"]             = "The selected folder does not exist.",
            // Validation results
            // Summary
            ["wiz: sum rows cols"]              = "Grid: {0} rows × {1} columns (the settings button is at the end of the first row)",
            ["wiz: sum theme"]                  = "Theme: {0}",
            ["wiz: sum language"]               = "Language: {0}",
        };

        // ── Active overrides for the selected non-English language ────────────

        /// <summary>
        /// Translations for the currently active language, loaded from a lang_*.xml file.
        /// Only entries that differ from English need to be present in the XML file —
        /// anything not listed here falls back to <see cref="_en"/>.
        /// This dictionary is cleared and refilled every time <see cref="Load"/> is called.
        /// </summary>
        private static Dictionary<string, string> _overrides = new Dictionary<string, string>();

        // Maximum size of a lang file accepted from any source.  512 KB is far more
        // than any real translation file will ever need (the current Dutch file is ~18 KB).
        // The limit prevents memory exhaustion if a large or malicious file is ever loaded.
        private const long MaxLangFileBytes = 512 * 1024;

        // ── Safe XML loader ───────────────────────────────────────────────────

        /// <summary>
        /// Loads a language XML file with hardened parser settings suitable for files
        /// that may originate from untrusted sources (e.g. a download server).
        ///
        /// <para>Protections applied:</para>
        /// <list type="bullet">
        ///   <item>File-size check before parsing — rejects files larger than
        ///     <see cref="MaxLangFileBytes"/> to prevent memory exhaustion.</item>
        ///   <item><c>DtdProcessing.Prohibit</c> — any DOCTYPE declaration causes an
        ///     immediate <see cref="XmlException"/>, which blocks both the
        ///     billion-laughs entity-expansion attack and external-entity (XXE) reads.</item>
        ///   <item><c>XmlResolver = null</c> on both the reader and the document —
        ///     belt-and-suspenders: no external resource is ever fetched.</item>
        ///   <item>Root-element name check — rejects files whose root is not
        ///     <c>&lt;Language&gt;</c> so garbage never reaches <c>_overrides</c>.</item>
        /// </list>
        ///
        /// <para>Throws on any failure so callers can decide whether to silently skip
        /// or report the error.</para>
        /// </summary>
        /// <exception cref="InvalidDataException">File too large or wrong root element.</exception>
        /// <exception cref="XmlException">Malformed XML or DOCTYPE present.</exception>
        private static XmlDocument LoadLangXml(string path)
        {
            // ── Size gate ────────────────────────────────────────────────────
            long fileSize = new FileInfo(path).Length;
            if (fileSize > MaxLangFileBytes)
                throw new InvalidDataException(
                    $"Language file exceeds the {MaxLangFileBytes / 1024} KB size limit " +
                    $"({fileSize / 1024} KB): {Path.GetFileName(path)}");

            // ── Parse with DTD prohibited ────────────────────────────────────
            // DtdProcessing.Prohibit throws XmlException immediately if a DOCTYPE
            // declaration is present — no entity expansion ever takes place.
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver   = null,
            };
            var doc = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(path, settings))
                doc.Load(reader);

            // ── Structure gate ───────────────────────────────────────────────
            if (doc.DocumentElement?.Name != "Language")
                throw new InvalidDataException(
                    $"Language file root element must be <Language> " +
                    $"(found <{doc.DocumentElement?.Name ?? "none"}>): {Path.GetFileName(path)}");

            return doc;
        }

        // ── Public API ────────────────────────────────────────────────────────

        /// <summary>
        /// Switches the active language to the one identified by <paramref name="code"/> and
        /// fires the <see cref="LanguageChanged"/> event so all open UI forms can refresh.
        ///
        /// The XML file format is:
        /// <code>
        ///   &lt;Language code="nl" name="Nederlands"&gt;
        ///     &lt;String key="Save" value="Opslaan" /&gt;
        ///     ...
        ///   &lt;/Language&gt;
        /// </code>
        ///
        /// Only strings that differ from English need to be in the file. Missing strings
        /// silently fall back to English.
        /// </summary>
        /// <param name="code">
        /// The BCP-47 language code to activate, e.g. "en", "nl", "fr".
        /// For "en" no file is read — the built-in English dictionary is used directly.
        /// </param>
        public static void Load(string code)
        {
            // Always start fresh so stale translations from the previous language do not bleed through.
            _overrides.Clear();

            // English is fully covered by _en — no file needed.
            if (code == "en")
            {
                CurrentCode = "en";
                CurrentName = "English";
                // Notify the UI even for English in case we are switching back from another language.
                LanguageChanged?.Invoke();
                return;
            }

            // Construct the expected file path, e.g. "C:\app\lang_nl.xml".
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"lang_{code}.xml");

            // Silently do nothing if the file does not exist — the app keeps showing English.
            if (!File.Exists(path)) return;

            // Load with hardened settings — silently keep English on any failure
            // (oversized file, malformed XML, wrong root element, etc.).
            XmlDocument doc;
            try   { doc = LoadLangXml(path); }
            catch { return; }
            var root = doc.DocumentElement;

            // Read the canonical code and display name from the XML root element's attributes,
            // falling back to the requested code if those attributes are absent.
            CurrentCode = root?.GetAttribute("code") ?? code;
            CurrentName = root?.GetAttribute("name") ?? code;

            // Walk every <String key="..." value="..." /> node and store it in _overrides.
            var nodes = doc.SelectNodes("/Language/String");
            if (nodes != null)
                foreach (XmlNode node in nodes)
                {
                    string key = node.Attributes?["key"]?.Value   ?? "";
                    string val = node.Attributes?["value"]?.Value ?? "";
                    // Skip any malformed nodes that have an empty key.
                    if (key != "") _overrides[key] = val;
                }

            // Tell the rest of the app that the language has changed so labels can be updated.
            LanguageChanged?.Invoke();
        }

        /// <summary>
        /// Returns the translated string for the given key in the currently active language.
        ///
        /// Lookup order (highest priority first):
        ///   1. The language overrides loaded from the XML file (<see cref="_overrides"/>)
        ///   2. The built-in English dictionary (<see cref="_en"/>)
        ///   3. The key itself — because keys are written as English text this always
        ///      produces a readable result, even for keys not yet added to <see cref="_en"/>.
        ///
        /// Usage example in a form:
        /// <code>
        ///   btnSave.Text = Lang.T("Save");
        /// </code>
        /// </summary>
        /// <param name="key">
        /// The translation key. Conventionally this is the English text for the string,
        /// so T("Save") returns "Save" in English and "Opslaan" in Dutch.
        /// </param>
        /// <returns>The best available translation for <paramref name="key"/>.</returns>
        public static string T(string key)
        {
            string text = Lookup(key);
            return PseudoExpansion > 0 ? Pseudo(text) : text;
        }

        private static string Lookup(string key)
        {
            // Check language-specific overrides first — they have the highest priority.
            if (_overrides.TryGetValue(key, out var ov)) return ov;

            // Fall back to the built-in English strings.
            if (_en.TryGetValue(key, out var en)) return en;

            // Last resort: return the key itself. Because keys equal the English text,
            // this guarantees the UI always shows something human-readable.
            return key;
        }

        // Strings of the language files read for TryGetIn, by file: re-read only when the file changed.
        private static readonly Dictionary<string, (DateTime Stamp, Dictionary<string, string> Strings)> _fileStrings =
            new Dictionary<string, (DateTime, Dictionary<string, string>)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The text of <paramref name="key"/> in the language <paramref name="code"/>, whatever language is active: for "en" the built-in
        /// English, for another language what its file says. False when that language has no text for the key (no fallback to English:
        /// the caller wants to know). Used to give something that is stored in a layout, such as the names of a style group, its
        /// text in every language the program knows.
        /// </summary>
        internal static bool TryGetIn(string code, string key, out string text)
        {
            text = null;
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(key)) return false;
            if (code == "en") return _en.TryGetValue(key, out text);
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"lang_{code}.xml");
                if (!File.Exists(path)) return false;
                DateTime stamp = File.GetLastWriteTimeUtc(path);
                if (!_fileStrings.TryGetValue(path, out var cached) || cached.Stamp != stamp)
                {
                    var strings = new Dictionary<string, string>(StringComparer.Ordinal);
                    var nodes = LoadLangXml(path).SelectNodes("/Language/String");
                    if (nodes != null)
                        foreach (XmlNode node in nodes)
                        {
                            string k = node.Attributes?["key"]?.Value ?? "";
                            if (k != "") strings[k] = node.Attributes?["value"]?.Value ?? "";
                        }
                    cached = (stamp, strings);
                    _fileStrings[path] = cached;
                }
                return cached.Strings.TryGetValue(key, out text);
            }
            catch { return false; }
        }

        /// <summary>
        /// Test / gallery hook (pseudo-localisation). When greater than 0, every string from
        /// <see cref="T"/> is lengthened by this fraction (0.4 = 40 % longer), which stands in for
        /// a language whose words are longer than English or Dutch. Used to check that dialogs
        /// size themselves from their text instead of relying on empty space. 0 = off (normal).
        /// </summary>
        internal static double PseudoExpansion { get; set; }

        /// <summary>
        /// Appends filler at the end, so mnemonics (&amp;) and {n} placeholders stay intact. A text of several words grows by more words
        /// ("xxxxx xxxxx …"), as a real translation does, so it can still wrap between them; one word (a button, a short label) grows by letters.
        /// An unbroken run of x's as long as a whole sentence made a wrapping label impossible to fit, which no translation does.
        /// </summary>
        private static string Pseudo(string text)
        {
            int extra = (int)Math.Ceiling(text.Length * PseudoExpansion);
            if (extra <= 0) return text;
            if (text.IndexOf(' ') < 0) return text + new string('x', extra);
            var sb = new System.Text.StringBuilder(text);
            while (extra > 0) { int n = Math.Min(extra - 1 > 0 ? extra - 1 : 1, 5); sb.Append(' ').Append('x', n); extra -= n + 1; }
            return sb.ToString();
        }

        /// <summary>
        /// Strips the WinForms mnemonic marker (<c>&amp;</c>) from a text string so it
        /// can be used as a control's <see cref="System.Windows.Forms.Control.AccessibleName"/>
        /// without confusing screen readers with a literal ampersand.
        /// </summary>
        /// <param name="text">The text to strip, e.g. <c>"&amp;Cancel"</c>.</param>
        /// <returns>The text with every <c>&amp;</c> character removed, e.g. <c>"Cancel"</c>.</returns>
        public static string StripMnemonic(string text) => text?.Replace("&", "") ?? "";

        /// <summary>
        /// Scans the application folder for all installed language files and returns them
        /// as a sorted list so the UI can populate a language-selection menu.
        ///
        /// English is always included first (it requires no file). All other languages are
        /// discovered by looking for files that match the pattern "lang_*.xml" and reading
        /// the code and name attributes from each file's root element.
        /// </summary>
        /// <returns>
        /// A list of (Code, Name) tuples, e.g. [("en","English"), ("nl","Nederlands")],
        /// sorted alphabetically by display name (case-insensitive). English is always present.
        /// </returns>
        public static List<(string Code, string Name)> GetAvailable()
        {
            // Start with English as the always-available baseline.
            var result = new List<(string, string)> { ("en", "English") };
            string dir = AppDomain.CurrentDomain.BaseDirectory;

            foreach (string file in Directory.GetFiles(dir, "lang_*.xml"))
            {
                try
                {
                    var doc  = LoadLangXml(file);   // throws on oversized / DTD / wrong root
                    string code = doc.DocumentElement?.GetAttribute("code") ?? "";
                    string name = doc.DocumentElement?.GetAttribute("name") ?? code;

                    // Skip files with no code, and skip "en" if it somehow has a file —
                    // English is already in the list from the hard-coded entry above.
                    if (code != "" && code != "en") result.Add((code, name));
                }
                catch { }
                // Silently skip any file that cannot be parsed (corrupt XML, wrong format, etc.)
                // so a broken language file does not crash the language picker.
            }

            // Sort by display name so the menu is in alphabetical order.
            result.Sort((a, b) => string.Compare(a.Item2, b.Item2, StringComparison.OrdinalIgnoreCase));
            return result;
        }
    }
}
