using System.Windows;
using System.Windows.Media;

namespace VibeCast.Retro.Room;

/// <summary>
/// A small drawing of each console, for the bar above the shelves. Drawn here from plain shapes: what one remembers of it across a room, and no more.
/// Dark consoles are drawn lighter than they are, and all have a bright edge, so that they can be told from what lies behind them.
/// </summary>
/// <param name="Wide">In units of a page that is 1080 high. All are <see cref="High"/> high.</param>
internal sealed record Badge(double Wide, Action<Badge.Pen> Draw)
{
    public const double High = 42;

    /// <summary>Draws in the units of the page, from the upper left corner of the badge.</summary>
    internal sealed class Pen(DrawingContext d)
    {
        private static readonly System.Windows.Media.Pen Rim = Line(0xF4F5F7, 2);
        private static System.Windows.Media.Pen Line(uint colour, double thick)
        {
            var p = new System.Windows.Media.Pen(Ink.Solid(colour), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }
        /// <summary>The outline of the console, with the bright edge.</summary>
        public void Body(string shape, uint colour) => d.DrawGeometry(Ink.Solid(colour), Rim, Geometry.Parse(shape));
        public void Body(double x, double y, double w, double h, double round, uint colour) => d.DrawRoundedRectangle(Ink.Solid(colour), Rim, new(x, y, w, h), round, round);
        public void Box(double x, double y, double w, double h, double round, uint colour) => d.DrawRoundedRectangle(Ink.Solid(colour), null, new(x, y, w, h), round, round);
        public void Fill(string shape, uint colour) => d.DrawGeometry(Ink.Solid(colour), null, Geometry.Parse(shape));
        public void Dot(double x, double y, double r, uint colour) => d.DrawEllipse(Ink.Solid(colour), null, new(x, y), r, r);
        public void Ring(double x, double y, double r, uint colour, double thick) => d.DrawEllipse(null, Line(colour, thick), new(x, y), r, r);
        public void Stroke(string shape, uint colour, double thick) => d.DrawGeometry(null, Line(colour, thick), Geometry.Parse(shape));
        public void Cross(double x, double y, double size, uint colour) { Box(x - size / 2, y - size / 6, size, size / 3, 0.5, colour); Box(x - size / 6, y - size / 2, size / 3, size, 0.5, colour); }
    }

    public static Badge? Of(string console) => All.GetValueOrDefault(console);

    /// <summary>A clock, for what was played lately.</summary>
    public static Badge Lately { get; } = new(36, p => { p.Ring(18, 21, 15, 0xF4F5F7, 3.5); p.Stroke("M18 12V21L24 25", 0xF4F5F7, 3.5); });
    /// <summary>The golden star that favourites have on the shelf as well.</summary>
    public static Badge Favourites { get; } = new(38, p => p.Fill("M19 3L24 14.5 36.5 15.7 27.1 24 29.9 36.3 19 29.9 8.1 36.3 10.9 24 1.5 15.7 14 14.500Z", 0xFFC548));

