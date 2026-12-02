using System.ComponentModel;
using RemoteMe.Core.Sessions;

namespace RemoteMe.UI;

// The session area of the main window: one tile, two side by side or four in a grid (decided on
// 2026-12-02), see SessionTiles. The tiles are made once and the ones not in use are hidden; the session
// controls are moved out of a tile before it is hidden, since a hidden control is left out of layout and
// its session would keep the old resolution.
//
// The tiles touch, and their frames make the line between them. The line can be dragged, and a double
// click puts it back in the middle (see TileLayout). Only the frames take the mouse, the rest of a tile is
// its session, so the line is caught in the frames of the two tiles beside it.
[DesignerCategory("Code")]
internal sealed class SessionGrid : Panel {
    // Room for the two buttons of a tile side by side; a tile lower than this still shows its buttons.
    private const int MinimumTileWidth = 360;
    private const int MinimumTileHeight = 200;
    private const int LineReach = 3;

    private int _count = 1;
    private double _columnSplit = TileLayout.Even;
    private double _rowSplit = TileLayout.Even;
    private int _columnAt;
    private int _rowAt;
    private Lines _dragging;

    public SessionGrid() {
        Dock = DockStyle.Fill;
        Tiles = [.. Enumerable.Range(0, 4).Select(_ => new SessionView { Dock = DockStyle.None })];
        Controls.AddRange([.. Tiles]);
        foreach (var tile in Tiles) {
            tile.MouseDown += OnTileMouseDown;
            tile.MouseMove += OnTileMouseMove;
            tile.MouseUp += (_, _) => EndDrag();
            tile.MouseCaptureChanged += (_, _) => EndDrag();
            tile.MouseLeave += (_, _) => {
                if (_dragging == Lines.None) {
                    tile.Cursor = Cursors.Default;
                }
            };
        }
        ShowCount();
    }

    // Raised when the user lets go of a line or puts it back in the middle.
    public event EventHandler? SplitChanged;

    [Flags]
    private enum Lines {
        None = 0,
        Column = 1,
        Row = 2,
    }

    public IReadOnlyList<SessionView> Tiles { get; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Count {
        get => _count;
        set {
            if (_count != value) {
                _count = value;
                ShowCount();
            }
        }
    }

    // The place of the line between the columns, as a fraction of the width.
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double ColumnSplit {
        get => _columnSplit;
        set {
            _columnSplit = value;
            PerformLayout();
        }
    }

    // The place of the line between the rows, as a fraction of the height.
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double RowSplit {
        get => _rowSplit;
        set {
            _rowSplit = value;
            PerformLayout();
        }
    }

    // Whether a point of a tile, in the tile's own coordinates, is on a line between the tiles.
    public bool IsOnLine(SessionView tile, Point point) => LinesAt(ToGrid(tile, point)) != Lines.None;

    protected override void OnLayout(LayoutEventArgs levent) {
        base.OnLayout(levent);
        var area = ClientSize;
        _columnAt = TileLayout.SplitAt(area.Width, _columnSplit, LogicalToDeviceUnits(MinimumTileWidth));
        _rowAt = TileLayout.SplitAt(area.Height, _rowSplit, LogicalToDeviceUnits(MinimumTileHeight));
        var bounds = TileLayout.Tiles(_count, area, _columnAt, _rowAt);
        for (var i = 0; i < _count; i++) {
            Tiles[i].Bounds = bounds[i];
        }
    }

    private static Point ToGrid(object? tile, Point point) => point + (Size)((Control)tile!).Location;

    private Lines LinesAt(Point point) {
        if (_count == 1) {
            return Lines.None;
        }
        var reach = LogicalToDeviceUnits(LineReach);
        var lines = Math.Abs(point.X - _columnAt) <= reach ? Lines.Column : Lines.None;
        if (_count == 4 && Math.Abs(point.Y - _rowAt) <= reach) {
            lines |= Lines.Row;
        }
        return lines;
    }

    private void OnTileMouseDown(object? sender, MouseEventArgs e) {
        var lines = e.Button == MouseButtons.Left ? LinesAt(ToGrid(sender, e.Location)) : Lines.None;
        if (lines == Lines.None) {
            return;
        }
        if (e.Clicks == 2) {
            if (lines.HasFlag(Lines.Column)) {
                _columnSplit = TileLayout.Even;
            }
            if (lines.HasFlag(Lines.Row)) {
                _rowSplit = TileLayout.Even;
            }
            PerformLayout();
            SplitChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        // The tile keeps the mouse while the line is dragged, also when the mouse goes over another tile.
        ((Control)sender!).Capture = true;
        _dragging = lines;
    }

    // The tiles follow the mouse while the line is dragged; each session takes its new size a moment after
    // the mouse stops, as when the window is resized.
    private void OnTileMouseMove(object? sender, MouseEventArgs e) {
        var point = ToGrid(sender, e.Location);
        if (_dragging == Lines.None) {
            ((Control)sender!).Cursor = LinesAt(point) switch {
                Lines.Column | Lines.Row => Cursors.SizeAll,
                Lines.Column => Cursors.SizeWE,
                Lines.Row => Cursors.SizeNS,
                _ => Cursors.Default,
            };
            return;
        }
        if (_dragging.HasFlag(Lines.Column)) {
            _columnSplit = DraggedTo(point.X, ClientSize.Width, LogicalToDeviceUnits(MinimumTileWidth));
        }
        if (_dragging.HasFlag(Lines.Row)) {
            _rowSplit = DraggedTo(point.Y, ClientSize.Height, LogicalToDeviceUnits(MinimumTileHeight));
        }
        PerformLayout();
    }

    private static double DraggedTo(int position, int length, int minimum) =>
        TileLayout.FractionOf(TileLayout.SplitAt(length, (double)position / Math.Max(1, length), minimum), length);

    private void EndDrag() {
        if (_dragging == Lines.None) {
            return;
        }
        _dragging = Lines.None;
        SplitChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowCount() {
        for (var i = 0; i < Tiles.Count; i++) {
            Tiles[i].Visible = i < _count;
        }
        PerformLayout();
    }
}
