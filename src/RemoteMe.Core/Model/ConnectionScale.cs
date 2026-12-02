namespace RemoteMe.Core.Model;

// The scales a connection can have instead of the monitor's, chosen in the menu of its row (decided on
// 2026-12-02). A smaller scale fits more of the remote desktop into a small tile, a larger one makes it
// easier to read.
public static class ConnectionScale {
    public static readonly IReadOnlyList<int> Choices = [100, 125, 150, 175, 200];

    // A scale from the settings file; anything the menu does not offer follows the monitor.
    public static int? Of(int? scale) => scale is { } value && Choices.Contains(value) ? value : null;
}
