using System.Drawing;

namespace RemoteMe.Core.Sessions;

// Where the tiles of the main window lie (decided on 2026-12-02). The line between the columns and the line
// between the rows can be dragged; their places are kept as fractions of the width and the height, so they
// hold when the window changes its size. Two tiles have only the line between the columns; four share both
// lines, so each line goes straight across.
public static class TileLayout {
    public const double Even = 0.5;

    // Where a line lies in a length: at its fraction, but leaving each side at least the minimum; a length too
    // short for two minimums is split in half.
    public static int SplitAt(int length, double? fraction, int minimum) {
        if (length < 2 * minimum) {
            return length / 2;
        }
        return Math.Clamp((int)Math.Round(length * (fraction ?? Even)), minimum, length - minimum);
    }

    // The fraction kept for a line dragged to a place; three decimals are finer than a pixel on any screen.
    public static double FractionOf(int position, int length) =>
        length > 0 ? Math.Round(Math.Clamp((double)position / length, 0, 1), 3) : Even;

    public static Rectangle[] Tiles(int count, Size area, int columnAt, int rowAt) {
        var right = area.Width - columnAt;
        var bottom = area.Height - rowAt;
        return count switch {
            1 => [new Rectangle(Point.Empty, area)],
            2 => [new Rectangle(0, 0, columnAt, area.Height), new Rectangle(columnAt, 0, right, area.Height)],
            _ => [
                new Rectangle(0, 0, columnAt, rowAt),
                new Rectangle(columnAt, 0, right, rowAt),
                new Rectangle(0, rowAt, columnAt, bottom),
                new Rectangle(columnAt, rowAt, right, bottom),
            ],
        };
    }
}
