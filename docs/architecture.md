# RemoteMe architecture

Design as of 2026-11-17. This document describes how the application is split into parts.

## Components

```mermaid
flowchart TD
    subgraph UI["UI windows"]
        Main["Main window<br/>list and session area"]
        SessionWindows["Session windows<br/>detached, full screen"]
        Dialogs["Dialogs<br/>connection form, log"]
        Unlock["Unlock window<br/>master password"]
    end
    subgraph Services["Application services"]
        SessionManager["Session manager<br/>session lifecycle"]
        Display["Display and scale<br/>window size and DPI"]
        Vault["Vault<br/>key, cipher, model"]
    end
    Rdp["RDP wrapper<br/>AxHost, COM events"]
    File[("Settings file<br/>AES-GCM, next to the exe")]
    Component["mstscax.dll<br/>Windows component"]
    Remote["Remote computer<br/>or Hyper-V host"]

    Main --> SessionManager
    SessionWindows --> Display
    Dialogs --> Vault
    Unlock --> Vault
    SessionManager --> Rdp
    Display --> Rdp
    Vault <--> File
    Rdp <--> Component
    Component <--> Remote
```

Dependencies go only from top to bottom: windows know about services, services do not know about
windows. COM lives only in the RDP wrapper. Cryptography and file access live only in the vault.

## Data flows

1. **Unlock.** The unlock window passes the password to the vault. The vault reads the file header
   (version, salt, iteration count, key check, revision, nonce), derives 32 bytes with PBKDF2 and splits
   them with HKDF into the encryption key and the key-check key, compares the key check, decrypts with
   AES-GCM, parses the JSON and gives the connection model to the main window. The key check (an HMAC
   made with the key-check key) tells a wrong password apart from a damaged file; the AES-GCM tag, which
   also covers the header, catches damage and tampering. An unlock costs exactly what one password guess
   costs. A file in format 1 (up to v0.8.1: 64 bytes from PBKDF2, two blocks of full cost, the first the
   encryption key and the second the key-check key) is still read, and the next save writes it in
   format 2. The layout is described in `src/RemoteMe.Core/Vault/VaultHeader.cs`.
   When the master password is remembered on this computer (a box in the unlock window, off by default,
   or the "..." menu), RemoteMe opens without the window: `RememberedPassword` keeps the password in
   `RemoteMe.<computer>-<id>.unlock` next to the settings file (the id is a hash of the machine id and
   the Windows user's SID), encrypted with DPAPI for the current Windows user, with the salt of the
   settings file in the entropy; a blob made for the whole computer is refused. The salt changes with each new master
   password, so a password changed here or on another computer, or a copy DPAPI cannot decrypt, brings
   the unlock window back with the reason. A master password changed in RemoteMe, or a file read again
   with another one, replaces the saved copy.
2. **Save.** Every change in the UI goes through `SettingsStore.Apply` and is saved at once. Check that
   the file on disk is still the one the vault read or wrote last; otherwise a conflict is reported,
   nothing is written, and the UI asks whether to read the file again or overwrite it. Then model to
   JSON, encryption with a new nonce and the
   next revision, write to a temporary file, atomic replace of the main file. Connection passwords are
   kept in memory as `ProtectedSecret` (encrypted with a per-process key) and go into and out of the
   JSON without plain-text strings; plain-text buffers are zeroed.
3. **Connect.** A double click in the list (or the "Connect" button of the session area) makes the session manager create a session and take the address,
   user name and password from the model (a connection without a saved password asks for it first).
   The session talks to the component through `IRdpClient` (Core): `RdpConnectRequest.For` turns the
   connection into what the component gets (for a Hyper-V VM: the host, the VM ID and the session kind,
   no credentials), and the RDP wrapper sets the properties and calls `Connect`. The component raises events (logon, automatic reconnect,
   disconnect with a reason code). They change the session state, which updates the status dot in the
   list, the text in the session area and the log. Disconnect texts are our own (`DisconnectReasons`).
   A dropped connection is reconnected only by the component; when it gives up, the session waits for
   the user.
4. **Size and scale.** The RDP control watches its own size, DPI, parent and visibility, waits 300 ms
   for a series of changes to end, calculates the size and the scale (`SessionDisplay`) and calls
   `UpdateSessionDisplaySettings`.
5. **Detach and full screen.** The UI moves the session's RDP control between session views (the main
   window, a separate session window, a borderless full-screen window) with the WinForms `Parent`
   property; stage 1 showed the session survives it. The session manager in Core does not know about
   windows.

## Projects and modules

Three projects, and the output is still one exe: `RemoteMe.Core` (no UI, covered by tests), `RemoteMe`
(WinForms and COM), `RemoteMe.Tests`.

Layout: `RemoteMe.slnx` in the root; `src/RemoteMe.Core` (`net10.0`), `src/RemoteMe` (`net10.0-windows`),
`tests/RemoteMe.Tests` (xUnit v3). Shared build settings are in `Directory.Build.props`, code style in
`.editorconfig`, the single-file publish profile in `src/RemoteMe/Properties/PublishProfiles/SingleFile.pubxml`.

