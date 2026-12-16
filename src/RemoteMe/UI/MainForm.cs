using System.ComponentModel;
using System.Runtime.InteropServices;
using RemoteMe.Core.Logging;
using RemoteMe.Core.Model;
using RemoteMe.Core.Sessions;
using RemoteMe.Core.Vault;
using RemoteMe.Input;
using RemoteMe.RdpInterop;

namespace RemoteMe.UI;

[DesignerCategory("Code")]
internal sealed class MainForm : TitleBarForm, IMessageFilter {
    private const string LogSource = "Settings";
    private const string ReturnText = "Return to main window";
    private const int DefaultListWidth = 300;
    private const int IconButtonSize = 40;
    private const string AddGlyph = "";
    private const string MoreGlyph = "";
    private const string FullScreenGlyph = "";
    private const string WindowGlyph = "";
    private const string TilesGlyph = "";

    private readonly SettingsStore _store;
    private readonly AppLog _log;
    private readonly string _logPath;
    private readonly SessionManager _sessions;
    private readonly Dictionary<Guid, SessionWindow> _windows = [];
    private readonly Dictionary<Guid, FullScreenWindow> _fullScreens = [];
    private readonly SplitContainer _split;
    private readonly Button _listStrip;
    private readonly ToolTip _toolTip = new();
    private readonly Font _stripFont;
    private readonly GlyphButton _fullScreenButton;
    private readonly GlyphButton _tilesButton;
    private readonly GlyphButton _addButton;
    private readonly GlyphButton _moreButton;
    private readonly TableLayoutPanel _bottomBar;
    private readonly WallpaperPanel _leftPanel;
    private readonly List<Button> _iconButtons = [];
    private readonly Panel _bottomLine;
    private readonly Font _glyphFont;
    private readonly ConnectionList _list;
    private readonly ClockPanel _clock;
    private readonly ListHandle _handle;
    private readonly SessionGrid _grid;
    private SessionTiles _tiles;
    private HotkeyHook? _hotkeys;
    private NativeMethods.WinEventProc? _focusCallback;
    private IntPtr _focusHook;
    private bool _handleDragging;
    private int _dragStartWidth;
    private bool _splitterDragged;
    private Guid? _menuConnectionId;
    private LogForm? _logForm;
    private bool _mainFullScreen;
    private Rectangle _windowedBounds;
    private bool _windowedMaximized;
    private bool _closing;

    public MainForm(SettingsStore store, AppLog log, string logPath) {
        _store = store;
        _log = log;
        _logPath = logPath;
        _sessions = new SessionManager(CreateRdpClient, log);

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1280, 800);
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterScreen;
        Text = Messages.Title;
        Icon = AppIcon.Value;

        _list = new ConnectionList { Dock = DockStyle.Fill };
        _glyphFont = new Font("Segoe MDL2 Assets", 11f);
        _addButton = CreateIconButton(AddGlyph, "Add connection");
        _tilesButton = CreateIconButton(TilesGlyph, "Sessions on screen");
        _fullScreenButton = CreateIconButton(FullScreenGlyph, "");
        ShowMainFullScreenState();
        _moreButton = CreateIconButton(MoreGlyph, "More commands");
        _bottomBar = new TableLayoutPanel {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            ColumnCount = 5,
            RowCount = 1,
            Padding = Padding.Empty,
            BackColor = Color.Transparent,
        };
        _bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _bottomBar.Controls.Add(_addButton, 0, 0);
        _bottomBar.Controls.Add(_tilesButton, 2, 0);
        _bottomBar.Controls.Add(_fullScreenButton, 3, 0);
        _bottomBar.Controls.Add(_moreButton, 4, 0);
        _bottomLine = new Panel { Dock = DockStyle.Bottom, Height = 1 };
        ApplyPalette();
        _clock = new ClockPanel { Dock = DockStyle.Bottom };

        _grid = new SessionGrid {
            ColumnSplit = store.Current.TileColumnSplit ?? TileLayout.Even,
            RowSplit = store.Current.TileRowSplit ?? TileLayout.Even,
        };
        _tiles = SessionTiles.Empty(store.Current.TileCount);
        _split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        _leftPanel = new WallpaperPanel { Dock = DockStyle.Fill };
        _leftPanel.Controls.Add(_list);
        _leftPanel.Controls.Add(_bottomLine);
        _leftPanel.Controls.Add(_clock);
        _leftPanel.Controls.Add(_bottomBar);
        // The tab lies above the rows and the circles and is always seen; the compact strip keeps its width
        // and the tab may cover the edge of a circle (decided on 2026-11-19).
        _handle = new ListHandle { Size = new Size(16, 48) };
        _leftPanel.Controls.Add(_handle);
        _handle.BringToFront();
        ShowHandleState();
        _split.Panel1.Controls.Add(_leftPanel);
        _split.Panel2.Controls.Add(_grid);
        _listStrip = new Button {
            Dock = DockStyle.Left,
            Width = 18,
            Text = "›",
            Visible = false,
            FlatStyle = FlatStyle.Flat,
            TabStop = false,
            BackColor = SystemColors.ControlDark,
            ForeColor = SystemColors.ControlLightLight,
            AccessibleName = "Show the list",
        };
        _listStrip.Font = _stripFont = new Font(_listStrip.Font.FontFamily, _listStrip.Font.Size * 1.6f, FontStyle.Bold);
        _listStrip.FlatAppearance.BorderSize = 0;
        _listStrip.FlatAppearance.MouseOverBackColor = SystemColors.Highlight;
        _toolTip.SetToolTip(_listStrip, "Show the list (Ctrl+Alt+Home)");
        Controls.Add(_split);
        Controls.Add(_listStrip);
        Controls.Add(TitleBar);

        ResumeLayout(false);

