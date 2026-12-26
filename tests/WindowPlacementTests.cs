// WindowPlacementTests.cs — every keyboard opens at the place the person gave it, fully on the screen (todo 12.4 and 12.8).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    public static partial class TestRunner
    {
        private static void T_WindowPlacement()
        {
            Section("Window placement — each keyboard at its own place, fully on the screen");

            // ── The rule, on made-up screens ──
            var wa = new Rectangle(0, 0, 1920, 1040);              // 1080 high, taskbar at the bottom
            void Fit(Rectangle window, Rectangle area, Rectangle expected, string what)
            {
                var r = WindowPlacement.Fit(window, area);
                Assert(r == expected && area.Contains(r), $"{what}: {r}");
            }
            Fit(new Rectangle(300, 200, 1050, 290), wa, new Rectangle(300, 200, 1050, 290), "a keyboard that fits stays where it is");
            Fit(new Rectangle(1500, 700, 1050, 290), wa, new Rectangle(870, 700, 1050, 290), "over the right edge: moved left only");
            Fit(new Rectangle(300, 900, 1050, 290), wa, new Rectangle(300, 750, 1050, 290), "over the bottom: moved to just above the taskbar");
            Fit(new Rectangle(-200, -50, 1050, 290), wa, new Rectangle(0, 0, 1050, 290), "over the left and the top: moved back in");
            Fit(new Rectangle(100, 100, 2400, 1200), wa, new Rectangle(0, 0, 1920, 1040), "larger than the screen: made to fit");
            Fit(new Rectangle(0, 0, 1050, 290), new Rectangle(60, 40, 1860, 1040), new Rectangle(60, 40, 1050, 290), "a taskbar at the left and the top is kept free");

            var left = new Rectangle(-1920, 0, 1920, 1040);
            void Place(Size size, Point? saved, Rectangle[] areas, Rectangle current, int border, Rectangle expected, string what)
            {
                var r = WindowPlacement.Place(size, saved, areas, current, border);
                Assert(r == expected, $"{what}: {r}");
            }
            var wide = new Size(1050, 290); var small = new Size(400, 300);
            Place(wide, null, new[] { wa }, wa, 0, new Rectangle(435, 750, 1050, 290), "never placed: centred at the bottom, just above the taskbar");
            Place(wide, null, new[] { wa, left }, left, 0, new Rectangle(-1485, 750, 1050, 290), "never placed: on the screen the keyboard is on now");
            Place(small, new Point(1520, 740), new[] { wa }, wa, 0, new Rectangle(1520, 740, 400, 300), "placed in the corner: opens there");
            Place(small, new Point(1527, 747), new[] { wa }, wa, 7, new Rectangle(1527, 747, 400, 300), "against the edge with an invisible border: exactly there, no gap");
            Place(wide, new Point(1500, 700), new[] { wa }, wa, 0, new Rectangle(870, 700, 1050, 290), "a place where it no longer fits: moved in");
            Place(small, new Point(-500, 100), new[] { wa, left }, wa, 0, new Rectangle(-500, 100, 400, 300), "placed on the other screen: opens there");
            Place(small, new Point(-500, 100), new[] { wa }, wa, 0, new Rectangle(760, 740, 400, 300), "that screen is gone: as if it was never placed");

            // ── Stored per keyboard, and used by the keyboard itself ──
            const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            string work = Path.Combine(Path.GetTempPath(), "osk_place_" + Guid.NewGuid().ToString("N"));
            string savedData = UserData.DirectoryOverride, savedReady = UserData.ReadyMadeFolderOverride, savedLang = Lang.CurrentCode;
            var savedLanguageOf = GroupNames.KeyboardLanguage;
            bool savedLight = ToolbarButton.IsLightTheme;
            KeyboardForm f = null;
            try
            {
                KeyboardForm.WordDatabaseDisabledForTest = true;
                string app = Path.Combine(work, "app");
                Directory.CreateDirectory(app);
                UserData.ReadyMadeFolderOverride = app;
                UserData.DirectoryOverride = Path.Combine(work, "data"); UserSettings.Reset();

                string file = Path.Combine(app, "A.kbl");
                Assert(UserSettings.PositionOf(file) == null && UserSettings.PositionOf(null) == null, "no place at first");
                UserSettings.SetPosition(file, new Point(-12, 34)); UserSettings.Reset();
                Assert(UserSettings.PositionOf(file.ToUpperInvariant()) == new Point(-12, 34), "kept in user.xml, whatever the case of the file name");
                UserSettings.CopyPosition(file, Path.Combine(work, "copy.kbl"));
                UserSettings.CopyPosition(Path.Combine(work, "none.kbl"), file);
                Assert(UserSettings.PositionOf(Path.Combine(work, "copy.kbl")) == new Point(-12, 34) && UserSettings.PositionOf(file) == new Point(-12, 34),
                    "a copy takes the place along; copying from a keyboard without a place changes nothing");
                for (int i = 0; i < UserSettings.PositionsMax; i++) UserSettings.SetPosition(Path.Combine(work, $"k{i}.kbl"), new Point(i, i));
                Assert(UserSettings.PositionOf(file) == null && UserSettings.PositionOf(Path.Combine(work, "k0.kbl")) != null, "only the keyboards moved last are kept");

                UserData.DirectoryOverride = Path.Combine(work, "data2"); UserSettings.Reset();
                string Make(string name, int w, int h)
                {
                    string p = Path.Combine(app, name);
                    SettingsManager.SaveSettings(KeyLayout.BuildDefaultQwerty(), new VisualTheme(), new WindowState { WindowWidth = w, WindowHeight = h }, new LayoutMeta(), p);
                    return p;
                }
                string numbers = Make("Numbers.kbl", 420, 260), letters = Make("Letters.kbl", 760, 260);
                f = new KeyboardForm(numbers);
                var screen = Screen.FromRectangle(f.Bounds).WorkingArea;
                int border = WindowPlacement.InvisibleBorder(f);
                void Open(string p) => typeof(KeyboardForm).GetMethod("ApplyLoadedSettings", Hidden).Invoke(f, new object[] { p, true });
                void Drag(Point to)       // as Windows reports a drag by the person
                {
                    typeof(Form).GetMethod("OnResizeBegin", Hidden).Invoke(f, new object[] { EventArgs.Empty });
                    f.Location = to;
                    typeof(Form).GetMethod("OnResizeEnd", Hidden).Invoke(f, new object[] { EventArgs.Empty });
                }
                Assert(f.Bottom == screen.Bottom + border && Math.Abs((f.Left + f.Right) - (screen.Left + screen.Right)) <= 1, $"a keyboard never moved starts centred at the bottom: {f.Bounds} on {screen}");
                Drag(f.Location);
                Assert(UserSettings.PositionOf(numbers) == null, "a click on the title bar without moving is no choice of a place");

                var corner = new Point(screen.Right + border - f.Width, screen.Bottom + border - f.Height);
                Drag(corner);
                Open(letters);
                Assert(Rectangle.FromLTRB(screen.Left - border, screen.Top, screen.Right + border, screen.Bottom + border).Contains(f.Bounds) && f.Width == 760,
                    $"a layout key opens the wide keyboard fully on the screen: {f.Bounds}");
                Open(numbers);
                Assert(f.Location == corner, $"back to the numbers: in the corner where the person put them, {f.Location} = {corner}");
                Assert(f.Width == 420, $"…at their own width, not that of the letters: {f.Width}");
                Open(letters); var top = new Point(screen.Left + 30, screen.Top + 20); Drag(top);
                Open(numbers); Assert(f.Location == corner, "moving the letters does not move the numbers");
                Open(letters); Assert(f.Location == top, "…and the letters open where they were put");
                Open(numbers);

                // ── Edit mode: the toolbars come on top of the keyboard, all of it stays on the screen ──
                var mode = typeof(KeyboardForm).GetMethod("SetMode", Hidden);
                void Mode(string name) => mode.Invoke(f, new[] { Enum.Parse(mode.GetParameters()[0].ParameterType, name) });
                var room = WindowPlacement.Room(screen, border);
                Mode("Edit");
                int bars = f.Height - 260;
                Assert(bars > 0 && f.Bottom == room.Bottom && f.Top == corner.Y - bars, $"Edit mode at the bottom of the screen: the toolbars come above the keys, which stay in place: {f.Bounds}");
                Mode("Normal");
                Assert(f.Location == corner && f.Height == 260, "leaving Edit mode: back at its place and height");
                Mode("Edit"); Open(letters);
                Assert(f.Location == top && f.Height == 260 + bars, $"loaded in Edit mode: the keys keep the height of the file, the toolbars are added: {f.Bounds}");
                Mode("Normal"); Assert(f.Height == 260, "…and leaving Edit mode leaves that height");
                Open(numbers); Mode("Edit"); Drag(new Point(f.Left - 50, f.Top - 40)); Mode("Normal");
                Assert(f.Location == new Point(corner.X - 50, corner.Y - 40) && UserSettings.PositionOf(numbers) == f.Location, $"dragged in Edit mode: the place of the keys is remembered, not that of the toolbars: {f.Location}");
                Drag(corner);

                // ── Without a title bar the window is not painted as a whole: the part added when it grows would stay unpainted ──
                int Style() => ((CreateParams)typeof(KeyboardForm).GetProperty("CreateParams", Hidden).GetValue(f)).ExStyle & 0x02000000;
                bool with = Style() != 0;
                f.FormBorderStyle = FormBorderStyle.None; bool without = Style() != 0;
                f.FormBorderStyle = FormBorderStyle.Sizable;
                Assert(with && !without && Style() != 0, "WS_EX_COMPOSITED only with a title bar");
                f.Location = corner;
                f.Close(); f.Dispose(); f = null;
                UserSettings.Reset();
                f = new KeyboardForm();
                Assert(f.Location == corner, $"the next start: the last keyboard, at its place: {f.Location}");
            }
            finally
            {
                if (f != null) { _ = f.Handle; f.Close(); f.Dispose(); }
                SendKeysHelper.SetUiControl(null);
                KeyboardForm.WordDatabaseDisabledForTest = false;
                GroupNames.KeyboardLanguage = savedLanguageOf;
                ToolbarButton.IsLightTheme = savedLight;
                UserData.ReadyMadeFolderOverride = savedReady;
                UserData.DirectoryOverride = savedData; UserSettings.Reset();
                Lang.Load(savedLang);
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }
}
