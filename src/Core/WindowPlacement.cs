// WindowPlacement.cs — where the keyboard window opens: at the place the person gave that keyboard (kept per keyboard in user.xml, see
// UserSettings.PositionOf), else centred at the bottom of the screen, just above the taskbar; always fully on the screen.
//
// Keyboards differ in size: from a small numeric keyboard at the right edge a layout key can open a wide AZERTY, which would then hang off
// the screen with its gear button (with the title bar hidden there is nothing left to drag it back with). And back again: the numeric
// keyboard returns to its own place, whatever had to be done for the AZERTY.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OnScreenKeyboard
{
    internal static class WindowPlacement
    {
        /// <summary>
        /// The window moved just enough to lie within <paramref name="area"/>; made smaller only when it is larger than that. A window that
        /// already fits stays exactly where it is.
        /// </summary>
        public static Rectangle Fit(Rectangle window, Rectangle area)
        {
            int w = Math.Min(window.Width, area.Width), h = Math.Min(window.Height, area.Height);
            return new Rectangle(
                Math.Max(area.Left, Math.Min(window.X, area.Right  - w)),
                Math.Max(area.Top,  Math.Min(window.Y, area.Bottom - h)), w, h);
        }

        /// <summary>The bounds for a keyboard of this size that is opened now.</summary>
        /// <param name="saved">The top left corner the person gave this keyboard, or null when they never placed it.</param>
        /// <param name="areas">The working areas (without the taskbar) of the screens there are now.</param>
        /// <param name="current">The working area of the screen the window is on now: for a keyboard without a place, or whose screen is gone.</param>
        /// <param name="border">The invisible part of the window frame at the left, the right and the bottom: it may lie off the screen, so a
        /// keyboard the person put against the edge comes back exactly there.</param>
        public static Rectangle Place(Size size, Point? saved, IEnumerable<Rectangle> areas, Rectangle current, int border)
        {
            if (saved is Point p)
            {
                var window = new Rectangle(p, size);
                Rectangle best = Rectangle.Empty; long most = 0;
                foreach (var a in areas)
                {
                    var common = Rectangle.Intersect(a, window);
                    long part = (long)common.Width * common.Height;
                    if (part > most) { most = part; best = a; }
                }
                if (most > 0) return Fit(window, Room(best, border));
            }
            var room = Room(current, border);
            return Fit(new Rectangle(room.Left + (room.Width - size.Width) / 2, room.Bottom - size.Height, size.Width, size.Height), room);
        }

        /// <summary>The working area with the room the invisible part of the window frame may take outside it.</summary>
        public static Rectangle Room(Rectangle area, int border) =>
            Rectangle.FromLTRB(area.Left - border, area.Top, area.Right + border, area.Bottom + border);

        /// <summary>Windows draws a thin line for the frame of a resizable window and leaves the rest of its width invisible.</summary>
        public static int InvisibleBorder(Form f) =>
            f.FormBorderStyle == FormBorderStyle.None ? 0 : Math.Max(0, (f.Width - f.ClientSize.Width) / 2 - 1);
    }
}
