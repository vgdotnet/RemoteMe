namespace RemoteMe.Core.Model;

// The keyboard layouts a connection can start its session with, instead of the layout this computer has on
// at the moment of connecting (decided on 2026-12-03). RDP sends one layout when it connects, and Windows on
// the remote computer adds it to the languages of the session when it has not got it; switching languages in
// the session then follows the remote computer's own list.
public static class KeyboardLayouts {
    public static readonly IReadOnlyList<KeyboardLayout> Choices = [
        new("00000409", "English (United States)"),
        new("00000419", "Russian"),
    ];

    // A layout from the settings file; anything the form does not offer is the layout of this computer.
    public static string? Of(string? id) =>
        Choices.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase))?.Id;
}

// A Windows keyboard layout: its id, as GetKeyboardLayoutName gives it, and the name the form shows.
public sealed record KeyboardLayout(string Id, string Name);
