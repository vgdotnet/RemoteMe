namespace RemoteMe.Core.Model;

public sealed record Settings {
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    // Display order of the groups. Within a group, connections follow their order in Connections.
    public IReadOnlyList<string> Groups { get; init; } = [];

    // The groups shown collapsed in the connection list, kept between runs (decided on 2026-11-19). The
    // JSON reader gives null, not the initial value, for a file written before it existed.
    public IReadOnlyList<string> CollapsedGroups {
        get;
        init => field = value ?? [];
    } = [];

    public IReadOnlyList<Connection> Connections { get; init; } = [];

    // The time zone of the clock above the list buttons, as a TimeZoneInfo id; null is the local time of
    // Windows. Left out of the file while null, so files without it open with the local time.
    public string? ClockTimeZone { get; init; }

    // The color of the doodle background of the left panel, one of ListBackground.Names; null, or a name
    // this version does not know, is the first one. Left out of the file while null.
    public string? Background { get; init; }

    // The width of the left panel the user last set, in pixels at 100% scale, so it is the same on screens
    // of any scale (decided on 2026-12-02); null is the default width. Left out of the file while null.
    public int? LeftPanelWidth { get; init; }

    // How many sessions the main window shows at once: 2 side by side or 4 in a grid (decided on
    // 2026-12-02). Null, or a count the menu does not offer, is one. Only the count is kept, not which
    // sessions the tiles showed: they change with every click on a row, and the file is shared through
    // the cloud drive. Left out of the file while null.
    public int? TileCount { get; init; }

    // Where the user put the line between the columns of tiles and the line between their rows, as fractions
    // of the width and the height of the session area (decided on 2026-12-02); null is the middle. Written
    // when the user lets go of a line. Left out of the file while null.
    public double? TileColumnSplit { get; init; }

    public double? TileRowSplit { get; init; }

    // Whether the main window has RemoteMe's own title bar, with the name and the resolution of the session
    // and the window buttons, also in full screen (decided on 2026-12-16). Null is shown; false is hidden,
    // which leaves the title bar of Windows in a window and none in full screen. Left out of the file while
    // null.
    public bool? TitleBar { get; init; }
}
