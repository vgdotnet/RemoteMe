using System.Drawing;

namespace RemoteMe.Core.Sessions;

// What the title bar of the main window says after the name of the connection (decided on 2026-12-16): the
// resolution and the scale the remote desktop has now, or what the session is doing while it has none.
public static class SessionSummary {
    // The desktop is null while its size is not known; the scale is null for a VM's console, which keeps the
    // guest's own.
    public static string Of(SessionState? state, Size? desktop, int? scale) => state switch {
        SessionState.Connected when desktop is { } size =>
            $"{size.Width} × {size.Height}" + (scale is { } percent ? $" · {percent}%" : ""),
        SessionState.Connected => "Connected",
        SessionState.Connecting => "Connecting...",
        SessionState.Reconnecting => "Reconnecting...",
        _ => "Not connected",
    };
}