        _sessions.SessionChanged += (_, id) => OnSessionChanged(id);
        _list.StatusOf = StatusOf;
        _addButton.Click += (_, _) => AddConnection();
        _clock.Click += (_, _) => ChooseClockTimeZone();
        _tilesButton.Click += (_, _) => ShowTilesMenu();
        _grid.SplitChanged += (_, _) => SaveTileSplit();
        _fullScreenButton.Click += (_, _) => ToggleMainFullScreen();
        _moreButton.Click += (_, _) => ShowMoreMenu();
        _listStrip.Click += (_, _) => ToggleList();
        _handle.Clicked += (_, _) => StepList();
        _handle.DragStarted += (_, _) => {
            _handleDragging = true;
            _dragStartWidth = _split.SplitterDistance;
        };
        _handle.Dragged += (_, offset) => {
            SetListWidth(_dragStartWidth + offset);
            SnapList();
        };
        _handle.DragEnded += (_, _) => {
            _handleDragging = false;
            SnapList();
            SaveListWidth();
        };
        _leftPanel.SizeChanged += (_, _) => PlaceHandle();
        _bottomBar.SizeChanged += (_, _) => FitBarButtons();
        _list.SizeChanged += (_, _) => PlaceHandle();
        _list.ClientSizeChanged += (_, _) => PlaceHandle();
        _list.Invalidated += (_, _) => _handle.Invalidate();
        _clock.Invalidated += (_, _) => _handle.Invalidate();
        _list.ConnectionSelected += (_, e) => ShowConnection(e.Connection);
        _list.ConnectionActivated += (_, e) => OpenConnection(e.Connection);
        _list.MenuRequested += (_, e) => ShowConnectionMenu(e.Connection.Id, e.ScreenLocation);
        _list.DeleteRequested += (_, e) => {
            _menuConnectionId = e.Connection.Id;
            DeleteConnection();
        };
        _list.MoveRequested += (_, e) => Save(s => SettingsEditor.MoveConnection(s, e.ConnectionId, e.Drop));
        _list.GroupMoveRequested += (_, e) => Save(s => SettingsEditor.MoveGroup(s, e.Group, e.BeforeGroup));
        _list.GroupCollapseChanged += (_, e) => Save(s => SettingsEditor.SetGroupCollapsed(s, e.Group, e.Collapsed));
        for (var i = 0; i < _grid.Tiles.Count; i++) {
            var index = i;
            _grid.Tiles[i].Overlay.PrimaryClicked += (_, _) => {
                FocusTile(index);
                OnMainPrimary();
            };
            _grid.Tiles[i].Overlay.SecondaryClicked += (_, _) => {
                FocusTile(index);
                OnMainSecondary();
            };
        }
        _store.Changed += (_, _) => ShowSettings();

