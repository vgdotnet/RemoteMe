using System.ComponentModel;
using System.Runtime.InteropServices;
using static RemoteMe.NativeMethods;

namespace RemoteMe.UI;

// A window that can have RemoteMe's own title bar instead of the one of Windows. The window keeps the style
// of a normal one, so it keeps its shadow, its snapping and its borders on the other three sides; only the
// room Windows leaves for its title bar is given to the client area. A window without a border, which is
// what full screen is here, shows the same title bar but is not moved or resized by it.
[DesignerCategory("Code")]
internal class TitleBarForm : Form {
    // How far down from the top edge the mouse resizes the window.
    private const int LogicalResizeHeight = 5;

    private bool _ownTitleBar;

    protected TitleBarForm() {
        TitleBar = new TitleBar { Visible = false };
    }

    // Added to the window by the derived class, after its other docked controls.
    protected TitleBar TitleBar { get; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    protected bool OwnTitleBar {
        get => _ownTitleBar;
        set {
            if (_ownTitleBar == value) {
                return;
            }
            _ownTitleBar = value;
            TitleBar.Visible = value;
            if (IsHandleCreated) {
                // Windows asks for the client area again.
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate | SwpFrameChanged);
            }
        }
    }

    private bool HasBorder => FormBorderStyle != FormBorderStyle.None;

    // The middle button and a double click on the title bar in full screen.
    protected virtual void RestoreFromFullScreen() {
    }

    protected override void OnResize(EventArgs e) {
        base.OnResize(e);
        TitleBar.Restores = !HasBorder || WindowState == FormWindowState.Maximized;
    }

    protected override void WndProc(ref Message m) {
        if (!_ownTitleBar) {
            base.WndProc(ref m);
            return;
        }
        switch (m.Msg) {
            case WmNcCalcSize when HasBorder:
                GiveTitleBarToClient(ref m);
                return;
            case WmNcActivate:
                TitleBar.Active = m.WParam != IntPtr.Zero;
                // Keeps Windows from drawing its own title bar over the window.
                m.LParam = -1;
                break;
            case WmNcHitTest:
                var point = TitleBar.PointToClient(ScreenPoint(m.LParam));
                if (TitleBar.ClientRectangle.Contains(point)) {
                    m.Result = HitTest(point);
                    return;
                }
                break;
            case WmNcMouseMove:
                var hovered = PartOf(m.WParam);
                TitleBar.Hovered = hovered;
                if (hovered is not null) {
                    TrackLeave();
                    return;
                }
                break;
            case WmNcMouseLeave:
                TitleBar.Hovered = null;
                TitleBar.Pressed = null;
                break;
            case WmNcLButtonDown or WmNcLButtonDblClk when PartOf(m.WParam) is { } part:
                // Windows would draw its own old-style button and follow the mouse itself.
                TitleBar.Hovered = part;
                TitleBar.Pressed = part;
                m.Result = IntPtr.Zero;
                return;
            case WmNcLButtonUp when PartOf(m.WParam) is { } part:
                var pressed = TitleBar.Pressed;
                TitleBar.Pressed = null;
                m.Result = IntPtr.Zero;
                if (pressed == part) {
                    BeginInvoke(() => Press(part));
                }
                return;
            case WmNcLButtonUp:
                TitleBar.Pressed = null;
                break;
            case WmNcLButtonDblClk when IsFullScreenCaption(m.WParam):
                m.Result = IntPtr.Zero;
                BeginInvoke(RestoreFromFullScreen);
                return;
            case WmNcLButtonDown or WmNcRButtonDown or WmNcRButtonUp when IsFullScreenCaption(m.WParam):
                m.Result = IntPtr.Zero;
                return;
        }
        base.WndProc(ref m);
    }

    // Both forms of the message start with the rectangle of the window, which comes back as the client area.
    // The left, right and bottom borders stay as Windows makes them, and the top goes up to the edge of the
    // window. A maximized window reaches over the edges of the monitor by its border, so its top stays below.
    private void GiveTitleBarToClient(ref Message m) {
        var top = Marshal.PtrToStructure<Rect>(m.LParam).Top;
        base.WndProc(ref m);
        var client = Marshal.PtrToStructure<Rect>(m.LParam);
        client.Top = top + (IsZoomed(Handle) ? BorderHeight() : 0);
        Marshal.StructureToPtr(client, m.LParam, false);
        m.Result = IntPtr.Zero;
    }

    private int BorderHeight() {
        var dpi = GetDpiForWindow(Handle);
        return GetSystemMetricsForDpi(SmCySizeFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
    }

    private int HitTest(Point point) {
        if (HasBorder && !IsZoomed(Handle) && point.Y < LogicalToDeviceUnits(LogicalResizeHeight)) {
            var corner = LogicalToDeviceUnits(2 * LogicalResizeHeight);
            return point.X < corner ? HtTopLeft : point.X >= TitleBar.Width - corner ? HtTopRight : HtTop;
        }
        return TitleBar.PartAt(point.X) switch {
            TitleBarPart.Minimize => HtMinButton,
            // Windows 11 shows its snap layouts over a maximize button, which a window in full screen must
            // not take, so there the button goes by a code Windows does nothing with.
            TitleBarPart.Maximize => HasBorder ? HtMaxButton : HtHelp,
            TitleBarPart.Close => HtClose,
            _ => HtCaption,
        };
    }

    private static TitleBarPart? PartOf(IntPtr hit) => (int)hit switch {
        HtMinButton => TitleBarPart.Minimize,
        HtMaxButton or HtHelp => TitleBarPart.Maximize,
        HtClose => TitleBarPart.Close,
        _ => null,
    };

    private bool IsFullScreenCaption(IntPtr hit) => !HasBorder && (int)hit == HtCaption;

    private void Press(TitleBarPart part) {
        // The window moves from under the mouse, which would leave the button lit.
        TitleBar.Hovered = null;
        switch (part) {
            case TitleBarPart.Minimize:
                WindowState = FormWindowState.Minimized;
                break;
            case TitleBarPart.Maximize when !HasBorder:
                RestoreFromFullScreen();
                break;
            case TitleBarPart.Maximize:
                WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                break;
            case TitleBarPart.Close:
                Close();
                break;
        }
    }

    private void TrackLeave() {
        var info = new TrackMouseEventInfo {
            Size = Marshal.SizeOf<TrackMouseEventInfo>(),
            Flags = TmeLeave | TmeNonClient,
            Window = Handle,
        };
        TrackMouseEvent(ref info);
    }

    private static Point ScreenPoint(IntPtr lParam) => new((short)((long)lParam & 0xFFFF), (short)(((long)lParam >> 16) & 0xFFFF));
}
