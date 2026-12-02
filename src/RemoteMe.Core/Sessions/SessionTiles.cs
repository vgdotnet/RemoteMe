namespace RemoteMe.Core.Sessions;

// The tiles of the session area of the main window: one, two side by side or four in a grid (option A of
// four mockups, decided on 2026-12-02). A tile shows the session of one connection or is empty. The
// focused tile is the one the keyboard goes to and the one a click on a row of the list fills.
public sealed class SessionTiles {
    public static readonly IReadOnlyList<int> Counts = [1, 2, 4];

    // Never changed in place: every change makes a new array.
    private readonly Guid?[] _connections;

    private SessionTiles(Guid?[] connections, int focused) {
        _connections = connections;
        Focused = focused;
    }

    public int Count => _connections.Length;

    public int Focused { get; }

    public Guid? FocusedConnection => _connections[Focused];

    public Guid? this[int index] => _connections[index];

    // A count from the settings file; anything but 2 or 4 is one tile.
    public static int CountOf(int? count) => count is 2 or 4 ? count.Value : 1;

    public static SessionTiles Empty(int? count) => new(new Guid?[CountOf(count)], 0);

    public int IndexOf(Guid connectionId) => Array.IndexOf(_connections, (Guid?)connectionId);

    public SessionTiles Focus(int index) => new(_connections, Math.Clamp(index, 0, Count - 1));

    // A connection a tile already shows focuses that tile; any other goes into the focused tile.
    public SessionTiles Show(Guid connectionId) {
        var index = IndexOf(connectionId);
        if (index >= 0) {
            return Focus(index);
        }
        var connections = (Guid?[])_connections.Clone();
        connections[Focused] = connectionId;
        return new(connections, Focused);
    }

    // Fewer tiles keep the first ones, and the focused tile's connection moves into the last kept tile when
    // its own tile goes. Empty tiles then take the open sessions no tile shows, in the order given.
    public SessionTiles WithCount(int count, IEnumerable<Guid> openSessions) {
        count = CountOf(count);
        var connections = new Guid?[count];
        Array.Copy(_connections, connections, Math.Min(count, Count));
        var focused = Focused;
        if (focused >= count) {
            focused = count - 1;
            if (FocusedConnection is { } kept) {
                connections[focused] = kept;
            }
        }
        var waiting = new Queue<Guid>(openSessions.Distinct().Where(id => Array.IndexOf(connections, (Guid?)id) < 0));
        for (var i = 0; i < count && waiting.Count > 0; i++) {
            connections[i] ??= waiting.Dequeue();
        }
        return new(connections, focused);
    }

    // Tiles whose connection was deleted become empty.
    public SessionTiles Keep(IReadOnlySet<Guid> connectionIds) {
        var connections = _connections.Select(id => id is { } value && connectionIds.Contains(value) ? id : null).ToArray();
        return new(connections, Focused);
    }
}