    private static readonly Dictionary<string, Badge> All = new()
    {
        // A beige PC under its screen.
        ["dos"] = new(48, p =>
        {
            p.Body(10, 2, 28, 22, 2, 0xD6CCB0); p.Box(13.5, 5.500, 21, 15, 1.5, 0x101218);
            p.Stroke("M17 9.500L20.5 13 17 16.500", 0x5BE08A, 2); p.Box(23, 15.5, 7, 2, 0, 0x5BE08A);
            p.Body(2, 25, 44, 14, 2, 0xD6CCB0);
            p.Box(25, 29, 17, 2.5, 0.5, 0x3A3830); p.Box(6, 29, 9, 2, 0, 0x8C8570); p.Box(6, 33, 9, 2, 0, 0x8C8570); p.Dot(20, 34, 1.7, 0x3FC46B);
        }),
        // One piece with a small screen, and the slit for the disk below it.
        ["mac"] = new(32, p =>
        {
            p.Body(3, 1, 26, 35, 2.5, 0xDED6C2); p.Box(6.5, 5, 19, 15, 2, 0x8E887A); p.Box(8, 6.5, 16, 12, 1.5, 0xE9F0EE);
            p.Fill("M10 8L10 14 11.500 12.700 12.800 15.300 13.800 14.800 12.600 12.300 14.500 12.100Z", 0x17181A);
            p.Box(15, 26, 11, 1.8, 0.5, 0x3A3830); p.Box(3, 32.5, 26, 1, 0, 0xA79F8B);
        }),
        // From the front: light above, dark below, with the flap and the two plugs.
        ["nes"] = new(60, p =>
        {
            p.Body(2, 8, 56, 27, 2, 0xD9D7D2);
            p.Fill("M3 22H57V34H3Z", 0x6B6A6C);
            p.Box(7, 12, 33, 10, 1, 0xB3B0AB); p.Box(7, 20, 33, 2, 0, 0x3A393B);
            p.Box(7, 26, 7, 4, 1, 0xE0342B); p.Box(17, 26, 7, 4, 1, 0xD9D7D2);
            p.Box(38, 25, 6, 7, 1, 0x1C1B1D); p.Box(47, 25, 6, 7, 1, 0x1C1B1D);
        }),
        // A black wedge with its red stripe.
        ["sms"] = new(60, p =>
        {
            p.Body("M12 9H48L58 26V34H2V26Z", 0x26272B);
            p.Fill("M4 26H56V30H4Z", 0xE3352C);
            p.Box(21, 13, 18, 4, 1, 0x7A7D86);
            p.Fill("M40 20H48L50 23H41Z", 0xE3352C);
        }),
        // From above: the great ring around the cartridge.
        ["genesis"] = new(56, p =>
        {
            p.Body("M8 5H48Q54 5 54 11V32Q54 38 48 38H8Q2 38 2 32V11Q2 5 8 5Z", 0x2B2C31);
            p.Ring(30, 19, 12, 0x9EA3AE, 3);
            p.Box(20, 16.5, 20, 5, 1.5, 0x0C0C0E);
            p.Box(7, 11, 4, 14, 2, 0x9EA3AE); p.Dot(9, 14, 2.6, 0xF0504A);
            p.Box(17, 34, 10, 2, 1, 0x9EA3AE); p.Box(33, 34, 10, 2, 1, 0x9EA3AE);
        }),
        // One corner is rounder than the others.
        ["gb"] = new(28, p =>
        {
            p.Body("M4 2H24Q26 2 26 4V33Q26 40 19 40H4Q2 40 2 38V4Q2 2 4 2Z", 0xC9C8C0);
            p.Box(5, 5, 18, 15, 2, 0x5B5F70); p.Box(8, 7, 12, 11, 0, 0xA6BC2C);
            p.Cross(9, 27.5, 8, 0x25262B);
            p.Dot(17, 29.5, 2.3, 0xB02358); p.Dot(22, 26.5, 2.3, 0xB02358);
        }),
        ["gg"] = new(60, p =>
        {
            p.Body("M12 7H48Q58 7 58 21T48 36H12Q2 36 2 21T12 7Z", 0x2B2C31);
            p.Box(17, 10, 26, 22, 2, 0x0C0C0E); p.Box(20, 13, 20, 15, 0, 0x55C0F0);
            p.Cross(10, 22, 9, 0xAEB3BE);
            p.Dot(48, 25, 2.7, 0x4F8DF5); p.Dot(53, 20, 2.7, 0x4F8DF5);
            p.Dot(49, 13, 1.8, 0xF0504A);
        }),
        // From above, with the two purple switches.
        ["snes"] = new(54, p =>
        {
            p.Body("M8 4H46Q52 4 52 10V33Q52 38 47 38H7Q2 38 2 33V10Q2 4 8 4Z", 0xD0CFD6);
            p.Box(12, 8, 30, 14, 2, 0xA9A8B3); p.Box(15, 12, 24, 5, 1, 0x35343C);
            p.Box(12, 25, 7, 10, 1.5, 0x7450C8); p.Box(35, 25, 7, 10, 1.5, 0x7450C8);
            p.Box(22, 27, 10, 6, 1.5, 0x8B8A96);
        }),
        // Like the first one, but coloured, with a round chin.
        ["gbc"] = new(28, p =>
        {
            p.Body("M5 2H23Q26 2 26 5V34Q26 38 14 40Q2 38 2 34V5Q2 2 5 2Z", 0x18A7A0);
            p.Fill("M5 5H23V19Q14 23 5 19Z", 0x1B1C20); p.Box(8, 7, 12, 11, 0, 0xF7E08A);
            p.Cross(9, 28, 8, 0x14151A);
            p.Dot(17, 30, 2.3, 0x14151A); p.Dot(22, 27, 2.3, 0x14151A);
        }),
        ["gba"] = new(60, p =>
        {
            p.Body("M13 8Q30 4 47 8Q57 9 58 17V27Q57 34 48 35Q30 38 12 35Q3 34 2 27V17Q3 9 13 8Z", 0x5A4FC8);
            p.Box(16, 10, 28, 21, 3, 0x17171C); p.Box(19, 13, 22, 15, 0, 0xBFE8F2);
            p.Cross(9, 20, 9, 0xE4E3F2);
            p.Dot(48, 23, 2.7, 0xE4E3F2); p.Dot(53, 18, 2.7, 0xE4E3F2);
        }),
        // From above: the round lid between two round buttons.
        ["psx"] = new(56, p =>
        {
            p.Body(2, 4, 52, 34, 3, 0xB9BBC2);
            p.Dot(28, 19, 13.5, 0x83868F); p.Dot(28, 19, 11.5, 0xD4D6DB); p.Dot(28, 19, 3, 0x83868F);
            p.Dot(9, 31, 3.6, 0x6B6E78); p.Dot(47, 31, 3.6, 0x6B6E78);
            p.Box(7, 8, 5, 2, 1, 0x3FC46B);
        }),
        // From the front: the arches, the cartridge on top and four plugs.
        ["n64"] = new(60, p =>
        {
            p.Body(20, 3, 20, 16, 2, 0x9BA0AA);
            p.Body("M2 36V24Q3 15 11 15Q17 15 19 18H41Q43 15 49 15Q57 15 58 24V36Z", 0x4A4E59);
            p.Box(24, 20, 12, 3, 1, 0xF0504A);
            foreach (var x in new[] { 10, 22.5, 35, 47.5 }) p.Box(x - 3.5, 27, 9, 6, 3, 0x101114);
        }),
        // Standing, as a tower with its ribs.
        ["ps2"] = new(34, p =>
        {
            p.Body(10, 2, 15, 35, 1.5, 0x23252D);
            p.Box(13, 5, 1.8, 29, 0, 0x6A7083); p.Box(16.5, 5, 1.8, 29, 0, 0x6A7083);
            p.Box(20.5, 5, 2, 14, 0, 0x3D7BFF); p.Dot(21.5, 31, 1.7, 0x3FC46B);
            p.Body(5, 36, 25, 4, 1.5, 0x3D7BFF);
        }),
        // From above: a great cross in the lid, and something green in the middle.
        ["xbox"] = new(56, p =>
        {
            p.Body(2, 4, 52, 34, 4, 0x24262A);
            p.Fill("M4 6H14L28 15 42 6H52V11L37 21 52 31V36H42L28 27 14 36H4V31L19 21 4 11Z", 0x565B63);
            p.Dot(28, 21, 7.5, 0x14240A); p.Dot(28, 21, 6, 0x86D62B);
        }),
        // A machine from the side of the player: its lit sign, the screen and the panel with a ball on its stick.
        ["arcade"] = new(34, p =>
        {
            p.Body("M4 1H30V9L28 11V23L32 27V31L30 32V41H4V32L2 31V27L6 23V11L4 9Z", 0x2B2440);
            p.Box(6, 3, 22, 5, 1, 0xFFC23A);
            p.Box(8.5, 11.5, 17, 11.5, 1, 0x8FE0F5);
            p.Fill("M6 24H28L31 28H3Z", 0xE0457B);
            p.Dot(11, 24, 2, 0xF0504A); p.Dot(20, 26, 1.2, 0xF4F5F7); p.Dot(24, 26, 1.2, 0xF4F5F7);
            p.Box(13, 33, 8, 5, 1, 0x6A5BD0);
        }),
        // From above: the round lid with its winding line, and four plugs in front.
        ["dc"] = new(44, p =>
        {
            p.Body(3, 2, 38, 35, 7, 0xE9E7E1);
            p.Dot(22, 17, 13.5, 0xB9B8B4); p.Dot(22, 17, 12.3, 0xF6F5F1);
            p.Stroke("M22 17.500Q23.500 15.500 21.200 15Q17.500 15 18 19Q19.500 23 24 21.500Q29 19 27 13Q23.500 8 17.500 10.500", 0xE2661E, 2);
            p.Box(8, 31.5, 28, 4, 1.5, 0x8C8D93);
            foreach (var x in new[] { 11, 18.3, 25.6, 33 }) p.Dot(x, 33.5, 1.2, 0x2A2B30);
        }),
        // Lying, with its arched back and the slot.
        ["ps3"] = new(60, p =>
        {
            p.Body("M2 34V20Q12 7 30 7T58 20V34Z", 0x1E2026);
            p.Fill("M3 20Q13 8.5 30 8.500T57 20Z", 0x4B505D);
            p.Box(3, 20, 54, 2.5, 0, 0xD3D7E0);
            p.Box(22, 27, 30, 2, 1, 0x8D93A2); p.Dot(9, 28, 2, 0xF0504A);
        }),
        // A cube with the lid on top and a handle.
        ["gc"] = new(46, p =>
        {
            p.Stroke("M14 9V3H32V9", 0xF4F5F7, 3.5);
            p.Body("M8 8H38L43 17V39H3V17Z", 0x6A5BD0);
            p.Fill("M8.5 9H37.500L41.8 16.800H4.200Z", 0x8E82E6);
            p.Fill("M12 13A11 3.2 0 1 0 34 13A11 3.2 0 1 0 12 13Z", 0x3A3180);
            p.Box(7, 21, 32, 13, 2, 0x3A3180);
            foreach (var x in new[] { 12.5, 19.5, 26.5, 33.5 }) p.Dot(x, 27.5, 2.4, 0xC9CBD6);
        }),
    };
}