        ShowSettings();
    }

    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width * 4 / 5), Math.Min(Height, area.Height * 4 / 5));
        CenterToScreen();
        SetListWidth(LogicalToDeviceUnits(_store.Current.LeftPanelWidth ?? DefaultListWidth));
        ApplyListMinimum();
        _clock.MinimumWidthChanged += (_, _) => ApplyListMinimum();
        // Moving only comes from the mouse or the keys on the splitter, not from the code setting the width.
        _split.SplitterMoving += (_, _) => _splitterDragged = true;
        _split.SplitterMoved += (_, _) => {
            SnapList();
            if (_splitterDragged) {
                _splitterDragged = false;
                SaveListWidth();
            }
        };
        _list.CompactWidthChanged += (_, _) => ApplyListMinimum();
        _hotkeys = new HotkeyHook(OnHotkey);
        Application.AddMessageFilter(this);
        // Kept in a field, so the callback is not collected while Windows still calls it.
        _focusCallback = OnFocusEvent;
        _focusHook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectFocus,
            NativeMethods.EventObjectFocus,
            IntPtr.Zero,
            _focusCallback,
            (uint)Environment.ProcessId,
            0,
            NativeMethods.WinEventOutOfContext);
        _list.Focus();
    }

    // Open sessions are closed without asking (decided on 2026-11-13).
    protected override void OnFormClosing(FormClosingEventArgs e) {
        base.OnFormClosing(e);
        if (e.Cancel) {
            return;
        }
        _closing = true;
        _hotkeys?.Dispose();
        _sessions.Dispose();
        foreach (var window in _fullScreens.Values.ToList()) {
            window.CloseFromCode();
        }
        foreach (var window in _windows.Values.ToList()) {
            window.CloseFromCode();
        }
        _fullScreens.Clear();
        _windows.Clear();
    }

    // The Palette colors are fixed values, so they are mixed again when Windows changes its colors.
    protected override void OnSystemColorsChanged(EventArgs e) {
        base.OnSystemColorsChanged(e);
        Palette.ResetAccent();
        ApplyPalette();
        _list.Invalidate();
        TitleBar.Invalidate();
    }

    // A new accent color in the Windows settings comes as a colorization change and as an
    // "ImmersiveColorSet" setting change.
    protected override void WndProc(ref Message m) {
        if (m.Msg == NativeMethods.WmDwmColorizationColorChanged
            || (m.Msg == NativeMethods.WmSettingChange && m.LParam != IntPtr.Zero
                && Marshal.PtrToStringUni(m.LParam) == "ImmersiveColorSet")) {
            Palette.ResetAccent();
            _list.Invalidate();
        }
        base.WndProc(ref m);
    }

    // A mouse button pressed in a tile's own windows, its frame, its status and its buttons, focuses the tile,
    // after the press has been handled; a press on the line between tiles only drags the line. A press in a
    // connected session never comes here: see OnFocusEvent.
    public bool PreFilterMessage(ref Message m) {
        if (_tiles.Count > 1
            && m.Msg is NativeMethods.WmLButtonDown or NativeMethods.WmRButtonDown or NativeMethods.WmMButtonDown
            && TileUnder(m.HWnd) is var tile and >= 0
            && tile != _tiles.Focused
            && !(m.HWnd == _grid.Tiles[tile].Handle && _grid.IsOnLine(_grid.Tiles[tile], PointOf(m.LParam)))) {
            BeginInvoke(() => FocusTile(tile));
        }
        return false;
    }

    private static Point PointOf(IntPtr lParam) => new((short)((long)lParam & 0xFFFF), (short)(((long)lParam >> 16) & 0xFFFF));

    // The window the keyboard went to is in a tile: that tile is focused. A connected session takes the mouse
    // and the keyboard in windows the component runs on threads of its own, whose messages the filter above
    // never sees (found on 2026-12-02); Windows reports the focus moving to them from any thread, on this one.
    private void OnFocusEvent(IntPtr hook, uint eventType, IntPtr window, int objectId, int childId, uint thread, uint time) {
        if (!_closing && _tiles.Count > 1 && TileUnder(window) is var tile and >= 0 && tile != _tiles.Focused) {
            BeginInvoke(() => FocusTile(tile));
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e) {
        if (_focusHook != IntPtr.Zero) {
            NativeMethods.UnhookWinEvent(_focusHook);
            _focusHook = IntPtr.Zero;
        }
        Application.RemoveMessageFilter(this);
        _toolTip.Dispose();
        _stripFont.Dispose();
        _glyphFont.Dispose();
        base.OnFormClosed(e);
    }

    private IRdpClient CreateRdpClient() {
        var control = new RdpClientControl();
        _grid.Tiles[_tiles.Focused].Attach(control);
        control.CreateControl();
        control.RequestGoFullScreen += (sender, _) => BeginInvoke(() => EnterFullScreen(IdOf(sender)));
        control.RequestLeaveFullScreen += (sender, _) => BeginInvoke(() => LeaveFullScreen(IdOf(sender)));
        control.DesktopChanged += (_, _) => RenderTitleBar();
        return control;
    }

    private Guid? IdOf(object? client) => _sessions.Sessions.FirstOrDefault(s => s.Client == client)?.Connection.Id;

    private static RdpClientControl ControlOf(Session session) => (RdpClientControl)session.Client;

    private bool IsAway(Guid id) => _windows.ContainsKey(id) || _fullScreens.ContainsKey(id);

    private ConnectionStatus StatusOf(Guid connectionId) => _sessions.Find(connectionId)?.State switch {
        SessionState.Connected => ConnectionStatus.Connected,
        SessionState.Connecting or SessionState.Reconnecting => ConnectionStatus.Busy,
        SessionState.Failed => ConnectionStatus.Error,
        _ => ConnectionStatus.NotConnected,
    };

    private void ShowSettings() {
        var ids = _store.Current.Connections.Select(c => c.Id).ToHashSet();
        foreach (var id in _fullScreens.Keys.Where(id => !ids.Contains(id)).ToList()) {
            LeaveFullScreen(id);
        }
        foreach (var id in _windows.Keys.Where(id => !ids.Contains(id)).ToList()) {
            ReturnToMain(id, disconnect: false);
        }
        _sessions.CloseMissing(ids);
        _list.ShowSettings(_store.Current);
        ApplyBackground();
        OwnTitleBar = _store.Current.TitleBar != false;
        _clock.ZoneId = _store.Current.ClockTimeZone;
        _toolTip.SetToolTip(_clock, $"{_clock.ZoneName}\nClick to change the time zone.");
        _tiles = _tiles.Keep(ids);
        _list.ActiveConnectionId = _tiles.FocusedConnection;
        RefreshViews();
    }

    private void OnSessionChanged(Guid connectionId) {
        if (_closing) {
            return;
        }
        _list.Invalidate();
        var session = _sessions.Find(connectionId);
        if (_fullScreens.ContainsKey(connectionId) && session?.State is not (SessionState.Connected or SessionState.Reconnecting)) {
            LeaveFullScreen(connectionId);
        }
        if (session?.State == SessionState.Connected) {
            _hotkeys?.Reinstall();
        }
        RefreshViews();
    }

    private void RefreshViews() {
        RenderMainView();
        RenderTitleBar();
        foreach (var (id, window) in _windows) {
            RenderWindow(id, window);
        }
    }

    // Every session control in the main window stays visible and docked in a tile, the one the tile shows
    // on top and the others behind it: a hidden control is left out of layout, so it would keep its old size
    // and its session the old resolution. A control in a tile no longer in use moves to the focused tile.
    private void RenderMainView() {
        foreach (var session in _sessions.Sessions) {
            var control = ControlOf(session);
            var tile = TileOf(control);
            if (tile < 0) {
                continue;
            }
            var shown = _tiles.IndexOf(session.Connection.Id);
            var target = shown >= 0 ? shown : tile < _tiles.Count ? tile : _tiles.Focused;
            if (target != tile) {
                _grid.Tiles[target].Attach(control);
            }
            control.Visible = true;
            control.TabStop = shown >= 0 && shown == _tiles.Focused;
            if (shown >= 0) {
                control.BringToFront();
            }
        }
        _grid.Count = _tiles.Count;
        for (var i = 0; i < _tiles.Count; i++) {
            _grid.Tiles[i].SetFrame(framed: _tiles.Count > 1, focused: i == _tiles.Focused);
            RenderTile(i);
        }
    }

    // The title bar names the connection of the focused tile and the resolution its session has now, also
    // when the session is in another window.
    private void RenderTitleBar() {
        if (FindConnection(_tiles.FocusedConnection) is not { } connection) {
            TitleBar.Text = Messages.Title;
            TitleBar.Summary = "";
            return;
        }
        var session = _sessions.Find(connection.Id);
        var control = session is null ? null : ControlOf(session);
        TitleBar.Text = connection.Name;
        TitleBar.Summary = SessionSummary.Of(session?.State, control?.DesktopSize, control?.DesktopScale);
    }

    private void RenderTile(int index) {
        var view = _grid.Tiles[index];
        if (FindConnection(_tiles[index]) is not { } connection) {
            view.Overlay.ShowState("", EmptyTileText(index));
            return;
        }
        var session = _sessions.Find(connection.Id);
        if (session is not null && IsAway(connection.Id)) {
            var inSeparateWindow = _windows.ContainsKey(connection.Id);
            view.Overlay.ShowState(
                connection.Name,
                _fullScreens.ContainsKey(connection.Id) ? "This session is in full screen." : "This session is open in a separate window.",
                "Show it",
                inSeparateWindow ? ReturnText : "");
            return;
        }
        RenderState(view, connection, session, failedSecondary: "Edit connection...", secondary: "");
    }

    private string EmptyTileText(int index) {
        if (_store.Current.Connections.Count == 0) {
            return "Add a connection with the button at the bottom left.";
        }
        if (_tiles.Count == 1) {
            return "Select a connection.";
        }
        return index == _tiles.Next(IsBusyInMain) ? "Select a connection in the list." : "Click here, then select a connection in the list.";
    }

    // The tile of the main window a session control is in, or -1 when it is in another window.
    private int TileOf(Control control) {
        for (var i = 0; i < _grid.Tiles.Count; i++) {
            if (control.Parent == _grid.Tiles[i]) {
                return i;
            }
        }
        return -1;
    }

    private void RenderWindow(Guid id, SessionWindow window) {
        if (FindConnection(id) is not { } connection) {
            return;
        }
        window.Text = $"{connection.Name} - {Messages.Title}";
        if (_fullScreens.ContainsKey(id)) {
            window.View.Overlay.ShowState(connection.Name, "This session is in full screen.", "Show it");
            return;
        }
        RenderState(window.View, connection, _sessions.Find(id), failedSecondary: ReturnText, secondary: ReturnText);
    }

    private static void RenderState(SessionView view, Connection connection, Session? session, string failedSecondary, string secondary) {
        switch (session?.State) {
            case null:
                view.Overlay.ShowState(connection.Name, "Not connected.", "Connect", secondary);
                break;
            case SessionState.Connecting:
                view.Overlay.ShowState(connection.Name, session.Message, "Cancel", secondary);
                break;
            case SessionState.Connected or SessionState.Reconnecting:
                view.Overlay.Visible = false;
                break;
            case SessionState.Failed:
                view.Overlay.ShowState(connection.Name, session.Message, "Reconnect", failedSecondary, isError: true);
                break;
            default:
                view.Overlay.ShowState(connection.Name, session.Message, "Connect", secondary);
                break;
        }
    }

    // A click on a row shows its session, and a session in another window is brought forward. A connection
    // without a running session only shows the session area with its "Connect" button; a double click
    // connects it (decided on 2026-11-18). With several tiles the row focuses the tile that already shows it,
    // or goes into a free tile, see SessionTiles.Next.
    private void ShowConnection(Connection connection) {
        ShowInMain(connection.Id);
        if (IsAway(connection.Id)) {
            ShowAway(connection.Id);
        }
    }

    private void ShowInMain(Guid connectionId) {
        _tiles = _tiles.Show(connectionId, IsBusyInMain);
        _list.ActiveConnectionId = _tiles.FocusedConnection;
        RefreshViews();
    }

    // The tile a session control goes to when it comes back to the main window.
    private SessionView MainTileFor(Guid connectionId) {
        _tiles = _tiles.Show(connectionId, IsBusyInMain);
        return _grid.Tiles[_tiles.Focused];
    }

    // A tile is taken by a session that is connecting or connected in it; one without a session, a failed one
    // or one away in another window leaves its tile free for the next connection.
    private bool IsBusyInMain(Guid connectionId) => !IsAway(connectionId) && _sessions.Find(connectionId)?.IsActive == true;

    // The keyboard goes to the session of the focused tile, and the list shows its connection.
    private void FocusTile(int index) {
        if (_closing || index == _tiles.Focused || index >= _tiles.Count) {
            return;
        }
        _tiles = _tiles.Focus(index);
        _list.ActiveConnectionId = _tiles.FocusedConnection;
        RefreshViews();
    }

    private int TileUnder(IntPtr window) {
        for (var i = 0; i < _tiles.Count; i++) {
            var view = _grid.Tiles[i];
            if (view.IsHandleCreated && (window == view.Handle || NativeMethods.IsChild(view.Handle, window))) {
                return i;
            }
        }
        return -1;
    }

    // More tiles take the open sessions of the main window that no tile shows, in list order.
    private void SetTileCount(int count) {
        if (count == _tiles.Count) {
            return;
        }
        var open = ConnectionListLayout.ConnectionOrder(_store.Current)
            .Where(id => !IsAway(id) && _sessions.Find(id)?.IsActive == true);
        _tiles = _tiles.WithCount(count, open);
        _list.ActiveConnectionId = _tiles.FocusedConnection;
        RefreshViews();
        int? stored = count == 1 ? null : count;
        if (stored != _store.Current.TileCount) {
            Save(s => s with { TileCount = stored });
        }
    }

    // Kept after the user lets go of a line between the tiles, and written only when a line moved.
    private void SaveTileSplit() {
        double? column = _grid.ColumnSplit == TileLayout.Even ? null : _grid.ColumnSplit;
        double? row = _grid.RowSplit == TileLayout.Even ? null : _grid.RowSplit;
        if (column != _store.Current.TileColumnSplit || row != _store.Current.TileRowSplit) {
            Save(s => s with { TileColumnSplit = column, TileRowSplit = row });
        }
    }

    private void OpenConnection(Connection connection) {
        ShowConnection(connection);
        if (!IsAway(connection.Id) && _sessions.Find(connection.Id)?.IsActive != true) {
            Connect(connection, this);
        }
    }

    private void OnMainPrimary() {
        if (FindConnection(_list.ActiveConnectionId) is not { } connection) {
            return;
        }
        if (IsAway(connection.Id)) {
            ShowAway(connection.Id);
        } else {
            ConnectOrCancel(connection, this);
        }
    }

    private void OnMainSecondary() {
        if (_list.ActiveConnectionId is not { } id) {
            return;
        }
        if (_windows.ContainsKey(id)) {
            ReturnToMain(id, disconnect: false);
        } else {
            EditConnection(id);
        }
    }

    private void ConnectOrCancel(Connection connection, IWin32Window owner) {
        var session = _sessions.Find(connection.Id);
        if (session?.State == SessionState.Connecting) {
            session.Disconnect();
        } else {
            Connect(connection, owner);
        }
    }

    private void Connect(Connection connection, IWin32Window owner) {
        if (connection.Kind == ConnectionKind.Network && connection.Password is not { IsEmpty: false }) {
            using var form = new CredentialsForm(connection);
            if (form.ShowDialog(owner) != DialogResult.OK) {
                return;
            }
            connection = connection with { UserName = form.UserName, Password = form.Password };
            if (form.SavePassword) {
                var saved = connection;
                Save(s => SettingsEditor.UpdateConnection(s, saved));
            }
        }
        var session = _sessions.GetOrCreate(connection);
        RefreshViews();
        session.Connect(connection);
    }

    private void ShowAway(Guid id) {
        Form form = _fullScreens.TryGetValue(id, out var fullScreen) ? fullScreen : _windows[id];
        if (form.WindowState == FormWindowState.Minimized) {
            form.WindowState = FormWindowState.Normal;
        }
        form.Activate();
    }

    private void OpenInSeparateWindow(Guid? id) {
        if (id is not { } connectionId || IsAway(connectionId)
            || _sessions.Find(connectionId) is not { } session || FindConnection(connectionId) is not { } connection) {
            return;
        }
        var offset = LogicalToDeviceUnits(40);
        var window = new SessionWindow(connectionId, connection.Name, new Rectangle(Left + offset, Top + offset, Width, Height));
        window.View.Overlay.PrimaryClicked += (_, _) => {
            if (_fullScreens.ContainsKey(connectionId)) {
                ShowAway(connectionId);
            } else if (FindConnection(connectionId) is { } current) {
                ConnectOrCancel(current, window);
            }
        };
        window.View.Overlay.SecondaryClicked += (_, _) => ReturnToMain(connectionId, disconnect: false);
        // Closing the window disconnects the session (decided on 2026-11-13).
        window.ClosedByUser += (_, _) => ReturnToMain(connectionId, disconnect: true, closeWindow: false);
        _windows[connectionId] = window;
        window.Show();
        var control = ControlOf(session);
        window.View.Attach(control);
        control.Visible = true;
        RefreshViews();
        window.Activate();
        _log.Information(connection.Name, "Moved to a separate window.");
    }

    private void ReturnToMain(Guid? id, bool disconnect, bool closeWindow = true) {
        if (id is not { } connectionId) {
            return;
        }
        if (_fullScreens.ContainsKey(connectionId)) {
            LeaveFullScreen(connectionId);
        }
        if (!_windows.Remove(connectionId, out var window)) {
            return;
        }
        if (_sessions.Find(connectionId) is { } session) {
            MainTileFor(connectionId).Attach(ControlOf(session));
            _log.Information(session.Connection.Name, disconnect ? "The separate window was closed." : "Returned to the main window.");
            if (disconnect) {
                session.Disconnect();
            }
        }
        if (closeWindow) {
            window.CloseFromCode();
        }
        if (_closing) {
            return;
        }
        ShowInMain(connectionId);
        Activate();
    }

    private void ToggleFullScreen(Guid? id) {
        if (id is not { } connectionId
            || _sessions.Find(connectionId) is not { State: SessionState.Connected or SessionState.Reconnecting } session) {
            return;
        }
        var entering = !_fullScreens.ContainsKey(connectionId);
        // The component answers with RequestGoFullScreen or RequestLeaveFullScreen; without it, do it here.
        if (!ControlOf(session).TrySetFullScreen(entering)) {
            if (entering) {
                EnterFullScreen(connectionId);
            } else {
                LeaveFullScreen(connectionId);
            }
        }
    }

    private void EnterFullScreen(Guid? id) {
        if (_closing || id is not { } connectionId || _fullScreens.ContainsKey(connectionId)
            || _sessions.Find(connectionId) is not { } session || FindConnection(connectionId) is not { } connection) {
            return;
        }
        var control = ControlOf(session);
        var window = new FullScreenWindow(connectionId, connection.Name, Screen.FromControl(control).Bounds);
        window.ClosedByUser += (_, _) => LeaveFullScreen(connectionId, closeWindow: false);
        _fullScreens[connectionId] = window;
        window.Show();
        window.View.Attach(control);
        window.View.Overlay.Visible = false;
        control.Visible = true;
        window.Activate();
        control.Focus();
        _hotkeys?.Reinstall();
        _log.Information(connection.Name, "Full screen.");
        RefreshViews();
    }

    private void LeaveFullScreen(Guid? id, bool closeWindow = true) {
        if (id is not { } connectionId || !_fullScreens.Remove(connectionId, out var window)) {
            return;
        }
        if (_sessions.Find(connectionId) is { } session) {
            var control = ControlOf(session);
            var host = _windows.TryGetValue(connectionId, out var separate) ? separate.View : MainTileFor(connectionId);
            host.Attach(control);
            control.TrySetFullScreen(false);
            if (separate is null) {
                _list.ActiveConnectionId = _tiles.FocusedConnection;
            }
            _log.Information(session.Connection.Name, "Left full screen.");
        }
        if (closeWindow) {
            window.CloseFromCode();
        }
        if (_closing) {
            return;
        }
        RefreshViews();
        (_windows.GetValueOrDefault(connectionId) as Form ?? this).Activate();
    }

    // The doodle background of the left panel, chosen in the "..." menu; the session area stays plain
    // gray (both decided on 2026-11-19).
    private void ApplyBackground() {
        var theme = Wallpaper.Theme(ListBackground.Of(_store.Current));
        if (theme != _leftPanel.Theme) {
            _leftPanel.Theme = theme;
        }
        TitleBar.Theme = theme;
    }

    private void ToggleList() {
        _split.Panel1Collapsed = !_split.Panel1Collapsed;
        _listStrip.Visible = _split.Panel1Collapsed;
    }

    // The full list gets as narrow as the clock lets it, so the city and its UTC offset stay whole; below
    // that only the compact strip of circles is left (both decided on 2026-11-19).
    private void ApplyListMinimum() {
        _split.Panel1MinSize = _list.CompactWidth;
        SnapList();
    }

    // A list dragged narrower than the clock goes to the compact strip or back to the clock's width,
    // whichever is nearer; while the tab is dragged the list follows the mouse and snaps when it is let go.
    private void SnapList() {
        var full = _clock.MinimumWidth;
        var compact = _list.CompactWidth;
        var width = _split.SplitterDistance;
        if (width < full && !_handleDragging) {
            var snapped = width - compact < full - width ? compact : full;
            if (snapped != width) {
                _split.SplitterDistance = snapped;
            }
        }
        SetCompactList(_split.SplitterDistance < full);
    }

    // The compact strip has room only for the time of the clock, and its buttons stand one under
    // another, as wide as the strip.
    private void SetCompactList(bool compact) {
        if (_list.Compact == compact) {
            return;
        }
        _list.Compact = compact;
        _clock.Compact = compact;
        ShowHandleState();
        _bottomBar.SuspendLayout();
        if (compact) {
            _bottomBar.SetCellPosition(_addButton, new TableLayoutPanelCellPosition(0, 0));
            _bottomBar.SetCellPosition(_tilesButton, new TableLayoutPanelCellPosition(0, 1));
            _bottomBar.SetCellPosition(_fullScreenButton, new TableLayoutPanelCellPosition(0, 2));
            _bottomBar.SetCellPosition(_moreButton, new TableLayoutPanelCellPosition(0, 3));
            _bottomBar.ColumnCount = 1;
            _bottomBar.RowCount = 4;
            _bottomBar.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100);
        } else {
            _bottomBar.ColumnCount = 5;
            _bottomBar.RowCount = 1;
            _bottomBar.ColumnStyles[0] = new ColumnStyle(SizeType.AutoSize);
            _bottomBar.SetCellPosition(_addButton, new TableLayoutPanelCellPosition(0, 0));
            _bottomBar.SetCellPosition(_tilesButton, new TableLayoutPanelCellPosition(2, 0));
            _bottomBar.SetCellPosition(_fullScreenButton, new TableLayoutPanelCellPosition(3, 0));
            _bottomBar.SetCellPosition(_moreButton, new TableLayoutPanelCellPosition(4, 0));
        }
        foreach (var button in BarButtons) {
            button.Anchor = compact ? AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Top | AnchorStyles.Left;
        }
        FitBarButtons();
        _bottomBar.ResumeLayout(true);
        PlaceHandle();
    }

    private GlyphButton[] BarButtons => [_addButton, _tilesButton, _fullScreenButton, _moreButton];

    // The full list gets as narrow as the clock, which leaves less room than the four buttons take at their
    // own width; then they share the width of the bar, so the list keeps its narrowest width (2026-12-02).
    // In the compact strip the buttons stand one under another and take the width of the strip.
    private void FitBarButtons() {
        if (_list.Compact) {
            return;
        }
        var buttons = BarButtons;
        var width = Math.Min(LogicalToDeviceUnits(IconButtonSize), _bottomBar.ClientSize.Width / buttons.Length);
        foreach (var button in buttons) {
            if (button.Width != width) {
                button.Width = width;
            }
        }
    }

    // A click on the tab: see ListWidth for where it takes the list.
    private void StepList() {
        SetListWidth(ListWidth.AfterHandleClick(_split.SplitterDistance, _clock.MinimumWidth, _list.CompactWidth));
        SnapList();
        SaveListWidth();
    }

    // Kept in the settings file after the user changes the width, and set again at the next start; written
    // only when it differs from the kept one.
    private void SaveListWidth() {
        var width = (int)Math.Round(_split.SplitterDistance * 96.0 / DeviceDpi);
        if (width != _store.Current.LeftPanelWidth) {
            Save(s => s with { LeftPanelWidth = width });
        }
    }

    // Kept within what the split allows, which throws for a distance out of its bounds.
    private void SetListWidth(int width) {
        var max = Math.Max(_split.Panel1MinSize, _split.Width - _split.SplitterWidth - _split.Panel2MinSize);
        _split.SplitterDistance = Math.Clamp(width, _split.Panel1MinSize, max);
    }

    // Half way down the left panel, at the right edge of the rows or the circles, left of their scroll bar
    // when they have one.
    private void PlaceHandle() {
        var right = _list.Left + _list.ClientSize.Width;
        _handle.Location = new Point(right - _handle.Width, (_leftPanel.ClientSize.Height - _handle.Height) / 2);
    }

    private void ShowHandleState() {
        var name = _list.Compact ? "Widen the list" : "Narrow the list";
        _handle.PointsRight = _list.Compact;
        _handle.AccessibleName = name;
        _toolTip.SetToolTip(_handle, name);
    }

    protected override void RestoreFromFullScreen() {
        if (_mainFullScreen) {
            ToggleMainFullScreen();
        }
    }

    // The main window covers its monitor, taskbar included, without the title bar of Windows; the list and
    // RemoteMe's own title bar stay. Only the border style changes, so the window and its session controls
    // are kept.
    private void ToggleMainFullScreen() {
        if (_mainFullScreen) {
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = _windowedBounds;
            if (_windowedMaximized) {
                WindowState = FormWindowState.Maximized;
            }
        } else {
            _windowedMaximized = WindowState == FormWindowState.Maximized;
            _windowedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var monitor = Screen.FromControl(this).Bounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = monitor;
        }
        _mainFullScreen = !_mainFullScreen;
        ShowMainFullScreenState();
    }

    // The buttons have no margins and the bar no padding, so a hovered button is filled up to the edges
    // like the clock and the rows of the list (decided on 2026-11-19).
    private GlyphButton CreateIconButton(string glyph, string name) {
        var button = new GlyphButton {
            Glyph = glyph,
            Font = _glyphFont,
            Size = new Size(IconButtonSize, IconButtonSize),
            Margin = Padding.Empty,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = SystemColors.ControlText,
            AccessibleName = name,
        };
        button.FlatAppearance.BorderSize = 0;
        _toolTip.SetToolTip(button, name);
        _iconButtons.Add(button);
        return button;
    }

    private void ApplyPalette() {
        foreach (var button in _iconButtons) {
            button.FlatAppearance.MouseOverBackColor = Palette.Hover;
            button.FlatAppearance.MouseDownBackColor = Palette.Pressed;
        }
        _bottomLine.BackColor = Palette.Separator;
    }

    private void ShowMainFullScreenState() {
        var name = _mainFullScreen ? "Back to a window" : "Full screen with the list";
        _fullScreenButton.Glyph = _mainFullScreen ? WindowGlyph : FullScreenGlyph;
        _fullScreenButton.AccessibleName = name;
        _toolTip.SetToolTip(_fullScreenButton, name);
    }

    private void OnHotkey(Hotkey hotkey) {
        if (_closing) {
            return;
        }
        var form = ActiveForm;
        switch (hotkey) {
            case Hotkey.FullScreen:
                ToggleFullScreen(CurrentSessionId(form));
                break;
            case Hotkey.ToggleList when form == this:
                ToggleList();
                break;
            case Hotkey.NextSession:
                CycleSession(form, forward: true);
                break;
            case Hotkey.PreviousSession:
                CycleSession(form, forward: false);
                break;
        }
    }

    private Guid? CurrentSessionId(Form? form) => form switch {
        SessionWindow window => window.ConnectionId,
        FullScreenWindow fullScreen => fullScreen.ConnectionId,
        _ => _list.ActiveConnectionId,
    };

    private void CycleSession(Form? form, bool forward) {
        var order = ConnectionListLayout.ConnectionOrder(_store.Current);
        var next = SessionCycle.Next(order, CurrentSessionId(form), id => _sessions.Find(id)?.IsActive == true, forward);
        if (next is not { } id) {
            return;
        }
        ShowInMain(id);
        if (IsAway(id)) {
            ShowAway(id);
            return;
        }
        if (WindowState == FormWindowState.Minimized) {
            WindowState = FormWindowState.Normal;
        }
        Activate();
        if (_sessions.Find(id) is { } session) {
            ControlOf(session).Focus();
        }
    }

    private void ShowConnectionMenu(Guid id, Point screenLocation) {
        _menuConnectionId = id;
        var session = _sessions.Find(id);
        var menu = new NativeMenu()
            .Add("Edit...", () => EditConnection(id))
            .Add("Disconnect", () => _sessions.Find(id)?.Disconnect(), enabled: session?.IsActive == true)
            .Add("Open in separate window", () => OpenInSeparateWindow(id), enabled: session is not null && !IsAway(id))
            .Add(ReturnText, () => ReturnToMain(id, disconnect: false), enabled: _windows.ContainsKey(id))
            .Add("Full screen", () => ToggleFullScreen(id), enabled: session?.State is SessionState.Connected or SessionState.Reconnecting,
                shortcut: "Ctrl+Alt+Break");
        // A VM's console keeps the guest's own resolution and scale, so it has no scale of its own.
        if (FindConnection(id) is { } connection && connection is not { Kind: ConnectionKind.HyperV, BasicSession: true }) {
            var monitor = session is null ? (int)Math.Round(DeviceDpi * 100.0 / 96) : ControlOf(session).MonitorScale;
            var scale = new NativeMenu().Add($"As monitor ({monitor}%)", () => SetScale(id, null), isChecked: connection.Scale is null);
            foreach (var choice in ConnectionScale.Choices) {
                scale.Add($"{choice}%", () => SetScale(id, choice), isChecked: connection.Scale == choice);
            }
            menu.AddSubmenu("Scale", scale);
        }
        // Only a VM's console needs it: the guest's sign-in screen waits for Ctrl+Alt+Del.
        if (FindConnection(id) is { Kind: ConnectionKind.HyperV, BasicSession: true }) {
            menu.Add("Send Ctrl+Alt+Del", () => SendCtrlAltDel(id), enabled: session?.State == SessionState.Connected);
        }
        menu.AddSeparator()
            .Add("Delete", () => {
                _menuConnectionId = id;
                DeleteConnection();
            });
        menu.Show(this, screenLocation);
    }

    private void ShowMoreMenu() {
        var current = ListBackground.Of(_store.Current);
        var background = new NativeMenu();
        foreach (var name in ListBackground.Names) {
            background.Add(name, () => Save(s => s with { Background = name }), isChecked: name == current);
        }
        var menu = new NativeMenu()
            .Add("Hide list", ToggleList, shortcut: "Ctrl+Alt+Home")
            .Add("Title bar", ToggleTitleBar, isChecked: OwnTitleBar)
            .Add("Clock time zone...", ChooseClockTimeZone)
            .AddSubmenu("Background", background)
            .Add("Change master password...", ChangeMasterPassword)
            .Add(
                "Remember master password on this computer",
                ToggleRememberedPassword,
                enabled: _store.Remembered is not null,
                isChecked: _store.IsRemembered)
            .Add("Log", ShowLog)
            .Add("About RemoteMe", () => {
                using var about = new AboutForm(_store.Path, _logPath);
                about.ShowDialog(this);
            });
        ShowMenuAbove(menu, _moreButton);
    }

    private void ToggleTitleBar() {
        bool? stored = OwnTitleBar ? false : null;
        Save(s => s with { TitleBar = stored });
    }

    private void ShowTilesMenu() {
        var menu = new NativeMenu()
            .Add("One session", () => SetTileCount(1), isChecked: _tiles.Count == 1)
            .Add("Two side by side", () => SetTileCount(2), isChecked: _tiles.Count == 2)
            .Add("Four in a grid", () => SetTileCount(4), isChecked: _tiles.Count == 4);
        ShowMenuAbove(menu, _tilesButton);
    }

    // Above the button: to its left in the full list, to its right in the compact strip.
    private void ShowMenuAbove(NativeMenu menu, Control owner) {
        var button = owner.RectangleToScreen(owner.ClientRectangle);
        if (_list.Compact) {
            menu.Show(this, new Point(button.Right, button.Bottom), NativeMethods.TpmLeftAlign | NativeMethods.TpmBottomAlign, button);
        } else {
            menu.Show(this, new Point(button.Right, button.Top), NativeMethods.TpmRightAlign | NativeMethods.TpmBottomAlign, button);
        }
    }

    // Kept with the connection and given to its session at once, without connecting again.
    private void SetScale(Guid id, int? scale) {
        if (FindConnection(id) is not { } connection || connection.Scale == scale) {
            return;
        }
        if (!Save(s => SettingsEditor.UpdateConnection(s, connection with { Scale = scale }))) {
            return;
        }
        _log.Information(connection.Name, scale is { } percent ? $"Scale {percent}%." : "Scale of the monitor.");
        if (_sessions.Find(id) is { } session) {
            ControlOf(session).SetScale(scale);
        }
    }

    private void SendCtrlAltDel(Guid? connectionId) {
        if (_sessions.Find(connectionId ?? Guid.Empty) is not { State: SessionState.Connected } session) {
            return;
        }
        var id = session.Connection.Id;
        if (IsAway(id)) {
            ShowAway(id);
        } else {
            ShowInMain(id);
        }
        ControlOf(session).SendCtrlAltDel();
    }

    private void AddConnection() {
        using var form = new ConnectionForm(null, _store.Current.Groups);
        if (form.ShowDialog(this) == DialogResult.OK && form.Result is { } connection) {
            if (Save(s => SettingsEditor.AddConnection(s, connection))) {
                ShowInMain(connection.Id);
            }
        }
    }

    private void EditConnection(Guid? connectionId) {
        if (FindConnection(connectionId) is not { } original) {
            return;
        }
        using var form = new ConnectionForm(original, _store.Current.Groups);
        if (form.ShowDialog(this) == DialogResult.OK && form.Result is { } connection) {
            Save(s => SettingsEditor.UpdateConnection(s, connection));
        }
    }

    private void DeleteConnection() {
        if (FindConnection(_menuConnectionId) is not { } connection) {
            return;
        }
        var question = _sessions.Find(connection.Id)?.IsActive == true
            ? $"Delete the connection \"{connection.Name}\"? Its session will be disconnected."
            : $"Delete the connection \"{connection.Name}\"?";
        if (Messages.Confirm(this, question)) {
            Save(s => SettingsEditor.RemoveConnection(s, connection.Id));
        }
    }

    private void ChooseClockTimeZone() {
        using var form = new TimeZoneForm(_store.Current.ClockTimeZone);
        if (form.ShowDialog(this) == DialogResult.OK && form.ZoneId != _store.Current.ClockTimeZone) {
            var zoneId = form.ZoneId;
            Save(s => s with { ClockTimeZone = zoneId });
        }
    }

    private void ChangeMasterPassword() {
        using var form = new ChangePasswordForm(_store);
        if (form.ShowDialog(this) != DialogResult.OK) {
            return;
        }
        var newPassword = form.NewPassword;
        Cursor.Current = Cursors.WaitCursor;
        try {
            if (Save(overwrite => _store.ChangeMasterPassword(newPassword, overwrite))) {
                _log.Information(LogSource, "The master password was changed.");
                Messages.Information(this, "The master password was changed.");
            }
        } catch (RememberedPasswordException ex) {
            _log.Information(LogSource, "The master password was changed.");
            _log.Warning(LogSource, ex.Message);
            Messages.Warning(this, $"The master password was changed.\n\n{ex.Message}");
        }
    }

    // The password is already in memory, so saving it needs no prompt.
    private void ToggleRememberedPassword() {
        try {
            if (_store.IsRemembered) {
                _store.Forget();
                _log.Information(LogSource, "The master password saved on this computer was removed.");
            } else {
                _store.Remember();
                _log.Information(LogSource, "The master password was saved on this computer.");
            }
        } catch (RememberedPasswordException ex) {
            _log.Error(LogSource, ex.Message);
            Messages.Error(this, ex.Message);
        }
    }

    private void ShowLog() {
        if (_logForm is null || _logForm.IsDisposed) {
            _logForm = new LogForm(_log, _logPath);
            _logForm.Show(this);
        } else {
            _logForm.Activate();
        }
    }

    private bool Save(Func<Settings, Settings> change) => Save(overwrite => _store.Apply(change, overwrite));

    // Saves and, when the file was changed outside, asks whether to read it again or overwrite it.
    private bool Save(Action<bool> save) {
        try {
            save(false);
            return true;
        } catch (VaultException ex) when (ex.Error == VaultError.Conflict) {
            _log.Warning(LogSource, "The settings file was changed outside RemoteMe.");
            switch (Messages.AskConflict(this)) {
                case ConflictChoice.Overwrite:
                    try {
                        save(true);
                        _log.Information(LogSource, "The settings file was overwritten.");
                        return true;
                    } catch (RememberedPasswordException) {
                        // The file was written; only the master password saved on this computer was not.
                        _log.Information(LogSource, "The settings file was overwritten.");
                        throw;
                    } catch (Exception inner) when (IsFileError(inner)) {
                        ReportSaveError(inner);
                        return false;
                    }
                case ConflictChoice.Reload:
                    Reload();
                    return false;
                default:
                    return false;
            }
        } catch (Exception ex) when (IsFileError(ex)) {
            ReportSaveError(ex);
            return false;
        }
    }

    private void Reload() {
        try {
            _store.Reload();
            _log.Information(LogSource, "The settings file was read again.");
        } catch (RememberedPasswordException ex) {
            // The same master password set again elsewhere gives the file a new salt.
            _log.Information(LogSource, "The settings file was read again.");
            _log.Warning(LogSource, ex.Message);
            Messages.Warning(this, ex.Message);
        } catch (VaultException ex) when (ex.Error == VaultError.WrongPassword) {
            using var form = UnlockForm.ForReload(_store);
            if (form.ShowDialog(this) == DialogResult.OK && form.Warning is { } warning) {
                _log.Warning(LogSource, warning);
                Messages.Warning(this, warning);
            }
        } catch (Exception ex) when (IsFileError(ex)) {
            _log.Error(LogSource, $"The settings file could not be read: {ex.Message}");
            Messages.Error(this, $"The settings file could not be read.\n\n{ex.Message}");
        }
    }

    private void ReportSaveError(Exception exception) {
        _log.Error(LogSource, $"The settings could not be saved: {exception.Message}");
        Messages.Error(this, $"The settings could not be saved.\n\n{exception.Message}");
    }

    private Connection? FindConnection(Guid? id) =>
        id is null ? null : _store.Current.Connections.FirstOrDefault(c => c.Id == id);

    private static bool IsFileError(Exception exception) =>
        exception is VaultException or IOException or UnauthorizedAccessException;
}
