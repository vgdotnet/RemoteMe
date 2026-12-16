using System.ComponentModel;

namespace RemoteMe.UI;

internal enum TitleBarPart {
    Caption,
    Minimize,
    Maximize,
    Close,
}

// RemoteMe's own title bar (option A of three mockups, decided on 2026-12-16): the icon, the name of the
// session, its resolution, and the window buttons. It only draws itself: the mouse goes through it to the
// window, see TitleBarForm, so Windows moves the window and offers its snap layouts as for any title bar.
[DesignerCategory("Code")]
internal sealed class TitleBar : Control {
    private const int LogicalHeight = 32;
    private const int LogicalButtonWidth = 46;
    private const int LogicalGlyphSize = 10;
    private const int LogicalIconSize = 16;
    private const int LogicalGap = 10;
    private const TextFormatFlags TextFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter
        | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private const TextFormatFlags GlyphFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
        | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;

    // Segoe MDL2 Assets: ChromeMinimize, ChromeMaximize, ChromeRestore, ChromeClose.
    private const char MinimizeGlyph = (char)0xE921;
    private const char MaximizeGlyph = (char)0xE922;
    private const char RestoreGlyph = (char)0xE923;
    private const char CloseGlyph = (char)0xE8BB;

    // The colors Windows 11 gives its own close button.
    private static readonly Color CloseHover = Color.FromArgb(0xC4, 0x2B, 0x1C);
    private static readonly Color ClosePressed = Color.FromArgb(0xC8, 0x3C, 0x31);

    private string _summary = "";
    private WallpaperTheme? _theme;
    private bool _active = true;
    private bool _restores;
    private TitleBarPart? _hovered;
    private TitleBarPart? _pressed;
    private Font? _nameFont;
    private Font? _glyphFont;

    public TitleBar() {
        SetStyle(ControlStyles.Selectable, false);
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        Dock = DockStyle.Top;
        Height = LogicalHeight;
        AccessibleRole = AccessibleRole.TitleBar;
    }

    // The text after the name: the resolution and the scale, or what the session is doing.
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Summary {
        get => _summary;
        set => Set(ref _summary, value);
    }

    // The color of the left panel; null is the plain gray of Windows.
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public WallpaperTheme? Theme {
        get => _theme;
        set => Set(ref _theme, value);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active {
        get => _active;
        set => Set(ref _active, value);
    }

    // Whether the middle button takes the window back from full screen or maximized.
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Restores {
        get => _restores;
        set => Set(ref _restores, value);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TitleBarPart? Hovered {
        get => _hovered;
        set => Set(ref _hovered, value);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TitleBarPart? Pressed {
        get => _pressed;
        set => Set(ref _pressed, value);
    }

    private int ButtonWidth => LogicalToDeviceUnits(LogicalButtonWidth);

    public TitleBarPart PartAt(int x) => ((ClientSize.Width - 1 - x) / ButtonWidth) switch {
        0 => TitleBarPart.Close,
        1 => TitleBarPart.Maximize,
        2 => TitleBarPart.Minimize,
        _ => TitleBarPart.Caption,
    };

    protected override void WndProc(ref Message m) {
        if (m.Msg == NativeMethods.WmNcHitTest) {
            m.Result = NativeMethods.HtTransparent;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnTextChanged(EventArgs e) {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e) {
        base.OnFontChanged(e);
        DropFonts();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e) {
        base.OnDpiChangedAfterParent(e);
        DropFonts();
        Invalidate();
    }

    protected override void Dispose(bool disposing) {
        if (disposing) {
            DropFonts();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e);
        var graphics = e.Graphics;
        var theme = SystemInformation.HighContrast ? null : _theme;
        var back = theme?.Base ?? SystemColors.Control;
        var ink = theme is null ? SystemColors.ControlText : Color.Black;
        var name = _active ? ink : Palette.Blend(back, ink, 0.6);
        var summary = Palette.Blend(back, ink, _active ? 0.7 : 0.55);
        graphics.Clear(back);

        var gap = LogicalToDeviceUnits(LogicalGap);
        var icon = LogicalToDeviceUnits(LogicalIconSize);
        graphics.DrawIcon(AppIcon.Value, new Rectangle(gap, (Height - icon) / 2, icon, icon));
        var left = gap + icon + gap;
        DrawTexts(graphics, Rectangle.FromLTRB(left, 0, Math.Max(left, Width - 3 * ButtonWidth - gap), Height), gap, name, summary);

        DrawButton(graphics, 2, TitleBarPart.Minimize, MinimizeGlyph, back, ink, name);
        DrawButton(graphics, 1, TitleBarPart.Maximize, _restores ? RestoreGlyph : MaximizeGlyph, back, ink, name);
        DrawButton(graphics, 0, TitleBarPart.Close, CloseGlyph, back, ink, name);
    }

    // The name gives way to the resolution when the window is narrow.
    private void DrawTexts(Graphics graphics, Rectangle area, int gap, Color nameColor, Color summaryColor) {
        _nameFont ??= new Font(Font, FontStyle.Bold);
        // Measured without the ellipsis, which would give the width of the text already cut.
        var summaryWidth = _summary.Length == 0 ? 0 : TextRenderer.MeasureText(graphics, _summary, Font, Size.Empty, TextFlags).Width + gap;
        var nameWidth = Math.Min(TextRenderer.MeasureText(graphics, Text, _nameFont, Size.Empty, TextFlags).Width, Math.Max(0, area.Width - summaryWidth));
        TextRenderer.DrawText(graphics, Text, _nameFont, area with { Width = nameWidth }, nameColor, TextFlags | TextFormatFlags.EndEllipsis);
        if (_summary.Length > 0) {
            var x = area.Left + nameWidth + gap;
            TextRenderer.DrawText(graphics, _summary, Font, Rectangle.FromLTRB(x, 0, Math.Max(x, area.Right), area.Bottom), summaryColor, TextFlags | TextFormatFlags.EndEllipsis);
        }
    }

    private void DrawButton(Graphics graphics, int fromRight, TitleBarPart part, char glyph, Color back, Color ink, Color glyphColor) {
        var bounds = new Rectangle(Width - (fromRight + 1) * ButtonWidth, 0, ButtonWidth, Height);
        if (_hovered == part) {
            var pressed = _pressed == part;
            var close = part == TitleBarPart.Close;
            using var fill = new SolidBrush(close ? pressed ? ClosePressed : CloseHover : Palette.Blend(back, ink, pressed ? 0.2 : 0.1));
            graphics.FillRectangle(fill, bounds);
            glyphColor = close ? Color.White : ink;
        }
        _glyphFont ??= new Font("Segoe MDL2 Assets", LogicalToDeviceUnits(LogicalGlyphSize), GraphicsUnit.Pixel);
        TextRenderer.DrawText(graphics, glyph.ToString(), _glyphFont, bounds, glyphColor, GlyphFlags);
    }

    private void DropFonts() {
        _nameFont?.Dispose();
        _nameFont = null;
        _glyphFont?.Dispose();
        _glyphFont = null;
    }

    private void Set<T>(ref T field, T value) {
        if (!EqualityComparer<T>.Default.Equals(field, value)) {
            field = value;
            Invalidate();
        }
    }
}
