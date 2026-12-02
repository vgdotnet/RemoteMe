using System.ComponentModel;

namespace RemoteMe.UI;

// Where session controls live: the main window, a separate session window or a full-screen window.
// A control moves between views with the WinForms Parent property, which keeps the session alive.
[DesignerCategory("Code")]
internal sealed class SessionView : Panel {
    private const int FrameWidth = 2;

    public SessionView() {
        Dock = DockStyle.Fill;
        // Its own cursor, so the arrows shown over a line between tiles do not pass to it.
        Overlay = new SessionOverlay { Cursor = Cursors.Default };
        Controls.Add(Overlay);
    }

    public SessionOverlay Overlay { get; }

    public void Attach(Control sessionControl) {
        sessionControl.Dock = DockStyle.Fill;
        sessionControl.Parent = this;
        if (Overlay.Visible) {
            Overlay.BringToFront();
        }
    }

    // A tile of the grid in the main window has a frame, blue while the keyboard goes to it: the selection
    // color of Windows, as the row of its connection in the list (blue asked for on 2026-12-02). The frame
    // keeps its width, so the session does not change its size when the focus moves.
    public void SetFrame(bool framed, bool focused) {
        var padding = framed ? new Padding(LogicalToDeviceUnits(FrameWidth)) : Padding.Empty;
        if (Padding != padding) {
            Padding = padding;
        }
        BackColor = !framed ? SystemColors.Control : focused ? SystemColors.Highlight : SystemColors.ControlDark;
    }
}