| Module | Project | Responsibility |
|---|---|---|
| Vault | Core | File format, key derivation, encryption, atomic write, master password change; `SettingsStore`: the settings the application works with, saved on every change, read again after an outside change; `RememberedPassword`: the master password saved on one computer with DPAPI (`Security/Dpapi.cs`) |
| Model | Core | Connections, groups, settings; schema version and migrations; `System.Text.Json` with source generation; edits (`SettingsEditor`) and the rows of the list with drop targets for dragging (`ConnectionListLayout`); where a click on the tab at the edge of the list takes its width (`ListWidth`); the scales a connection can have instead of the monitor's (`ConnectionScale`); the keyboard layouts a session can start with (`KeyboardLayouts`) |
| Sessions | Core | Session manager, states (disconnected, connecting, connected, reconnecting, failed), disconnect reason texts, `IRdpClient` (the component as the sessions see it), size and scale calculation (`SessionDisplay`), which session each tile of the main window shows and which tile has the keyboard (`SessionTiles`), where the tiles lie and where the lines between them can be dragged (`TileLayout`), what the title bar says about a session (`SessionSummary`) |
| Clock | Core | `ClockZone`: the time zone of the clock above the list buttons - finding it by id, its main city, the UTC offset text, search by city or offset |
| Log | Core | In-memory log of the run with a size limit, the log file written on its own thread, the hang detector and the marker of an unfinished run (`Logging/`, since `.gitignore` ignores `Log/` folders); the watchdog thread, the error handlers and the copy of the Windows crash records are in `RemoteMe/App` |
| RdpInterop | RemoteMe | `RdpClientControl` derived from `AxHost` and implementing `IRdpClient`, hand-declared COM interfaces, event sink |
| Display | RemoteMe | In `RdpClientControl`: delay for a series of size and DPI changes, the window's own DPI |
| UI | RemoteMe | Unlock window, main window (list, clock with a time zone window, one, two or four session tiles with a status overlay each and lines between them that can be dragged (`SessionGrid`), its own title bar with the name and the resolution of the session in place of the one of Windows (`TitleBar`, `TitleBarForm`), which the menu can hide), separate session window, full-screen window, connection form, password prompt for a connection, log window; menus drawn by Windows (`NativeMenu`), icon buttons that center their icon by its ink (`GlyphButton`), the tab at the edge of the list that narrows, widens and drags it (`ListHandle`) |
| Input | RemoteMe | `HotkeyHook`: low-level keyboard hook for the hotkeys while the focus is inside the remote desktop |
| App | RemoteMe | Entry point, manual wiring of dependencies, single instance, unhandled error handling |
| Build | - | Single-file publish profile; GitHub Actions: build, tests and formatting on every push (`build.yml`), a release with the exe and its SHA-256 for each `vX.Y.Z` tag (`release.yml`), not signed; a signing step through SignPath runs only when configured |

## Platform conventions

- .NET 10 (LTS), C# 14, nullable enabled, warnings as errors.
- `ApplicationHighDpiMode = PerMonitorV2` in the project file.
- `Rfc2898DeriveBytes.Pbkdf2` (SHA-256, at least 600,000 iterations as OWASP recommends), `HKDF`,
  `AesGcm`, `CryptographicOperations.ZeroMemory`.
- No trimming and no Native AOT: WinForms and built-in COM interop are not compatible with them.
- No third-party packages in the application itself.

## Technical risks

| Risk | What to do |
|---|---|
| The RDP component may not survive a move between windows | Checked in stage 1: it survives a move with the WinForms `Parent` property, no reconnect |
| The component captures keys inside the session | Its input window runs on its own thread, so the message loop never sees session keys; hotkeys need a low-level keyboard hook |
| All sessions run on one UI thread (an ActiveX requirement) | Accept for the first version; if it becomes a problem, one process per session |
| A series of resize events | Send only the final size; the width must be even, from 200 to 8192 |
| Scale change on the fly inside the guest Windows | Checked in stage 1: `UpdateSessionDisplaySettings` applies a new scale without a reconnect |
| Single-file may extract libraries to a temporary folder | Checked in stages 0 and 7: nothing is extracted |
| The settings file is edited on two machines | Single instance, atomic write, a version counter inside the file |
| Direct Hyper-V connection | The stage 1 probe found the settings for the local host with the current Windows account; the guest's password stays in a Windows dialog, a remote host is out of scope |

## Security risks

| Risk | What to do |
|---|---|
| Master password guessing on a copied file | Expensive key derivation, a warning for a password shorter than 12 characters (no hard minimum, by the owner's decision), parameters in the header so they can be raised later |
| A replaced or rolled back file (for example, a lowered iteration count) | The header is part of the data authenticated by AES-GCM; limits on accepted parameters |
| Passwords in process memory (.NET strings cannot be zeroed, dumps, page file) | Keep connection passwords encrypted and decrypt them only at connect time; zero the buffers; never write secrets to the log or to error messages |
| An unlocked application left unattended | Accepted: there is no auto-lock |
| The master password remembered on a computer | Off by default. Anyone signed in to Windows as this user on that computer, and any program running as this user, opens the connections without the password; accepted by the owner when the box is ticked. The copy is encrypted with DPAPI for this user (a blob made for the whole computer, which any of its users can make, is refused) and fits only the settings file and master password it was saved for; it travels with the shared folder but cannot be decrypted on another computer or for another user |
| Untrusted server certificate, man-in-the-middle attack | NLA (CredSSP) is offered and used whenever the server supports it, but not required: a server without it can choose TLS, and the password then goes inside TLS, as with mstsc's defaults. The component warns when it cannot verify the server, and Windows remembers the consent on each machine |
| The current Windows account signing in to another computer's Hyper-V host | Only this computer is accepted as the host: `localhost`, a loopback address, its name or one of its addresses. The connection form refuses another host, and a VM connection whose host is another computer (in a settings file shared with another machine) is not started |
| RDP bitmap cache on disk and traces in the registry | Turn off the persistent cache; the server certificate thumbprints the component keeps in the registry, shared with mstsc, stay |
| Clipboard and drives shared between sessions of different clients | Redirection is set per connection, drives are off by default |
| A replaced unsigned exe in a synced folder | A SHA-256 checksum with every release; releases are not signed (decided on 2026-11-17, after SignPath Foundation declined the application; the project can apply again later) |
| Public repository | No real addresses or user names in tests and screenshots |
