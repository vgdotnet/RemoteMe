namespace RemoteMe.Core.Model;

// The keyboard layouts a connection can start its session with, instead of the layout this computer has on
// at the moment of connecting (decided on 2026-12-03). RDP sends one layout when it connects; the component
// sends these ids as they are (checked against a fake server on 2026-12-07). Windows on the remote computer
// can put the layout under its own default language, so a Russian language with the US layout appears when
// that language is Russian and English is sent. A session still signed in keeps the layout it started with,
// and IgnoreRemoteKeyboardLayout on the remote computer makes it keep only its own languages.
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
