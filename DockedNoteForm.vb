Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports Microsoft.Win32

Public Class DockedNoteForm
    Inherits FormEX

    Private Enum EdgeSide
        None
        Left
        Right
        Top
        Bottom
    End Enum

    ''' A tab that sits just outside a slid-away note. Clicking it pulls the note back out.
    ''' </summary>
    Private _peekTab As PeekTab

    Private Const SnapDistance As Integer = 14
    Private Const PeekStrip As Integer = 10

    Private Const MinStrip As Integer = 1
    Private Const MaxStrip As Integer = 16

    <DllImport("user32.dll")>
    Private Shared Function GetWindow(hWnd As IntPtr, cmd As Integer) As IntPtr
    End Function

    Private _origOwner As IntPtr = IntPtr.Zero

    ''' Width of the strip left on screen when the note slides away, in device pixels.
    Private Function StripThickness() As Integer
        If _settings Is Nothing Then Return Dpi.S(PeekStrip)
        Return Dpi.S(Math.Max(MinStrip, Math.Min(MaxStrip, _settings.EdgeStripWidth)))
    End Function

    Private _edgeGrip As EdgeSlideGrip
    Private _edgeGrip2 As EdgeSlideGrip

    ' ---- state ----
    Private ReadOnly _settings As AppSettings

    Private _theme As AppTheme
    Private _activeCard As NoteCard
    Private _restoreSize As Size
    Private _shownBounds As Rectangle
    Private _autoHidden As Boolean
    Private _sliding As Boolean
    Private _leaveTicks As Integer
    Private _inMoveSize As Boolean
    Private _menuOpen As Boolean
    Private _exiting As Boolean

    Private _searchOpen As Boolean
    Private _preSearchHeight As Integer = 0

    Private _fixingZOrder As Boolean

    Private _peekRaised As Boolean

    ' Activation guard: Windows activates the next window in the z-order when another app is
    ' closed/minimised. That is NOT the user choosing DockedNotes, so it must not reveal it.
    Private ReadOnly _startupLaunch As Boolean = StartupManager.IsStartupLaunch()
    Private _allowActivation As Boolean = Not StartupManager.IsStartupLaunch()
    Private _passiveActivation As Boolean
    Private _modalOpen As Boolean
    Private _zFixQueued As Boolean
    Private _miStartup As ToolStripMenuItem
    Private _miMdShortcuts As ToolStripMenuItem
    Private _miManual As ToolStripMenuItem
    Private _miClickStrip, _miClickTab, _miHoverStrip, _miHoverTab As ToolStripMenuItem
    Private _hoverMenu As ToolStripMenuItem
    Private _titleRight As Integer

    ' Slide-out state
    Private _slideButton As CaptionButton
    Private _manualHidden As Boolean
    Private _forceHide As Boolean
    Private _dwellTicks As Integer
    Private _lastMouse As Point
    ' While "now" is before this, the cursor position is not trusted (just signed in / unlocked /
    ' returned from a UAC prompt, where Windows reports (0,0) = the top-left hot zone).
    Private _ignoreMouseUntil As DateTime = DateTime.MinValue
    ' A held mouse button only counts as "clicking the strip" if the press began on the note.
    ' A press that began in another app (selecting text there) and slid onto the strip does not.
    Private _buttonWasDown As Boolean
    Private _pressBeganOnNote As Boolean
    ' Set while an image or file drag is over the hidden strip: slide out for it.
    Private _dropRevealUntil As DateTime = DateTime.MinValue

    ' ---- UI ----
    Private _toolbar As PanelEX

    Private _searchBar As PanelEX
    Private _searchWrap As PanelEX

    Private _searchBox As TextBox

    Private _searchStatus As Label
    Private _searchTimer As Timer
    Private _matchTotal As Integer
    Private _matchCursor As Integer = -1


    Private _btnSearchClear As IconButton

    Private _stack As NoteStack
    Private _btnAdd As IconButton
    Private _btnView As ViewButton

    ' arrange / show state (not saved: everything is shown again at every start)
    Private _priorityOnly As Boolean
    Private ReadOnly _hiddenGroups As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private _viewMenu As ContextMenuStrip
    Private _viewClosedAt As DateTime
    Private _keepViewOpen As Boolean
    Private _userMinimized As Boolean
    Private _btnDock As IconButton
    Private _btnSearch As IconButton
    Private _btnBold As IconButton
    Private _btnItalic As IconButton
    Private _btnUnderline As IconButton
    Private _toolbarOrder As IconButton()
    Private _toolbarFont As Font
    Private _pinButton As CaptionButton
    Private _menuButton As CaptionButton
    Private _menu As ContextMenuStrip
    Private _tray As NotifyIcon
    Private _trayMenu As ContextMenuStrip
    Private _autoTimer As Timer
    Private _indexTimer As Timer        ' debounces writes of the notes index

    ' menu items we need to keep in sync
    Private _opacityTrack As TrackBar

    Private _opacityLabel As ToolStripLabel
    Private _miSnap As ToolStripMenuItem
    Private _miAutoHide As ToolStripMenuItem
    Private _miRounded As ToolStripMenuItem
    Private _miTaskbar As ToolStripMenuItem
    Private _miCloseTray As ToolStripMenuItem
    Private _miRemember As ToolStripMenuItem
    Private _trayTaskbar As ToolStripMenuItem
    Private ReadOnly _choiceItems As New List(Of ToolStripMenuItem)()

    Private _dockDrop As ToolStripDropDown
    Private _dockClosedAt As DateTime
    Private _menuClosedAt As DateTime

    Private _btnDate As IconButton
    Private _selectedDate As Date? = DateTime.Today   ' Defaults to Today + Persistent notes on startup
    Private _dateDrop As ToolStripDropDown
    Private _dateClosedAt As DateTime

    Private _btnSearchAllDates As IconButton
    Private _searchAllDates As Boolean = True


    ' =========================================================
    ' Construction
    ' =========================================================

    Public Sub New()
        MyBase.New()

        AppPaths.MigrateLegacyData()
        _settings = AppSettings.Load()
        CodeLanguages.LastUsed = If(_settings.LastCodeLanguage, "")
        ' Colour pickers opened from a text block run through the same guard as every other dialog.
        NoteEditor.DialogRunner = Function(show As Func(Of Color?)) RunModal(show)
        _ignoreMouseUntil = DateTime.UtcNow.AddSeconds(If(_startupLaunch, 6, 1))
        StartupManager.Refresh()
        _theme = AppTheme.Find(_settings.ThemeName)

        Text = "DockedNotes"
        Font = New Font("Segoe UI", 9.0F)
        Icon = AppIcon.CreateIcon()
        CustomIcon = AppIcon.CreateBitmap(64)
        KeyPreview = True

        ' Freely resizable down to a tiny rectangle.
        MinimumSize = New Size(Dpi.S(112), TitleHeightPx + Dpi.S(48))
        _restoreSize = New Size(Math.Max(MinimumSize.Width, _settings.RestoreWidth),
                                    Math.Max(MinimumSize.Height, _settings.RestoreHeight))
        ClientSize = _restoreSize

        BuildCaptionButtons()
        BuildLayout()
        BuildMenu()
        BuildTray()

        _autoTimer = New Timer() With {.Interval = 25}
        AddHandler _autoTimer.Tick, AddressOf AutoHideTick

        _indexTimer = New Timer() With {.Interval = 400}
        AddHandler _indexTimer.Tick,
            Sub(s, e)
                _indexTimer.Stop()
                SaveIndex()
            End Sub

        'One time build of the app icon for testing / distribution.
        'Dim icoOut As String = IO.Path.Combine(
        'Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        '"AppIcon.ico")
        'AppIcon.SaveMultiResIco(icoOut)

        LoadNotes()
        ApplyFilter()
        ApplyTheme()
        RestoreWindowBounds()
        ApplySettings()


        AddHandler SystemEvents.DisplaySettingsChanged, AddressOf OnDisplayChanged
        AddHandler SystemEvents.SessionSwitch, AddressOf OnSessionChanged
        AddHandler SystemEvents.PowerModeChanged, AddressOf OnPowerChanged
    End Sub

    ''' <summary>
    ''' Renders the app icon at standard Windows sizes (16..256 px) and writes a
    ''' multi-resolution .ico file with PNG-compressed frames, disposing all GDI resources.
    ''' </summary>

    Private Sub BuildCaptionButtons()
        _slideButton = AddCaptionButton(GlyphKind.ChevronRight, "Slide out to the screen edge", AddressOf SlideButtonClicked)
        _menuButton = AddCaptionButton(GlyphKind.Gear, "Settings", AddressOf ShowSettingsMenu)
        _pinButton = AddCaptionButton(GlyphKind.Pin, "Stay on top", AddressOf TogglePin)
    End Sub

    Private Sub BuildLayout()
        _toolbarFont = New Font("Segoe UI", 10.5F, FontStyle.Bold)

        ' ---- toolbar ----
        _toolbar = New PanelEX() With {
                .Dock = DockStyle.Top, .Height = Dpi.S(46),
                .ShowTopBorder = False, .ShowLeftBorder = False, .ShowRightBorder = False}
        AddHandler _toolbar.Paint, AddressOf PaintToolbar
        AddHandler _toolbar.Resize, Sub(s, e) LayoutToolbar()

        _btnBold = MakeToolButton(GlyphKind.Bold, "Bold (Ctrl+B)", Sub() _activeCard?.ToggleStyle(FontStyle.Bold))
        _btnItalic = MakeToolButton(GlyphKind.Italic, "Italic (Ctrl+I)", Sub() _activeCard?.ToggleStyle(FontStyle.Italic))
        _btnUnderline = MakeToolButton(GlyphKind.Underline, "Underline (Ctrl+U)", Sub() _activeCard?.ToggleStyle(FontStyle.Underline))
        _btnSearch = MakeToolButton(GlyphKind.Search, "Search (Ctrl+F)", AddressOf ToggleSearch)
        _btnDock = MakeToolButton(GlyphKind.Dock, "Dock to a screen corner or edge", AddressOf ShowDockPicker)
        _btnAdd = MakeToolButton(GlyphKind.Add, "New note (Ctrl+N)", Sub() AddNote())
        _btnView = New ViewButton()
        AddHandler _btnView.Click, Sub(s, e) ShowViewMenu()
        _toolbar.Controls.Add(_btnView)
        _btnDate = MakeToolButton(GlyphKind.Calendar, "Filter by date (Today)", AddressOf ShowDatePicker)
        ' right-to-left priority: the first ones survive the longest when the window shrinks
        _toolbarOrder = New IconButton() {_btnAdd, _btnDock, _btnSearch, _btnBold, _btnItalic, _btnUnderline}

        ' ---- search bar ----
        _searchBar = New PanelEX() With {
    .Dock = DockStyle.Top, .Height = Dpi.S(46), .Visible = False,
    .ShowTopBorder = False, .ShowLeftBorder = False, .ShowRightBorder = False,
    .Padding = New Padding(Dpi.S(8), Dpi.S(6), Dpi.S(8), Dpi.S(6))}
        _searchWrap = New PanelEX() With {
            .Dock = DockStyle.Fill, .BackColor = Color.White,
            .Padding = New Padding(Dpi.S(10), 0, Dpi.S(4), 0)}
        ' The three children are placed by LayoutSearchWrap (no Dock): the calendar toggle sits flush
        ' against the right edge of the box, the match counter right before it, the text fills the rest.
        _searchBox = New TextBox() With {
            .BorderStyle = BorderStyle.None,
            .Font = New Font("Segoe UI", 10.0F), .BackColor = Color.White}
        _searchStatus = New Label() With {
            .AutoSize = False, .Width = Dpi.S(78),
            .TextAlign = ContentAlignment.MiddleRight, .BackColor = Color.White,
            .ForeColor = Color.Gray, .Font = New Font("Segoe UI", 8.5F)}

        _btnSearchAllDates = New IconButton() With {
            .Glyph = GlyphKind.Calendar,
            .Size = New Size(Dpi.S(26), Dpi.S(26)),
            .Active = _searchAllDates}
        _btnSearchAllDates.Tip = If(_searchAllDates, "Search all dates (on)", "Search selected date only")
        AddHandler _btnSearchAllDates.Click,
            Sub(s, e)
                _searchAllDates = Not _searchAllDates
                _btnSearchAllDates.Active = _searchAllDates
                _btnSearchAllDates.Tip = If(_searchAllDates, "Search all dates (on)", "Search selected date only")
                ApplyFilter()
            End Sub

        _searchWrap.Controls.Add(_btnSearchAllDates)
        _searchWrap.Controls.Add(_searchStatus)
        _searchWrap.Controls.Add(_searchBox)
        AddHandler _searchWrap.Resize, Sub(s, e) LayoutSearchWrap()
        _searchBar.Controls.Add(_searchWrap)


        ' Typing waits a moment so the notes are not re-scanned on every single keystroke.
        _searchTimer = New Timer() With {.Interval = 180}
        AddHandler _searchTimer.Tick, Sub(s, e) ApplyFilter()

        AddHandler _searchBox.HandleCreated,
            Sub(s, e) NativeMethods.SendMessageText(_searchBox.Handle, NativeMethods.EM_SETCUEBANNER,
                                                    New IntPtr(1), "Search notes...")
        AddHandler _searchBox.TextChanged,
            Sub(s, e)
                _searchTimer.Stop()
                _searchTimer.Start()
            End Sub

        ' Enter = next match, Shift+Enter = previous. Suppressing the key press is what
        ' stops Windows from beeping on Enter in a single-line text box.
        AddHandler _searchBox.KeyDown,
            Sub(s, e)
                If e.KeyCode = Keys.Enter Then
                    e.SuppressKeyPress = True
                    e.Handled = True
                    If _searchTimer.Enabled Then ApplyFilter()
                    GoToMatch(Not e.Shift)
                End If
            End Sub


        ' ---- notes list ----
        _stack = New NoteStack() With {.Dock = DockStyle.Fill}

        Controls.Add(_stack)
        Controls.Add(_searchBar)
        Controls.Add(_toolbar)

        BuildEdgeGrip()
        LayoutToolbar()
    End Sub

    Private Sub SearchForText(text As String)

        text = text.Trim()

        If text.Length = 0 Then Return

        If Not _searchOpen Then
            OpenSearch()
        End If

        _searchBox.Text = text

        ApplyFilter()

        _searchBox.Focus()
        _searchBox.SelectAll()

    End Sub

    Private Sub LayoutSearchWrap()
        If _searchWrap Is Nothing OrElse _searchBox Is Nothing Then Return
        Dim r As Rectangle = _searchWrap.DisplayRectangle
        If r.Width <= 0 OrElse r.Height <= 0 Then Return

        Dim bs As Integer = Math.Min(_btnSearchAllDates.Width, r.Height)
        _btnSearchAllDates.SetBounds(r.Right - bs, r.Top + (r.Height - bs) \ 2, bs, bs)

        Dim statusW As Integer = _searchStatus.Width
        _searchStatus.SetBounds(_btnSearchAllDates.Left - statusW, r.Top, statusW, r.Height)

        Dim boxH As Integer = Math.Min(r.Height, _searchBox.PreferredHeight)
        _searchBox.SetBounds(r.Left, r.Top + (r.Height - boxH) \ 2,
                             Math.Max(10, _searchStatus.Left - r.Left - Dpi.S(4)), boxH)
    End Sub


    Private Function MakeToolButton(glyph As GlyphKind, tip As String, onClick As Action) As IconButton
        Dim b As New IconButton() With {.Glyph = glyph, .Tip = tip, .Size = New Size(Dpi.S(30), Dpi.S(30))}
        AddHandler b.Click, Sub(s, e) onClick()
        _toolbar.Controls.Add(b)
        Return b
    End Function

    ' =========================================================
    ' Edge grip (manual slide mode only)
    ' =========================================================

    Private Sub BuildEdgeGrip()
        _edgeGrip = New EdgeSlideGrip() With {.Visible = False}
        _edgeGrip2 = New EdgeSlideGrip() With {.Visible = False}
        AddHandler _edgeGrip.GripClicked, AddressOf EdgeGripClicked
        AddHandler _edgeGrip2.GripClicked, AddressOf EdgeGripClicked

        'small outside button to click on when the note is slid away. It is not a resize grip, it is a drop target only.

        _peekTab = New PeekTab() With {.AllowDrop = True, .TopMost = True}
        AddHandler _peekTab.TabClicked, AddressOf PeekTabClicked
        AddHandler _peekTab.DragEnter, AddressOf Strip_DragOver
        AddHandler _peekTab.DragOver, AddressOf Strip_DragOver

        ' The strip that stays visible when the note has slid away is a drop target only so it
        ' can tell what is being dragged over it: images and files slide the note out, text
        ' does not. The drop itself happens on the note once it is out.
        For Each c As Control In New Control() {_edgeGrip, _edgeGrip2, Me}
            c.AllowDrop = True
            AddHandler c.DragEnter, AddressOf Strip_DragOver
            AddHandler c.DragOver, AddressOf Strip_DragOver
        Next
        Controls.Add(_edgeGrip)
        Controls.Add(_edgeGrip2)
        _edgeGrip.BringToFront()
        _edgeGrip2.BringToFront()
    End Sub

    ''' True while the note sits fully slid away, so only its strip and the peek tab show.
    Private Function IsParked() As Boolean
        If _settings Is Nothing OrElse Not Visible OrElse WindowState <> FormWindowState.Normal Then Return False
        If Not (_settings.ManualSlide OrElse _settings.AutoHide) Then Return False
        Dim edge As EdgeSide = GetEdge()
        Return edge <> EdgeSide.None AndAlso Location = HiddenLocation(edge)
    End Function

    Private Sub UpdatePeekTab()

        If _peekTab Is Nothing OrElse _settings Is Nothing Then Return
        Dim show As Boolean = IsParked()

        ' With "Click to slide out: Peek tab only", the grip in the strip of a slid-away note is
        ' just a picture. Inside the shown note it stays a button as before.
        Dim inert As Boolean = show AndAlso _settings.StripClickTabOnly
        If _edgeGrip IsNot Nothing Then _edgeGrip.Inert = inert
        If _edgeGrip2 IsNot Nothing Then _edgeGrip2.Inert = inert

        If Not show Then
            _peekTab.Hide()
            Return
        End If
        Dim side As GripSide
        Select Case GetEdge()
            Case EdgeSide.Left : side = GripSide.Right
            Case EdgeSide.Right : side = GripSide.Left
            Case EdgeSide.Top : side = GripSide.Bottom
            Case Else : side = GripSide.Top
        End Select
        _peekTab.Accent = _theme.Accent
        _peekTab.PlaceAgainst(Bounds, side)
        If Not _peekTab.Visible Then _peekTab.Show()
    End Sub

    Private Sub PeekTabClicked(sender As Object, e As EventArgs)
        _manualHidden = False
        _forceHide = False
        _passiveActivation = False
        _dwellTicks = 3          ' in hover mode, count the click as a finished hover
        SetTickRate(True)
    End Sub

    <DllImport("user32.dll")>
    Private Shared Function GetWindowLong(hWnd As IntPtr, index As Integer) As Integer
    End Function

    Private Function IsReallyTopMost() As Boolean
        Return IsHandleCreated AndAlso (GetWindowLong(Handle, -20) And &H8) <> 0   ' GWL_EXSTYLE, WS_EX_TOPMOST
    End Function

    Private Sub RaiseForPeek()
        If Not IsHandleCreated Then Return
        If Not _peekRaised Then
            _peekRaised = True
            _origOwner = GetWindow(Handle, 4)                       ' WinForms' hidden owner
        End If
        If Not IsReallyTopMost() Then
            If _origOwner <> IntPtr.Zero Then
                NativeMethods.SetWindowPos(_origOwner, New IntPtr(-1), 0, 0, 0, 0, &H1 Or &H2 Or &H10)
            End If
            NativeMethods.SetWindowPos(Handle, New IntPtr(-1), 0, 0, 0, 0, &H1 Or &H2 Or &H10)
        End If
    End Sub

    Private Sub DropPeek()
        If Not _peekRaised Then Return
        _peekRaised = False
        If _origOwner <> IntPtr.Zero Then
            NativeMethods.SetWindowPos(_origOwner, New IntPtr(-2), 0, 0, 0, 0, &H1 Or &H2 Or &H10)
        End If
        NativeMethods.SetWindowPos(Handle, New IntPtr(-2), 0, 0, 0, 0, &H1 Or &H2 Or &H10)
        SendToDesktopBottom()
    End Sub

    ''' <summary>
    ''' Shows the grip only in manual-slide mode while the note sits against a screen edge, on the
    ''' side facing AWAY from that edge: that is the part still visible after the note slides out.
    ''' </summary>
    Private Sub UpdateEdgeGrip()
        If _edgeGrip Is Nothing OrElse _edgeGrip2 Is Nothing Then Return
        Dim edge As EdgeSide = GetEdge()
        Dim show As Boolean = _settings IsNot Nothing AndAlso _settings.ManualSlide AndAlso
                          WindowState = FormWindowState.Normal AndAlso edge <> EdgeSide.None

        _edgeGrip.Visible = show
        _edgeGrip2.Visible = show

        Dim thickness As Integer = Dpi.S(PeekStrip)
        CaptionRightMargin = If(show AndAlso (edge = EdgeSide.Left OrElse edge = EdgeSide.Right), thickness, 0)

        If Not show Then Return

        If edge = EdgeSide.Left OrElse edge = EdgeSide.Right Then
            _edgeGrip.AllowResizeEdge = (edge = EdgeSide.Right)   ' Left grip is open only when docked Right
            _edgeGrip2.AllowResizeEdge = (edge = EdgeSide.Left)   ' Right grip is open only when docked Left
            _edgeGrip.PlaceOn(GripSide.Left, ClientSize, thickness)
            _edgeGrip2.PlaceOn(GripSide.Right, ClientSize, thickness)
        Else
            _edgeGrip.AllowResizeEdge = (edge = EdgeSide.Bottom)  ' Top grip is open only when docked Bottom
            _edgeGrip2.AllowResizeEdge = (edge = EdgeSide.Top)    ' Bottom grip is open only when docked Top
            _edgeGrip.PlaceOn(GripSide.Top, ClientSize, thickness)
            _edgeGrip2.PlaceOn(GripSide.Bottom, ClientSize, thickness)
        End If

        '' Only the grip facing into the screen; the peek tab replaces the one against the edge.
        'Dim innerIsSecond As Boolean = (edge = EdgeSide.Left OrElse edge = EdgeSide.Top)
        '_edgeGrip.Visible = innerIsSecond
        '_edgeGrip2.Visible = Not innerIsSecond

        _edgeGrip.BringToFront()
        _edgeGrip2.BringToFront()
    End Sub

    Private Sub Strip_DragOver(sender As Object, e As DragEventArgs)
        e.Effect = DragDropEffects.None
        If (_autoHidden OrElse _manualHidden) AndAlso DropImport.ShouldReveal(e.Data) Then
            ' Refreshed on every DragOver; the slide timer reveals the note while it is set.
            _dropRevealUntil = DateTime.UtcNow.AddMilliseconds(400)
            SetTickRate(True)
        End If
    End Sub

    Private Sub EdgeGripClicked(sender As Object, e As EventArgs)
        If _autoHidden OrElse _manualHidden Then
            If _settings.StripClickTabOnly AndAlso IsParked() Then Return   ' only the peek tab brings it out
            ShowNote()
        Else
            SlideButtonClicked()
        End If
    End Sub

    ' =========================================================
    ' Toolbar layout + painting
    ' =========================================================

    Private Sub LayoutToolbar()
        If _toolbar Is Nothing OrElse _toolbarOrder Is Nothing Then Return
        Dim pad As Integer = Dpi.S(8)
        Dim gap As Integer = Dpi.S(4)
        Dim side As Integer = _btnAdd.Width
        Dim y As Integer = (_toolbar.ClientSize.Height - side) \ 2
        Dim x As Integer = _toolbar.ClientSize.Width - pad - side
        Dim titleW As Integer = TextRenderer.MeasureText("MY NOTES", _toolbarFont).Width + Dpi.S(34)

        ' Same order as before, with the arrange / filter button right after Search.
        Dim items As New List(Of Control)()
        For k As Integer = 0 To _toolbarOrder.Length - 1
            items.Add(_toolbarOrder(k))
            If k = 2 Then
                If _btnView IsNot Nothing Then items.Add(_btnView)
                If _btnDate IsNot Nothing Then items.Add(_btnDate)
            End If
        Next


        For i As Integer = 0 To items.Count - 1
            Dim b As Control = items(i)
            Dim minLeft As Integer = If(i < 3, pad, titleW + pad)
            If x < minLeft Then
                b.Visible = False
            Else
                b.Visible = True
                b.Location = New Point(x, y)
                x -= side + gap
            End If
        Next
        _titleRight = x + gap
        _toolbar.Invalidate()
        If _inMoveSize Then _toolbar.Update()
    End Sub

    Private Sub PaintToolbar(sender As Object, e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim left As Integer = Dpi.S(14)
        Dim room As Integer = _titleRight - left - Dpi.S(4)
        If room < Dpi.S(36) Then Return

        Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
                                           TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or
                                           TextFormatFlags.SingleLine
        Dim textW As Integer = TextRenderer.MeasureText("MY NOTES", _toolbarFont).Width
        TextRenderer.DrawText(g, "MY NOTES", _toolbarFont,
                                  New Rectangle(left, 0, Math.Min(room, textW + 2), _toolbar.Height - 2),
                                  _theme.Ink, flags)

        Dim count As String = _stack.Controls.Count.ToString()
        Dim chipH As Integer = Dpi.S(18)
        Dim chipW As Integer = Math.Max(chipH, TextRenderer.MeasureText(count, Font).Width + Dpi.S(10))
        Dim chipX As Integer = left + textW + Dpi.S(8)
        If chipX + chipW <= left + room Then
            Dim chip As New RectangleF(chipX, (_toolbar.Height - chipH) / 2.0F, chipW, chipH)
            Using path As GraphicsPath = Gfx.RoundedRect(chip, chipH / 2.0F)
                Using br As New SolidBrush(Color.FromArgb(90, _theme.Accent))
                    g.FillPath(br, path)
                End Using
            End Using
            TextRenderer.DrawText(g, count, Font, Rectangle.Round(chip), _theme.Ink,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                      TextFormatFlags.NoPadding)
        End If
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If WindowState = FormWindowState.Normal Then _userMinimized = False
        If _toolbar Is Nothing OrElse WindowState = FormWindowState.Minimized Then Return

        ' Resizes that do not come from the user's own drag (docking, search bar, work-area change,
        ' slide) must not be painted through the composited list either: pause it until things settle.
        If Not _inMoveSize AndAlso _stack IsNot Nothing Then _stack.PulseUncomposited()

        Dim room As Integer = ClientSize.Height - TitleHeightPx
        _toolbar.Visible = room >= Dpi.S(150)
        _searchBar.Visible = _searchOpen AndAlso room >= Dpi.S(190)
        UpdateEdgeGrip()
        LayoutToolbar()
        If _inMoveSize AndAlso _stack IsNot Nothing Then
            _stack.Update()
        End If
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        UpdatePeekTab()
    End Sub


    ' =========================================================
    ' Theme
    ' =========================================================
    Private Sub ApplyTheme()
        Dim t As AppTheme = _theme
        TitleBarColor1 = t.TitleStart
        TitleBarColor2 = t.TitleEnd
        BorderColor = t.Border
        BackColor = t.Surface
        _toolbar.BackColor = t.Toolbar
        _toolbar.BorderColor = t.Divider
        _searchBar.BackColor = t.Surface
        _searchBar.BorderColor = t.Divider
        _searchWrap.BorderColor = t.CardBorder
        _stack.BackColor = t.Surface
        _stack.EmptyColor = t.Muted
        For Each b As IconButton In _toolbarOrder
            b.GlyphColor = t.Ink
            b.HoverBackColor = t.HoverTint
            b.ActiveBackColor = Color.FromArgb(80, t.Accent)
        Next
        _btnView.GlyphColor = t.Ink
        _btnView.HoverBackColor = t.HoverTint
        _btnView.AccentColor = t.Accent
        _btnDate.GlyphColor = t.Ink
        _btnDate.HoverBackColor = t.HoverTint
        _btnDate.ActiveBackColor = Color.FromArgb(80, t.Accent)
        _btnAdd.FillColor = t.Accent
        _btnAdd.FillGlyphColor = Color.White

        If _btnSearchAllDates IsNot Nothing Then
            _btnSearchAllDates.GlyphColor = t.Ink
            _btnSearchAllDates.HoverBackColor = t.HoverTint
            _btnSearchAllDates.ActiveBackColor = Color.FromArgb(80, t.Accent)
        End If

        For Each c As NoteCard In Cards()
            c.ApplyTheme(t)
        Next

        For Each grip As EdgeSlideGrip In New EdgeSlideGrip() {_edgeGrip, _edgeGrip2}
            If grip IsNot Nothing Then
                grip.BackColor = t.Surface
                grip.AccentColor = t.Accent
                grip.InkColor = t.Ink
            End If
        Next

        If _peekTab IsNot Nothing Then
            _peekTab.Accent = t.Accent
            _peekTab.Ink = Color.White
            _peekTab.Redraw()
        End If
        UpdatePeekTab()


        _toolbar.Invalidate()
        Invalidate()
    End Sub

    ' =========================================================
    ' Notes
    ' =========================================================
    Private Function Cards() As List(Of NoteCard)
        Return _stack.Controls.OfType(Of NoteCard)().ToList()
    End Function

    Private Sub LoadNotes()
        Directory.CreateDirectory(AppPaths.NotesFolder)
        Dim metas As New List(Of NoteMeta)()
        Dim known As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each m As NoteMeta In NoteIndex.Load().Notes
            If Not String.IsNullOrEmpty(m.Id) AndAlso known.Add(m.Id) Then metas.Add(m)
        Next
        ' Every file a known note owns (block files, or the old single <id>.rtf).
        Dim knownFiles As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each m As NoteMeta In metas
            knownFiles.Add(m.Id & ".rtf")
            If m.Blocks IsNot Nothing Then
                For Each b As BlockMeta In m.Blocks
                    If Not String.IsNullOrEmpty(b.FileName) Then knownFiles.Add(b.FileName)
                Next
            End If
        Next
        Dim orphans As List(Of String) = Directory.GetFiles(AppPaths.NotesFolder, "*.rtf").
            Where(Function(f) Not knownFiles.Contains(Path.GetFileName(f)) AndAlso
                              Not Path.GetFileNameWithoutExtension(f).Contains("_")).
            OrderBy(Function(f) File.GetCreationTime(f)).ToList()
        For Each f As String In orphans
            metas.Add(New NoteMeta() With {
    .Id = Path.GetFileNameWithoutExtension(f),
    .Title = UniqueTitle(metas.Select(Function(m) m.Title)),
    .ColorIndex = metas.Count})
        Next
        Dim legacyText As String = Nothing
        If metas.Count = 0 AndAlso File.Exists(AppPaths.LegacyNote) Then
            Try
                legacyText = NoteCrypto.ReadAllText(AppPaths.LegacyNote)
            Catch ex As IOException
                legacyText = Nothing
            End Try
            If Not String.IsNullOrEmpty(legacyText) Then
                metas.Add(New NoteMeta() With {.Title = "Note 1"})
            End If
        End If
        ' Build all cards under one suspended layout: one flow pass instead of one per card.
        _stack.SuspendLayout()
        Try
            For Each m As NoteMeta In metas
                Dim card As NoteCard = AddCard(m)
                If legacyText IsNot Nothing Then card.ImportText(legacyText)
            Next
        Finally
            _stack.ResumeLayout(False)
        End Try
        _stack.ResizeCards()
        _stack.PerformLayout()
        SaveIndex()
    End Sub

    Private Shared Function UniqueTitle(existing As IEnumerable(Of String)) As String
        Dim used As New HashSet(Of String)(existing, StringComparer.OrdinalIgnoreCase)
        Dim n As Integer = used.Count + 1
        Do While used.Contains("Note " & n.ToString())
            n += 1
        Loop
        Return "Note " & n.ToString()
    End Function

    Private Function AddCard(meta As NoteMeta) As NoteCard
        Dim card As New NoteCard(meta, _theme)
        AddHandler card.Activated, Sub(s, e) _activeCard = card
        AddHandler card.DeleteRequested, AddressOf OnCardDelete
        AddHandler card.MoveRequested, AddressOf OnCardMove
        AddHandler card.MetaChanged, Sub(c) QueueSaveIndex()
        AddHandler card.ViewImageRequested, AddressOf ShowImage
        AddHandler card.SaveImageRequested, AddressOf SaveImageAs
        AddHandler card.PickImagesRequested, AddressOf PickImages
        AddHandler card.TransferDateRequested, AddressOf OnCardTransferDate
        AddHandler card.SearchRequested, AddressOf SearchForText

        card.Confirm = AddressOf ConfirmPrompt
        card.GroupProvider = AddressOf ExistingGroups
        card.AskText = AddressOf PromptText
        AddHandler card.OrganizationChanged, Sub(c) ApplyFilter()
        _stack.Controls.Add(card)
        _stack.ResizeCards()
        _toolbar.Invalidate()
        Return card
    End Function

    Private Sub AddNote()
        Dim created As DateTime = DateTime.Now
        Dim switchToToday As Boolean = False

        If _selectedDate.HasValue AndAlso _selectedDate.Value.Date <> DateTime.Today Then
            Select Case AskAddDate(_selectedDate.Value.Date)
                Case DialogResult.Yes
                    created = _selectedDate.Value.Date.Add(DateTime.Now.TimeOfDay)
                Case DialogResult.No
                    switchToToday = True
                Case Else
                    Return
            End Select
        End If

        If _searchBox.TextLength > 0 Then _searchBox.Clear()
        ' A brand-new note has no star and no group: make sure the current filter cannot hide it.
        If _priorityOnly OrElse _hiddenGroups.Count > 0 Then
            _priorityOnly = False
            _hiddenGroups.Clear()
            ApplyFilter()
        End If
        If switchToToday Then
            _selectedDate = DateTime.Today
            ApplyFilter()
        End If

        Dim meta As New NoteMeta() With {
            .Title = UniqueTitle(Cards().Select(Function(c) c.Meta.Title)),
            .ColorIndex = _stack.Controls.Count,
            .Created = created}
        Dim card As NoteCard = AddCard(meta)
        _activeCard = card
        SaveIndex()
        _stack.BringIntoView(card)
        card.FocusEditor()
    End Sub

    Private Sub OnCardDelete(sender As Object, e As EventArgs)
        Dim card As NoteCard = DirectCast(sender, NoteCard)
        If card.AnyContent AndAlso Not ConfirmPrompt("Delete " & ChrW(34) & card.Meta.Title & ChrW(34) & "? This cannot be undone.") Then Return
        If _activeCard Is card Then _activeCard = Nothing
        card.DeleteFile()
        _stack.Controls.Remove(card)
        card.Dispose()
        SaveIndex()
        ApplyFilter()
        _toolbar.Invalidate()
    End Sub

    Private Sub OnCardMove(card As NoteCard, delta As Integer)
        Dim idx As Integer = _stack.Controls.GetChildIndex(card)
        Dim target As Integer = Math.Max(0, Math.Min(_stack.Controls.Count - 1, idx + delta))
        If target = idx Then Return
        _stack.Controls.SetChildIndex(card, target)
        _stack.BringIntoView(card)
        SaveIndex()
    End Sub

    ''' <summary>Coalesces bursts of changes (typing, collapsing, dragging) into one write.</summary>
    Private Sub QueueSaveIndex()
        If _indexTimer Is Nothing Then Return
        _indexTimer.Stop()
        _indexTimer.Start()
    End Sub

    Private Sub SaveIndex()
        If _indexTimer IsNot Nothing Then _indexTimer.Stop()
        Dim index As New NoteIndex()
        For Each c As NoteCard In Cards()
            index.Notes.Add(c.Meta)
        Next
        index.Save()
    End Sub

    Private Sub FlushAll()
        For Each c As NoteCard In Cards()
            c.Flush()
        Next
    End Sub

    Private Sub ShowDatePicker()
        If _dateDrop IsNot Nothing AndAlso _dateDrop.Visible Then
            _dateDrop.Close()
            Return
        End If
        If (DateTime.UtcNow - _dateClosedAt).TotalMilliseconds < 300 Then Return

        Dim cal As New CalendarView() With {.AccentColor = _theme.Accent, .SelectedDate = _selectedDate}
        cal.SetMarkedDates(Cards().Select(Function(c) c.Meta.Created.Date).Distinct().ToArray())

        Dim drop As New ToolStripDropDown() With {.AutoClose = True, .BackColor = Color.White, .Padding = Padding.Empty}
        Dim host As New ToolStripControlHost(cal) With {
            .Margin = Padding.Empty, .Padding = Padding.Empty, .AutoSize = False, .Size = cal.Size}
        drop.Items.Add(host)
        _dateDrop = drop

        AddHandler cal.DateChosen,
            Sub(d)
                _selectedDate = d.Date
                drop.Close()
                ApplyFilter()
            End Sub
        AddHandler cal.TodayChosen,
            Sub(s, e)
                _selectedDate = DateTime.Today
                drop.Close()
                ApplyFilter()
            End Sub
        AddHandler cal.AllDatesChosen,
            Sub(s, e)
                _selectedDate = Nothing
                drop.Close()
                ApplyFilter()
            End Sub
        AddHandler drop.Opened, Sub(s, e) _menuOpen = True
        AddHandler drop.Closing,
            Sub(s, e)
                If e.CloseReason = ToolStripDropDownCloseReason.AppClicked AndAlso
                   _btnDate.ClientRectangle.Contains(_btnDate.PointToClient(Control.MousePosition)) Then
                    _dateClosedAt = DateTime.UtcNow
                End If
            End Sub
        AddHandler drop.Closed,
            Sub(s, e)
                _menuOpen = False
                _dateClosedAt = DateTime.UtcNow
                If _dateDrop Is drop Then _dateDrop = Nothing
                BeginInvoke(New Action(Sub() drop.Dispose()))
            End Sub

        drop.Show(_btnDate, New Point(0, _btnDate.Height + Dpi.S(2)))
    End Sub

    Private Sub OnCardTransferDate(card As NoteCard)
        Dim picked As Date? = RunModal(
        Function() As Date?
            Using dlg As New Form() With {
                .Text = "Transfer note to date",
                .FormBorderStyle = FormBorderStyle.FixedDialog,
                .StartPosition = FormStartPosition.Manual,
                .MaximizeBox = False,
                .MinimizeBox = False,
                .ShowInTaskbar = False,
                .TopMost = True,
                .BackColor = Color.White,
                .Font = New Font("Segoe UI", 9.0F)
            }
                Dim cal As New CalendarView() With {
                    .ShowFooter = False,
                    .AccentColor = _theme.Accent,
                    .Location = New Point(Dpi.S(12), Dpi.S(12))
                }
                cal.SetMarkedDates(Cards().Select(Function(c) c.Meta.Created.Date).Distinct().ToArray())
                Dim initialDate As Date = card.Meta.Created.Date
                If initialDate.Year < 1900 OrElse initialDate.Year > 2200 Then initialDate = DateTime.Today
                cal.SelectedDate = initialDate

                Dim okBtn As New Button() With {
                    .Text = "Transfer", .DialogResult = DialogResult.OK,
                    .Width = Dpi.S(84), .Height = Dpi.S(28)
                }
                Dim cancelBtn As New Button() With {
                    .Text = "Cancel", .DialogResult = DialogResult.Cancel,
                    .Width = Dpi.S(84), .Height = Dpi.S(28)
                }
                dlg.AcceptButton = okBtn
                dlg.CancelButton = cancelBtn
                dlg.Controls.AddRange(New Control() {cal, okBtn, cancelBtn})

                AddHandler dlg.Load,
                    Sub(s, e)
                        ' MonthCalendar now has its real Win32 size; place buttons cleanly underneath
                        Dim pad As Integer = Dpi.S(12)
                        Dim gap As Integer = Dpi.S(8)
                        Dim btnY As Integer = cal.Bottom + Dpi.S(10)
                        cancelBtn.Location = New Point(cal.Right - cancelBtn.Width, btnY)
                        okBtn.Location = New Point(cancelBtn.Left - gap - okBtn.Width, btnY)
                        dlg.ClientSize = New Size(cal.Right + pad, okBtn.Bottom + pad)

                        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
                        dlg.Location = New Point(wa.Left + (wa.Width - dlg.Width) \ 2,
                                                 wa.Top + (wa.Height - dlg.Height) \ 2)
                    End Sub

                If dlg.ShowDialog(Me) = DialogResult.OK Then Return cal.SelectedDate
                Return Nothing
            End Using
        End Function)

        If picked.HasValue Then
            card.TransferToDate(picked.Value)
        End If
    End Sub


    ' =========================================================
    ' Search
    ' =========================================================
    ' =========================================================
    ' Priority notes and groups: arrange / show menu
    ' =========================================================

    Private Function ExistingGroups() As IEnumerable(Of String)
        Return Cards().Select(Function(c) c.Meta.GroupName).
            Where(Function(g) Not String.IsNullOrWhiteSpace(g)).
            Distinct(StringComparer.OrdinalIgnoreCase).
            OrderBy(Function(g) g, StringComparer.OrdinalIgnoreCase).ToList()
    End Function

    Private Function PassesViewFilter(c As NoteCard, Optional searching As Boolean = False) As Boolean
        If _priorityOnly AndAlso Not c.Meta.Priority Then Return False
        If _hiddenGroups.Contains(If(c.Meta.GroupName, "")) Then Return False

        ' Skip the date filter while actively searching if "Search all dates" is enabled
        Dim ignoreDate As Boolean = searching AndAlso _searchAllDates
        If Not ignoreDate AndAlso _selectedDate.HasValue Then
            If Not c.Meta.Persistent AndAlso c.Meta.Created.Date <> _selectedDate.Value.Date Then
                Return False
            End If
        End If

        Return True
    End Function

    Private Function PromptText(title As String, prompt As String, initial As String) As String
        Return RunModal(
            Function()
                Using dlg As New TextPromptForm(title, prompt, initial)
                    If dlg.ShowDialog(Me) = DialogResult.OK Then Return dlg.Value
                    Return Nothing
                End Using
            End Function)
    End Function

    ' Re-orders the notes (this IS the saved order afterwards; Move up / Move down still work).
    Private Sub ApplyOrder(ordered As List(Of NoteCard))
        _stack.SuspendLayout()
        Try
            For i As Integer = 0 To ordered.Count - 1
                _stack.Controls.SetChildIndex(ordered(i), i)
            Next
        Finally
            _stack.ResumeLayout(True)
        End Try
        SaveIndex()
    End Sub

    Private Sub ArrangeByPriority()
        Dim ordered As List(Of NoteCard) = Cards().
            Select(Function(c, i) New With {.Card = c, .Index = i}).
            OrderByDescending(Function(x) x.Card.Meta.Priority).
            ThenBy(Function(x) x.Index).
            Select(Function(x) x.Card).ToList()
        ApplyOrder(ordered)
    End Sub

    Private Sub ArrangeByGroup()
        Dim ordered As List(Of NoteCard) = Cards().
            Select(Function(c, i) New With {.Card = c, .Index = i}).
            OrderBy(Function(x) If(String.IsNullOrEmpty(x.Card.Meta.GroupName), 1, 0)).
            ThenBy(Function(x) If(x.Card.Meta.GroupName, ""), StringComparer.OrdinalIgnoreCase).
            ThenByDescending(Function(x) x.Card.Meta.Priority).
            ThenBy(Function(x) x.Index).
            Select(Function(x) x.Card).ToList()
        ApplyOrder(ordered)
    End Sub

    Private Sub ShowViewMenu()
        If _viewMenu IsNot Nothing AndAlso _viewMenu.Visible Then
            _viewMenu.Close()
            Return
        End If
        If (DateTime.UtcNow - _viewClosedAt).TotalMilliseconds < 300 Then Return

        Dim m As New ContextMenuStrip() With {.BackColor = Color.White, .ShowCheckMargin = True, .ShowImageMargin = False}
        _viewMenu = m

        m.Items.Add(MenuItem("Arrange: priority notes first", AddressOf ArrangeByPriority))
        m.Items.Add(MenuItem("Arrange: by group", AddressOf ArrangeByGroup))
        m.Items.Add(New ToolStripSeparator())

        Dim onlyPriority As New ToolStripMenuItem("Show only priority notes") With {.Checked = _priorityOnly}
        AddHandler onlyPriority.Click,
            Sub(s, e)
                _keepViewOpen = True                 ' stay open so several choices can be made in one go
                _priorityOnly = Not _priorityOnly
                onlyPriority.Checked = _priorityOnly
                ApplyFilter()
            End Sub
        m.Items.Add(onlyPriority)
        m.Items.Add(New ToolStripSeparator())

        m.Items.Add(New ToolStripLabel("Show these groups:"))
        Dim groupItems As New List(Of ToolStripMenuItem)()
        Dim keys As New List(Of String)()
        keys.Add("")                                  ' notes without a group
        keys.AddRange(ExistingGroups())
        For Each key As String In keys
            Dim k As String = key
            Dim it As New ToolStripMenuItem(If(k.Length = 0, "(No group)", k)) With {.Checked = Not _hiddenGroups.Contains(k)}
            AddHandler it.Click,
                Sub(s, e)
                    _keepViewOpen = True
                    If _hiddenGroups.Contains(k) Then _hiddenGroups.Remove(k) Else _hiddenGroups.Add(k)
                    it.Checked = Not _hiddenGroups.Contains(k)
                    ApplyFilter()
                End Sub
            groupItems.Add(it)
            m.Items.Add(it)
        Next
        If keys.Count = 1 Then
            m.Items.Add(New ToolStripLabel("(no groups yet: set one from a note's gear menu)") With {.Enabled = False})
        End If

        m.Items.Add(New ToolStripSeparator())

        Dim showAll As New ToolStripMenuItem("Show everything")
        AddHandler showAll.Click,
            Sub(s, e)
                ' Not a check-style item: no _keepViewOpen, the menu closes normally. The filter is
                ' applied after it has closed so the list is not re-flowed under an open menu.
                _priorityOnly = False
                _hiddenGroups.Clear()
                '_selectedDate = Nothing          ' un-comment to also clear the date filter
                BeginInvoke(New System.Windows.Forms.MethodInvoker(Sub() ApplyFilter()))
            End Sub
        m.Items.Add(showAll)


        AddHandler m.Opened, Sub(s, e) _menuOpen = True
        AddHandler m.Closing,
            Sub(s, e)
                If _keepViewOpen AndAlso e.CloseReason = ToolStripDropDownCloseReason.ItemClicked Then
                    e.Cancel = True
                    _keepViewOpen = False
                ElseIf e.CloseReason = ToolStripDropDownCloseReason.AppClicked AndAlso
                       _btnView.ClientRectangle.Contains(_btnView.PointToClient(Control.MousePosition)) Then
                    _viewClosedAt = DateTime.UtcNow
                End If
            End Sub
        AddHandler m.Closed,
            Sub(s, e)
                _menuOpen = False
                _keepViewOpen = False
                _viewClosedAt = DateTime.UtcNow
                If _viewMenu Is m Then _viewMenu = Nothing
                BeginInvoke(New Action(Sub() m.Dispose()))
            End Sub

        m.Show(_btnView, New Point(0, _btnView.Height + Dpi.S(2)))
    End Sub

    Private Sub ToggleSearch()
        If _searchOpen Then CloseSearch() Else OpenSearch()
    End Sub

    Private Sub OpenSearch()
        _searchOpen = True
        _btnSearch.Active = True

        Dim minSearchClientH As Integer = TitleHeightPx + Dpi.S(190)
        If WindowState = FormWindowState.Normal AndAlso ClientSize.Height < minSearchClientH Then
            _preSearchHeight = Height
            Dim delta As Integer = minSearchClientH - ClientSize.Height
            Dim wa As Rectangle = WorkAreaOf(Bounds)
            Dim newH As Integer = Math.Min(wa.Height, Height + delta)
            Dim newY As Integer = If(Bottom + delta > wa.Bottom, Math.Max(wa.Top, wa.Bottom - newH), Top)
            SetBounds(Left, newY, Width, newH)
            _shownBounds = Bounds
        Else
            _preSearchHeight = 0
        End If

        _searchBar.Visible = ClientSize.Height - TitleHeightPx >= Dpi.S(190)
        PerformLayout()
        _stack.ResizeCards()
        _stack.Invalidate(True)

        If _searchBar.Visible Then
            _searchBox.Focus()
            _searchBox.SelectAll()
        End If
    End Sub

    Private Sub CloseSearch()
        _searchOpen = False
        _btnSearch.Active = False
        _searchBox.Clear()
        _searchBar.Visible = False
        ApplyFilter()

        If _preSearchHeight > 0 AndAlso WindowState = FormWindowState.Normal Then
            Dim restoreH As Integer = _preSearchHeight
            _preSearchHeight = 0
            Dim wa As Rectangle = WorkAreaOf(Bounds)
            Dim newY As Integer = If(Math.Abs(Bottom - wa.Bottom) <= 2, wa.Bottom - restoreH, Top)
            SetBounds(Left, newY, Width, restoreH)
            _shownBounds = Bounds
        End If

        PerformLayout()
        _stack.ResizeCards()
        _stack.Invalidate(True)
    End Sub

    Private Sub ApplyFilter()
        _searchTimer.Stop()
        Dim q As String = _searchBox.Text.Trim()
        Dim searching As Boolean = (q.Length > 0)
        Dim total As Integer = 0

        _stack.SuspendLayout()
        Try
            For Each c As NoteCard In Cards()
                Dim passes As Boolean = PassesViewFilter(c, searching)
                Dim n As Integer = 0
                If passes Then
                    n = c.ShowMatches(q)
                Else
                    c.ClearMatches()
                End If
                Dim show As Boolean = passes AndAlso ((Not searching) OrElse n > 0 OrElse c.TitleMatches(q))
                If c.Visible <> show Then c.Visible = show
                If show Then total += n
            Next

            If searching Then
                _stack.EmptyText = "No notes match """ & q & """"
            ElseIf _selectedDate.HasValue Then
                Dim label As String = If(_selectedDate.Value.Date = DateTime.Today, "today",
                                         _selectedDate.Value.ToString("d MMM yyyy"))
                _stack.EmptyText = "No notes for " & label & vbLf & "Click + to add one, or pick another date"
            Else
                _stack.EmptyText = "Click + to add your first note"
            End If
        Finally
            _stack.ResumeLayout(True)
        End Try
        _stack.ResizeCards()
        _stack.Invalidate(True)

        If _btnDate IsNot Nothing Then
            _btnDate.Active = _selectedDate.HasValue
            If Not _selectedDate.HasValue Then
                _btnDate.Tip = "Filter by date (Showing all dates)"
            ElseIf _selectedDate.Value.Date = DateTime.Today Then
                _btnDate.Tip = "Filter by date: Today"
            Else
                _btnDate.Tip = "Filter by date: " & _selectedDate.Value.ToString("ddd, d MMM yyyy")
            End If
        End If

        _matchTotal = total
        _matchCursor = -1
        UpdateSearchStatus(q)
        If _btnView IsNot Nothing Then _btnView.FilterActive = _priorityOnly OrElse _hiddenGroups.Count > 0
    End Sub

    Private Sub UpdateSearchStatus(q As String)
        If _searchStatus Is Nothing Then Return
        If q.Length = 0 Then
            _searchStatus.Text = ""
        ElseIf _matchTotal = 0 Then
            _searchStatus.Text = "No matches"
        ElseIf _matchCursor < 0 Then
            _searchStatus.Text = _matchTotal.ToString() & " found"
        Else
            _searchStatus.Text = (_matchCursor + 1).ToString() & " / " & _matchTotal.ToString()
        End If
    End Sub

    ' Jumps to the next / previous match across all visible notes (expanding a collapsed note
    ' if the match is inside it) and scrolls the list so the match is on screen.
    Private Sub GoToMatch(forward As Boolean)
        If _matchTotal <= 0 Then Return

        If forward Then
            _matchCursor += 1
        ElseIf _matchCursor < 0 Then
            _matchCursor = _matchTotal - 1
        Else
            _matchCursor -= 1
        End If
        If _matchCursor >= _matchTotal Then _matchCursor = 0
        If _matchCursor < 0 Then _matchCursor = _matchTotal - 1

        For Each c0 As NoteCard In Cards()
            c0.ClearActiveMatchHighlight()
        Next

        Dim i As Integer = _matchCursor
        For Each c As NoteCard In Cards()
            If Not c.Visible Then Continue For
            Dim n As Integer = c.MatchCount
            If i < n Then
                Dim pt As Point = c.RevealMatch(i)
                If pt <> Point.Empty Then _stack.RevealScreenPoint(pt)
                Exit For
            End If
            i -= n
        Next
        UpdateSearchStatus(_searchBox.Text.Trim())
    End Sub


    ' =========================================================
    ' Settings menu
    ' =========================================================
    Private Sub BuildMenu()
        _menu = New ContextMenuStrip() With {.BackColor = Color.White}
        AddHandler _menu.Opening, AddressOf SyncMenu
        AddHandler _menu.Opened,
    Sub(s, e)
        _menuOpen = True
        _menuButton.Checked = True
        InvalidateCaption()
    End Sub
        AddHandler _menu.Closing,
    Sub(s, e)
        If e.CloseReason = ToolStripDropDownCloseReason.AppClicked AndAlso
           _menuButton.Bounds.Contains(PointToClient(Control.MousePosition)) Then
            _menuClosedAt = DateTime.UtcNow
        End If
    End Sub

        AddHandler _menu.Closed,
    Sub(s, e)
        _menuOpen = False
        _menuButton.Checked = False
        _menuClosedAt = DateTime.UtcNow
        InvalidateCaption()
        SaveState()
    End Sub

        _menu.Items.Add(MenuItem("New note", Sub() AddNote(), "Ctrl+N"))
        _menu.Items.Add(MenuItem("Search notes", AddressOf ToggleSearch, "Ctrl+F"))
        '_menu.Items.Add(New ToolStripSeparator()) 'Separator for opacity trackbar hidden
        ' opacity slider
        _opacityLabel = New ToolStripLabel("Opacity")
        _opacityTrack = New TrackBar() With {
    .Minimum = 30, .Maximum = 100, .TickStyle = TickStyle.None, .AutoSize = False,
    .Size = New Size(Dpi.S(190), Dpi.S(1)), .BackColor = Color.White}
        '.Size = New Size(Dpi.S(190), Dpi.S(26)), .BackColor = Color.White} 'Default Size

        AddHandler _opacityTrack.ValueChanged,
    Sub(s, e)
        _settings.Opacity = _opacityTrack.Value / 100.0R
        Opacity = _settings.Opacity
        _opacityLabel.Text = "Opacity: " & _opacityTrack.Value.ToString() & "%"
        _opacityTrack.Visible = False 'Hidden feature
        _opacityLabel.Visible = False 'Hidden feature
    End Sub
        _menu.Items.Add(_opacityLabel)
        _menu.Items.Add(New ToolStripControlHost(_opacityTrack) With {.AutoSize = False, .Size = _opacityTrack.Size})
        ' theme submenu
        Dim themeMenu As New ToolStripMenuItem("Theme")
        For Each t As AppTheme In AppTheme.All
            Dim theme As AppTheme = t
            Dim it As New ToolStripMenuItem(t.Name) With {.Tag = t}
            AddHandler it.Click,
    Sub(s, e)
        _theme = theme
        _settings.ThemeName = theme.Name
        ApplyTheme()
        SaveState()
    End Sub
            _choiceItems.Add(it)
            themeMenu.DropDownItems.Add(it)
        Next
        _menu.Items.Add(themeMenu)
        ' window layer submenu
        Dim layerMenu As New ToolStripMenuItem("Window layer")
        Dim layers As (WindowLayer, String)() = {
    (WindowLayer.TopMost, "Always on top"),
    (WindowLayer.Desktop, "Behind other windows (desktop widget)")}
        For Each l As (WindowLayer, String) In layers
            Dim layer As WindowLayer = l.Item1
            Dim it As New ToolStripMenuItem(l.Item2) With {.Tag = layer}
            AddHandler it.Click,
        Sub(s, e)
            _settings.Layer = layer
            ApplySettings()
            SaveState()
        End Sub
            _choiceItems.Add(it)
            layerMenu.DropDownItems.Add(it)
        Next
        _menu.Items.Add(layerMenu)
        ' dock submenu
        Dim dockMenu As New ToolStripMenuItem("Dock to screen")
        Dim docks As (DockPosition, String)() = {
    (DockPosition.TopLeft, "Top left"), (DockPosition.Top, "Top (full width)"),
    (DockPosition.TopRight, "Top right"), (DockPosition.Left, "Left (full height)"),
    (DockPosition.Right, "Right (full height)"), (DockPosition.BottomLeft, "Bottom left"),
    (DockPosition.Bottom, "Bottom (full width)"), (DockPosition.BottomRight, "Bottom right"),
    (DockPosition.Free, "Free / undock")}
        For Each d As (DockPosition, String) In docks
            Dim pos As DockPosition = d.Item1
            Dim it As New ToolStripMenuItem(d.Item2) With {.Tag = pos}
            AddHandler it.Click, Sub(s, e) ApplyDock(pos)
            _choiceItems.Add(it)
            dockMenu.DropDownItems.Add(it)
        Next
        _menu.Items.Add(dockMenu)
        _menu.Items.Add(New ToolStripSeparator())
        _miSnap = MenuItem("Snap to screen edges", Sub() Change(Sub() _settings.SnapToEdges = Not _settings.SnapToEdges))
        _miAutoHide = MenuItem("Auto-hide at screen edge (hover)",
        Sub() Change(Sub()
                         _settings.AutoHide = Not _settings.AutoHide
                         _settings.ManualSlide = Not _settings.AutoHide
                     End Sub))
        _miManual = MenuItem("Manual slide-in and slide-out",
        Sub() Change(Sub()
                         _settings.ManualSlide = Not _settings.ManualSlide
                         _settings.AutoHide = Not _settings.ManualSlide
                     End Sub))

        Dim stripMenu As New ToolStripMenuItem("Edge strip width")
        Dim widths As (Integer, String)() = {
    (1, "Hairline"), (3, "Thin"), (6, "Medium"), (10, "Standard"), (14, "Wide")}
        For Each w As (Integer, String) In widths
            Dim px As Integer = w.Item1
            Dim it As New ToolStripMenuItem(w.Item2) With {.Tag = px}
            AddHandler it.Click, Sub(s, e) Change(Sub() _settings.EdgeStripWidth = px)
            _choiceItems.Add(it)
            stripMenu.DropDownItems.Add(it)
        Next
        _menu.Items.Add(stripMenu)

        _miClickStrip = New ToolStripMenuItem("Anywhere on the strip")
        _miClickTab = New ToolStripMenuItem("Peek tab only")
        AddHandler _miClickStrip.Click, Sub(s, e) Change(Sub() _settings.StripClickTabOnly = False)
        AddHandler _miClickTab.Click, Sub(s, e) Change(Sub() _settings.StripClickTabOnly = True)
        Dim clickMenu As New ToolStripMenuItem("Click to slide out")
        clickMenu.DropDownItems.AddRange(New ToolStripItem() {_miClickStrip, _miClickTab})
        _menu.Items.Add(clickMenu)

        _miHoverStrip = New ToolStripMenuItem("Anywhere on the strip")
        _miHoverTab = New ToolStripMenuItem("Peek tab only")
        AddHandler _miHoverStrip.Click, Sub(s, e) Change(Sub() _settings.StripHoverTabOnly = False)
        AddHandler _miHoverTab.Click, Sub(s, e) Change(Sub() _settings.StripHoverTabOnly = True)
        _hoverMenu = New ToolStripMenuItem("Hover to slide out")
        _hoverMenu.DropDownItems.AddRange(New ToolStripItem() {_miHoverStrip, _miHoverTab})
        _menu.Items.Add(_hoverMenu)

        _miRounded = MenuItem("Rounded corners", Sub() Change(Sub() _settings.RoundedCorners = Not _settings.RoundedCorners))
        _miTaskbar = MenuItem("Show taskbar button", Sub() Change(Sub() _settings.ShowInTaskbar = Not _settings.ShowInTaskbar))
        _miCloseTray = MenuItem("Close button hides to tray", Sub() Change(Sub() _settings.CloseToTray = Not _settings.CloseToTray))
        _miRemember = MenuItem("Remember position", Sub() Change(Sub() _settings.RememberPosition = Not _settings.RememberPosition))
        _miStartup = MenuItem("Start with Windows", AddressOf ToggleStartup)
        _miMdShortcuts = MenuItem("Markdown shortcuts while typing", Sub() Change(Sub() _settings.MarkdownShortcuts = Not _settings.MarkdownShortcuts))
        _menu.Items.AddRange(New ToolStripItem() {_miSnap, _miAutoHide, _miManual, _miRounded, _miTaskbar, _miCloseTray, _miRemember, _miStartup, _miMdShortcuts})
        _menu.Items.Add(New ToolStripSeparator())

        ' protect notes submenu
        Dim protectMenu As New ToolStripMenuItem("Protect notes")
        Dim miProtectOff As New ToolStripMenuItem("Off", Nothing, Sub(s, e) SetProtection(NoteProtection.Off))
        Dim miProtectWindows As New ToolStripMenuItem("With my Windows account", Nothing,
                                                      Sub(s, e) SetProtection(NoteProtection.WindowsAccount))
        Dim miProtectPassword As New ToolStripMenuItem("With a password...", Nothing,
                                                       Sub(s, e) SetProtection(NoteProtection.Password))
        Dim miChangePassword As New ToolStripMenuItem("Change password...", Nothing, Sub(s, e) ChangeProtectionPassword())
        protectMenu.DropDownItems.AddRange(New ToolStripItem() {
            miProtectOff, miProtectWindows, miProtectPassword, New ToolStripSeparator(), miChangePassword})
        AddHandler protectMenu.DropDownOpening,
            Sub(s, e)
                miProtectOff.Checked = (NoteCrypto.Mode = NoteProtection.Off)
                miProtectWindows.Checked = (NoteCrypto.Mode = NoteProtection.WindowsAccount)
                miProtectPassword.Checked = (NoteCrypto.Mode = NoteProtection.Password)
                miChangePassword.Enabled = (NoteCrypto.Mode = NoteProtection.Password)
            End Sub
        _menu.Items.Add(protectMenu)

        _menu.Items.Add(MenuItem("Reset DockedNotes...", AddressOf ResetEverything))
        _menu.Items.Add(MenuItem("About DockedNotes...", AddressOf ShowAbout))
        _menu.Items.Add(New ToolStripSeparator())
        _menu.Items.Add(MenuItem("Hide to tray", AddressOf HideToTray))
        _menu.Items.Add(MenuItem("Exit DockedNotes", AddressOf ExitApp))
    End Sub

    Private Function MenuItem(text As String, onClick As Action, Optional shortcut As String = "") As ToolStripMenuItem
        Dim it As New ToolStripMenuItem(text)
        If shortcut.Length > 0 Then it.ShortcutKeyDisplayString = shortcut
        AddHandler it.Click, Sub(s, e) onClick()
        Return it
    End Function

    ''' Runs a settings change, then re-applies and saves everything.
    Private Sub Change(modify As Action)
        modify()
        ApplySettings()
        SaveState()
    End Sub

    Private Sub SyncMenu(sender As Object, e As System.ComponentModel.CancelEventArgs)
        _opacityTrack.Value = Math.Max(30, Math.Min(100, CInt(_settings.Opacity * 100)))
        _opacityLabel.Text = "Opacity: " & _opacityTrack.Value.ToString() & "%"
        _miSnap.Checked = _settings.SnapToEdges
        _miAutoHide.Checked = _settings.AutoHide
        _miManual.Checked = _settings.ManualSlide
        _miRounded.Checked = _settings.RoundedCorners
        _miTaskbar.Checked = _settings.ShowInTaskbar
        _miCloseTray.Checked = _settings.CloseToTray
        _miRemember.Checked = _settings.RememberPosition
        _miStartup.Checked = StartupManager.IsEnabled()
        _miMdShortcuts.Checked = _settings.MarkdownShortcuts
        _miClickStrip.Checked = Not _settings.StripClickTabOnly
        _miClickTab.Checked = _settings.StripClickTabOnly
        _miHoverStrip.Checked = Not _settings.StripHoverTabOnly
        _miHoverTab.Checked = _settings.StripHoverTabOnly
        _hoverMenu.Enabled = _settings.AutoHide AndAlso Not _settings.ManualSlide
        For Each it As ToolStripMenuItem In _choiceItems
            If TypeOf it.Tag Is AppTheme Then
                it.Checked = DirectCast(it.Tag, AppTheme).Name = _settings.ThemeName
            ElseIf TypeOf it.Tag Is WindowLayer Then
                it.Checked = DirectCast(it.Tag, WindowLayer) = _settings.Layer
            ElseIf TypeOf it.Tag Is DockPosition Then
                it.Checked = DirectCast(it.Tag, DockPosition) = _settings.DockPosition
            ElseIf TypeOf it.Tag Is Integer Then
                it.Checked = DirectCast(it.Tag, Integer) = _settings.EdgeStripWidth
            End If
        Next
    End Sub

    Private Sub ShowSettingsMenu()
        If _menu Is Nothing Then Return

        If _menu.Visible Then
            _menu.Close()
            Return
        End If

        If (DateTime.UtcNow - _menuClosedAt).TotalMilliseconds < 300 Then
            Return
        End If

        _menu.Show(Me, New Point(
        _menuButton.Bounds.Left,
        _menuButton.Bounds.Bottom + Dpi.S(4)))
    End Sub

    Private Sub TogglePin()
        _settings.Layer = If(_settings.Layer = WindowLayer.TopMost, WindowLayer.Desktop, WindowLayer.TopMost)
        ApplySettings()
        SaveState()
    End Sub

    Private Sub ApplySettings()
        ' Fallback if an older settings file still has Normal saved
        'If _settings.Layer = WindowLayer.Normal Then
        '    _settings.Layer = WindowLayer.Desktop
        'End If

        Opacity = Math.Max(0.3R, Math.Min(1.0R, _settings.Opacity))
        NoteEditor.MarkdownShortcuts = _settings.MarkdownShortcuts

        Dim wantTopMost As Boolean = (_settings.Layer = WindowLayer.TopMost)
        If TopMost <> wantTopMost Then
            TopMost = wantTopMost
        End If

        _pinButton.Checked = TopMost
        InvalidateCaption()

        If ShowInTaskbar <> _settings.ShowInTaskbar Then
            ShowInTaskbar = _settings.ShowInTaskbar
        End If

        CornerRadius = If(_settings.RoundedCorners, 8, 0)

        If IsHandleCreated AndAlso _settings.Layer = WindowLayer.Desktop Then
            SendToDesktopBottom()
        End If

        _autoTimer.Enabled = True
        If Not _settings.AutoHide AndAlso Not _settings.ManualSlide AndAlso _autoHidden AndAlso Not _manualHidden Then
            ShowFully()
        End If

        UpdateEdgeGrip()
        UpdatePeekTab()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        'If _settings IsNot Nothing AndAlso _settings.Layer = WindowLayer.Desktop Then
        '    Dim shell As IntPtr = NativeMethods.FindDesktopShell()
        '    If shell <> IntPtr.Zero Then NativeMethods.SetOwner(Handle, shell)
        'End If
    End Sub

    ' =========================================================
    ' Dock picker
    ' =========================================================
    Private Sub ShowDockPicker()
        If _dockDrop IsNot Nothing AndAlso _dockDrop.Visible Then
            _dockDrop.Close()
            Return
        End If
        If (DateTime.UtcNow - _dockClosedAt).TotalMilliseconds < 300 Then
            Return
        End If
        Dim picker As New DockGridPicker() With {
    .Current = _settings.DockPosition, .Accent = _theme.Accent, .Ink = _theme.Ink}
        Dim host As New ToolStripControlHost(picker) With {
    .Margin = Padding.Empty, .Padding = Padding.Empty, .AutoSize = False, .Size = picker.Size}
        Dim drop As New ToolStripDropDown() With {
    .AutoClose = True, .BackColor = Color.White, .Padding = New Padding(Dpi.S(6))}
        drop.Items.Add(host)
        _dockDrop = drop
        AddHandler picker.Picked,
    Sub(pos)
        drop.Close()
        ApplyDock(pos)
    End Sub
        AddHandler drop.Opened,
    Sub(s, e)
        _menuOpen = True
        _btnDock.Active = True
    End Sub
        AddHandler drop.Closing,
    Sub(s, e)
        If e.CloseReason = ToolStripDropDownCloseReason.AppClicked AndAlso
    _btnDock.ClientRectangle.Contains(_btnDock.PointToClient(Control.MousePosition)) Then
            _dockClosedAt = DateTime.UtcNow
        End If
    End Sub
        AddHandler drop.Closed,
    Sub(s, e)
        _menuOpen = False
        _btnDock.Active = False
        _dockClosedAt = DateTime.UtcNow
        If _dockDrop Is drop Then _dockDrop = Nothing
        BeginInvoke(New Action(Sub() drop.Dispose()))
    End Sub
        drop.Show(_btnDock, New Point(0, _btnDock.Height + Dpi.S(2)))
    End Sub

    ' =========================================================
    ' Docking, snapping, remembered position
    ' =========================================================
    Private Function WorkAreaOf(r As Rectangle) As Rectangle
        Return Screen.FromRectangle(r).WorkingArea
    End Function

    Private Sub ApplyDock(pos As DockPosition)
        _settings.DockPosition = pos
        If pos = DockPosition.Free Then
            SaveState()
            Return
        End If
        Dim basis As Rectangle = If(_autoHidden, _shownBounds, Bounds)
        Dim wa As Rectangle = WorkAreaOf(basis)
        Dim w As Integer = Math.Min(wa.Width, Math.Max(MinimumSize.Width, _restoreSize.Width))
        Dim h As Integer = Math.Min(wa.Height, Math.Max(MinimumSize.Height, _restoreSize.Height))
        Dim b As Rectangle
        Select Case pos
            Case DockPosition.Left : b = New Rectangle(wa.Left, wa.Top, w, wa.Height)
            Case DockPosition.Right : b = New Rectangle(wa.Right - w, wa.Top, w, wa.Height)
            Case DockPosition.Top : b = New Rectangle(wa.Left, wa.Top, wa.Width, h)
            Case DockPosition.Bottom : b = New Rectangle(wa.Left, wa.Bottom - h, wa.Width, h)
            Case DockPosition.TopLeft : b = New Rectangle(wa.Left, wa.Top, w, h)
            Case DockPosition.TopRight : b = New Rectangle(wa.Right - w, wa.Top, w, h)
            Case DockPosition.BottomLeft : b = New Rectangle(wa.Left, wa.Bottom - h, w, h)
            Case Else : b = New Rectangle(wa.Right - w, wa.Bottom - h, w, h)
        End Select
        _autoHidden = False
        Bounds = b
        _shownBounds = b
        UpdateSlideControls()
        SaveState()
    End Sub

    Private Function DetectDock(b As Rectangle, wa As Rectangle) As DockPosition
        Dim tol As Integer = 2
        Dim atL As Boolean = Math.Abs(b.Left - wa.Left) <= tol
        Dim atR As Boolean = Math.Abs(b.Right - wa.Right) <= tol
        Dim atT As Boolean = Math.Abs(b.Top - wa.Top) <= tol
        Dim atB As Boolean = Math.Abs(b.Bottom - wa.Bottom) <= tol
        If atT AndAlso atB Then
            If atL AndAlso Not atR Then Return DockPosition.Left
            If atR AndAlso Not atL Then Return DockPosition.Right
        End If
        If atL AndAlso atR Then
            If atT AndAlso Not atB Then Return DockPosition.Top
            If atB AndAlso Not atT Then Return DockPosition.Bottom
        End If
        If atL AndAlso atT Then Return DockPosition.TopLeft
        If atR AndAlso atT Then Return DockPosition.TopRight
        If atL AndAlso atB Then Return DockPosition.BottomLeft
        If atR AndAlso atB Then Return DockPosition.BottomRight
        Return DockPosition.Free
    End Function

    Private Sub RestoreWindowBounds()
        If Not (_settings.RememberPosition AndAlso _settings.HasBounds) Then
            StartPosition = FormStartPosition.CenterScreen
            Return
        End If
        Dim b As New Rectangle(_settings.X, _settings.Y,
    Math.Max(MinimumSize.Width, _settings.Width),
    Math.Max(MinimumSize.Height, _settings.Height))
        Dim visibleEnough As Boolean = Screen.AllScreens.Any(
    Function(sc)
        Dim i As Rectangle = Rectangle.Intersect(b, sc.WorkingArea)
        Return i.Width >= Dpi.S(80) AndAlso i.Height >= Dpi.S(40)
    End Function)
        If visibleEnough Then
            StartPosition = FormStartPosition.Manual
            Bounds = b
        Else
            StartPosition = FormStartPosition.CenterScreen
        End If
    End Sub

    Private Sub SaveState()
        _settings.LastCodeLanguage = CodeLanguages.LastUsed
        If WindowState = FormWindowState.Normal AndAlso Not _autoHidden AndAlso Visible Then
            _shownBounds = Bounds
        End If
        If Not _shownBounds.IsEmpty Then
            _settings.HasBounds = True
            _settings.X = _shownBounds.X
            _settings.Y = _shownBounds.Y
            _settings.Width = _shownBounds.Width
            _settings.Height = _shownBounds.Height
        End If
        _settings.RestoreWidth = _restoreSize.Width
        _settings.RestoreHeight = _restoreSize.Height
        _settings.Save()
    End Sub

    Private Sub OnDisplayChanged(sender As Object, e As EventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        BeginInvoke(New Action(
    Sub()
        If _settings.DockPosition <> DockPosition.Free Then
            ApplyDock(_settings.DockPosition)
        End If
    End Sub))
    End Sub

    ' =========================================================
    ' Auto-hide at screen edge + Win+D Desktop Z-order guard
    ' =========================================================
    Private Function GetEdge() As EdgeSide
        If _shownBounds.IsEmpty Then Return EdgeSide.None
        Dim wa As Rectangle = WorkAreaOf(_shownBounds)
        Dim tol As Integer = 2
        Dim atL As Boolean = _shownBounds.Left <= wa.Left + tol
        Dim atR As Boolean = _shownBounds.Right >= wa.Right - tol
        Dim atT As Boolean = _shownBounds.Top <= wa.Top + tol
        Dim atB As Boolean = _shownBounds.Bottom >= wa.Bottom - tol

        ' A full-width note (Top or Bottom dock) touches the left and right edges too.
        ' It slides up or down, so for those the top and bottom win.
        If atL AndAlso atR AndAlso Not (atT AndAlso atB) Then
            If atT Then Return EdgeSide.Top
            If atB Then Return EdgeSide.Bottom
        End If

        If atL Then Return EdgeSide.Left
        If atR Then Return EdgeSide.Right
        If atT Then Return EdgeSide.Top
        If atB Then Return EdgeSide.Bottom
        Return EdgeSide.None
    End Function

    Private Function HiddenLocation(edge As EdgeSide) As Point
        Dim wa As Rectangle = WorkAreaOf(_shownBounds)
        Dim strip As Integer = StripThickness()
        Select Case edge
            Case EdgeSide.Left : Return New Point(wa.Left - _shownBounds.Width + strip, _shownBounds.Y)
            Case EdgeSide.Right : Return New Point(wa.Right - strip, _shownBounds.Y)
            Case EdgeSide.Top : Return New Point(_shownBounds.X, wa.Top - _shownBounds.Height + strip)
            Case Else : Return New Point(_shownBounds.X, wa.Bottom - strip)
        End Select
    End Function

    Private Function HotZone(edge As EdgeSide) As Rectangle
        Dim strip As Integer = StripThickness() + Dpi.S(4)
        Dim wa As Rectangle = WorkAreaOf(_shownBounds)
        If Not _autoHidden Then
            Return Rectangle.Inflate(_shownBounds, 2, 2)
        End If
        Select Case edge
            Case EdgeSide.Left : Return New Rectangle(wa.Left - 20, _shownBounds.Y, strip + 20, _shownBounds.Height)
            Case EdgeSide.Right : Return New Rectangle(wa.Right - strip, _shownBounds.Y, strip + 20, _shownBounds.Height)
            Case EdgeSide.Top : Return New Rectangle(_shownBounds.X, wa.Top - 20, _shownBounds.Width, strip + 20)
            Case Else : Return New Rectangle(_shownBounds.X, wa.Bottom - strip, _shownBounds.Width, strip + 20)
        End Select
    End Function

    Private Shared Function StepToward(current As Integer, target As Integer) As Integer
        Dim d As Integer = target - current
        If Math.Abs(d) <= 2 Then Return target
        Dim s As Integer = CInt(d * 0.35)
        If s = 0 Then s = Math.Sign(d)
        Return current + s
    End Function

    Private Sub AutoHideTick(sender As Object, e As EventArgs)
        If Not Visible OrElse _inMoveSize Then Return

        ' ---- reliable cursor position ----
        ' On the secure desktop (UAC / Defender prompts), at the lock screen and right after
        ' sign-in Windows reports (0,0), which is inside the hot zone of a left/top docked note.
        Dim mousePos As Point
        Dim haveMouse As Boolean = NativeMethods.TryGetCursorPos(mousePos)
        If haveMouse Then
            If mousePos = Point.Empty AndAlso (Math.Abs(_lastMouse.X) + Math.Abs(_lastMouse.Y)) > Dpi.S(80) Then
                _ignoreMouseUntil = DateTime.UtcNow.AddMilliseconds(1500)   ' teleport to (0,0)
            End If
            _lastMouse = mousePos
        End If
        Dim trusted As Boolean = haveMouse AndAlso DateTime.UtcNow >= _ignoreMouseUntil

        ' A real click on the note ends the "passive activation" state.
        If trusted AndAlso _passiveActivation AndAlso Control.MouseButtons <> MouseButtons.None AndAlso
           Bounds.Contains(mousePos) Then
            _passiveActivation = False
        End If

        ' Keep widget visible above desktop icons if Win+D raised WorkerW/Progman
        If _settings.Layer = WindowLayer.Desktop Then
            If WindowState = FormWindowState.Minimized Then
                WindowState = FormWindowState.Normal
            End If
            EnsureAboveDesktopShell()
        End If
        If _settings.Layer = WindowLayer.TopMost Then KeepOnTop()
        If _peekTab IsNot Nothing AndAlso _peekTab.Visible Then _peekTab.KeepOnTop()

        If WindowState <> FormWindowState.Normal Then
            SetTickRate(False)
            Return
        End If
        Dim edge As EdgeSide = GetEdge()
        If edge = EdgeSide.None Then
            SetTickRate(False)
            Return
        End If

        Dim hot As Rectangle = HotZone(edge)
        Dim onTab As Boolean = trusted AndAlso _peekTab IsNot Nothing AndAlso _peekTab.Visible AndAlso
                               _peekTab.Bounds.Contains(mousePos)
        Dim inHot As Boolean = (trusted AndAlso hot.Contains(mousePos)) OrElse onTab
        Dim inWindow As Boolean = trusted AndAlso Bounds.Contains(mousePos)
        Dim over As Boolean = inHot OrElse inWindow

        ' While the note sits fully slid away, the "Peek tab only" choices narrow what counts.
        ' Once it starts sliding out, the whole note counts again as before.
        Dim parked As Boolean = IsParked()
        Dim clickTabOnly As Boolean = parked AndAlso _settings.StripClickTabOnly
        Dim hoverTabOnly As Boolean = parked AndAlso _settings.StripHoverTabOnly
        Dim target As Point = Location

        ' Where did the button that is held now go down? Only a press that began on the note or
        ' its strip is a click on it. A press that began elsewhere is a text selection or a drag
        ' in another app; drags of images and files are recognised separately (Strip_DragOver).
        Dim buttonDown As Boolean = NativeMethods.IsMouseButtonDown()
        If buttonDown AndAlso Not _buttonWasDown Then _pressBeganOnNote = over
        If Not buttonDown Then _pressBeganOnNote = False
        _buttonWasDown = buttonDown
        Dim heldFromElsewhere As Boolean = buttonDown AndAlso Not _pressBeganOnNote
        Dim dropReveal As Boolean = DateTime.UtcNow < _dropRevealUntil

        If _settings.ManualSlide OrElse Not _settings.AutoHide Then
            ' ---- manual mode: only the button / strip click / tray / image drag move the note ----
            If _manualHidden Then
                target = HiddenLocation(edge)
                Dim clickHit As Boolean = If(clickTabOnly, onTab, inHot)
                If dropReveal OrElse (trusted AndAlso clickHit AndAlso Control.MouseButtons = MouseButtons.Left AndAlso
                                      Not heldFromElsewhere) Then
                    _manualHidden = False
                    target = _shownBounds.Location
                End If
            Else
                target = _shownBounds.Location
            End If
        Else
            ' ---- hover auto-hide ----
            ' A text selection dragged in from another app is not a hover: the hidden note
            ' ignores it. Image and file drags reveal it straight away.
            Dim clickOver As Boolean = If(clickTabOnly, onTab, over)
            If hoverTabOnly Then over = onTab
            If heldFromElsewhere AndAlso _autoHidden AndAlso Not dropReveal Then over = False
            Dim clickingOrPopup As Boolean = (clickOver AndAlso Control.MouseButtons <> MouseButtons.None AndAlso Not heldFromElsewhere) OrElse
                                             (NativeMethods.GetCapture() <> IntPtr.Zero) OrElse dropReveal
            Dim isFocused As Boolean = (Form.ActiveForm Is Me) AndAlso Not _passiveActivation AndAlso
                                       (Not _autoHidden OrElse ContainsFocus)
            Dim busy As Boolean = isFocused OrElse _menuOpen OrElse _modalOpen OrElse clickingOrPopup

            If Not trusted Then
                ' No reliable cursor (or just signed in / unlocked): never reveal, ignore focus.
                over = False
                busy = _menuOpen OrElse _modalOpen
                clickingOrPopup = False
                If DateTime.UtcNow < _ignoreMouseUntil Then _passiveActivation = True
            End If

            If _forceHide Then
                If over Then
                    over = False
                    busy = False
                Else
                    _forceHide = False
                End If
            End If

            ' Hover intent: the cursor must rest on the strip briefly before it slides out.
            If over Then _dwellTicks += 1 Else _dwellTicks = 0
            If _autoHidden AndAlso Not clickingOrPopup AndAlso _dwellTicks < 3 Then over = False

            If over OrElse busy Then
                _leaveTicks = 0
                target = _shownBounds.Location
            Else
                _leaveTicks += 1
                If _leaveTicks > 12 Then target = HiddenLocation(edge)
            End If
        End If

        If _settings.Layer = WindowLayer.Desktop Then
            If target = _shownBounds.Location AndAlso (Location <> target OrElse _peekRaised) Then
                RaiseForPeek()                              ' starting to slide out
            ElseIf _peekRaised AndAlso target = HiddenLocation(edge) AndAlso Location = target Then
                DropPeek()                                       ' back in its hiding spot
            End If
        End If

        Dim animating As Boolean = (target <> Location)
        If animating Then
            _sliding = True
            Try
                SetBounds(StepToward(Left, target.X), StepToward(Top, target.Y), _shownBounds.Width, _shownBounds.Height)
            Finally
                _sliding = False
            End Try
        End If
        _autoHidden = (Location <> _shownBounds.Location)
        If animating Then UpdatePeekTab()

        ' Poll fast only while something can actually happen (sliding, hover auto-hide, a hidden
        ' note waiting for a click on its strip). Otherwise 10 checks a second is plenty.
        SetTickRate(animating OrElse _manualHidden OrElse dropReveal OrElse (_settings.AutoHide AndAlso Not _settings.ManualSlide))
    End Sub

    Private Sub SetTickRate(fast As Boolean)
        Dim ms As Integer = If(fast, 25, 100)
        If _autoTimer.Interval <> ms Then _autoTimer.Interval = ms
    End Sub

    Private Sub ShowFully()
        If Not _shownBounds.IsEmpty Then
            _sliding = True
            Try
                Bounds = _shownBounds
            Finally
                _sliding = False
            End Try
        End If
        _autoHidden = False
        _manualHidden = False
        _forceHide = False
    End Sub

    ' =========================================================
    ' Tray
    ' =========================================================
    Private Sub BuildTray()
        _trayMenu = New ContextMenuStrip()
        _trayMenu.Items.Add(MenuItem("Show note", AddressOf ShowNote))
        _trayMenu.Items.Add(MenuItem("New note", Sub()
                                                     ShowNote()
                                                     AddNote()
                                                 End Sub))
        _trayMenu.Items.Add(New ToolStripSeparator())
        _trayTaskbar = MenuItem("Show taskbar button", Sub()
                                                           _settings.ShowInTaskbar = Not _settings.ShowInTaskbar
                                                           ApplySettings()
                                                           SaveState()
                                                       End Sub)
        _trayMenu.Items.Add(_trayTaskbar)
        _trayMenu.Items.Add(MenuItem("About DockedNotes...", AddressOf ShowAbout))
        _trayMenu.Items.Add(MenuItem("Hide to tray", AddressOf HideToTray))
        _trayMenu.Items.Add(New ToolStripSeparator())
        _trayMenu.Items.Add(MenuItem("Exit", AddressOf ExitApp))
        AddHandler _trayMenu.Opening, Sub(s, e) _trayTaskbar.Checked = _settings.ShowInTaskbar
        _tray = New NotifyIcon() With {.Icon = Icon, .Text = "DockedNotes", .ContextMenuStrip = _trayMenu, .Visible = True}
        AddHandler _tray.MouseClick,
    Sub(s, e)
        If e.Button = MouseButtons.Left Then ShowNote()
    End Sub
    End Sub

    Public Sub ShowNote()
        _allowActivation = True            ' explicit request (tray / second launch)
        _passiveActivation = False
        _manualHidden = False
        _forceHide = False
        If Not Visible Then Show()
        If WindowState = FormWindowState.Minimized Then WindowState = FormWindowState.Normal
        If _autoHidden Then ShowFully()
        If _settings.Layer = WindowLayer.Desktop Then
            NativeMethods.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
    NativeMethods.SWP_NOMOVE Or NativeMethods.SWP_NOSIZE)
        End If
        Activate()
        _activeCard?.FocusEditor()
        If _settings.Layer = WindowLayer.Desktop AndAlso Form.ActiveForm IsNot Me Then
            SendToDesktopBottom()
        End If
        BeginInvoke(New Action(Sub() _allowActivation = False))
    End Sub

    Private Sub HideToTray()
        Hide()
    End Sub

    Private Sub ExitApp()
        _exiting = True
        Close()
    End Sub

    Protected Overrides Sub OnMinimizeClicked()
        _userMinimized = True
        If _settings.ShowInTaskbar Then
            MyBase.OnMinimizeClicked()
        Else
            HideToTray()
        End If
    End Sub

    ' =========================================================
    ' Z-order: "behind other windows" desktop-widget mode
    ' =========================================================
    Private Sub SendToDesktopBottom()
        If Not IsHandleCreated OrElse _fixingZOrder OrElse _modalOpen OrElse _peekRaised Then Return
        _fixingZOrder = True
        Try
            NativeMethods.PlaceAboveDesktopIcons(Handle)
        Finally
            _fixingZOrder = False
        End Try
    End Sub

    ' "Always on top" can silently be lost (another program re-orders windows, Win+D, switching apps).
    ' The form's TopMost property reads the REAL window style, so "not TopMost" means it was stripped.
    Private Sub KeepOnTop()
        If Not IsHandleCreated OrElse _modalOpen Then Return
        If WindowState = FormWindowState.Minimized AndAlso Not _userMinimized Then WindowState = FormWindowState.Normal
        If Not TopMost Then TopMost = True
    End Sub

    Private Sub EnsureAboveDesktopShell()
        If _peekRaised Then Return
        If Not IsHandleCreated OrElse _fixingZOrder Then Return
        If NativeMethods.IsDesktopAboveWindow(Handle) Then
            SendToDesktopBottom()
        End If
    End Sub

    Protected Overrides Sub OnDeactivate(e As EventArgs)
        MyBase.OnDeactivate(e)

        If _modalOpen Then Return

        If _peekRaised Then DropPeek()
        _passiveActivation = False


        If _settings.AutoHide AndAlso Not _settings.ManualSlide Then _leaveTicks = Math.Max(_leaveTicks, 13)

        If _settings.Layer = WindowLayer.Desktop Then QueueZOrderFix()
        If _settings.Layer = WindowLayer.TopMost AndAlso IsHandleCreated Then
            BeginInvoke(New Action(AddressOf KeepOnTop))

        End If
    End Sub

    ''' <summary>
    ''' Re-sinks the widget behind other windows AFTER Windows has finished switching the active
    ''' window (doing it inside the deactivate notification makes the desktop flash), and only once
    ''' no matter how many deactivations arrive.
    ''' </summary>
    Private Sub QueueZOrderFix()
        If _zFixQueued OrElse Not IsHandleCreated Then Return
        _zFixQueued = True
        BeginInvoke(New Action(
            Sub()
                _zFixQueued = False
                If _settings.Layer = WindowLayer.Desktop AndAlso Form.ActiveForm IsNot Me Then SendToDesktopBottom()
            End Sub))
    End Sub

    ' =========================================================
    ' Window messages: hit-testing, snapping, move/size, Win+D
    ' =========================================================
    Protected Overrides Sub WndProc(ByRef m As Message)
        Select Case m.Msg
            Case NativeMethods.WM_MOUSEACTIVATE
                ' "Click to slide out: Peek tab only": a click on the strip of a slid-away note does
                ' nothing. The note is not activated and the click is thrown away.
                If _settings IsNot Nothing AndAlso _settings.StripClickTabOnly AndAlso IsParked() Then
                    m.Result = New IntPtr(4)   ' MA_NOACTIVATEANDEAT
                    Return
                End If
                _passiveActivation = False
            Case NativeMethods.WM_ACTIVATE
                Dim state As Integer = CInt(m.WParam.ToInt64() And &HFFFFL)
                If state = NativeMethods.WA_CLICKACTIVE Then
                    _passiveActivation = False
                ElseIf state = NativeMethods.WA_ACTIVE Then
                    OnSystemActivation()
                End If
            Case NativeMethods.WM_SYSCOMMAND
                ' A click on our taskbar button slides a docked note out or in instead of minimizing it
                If _settings IsNot Nothing AndAlso (m.WParam.ToInt32() And &HFFF0) = NativeMethods.SC_MINIMIZE AndAlso
                   ToggleSlideFromTaskbar(False) Then
                    Return
                End If
                ' Block Win+D / Show Desktop from minimizing the widget in Desktop layer mode
                If _settings IsNot Nothing AndAlso _settings.Layer = WindowLayer.Desktop AndAlso
    (m.WParam.ToInt32() And &HFFF0) = NativeMethods.SC_MINIMIZE Then
                    Return
                End If
            Case NativeMethods.WM_SIZE
                ' Some Windows versions minimize from the taskbar without WM_SYSCOMMAND: undo it and slide instead
                If _settings IsNot Nothing AndAlso m.WParam.ToInt32() = NativeMethods.SIZE_MINIMIZED AndAlso
                   Not _userMinimized AndAlso ToggleSlideFromTaskbar(True) Then
                    Exit Select
                End If
                ' Fallback if Windows forces a minimize without WM_SYSCOMMAND
                If _settings IsNot Nothing AndAlso _settings.Layer = WindowLayer.Desktop AndAlso
    m.WParam.ToInt32() = NativeMethods.SIZE_MINIMIZED Then
                    BeginInvoke(New Action(
    Sub()
        If WindowState = FormWindowState.Minimized Then
            WindowState = FormWindowState.Normal
        End If
        SendToDesktopBottom()
    End Sub))
                End If
            Case NativeMethods.WM_SETTINGCHANGE
                ' Re-fit docked windows when the Windows Taskbar resizes, moves, or auto-hides
                If m.WParam.ToInt32() = NativeMethods.SPI_SETWORKAREA AndAlso
    _settings IsNot Nothing AndAlso _settings.DockPosition <> DockPosition.Free Then
                    BeginInvoke(New Action(Sub() ApplyDock(_settings.DockPosition)))
                End If
            Case NativeMethods.WM_NCLBUTTONDBLCLK
                ' Prevent double-clicking the title bar from maximizing the widget
                Return
            Case NativeMethods.WM_NCHITTEST
                MyBase.WndProc(m)
                Dim ht As Integer = m.Result.ToInt32()
                ' Prevent resizing while partially off-screen in auto-hide mode
                If _autoHidden Then
                    If ht >= NativeMethods.HTLEFT AndAlso ht <= NativeMethods.HTBOTTOMRIGHT Then
                        m.Result = New IntPtr(NativeMethods.HTCLIENT)
                    End If
                    Return
                End If
                ' Lock anchored edges when docked so user can only resize from free inward edges
                If _settings IsNot Nothing AndAlso _settings.DockPosition <> DockPosition.Free Then
                    Dim pos As DockPosition = _settings.DockPosition
                    Dim lockLeft As Boolean = (pos = DockPosition.Left OrElse pos = DockPosition.TopLeft OrElse
    pos = DockPosition.BottomLeft OrElse pos = DockPosition.Top OrElse
    pos = DockPosition.Bottom)
                    Dim lockRight As Boolean = (pos = DockPosition.Right OrElse pos = DockPosition.TopRight OrElse
    pos = DockPosition.BottomRight OrElse pos = DockPosition.Top OrElse
    pos = DockPosition.Bottom)
                    Dim lockTop As Boolean = (pos = DockPosition.Top OrElse pos = DockPosition.TopLeft OrElse
    pos = DockPosition.TopRight OrElse pos = DockPosition.Left OrElse
    pos = DockPosition.Right)
                    Dim lockBottom As Boolean = (pos = DockPosition.Bottom OrElse pos = DockPosition.BottomLeft OrElse
    pos = DockPosition.BottomRight OrElse pos = DockPosition.Left OrElse
    pos = DockPosition.Right)
                    If lockLeft Then
                        If ht = NativeMethods.HTLEFT Then ht = NativeMethods.HTCLIENT
                        If ht = NativeMethods.HTTOPLEFT Then ht = NativeMethods.HTTOP
                        If ht = NativeMethods.HTBOTTOMLEFT Then ht = NativeMethods.HTBOTTOM
                    End If
                    If lockRight Then
                        If ht = NativeMethods.HTRIGHT Then ht = NativeMethods.HTCLIENT
                        If ht = NativeMethods.HTTOPRIGHT Then ht = NativeMethods.HTTOP
                        If ht = NativeMethods.HTBOTTOMRIGHT Then ht = NativeMethods.HTBOTTOM
                    End If
                    If lockTop Then
                        If ht = NativeMethods.HTTOP Then ht = NativeMethods.HTCLIENT
                        If ht = NativeMethods.HTTOPLEFT Then ht = NativeMethods.HTLEFT
                        If ht = NativeMethods.HTTOPRIGHT Then ht = NativeMethods.HTRIGHT
                    End If
                    If lockBottom Then
                        If ht = NativeMethods.HTBOTTOM Then ht = NativeMethods.HTCLIENT
                        If ht = NativeMethods.HTBOTTOMLEFT Then ht = NativeMethods.HTLEFT
                        If ht = NativeMethods.HTBOTTOMRIGHT Then ht = NativeMethods.HTRIGHT
                    End If
                    m.Result = New IntPtr(ht)
                End If
                Return
            Case NativeMethods.WM_ENTERSIZEMOVE
                If _autoHidden Then ShowFully()
                _inMoveSize = True
                _stack?.SetComposited(False)

            Case NativeMethods.WM_EXITSIZEMOVE
                _inMoveSize = False
                _stack?.SetComposited(True)
                OnMoveSizeEnded()
            Case NativeMethods.WM_MOVING
                If _settings.SnapToEdges AndAlso Not _autoHidden Then
                    SnapMovingRect(m)
                    m.Result = New IntPtr(1)
                    Return
                End If
            Case NativeMethods.WM_WINDOWPOSCHANGING
                If _settings IsNot Nothing AndAlso _settings.Layer = WindowLayer.TopMost AndAlso Not _modalOpen Then
                    ' Nobody else gets to push an "always on top" window below the others.
                    Dim wpt As WINDOWPOS = Marshal.PtrToStructure(Of WINDOWPOS)(m.LParam)
                    If (wpt.flags And CUInt(NativeMethods.SWP_NOZORDER)) = 0 AndAlso
                       (wpt.hwndInsertAfter = New IntPtr(-2) OrElse wpt.hwndInsertAfter = NativeMethods.HWND_BOTTOM) Then
                        wpt.hwndInsertAfter = New IntPtr(-1)
                        Marshal.StructureToPtr(wpt, m.LParam, False)
                    End If
                End If
                If _settings IsNot Nothing AndAlso _settings.Layer = WindowLayer.Desktop AndAlso
                    Not _fixingZOrder AndAlso Not _modalOpen AndAlso Not _peekRaised AndAlso Form.ActiveForm IsNot Me Then
                    Dim wp As WINDOWPOS = Marshal.PtrToStructure(Of WINDOWPOS)(m.LParam)
                    If (wp.flags And CUInt(NativeMethods.SWP_NOZORDER)) = 0 Then
                        wp.hwndInsertAfter = NativeMethods.HWND_BOTTOM
                        Marshal.StructureToPtr(wp, m.LParam, False)
                    End If
                End If

        End Select
        MyBase.WndProc(m)
    End Sub

    Private Sub SnapMovingRect(ByRef m As Message)
        Dim r As NativeRect = Marshal.PtrToStructure(Of NativeRect)(m.LParam)
        Dim w As Integer = r.Right - r.Left
        Dim h As Integer = r.Bottom - r.Top
        Dim wa As Rectangle = Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)).WorkingArea
        Dim d As Integer = Dpi.S(SnapDistance)
        If Math.Abs(r.Left - wa.Left) <= d Then
            r.Left = wa.Left
            r.Right = r.Left + w
        ElseIf Math.Abs(r.Right - wa.Right) <= d Then
            r.Right = wa.Right
            r.Left = r.Right - w
        End If
        If Math.Abs(r.Top - wa.Top) <= d Then
            r.Top = wa.Top
            r.Bottom = r.Top + h
        ElseIf Math.Abs(r.Bottom - wa.Bottom) <= d Then
            r.Bottom = wa.Bottom
            r.Top = r.Bottom - h
        End If
        Marshal.StructureToPtr(r, m.LParam, False)
    End Sub

    Private Sub OnMoveSizeEnded()
        _preSearchHeight = 0
        If _autoHidden OrElse WindowState <> FormWindowState.Normal Then Return
        Dim prevDock As DockPosition = _settings.DockPosition
        Dim pos As DockPosition = DetectDock(Bounds, WorkAreaOf(Bounds))
        _settings.DockPosition = pos
        ' Remember the "free" size so Left/Right/Top/Bottom docks can restore it later.
        Select Case pos
            Case DockPosition.Left, DockPosition.Right
                _restoreSize = New Size(Width, _restoreSize.Height)
            Case DockPosition.Top, DockPosition.Bottom
                _restoreSize = New Size(_restoreSize.Width, Height)
            Case Else
                If prevDock = DockPosition.Left OrElse prevDock = DockPosition.Right Then
                    _restoreSize = New Size(Width, _restoreSize.Height)
                ElseIf prevDock = DockPosition.Top OrElse prevDock = DockPosition.Bottom Then
                    _restoreSize = New Size(_restoreSize.Width, Height)
                Else
                    _restoreSize = Size
                End If
        End Select
        _shownBounds = Bounds
        UpdateSlideControls()
        SaveState()
    End Sub

    Protected Overrides Sub OnLocationChanged(e As EventArgs)
        MyBase.OnLocationChanged(e)
        ' Sync bounds if moved externally (e.g. Win+Shift+Arrow across monitors)
        If _settings IsNot Nothing AndAlso Visible AndAlso WindowState = FormWindowState.Normal AndAlso
       Not _inMoveSize AndAlso Not _autoHidden AndAlso Not _sliding Then
            _shownBounds = Bounds
            _settings.DockPosition = DetectDock(Bounds, WorkAreaOf(Bounds))
            UpdateSlideControls()
        End If
        UpdatePeekTab()
    End Sub

    ' =========================================================
    ' Keyboard
    ' =========================================================
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Control Or Keys.N
                AddNote()
                Return True
            Case Keys.Control Or Keys.F
                ToggleSearch()
                Return True
            Case Keys.F3
                If _searchOpen Then
                    GoToMatch(True)
                    Return True
                End If
            Case Keys.Shift Or Keys.F3
                If _searchOpen Then
                    GoToMatch(False)
                    Return True
                End If

            Case Keys.Escape
                If _searchOpen Then
                    CloseSearch()
                    Return True
                End If


        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    ' =========================================================
    ' Form events
    ' =========================================================
    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _settings.RememberPosition AndAlso
    _settings.DockPosition <> DockPosition.Free Then
            ApplyDock(_settings.DockPosition)
        End If
        _shownBounds = Bounds
        UpdateSlideControls()
        ApplyFilter()
        If _stack.Controls.Count = 0 Then
            AddNote()
        Else
            _activeCard = Cards()(0)
            ' A launch from the Windows startup entry must not grab keyboard focus.
            If Not _startupLaunch Then _activeCard.FocusEditor()
        End If
        If _settings.Layer = WindowLayer.Desktop Then
            BeginInvoke(New Action(AddressOf SendToDesktopBottom))
        End If
        BeginInvoke(New Action(Sub() _allowActivation = False))
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _settings.CloseToTray AndAlso Not _exiting AndAlso e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            HideToTray()
            Return
        End If
        MyBase.OnFormClosing(e)
        If Not e.Cancel Then
            _autoTimer.Stop()
            FlushAll()
            SaveIndex()
            If _autoHidden Then ShowFully()
            SaveState()
            _tray.Visible = False
        End If
    End Sub


    ' =========================================================
    ' Activation guard (fixes: note pops out when another app closes/minimises)
    ' =========================================================

    ''' <summary>
    ''' Called when we are activated by something other than a click on us
    ''' (WA_ACTIVE), which is what Windows does when it picks "the next window"
    ''' after another program is closed or minimised.
    ''' </summary>
    Private Sub OnSystemActivation()
        If _allowActivation OrElse _modalOpen OrElse _menuOpen Then Return
        If Not Visible OrElse WindowState <> FormWindowState.Normal Then Return
        ' The user clicked our taskbar button: that is deliberate. A note slid in to the edge slides out.
        If NativeMethods.IsTaskbarButtonAreaAt(Control.MousePosition) Then
            If (_autoHidden OrElse _manualHidden) AndAlso GetEdge() <> EdgeSide.None Then
                BeginInvoke(New Action(AddressOf ShowNote))
            End If
            Return
        End If
        If Control.MouseButtons <> MouseButtons.None Then Return
        ' Menus/dialogs of our own hand activation back to us a moment after they close.
        If (DateTime.UtcNow - _menuClosedAt).TotalMilliseconds < 600 OrElse
           (DateTime.UtcNow - _dockClosedAt).TotalMilliseconds < 600 Then Return
        If CursorOnTaskbar() Then Return

        BeginInvoke(New Action(AddressOf DeflectActivation))
    End Sub

    Private Sub DeflectActivation()
        If IsDisposed OrElse Not IsHandleCreated OrElse Not Visible Then Return
        If _allowActivation OrElse _modalOpen OrElse _menuOpen Then Return
        If Control.MouseButtons <> MouseButtons.None Then Return

        _passiveActivation = True
        ' Give activation to the window Windows would otherwise have chosen.
        NativeMethods.ActivateNextWindow(Handle)
        If _settings.Layer = WindowLayer.Desktop Then SendToDesktopBottom()
    End Sub

    ''' <summary>
    ''' Windows minimizes a window when its taskbar button is clicked while it is in front. For a
    ''' note docked to an edge that is never wanted: the hidden note used to drop to the taskbar and
    ''' bounce back as the thin strip. Instead the click slides the note out (or back in when shown).
    ''' Returns True when the click was handled here.
    ''' </summary>
    Private Function ToggleSlideFromTaskbar(alreadyMinimized As Boolean) As Boolean
        If _modalOpen OrElse Not NativeMethods.IsTaskbarButtonAreaAt(Control.MousePosition) Then Return False
        If GetEdge() = EdgeSide.None Then Return False
        Dim wasHidden As Boolean = _autoHidden OrElse _manualHidden
        BeginInvoke(New Action(
            Sub()
                If IsDisposed Then Return
                If alreadyMinimized AndAlso WindowState = FormWindowState.Minimized Then WindowState = FormWindowState.Normal
                If wasHidden Then
                    ShowNote()
                Else
                    SlideButtonClicked()
                End If
            End Sub))
        Return True
    End Function

    Private Shared Function CursorOnTaskbar() As Boolean
        Dim p As Point = Control.MousePosition
        Dim scr As Screen = Screen.FromPoint(p)
        Return scr.Bounds.Contains(p) AndAlso Not scr.WorkingArea.Contains(p)
    End Function

    ''' <summary>Runs a blocking prompt/dialog without the auto-hide or z-order logic interfering.</summary>
    Private Function RunModal(Of T)(show As Func(Of T)) As T
        Dim wasActive As Boolean = (Form.ActiveForm Is Me)
        Dim focusCtl As Control = ActiveControl
        _modalOpen = True
        Try
            If _autoHidden Then ShowFully()
            If _settings.Layer = WindowLayer.Desktop AndAlso IsHandleCreated Then
                NativeMethods.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                                       NativeMethods.SWP_NOMOVE Or NativeMethods.SWP_NOSIZE Or NativeMethods.SWP_NOACTIVATE)
            End If
            Return show()
        Finally
            _modalOpen = False
            _menuClosedAt = DateTime.UtcNow
            If wasActive Then
                ' Hand focus straight back to where the user was.
                _allowActivation = True
                Activate()
                If focusCtl IsNot Nothing AndAlso Not focusCtl.IsDisposed AndAlso focusCtl.CanFocus Then focusCtl.Focus()
                BeginInvoke(New Action(Sub() _allowActivation = False))
            ElseIf _settings.Layer = WindowLayer.Desktop Then
                SendToDesktopBottom()
            End If
        End Try
    End Function

    ' =========================================================
    ' Start with Windows / Reset / About
    ' =========================================================

    Private Sub ToggleStartup()
        Try
            StartupManager.SetEnabled(Not StartupManager.IsEnabled())
        Catch ex As Exception
            RunModal(Function() MessageBox.Show(Me, "Could not change the startup setting:" & vbLf & ex.Message,
                                                "DockedNotes", MessageBoxButtons.OK, MessageBoxIcon.Warning))
        End Try
    End Sub

    Private Sub ShowAbout()
        RunModal(Function()
                     Using dlg As New AboutForm(_theme)
                         dlg.StartPosition = FormStartPosition.Manual
                         Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
                         dlg.Location = New Point(wa.Left + (wa.Width - dlg.Width) \ 2,
                                                  wa.Top + (wa.Height - dlg.Height) \ 2)
                         Return dlg.ShowDialog(Me)
                     End Using
                 End Function)
    End Sub

    Private Sub ResetEverything()
        Dim ok As Boolean = RunModal(Function() ConfirmForm.Ask(Me, _theme,
        "Reset DockedNotes?" & vbLf & vbLf &
        "This permanently deletes ALL notes and ALL settings, removes the Start with Windows entry, " &
        "and returns the app to a fresh install. This cannot be undone.",
        "Reset", "Cancel", danger:=True))
        If Not ok Then Return

        _autoTimer.Stop()
        If _autoHidden Then ShowFully()
        DropPeek()                       ' end any "behind other windows" peek before moving the window
        If _searchOpen Then CloseSearch()
        _activeCard = Nothing

        ' 1. Remove every note (cards + their rtf files)
        For Each c As NoteCard In Cards()
            c.DeleteFile()
            _stack.Controls.Remove(c)
            c.Dispose()
        Next

        ' 2. Remove anything left on disk (orphaned rtf files, index, settings, legacy note)
        DeleteUserData()

        ' 3. Startup entry
        Try
            StartupManager.SetEnabled(False)
        Catch ex As Exception
            ' Registry may be locked down; nothing more we can do.
        End Try

        ' 4. Back to default settings (copied in place because _settings is read-only)
        Dim fresh As New AppSettings()
        For Each p As PropertyInfo In GetType(AppSettings).GetProperties()
            If p.CanRead AndAlso p.CanWrite AndAlso p.GetIndexParameters().Length = 0 Then
                p.SetValue(_settings, p.GetValue(fresh))
            End If
        Next
        _theme = AppTheme.Find(_settings.ThemeName)
        _restoreSize = New Size(Math.Max(MinimumSize.Width, fresh.RestoreWidth),
                            Math.Max(MinimumSize.Height, fresh.RestoreHeight))
        ClientSize = _restoreSize
        Dim wa As Rectangle = Screen.FromControl(Me).WorkingArea
        Location = New Point(wa.Left + (wa.Width - Width) \ 2, wa.Top + (wa.Height - Height) \ 2)
        _shownBounds = Bounds

        ApplyTheme()
        ApplySettings()

        ' 5. One fresh empty note, like a first run
        AddNote()
        SaveIndex()
        SaveState()
        _toolbar.Invalidate()
    End Sub

    Private Shared Sub DeleteUserData()
        Try
            If IO.Directory.Exists(AppPaths.NotesFolder) Then
                For Each f As String In IO.Directory.GetFiles(AppPaths.NotesFolder)
                    Try
                        IO.File.Delete(f)
                    Catch ex As Exception
                        ' Locked file: skip it.
                    End Try
                Next
            End If
        Catch ex As Exception
            ' Folder not accessible.
        End Try

        For Each f As String In New String() {AppPaths.IndexFile, AppPaths.IndexFile & ".tmp",
                                              AppPaths.SettingsFile, AppPaths.SettingsFile & ".tmp",
                                              AppPaths.LegacyNote}
            Try
                If IO.File.Exists(f) Then IO.File.Delete(f)
            Catch ex As Exception
                ' Skip.
            End Try
        Next

        ' Protection goes back to Off (protection.json is removed).
        NoteCrypto.Reset()

    End Sub

    ' =========================================================
    ' Protect notes (encryption on disk)
    ' =========================================================

    Private Sub SetProtection(target As NoteProtection)
        Dim current As NoteProtection = NoteCrypto.Mode
        If target = current Then Return

        ' Leaving the password lock needs the password, even though the notes are open.
        If current = NoteProtection.Password Then
            Dim allowed As Boolean = RunModal(Function() PasswordForm.Ask(Me, _theme,
                "Enter your password to turn off the password lock.",
                {"Password"}, "Continue", "Cancel",
                Function(v) If(NoteCrypto.CheckPassword(v(0)), Nothing, "That password isn't right.")))
            If Not allowed Then Return
        End If

        Dim info As ProtectionInfo = Nothing
        Dim newKey As Byte() = Nothing
        Select Case target
            Case NoteProtection.Off
                If Not RunModal(Function() ConfirmForm.Ask(Me, _theme,
                    "Stop protecting your notes?" & vbLf & vbLf &
                    "They will be stored unencrypted again, so anyone who can open your data folder can read them.",
                    "Turn off", "Cancel")) Then Return
                info = New ProtectionInfo() With {.Mode = NoteProtection.Off}

            Case NoteProtection.WindowsAccount
                If Not RunModal(Function() ConfirmForm.Ask(Me, _theme,
                    "Protect your notes with your Windows account?" & vbLf & vbLf &
                    "Notes are encrypted on disk and open by themselves while you're signed in. Anyone who copies " &
                    "the data folder, or signs in as someone else, sees only scrambled data." & vbLf & vbLf &
                    "A backup copy of the folder only opens under this Windows account on this PC. Before you " &
                    "reinstall Windows or move to a new PC, turn protection off or switch to a password.",
                    "Protect", "Cancel")) Then Return
                info = New ProtectionInfo() With {.Mode = NoteProtection.WindowsAccount}

            Case NoteProtection.Password
                Dim chosen As Boolean = RunModal(Function() PasswordForm.Ask(Me, _theme,
                    "Choose a password for your notes." & vbLf & vbLf &
                    "DockedNotes asks for it every time it starts. If you forget it, your notes can't be " &
                    "recovered. Nobody can reset it, not even DockedNotes.",
                    {"New password", "Type it again"}, "Lock notes", "Cancel",
                    Function(v)
                        If v(0).Length < 4 Then Return "Use at least 4 characters."
                        If v(0) <> v(1) Then Return "The two passwords don't match."
                        info = NoteCrypto.CreatePasswordInfo(v(0), newKey)
                        Return Nothing
                    End Function))
                If Not chosen Then Return
        End Select

        ' Everything on disk first, then convert.
        FlushAll()
        SaveIndex()
        Dim unreadable As List(Of String) = NoteCrypto.FindUnreadable()
        If unreadable.Count > 0 AndAlso Not RunModal(Function() ConfirmForm.Ask(Me, _theme,
            unreadable.Count.ToString() & " file(s) in your notes folder can't be decrypted right now, so they " &
            "can't be converted. They will be left exactly as they are." & vbLf & vbLf & "Continue anyway?",
            "Continue", "Cancel", danger:=True)) Then Return

        Dim message As String = Nothing
        Cursor = Cursors.WaitCursor
        Try
            NoteCrypto.Switch(target, info, newKey, unreadable, message)
        Finally
            Cursor = Cursors.Default
        End Try
        If Not String.IsNullOrEmpty(message) Then
            RunModal(Function() MessageBox.Show(Me, message, "DockedNotes", MessageBoxButtons.OK, MessageBoxIcon.Information))
        End If
    End Sub

    Private Sub ChangeProtectionPassword()
        Dim changed As Boolean = RunModal(Function() PasswordForm.Ask(Me, _theme,
            "Change your notes password." & vbLf & vbLf &
            "If you forget the new one, your notes can't be recovered.",
            {"Current password", "New password", "Type it again"}, "Change", "Cancel",
            Function(v)
                If v(1).Length < 4 Then Return "Use at least 4 characters for the new password."
                If v(1) <> v(2) Then Return "The new passwords don't match."
                Return NoteCrypto.ChangePassword(v(0), v(1))
            End Function))
        If changed Then
            RunModal(Function() MessageBox.Show(Me, "Your password was changed.", "DockedNotes",
                                                MessageBoxButtons.OK, MessageBoxIcon.Information))
        End If
    End Sub


    ' =========================================================
    ' Manual slide-out button
    ' =========================================================

    Private Sub SlideButtonClicked()
        If WindowState <> FormWindowState.Normal Then Return
        If GetEdge() = EdgeSide.None Then SnapToNearestEdge()
        If GetEdge() = EdgeSide.None Then Return

        If _settings.ManualSlide OrElse Not _settings.AutoHide Then
            _manualHidden = True
        Else
            _forceHide = True
            _leaveTicks = 100
        End If

        ' Let go of keyboard focus so the note does not hold itself open.
        _passiveActivation = True
        NativeMethods.ActivateNextWindow(Handle)
    End Sub

    Private Sub SnapToNearestEdge()
        Dim wa As Rectangle = WorkAreaOf(Bounds)
        Dim b As Rectangle = Bounds
        If b.Left + b.Width \ 2 < wa.Left + wa.Width \ 2 Then
            b.X = wa.Left
        Else
            b.X = wa.Right - b.Width
        End If
        Bounds = b
        _shownBounds = b
        _settings.DockPosition = DetectDock(b, wa)
        UpdateSlideControls()
        SaveState()
    End Sub

    ''' <summary>Points the title-bar arrow at the edge the note will slide into.</summary>
    Private Sub UpdateSlideGlyph()
        If _slideButton Is Nothing Then Return
        Dim edge As EdgeSide = GetEdge()
        Dim g As GlyphKind
        Select Case edge
            Case EdgeSide.Left : g = GlyphKind.ChevronLeft
            Case EdgeSide.Top : g = GlyphKind.ChevronUp
            Case EdgeSide.Bottom : g = GlyphKind.ChevronDown
            Case EdgeSide.Right : g = GlyphKind.ChevronRight
            Case Else
                Dim wa As Rectangle = WorkAreaOf(If(_shownBounds.IsEmpty, Bounds, _shownBounds))
                g = If(Left + Width \ 2 < wa.Left + wa.Width \ 2, GlyphKind.ChevronLeft, GlyphKind.ChevronRight)
        End Select
        If _slideButton.Glyph <> g Then
            _slideButton.Glyph = g
            InvalidateCaption()
        End If
    End Sub

    Private Sub UpdateSlideControls()
        UpdateSlideGlyph()
        UpdateEdgeGrip()
    End Sub

    ' =========================================================
    ' Sign-in / unlock / resume: never treat these as "mouse over the strip"
    ' =========================================================

    Private Sub OnSessionChanged(sender As Object, e As SessionSwitchEventArgs)
        _ignoreMouseUntil = DateTime.UtcNow.AddSeconds(4)
    End Sub

    Private Sub OnPowerChanged(sender As Object, e As PowerModeChangedEventArgs)
        If e.Mode = PowerModes.Resume Then _ignoreMouseUntil = DateTime.UtcNow.AddSeconds(4)
    End Sub

    ' =========================================================
    ' Prompts and viewers (all routed through RunModal)
    ' =========================================================

    Private Function ConfirmPrompt(message As String) As Boolean
        Return RunModal(Function() ConfirmForm.Ask(Me, _theme, message))
    End Function

    ''' <summary>Yes = add to the shown date, No = switch to today, Cancel = do nothing.</summary>
    Private Function AskAddDate(shown As Date) As DialogResult
        Return RunModal(
            Function() As DialogResult
                Using dlg As New Form() With {
                    .Text = "Add note",
                    .FormBorderStyle = FormBorderStyle.FixedDialog,
                    .StartPosition = FormStartPosition.CenterParent,
                    .MaximizeBox = False,
                    .MinimizeBox = False,
                    .ShowInTaskbar = False,
                    .TopMost = True,
                    .BackColor = Color.White,
                    .Font = New Font("Segoe UI", 9.0F)}

                    Dim pad As Integer = Dpi.S(16)
                    Dim lbl As New Label() With {
                        .AutoSize = False,
                        .Location = New Point(pad, pad),
                        .Size = New Size(Dpi.S(380), Dpi.S(62)),
                        .Text = "You are viewing " & shown.ToString("dddd, d MMMM yyyy") & "." & vbLf & vbLf &
                                "Add the new note to that date, or switch to today?"}

                    Dim bAdd As New Button() With {
                        .Text = "Add to " & shown.ToString("d MMM"), .DialogResult = DialogResult.Yes,
                        .Size = New Size(Dpi.S(124), Dpi.S(30))}
                    Dim bToday As New Button() With {
                        .Text = "Switch to today", .DialogResult = DialogResult.No,
                        .Size = New Size(Dpi.S(124), Dpi.S(30))}
                    Dim bCancel As New Button() With {
                        .Text = "Cancel", .DialogResult = DialogResult.Cancel,
                        .Size = New Size(Dpi.S(84), Dpi.S(30))}

                    dlg.ClientSize = New Size(lbl.Right + pad, lbl.Bottom + Dpi.S(14) + bAdd.Height + pad)
                    Dim y As Integer = lbl.Bottom + Dpi.S(14)
                    bCancel.Location = New Point(dlg.ClientSize.Width - pad - bCancel.Width, y)
                    bToday.Location = New Point(bCancel.Left - Dpi.S(8) - bToday.Width, y)
                    bAdd.Location = New Point(bToday.Left - Dpi.S(8) - bAdd.Width, y)

                    dlg.AcceptButton = bAdd
                    dlg.CancelButton = bCancel
                    dlg.Controls.AddRange(New Control() {lbl, bAdd, bToday, bCancel})
                    Return dlg.ShowDialog(Me)
                End Using
            End Function)
    End Function


    Private Sub ShowImage(img As Image, backingStream As IO.MemoryStream, title As String, filePath As String, label As String)
        Dim savedScroll As New Point(-_stack.AutoScrollPosition.X, -_stack.AutoScrollPosition.Y)

        RunModal(Function()
                     Using dlg As New ImageViewerForm(_theme, img, backingStream, title, filePath, label)
                         AddHandler dlg.SaveRequested, AddressOf SaveImageAs
                         Return dlg.ShowDialog(Me)
                     End Using
                 End Function)
        _stack.AutoScrollPosition = savedScroll
    End Sub

    Private Shared Function SanitizeFileName(raw As String) As String
        If String.IsNullOrWhiteSpace(raw) Then Return "image"

        Dim invalid As Char() = Path.GetInvalidFileNameChars()
        Dim sb As New System.Text.StringBuilder(raw.Length)
        For Each ch As Char In raw.Trim()
            If Array.IndexOf(invalid, ch) >= 0 OrElse Char.IsControl(ch) Then
                sb.Append("_"c)
            Else
                sb.Append(ch)
            End If
        Next

        Dim cleaned As String = sb.ToString().Trim().TrimEnd("."c, " "c)
        If cleaned.Length = 0 Then Return "image"

        Dim upper As String = cleaned.ToUpperInvariant()
        Dim reserved As String() = {"CON", "PRN", "AUX", "NUL",
                                    "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                                    "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"}
        If Array.IndexOf(reserved, upper) >= 0 Then
            cleaned &= "_img"
        End If

        If cleaned.Length > 60 Then cleaned = cleaned.Substring(0, 60).TrimEnd("."c, " "c)
        Return If(cleaned.Length = 0, "image", cleaned)
    End Function

    ' [MODIFIED] Uses the sanitized label as the default filename in SaveFileDialog
    Private Sub SaveImageAs(sourcePath As String, fallbackImg As Image, Optional label As String = Nothing)
        Dim ext As String = If(Not String.IsNullOrEmpty(sourcePath), Path.GetExtension(sourcePath).ToLowerInvariant(), ".png")
        If String.IsNullOrEmpty(ext) Then ext = ".png"
        Dim baseName As String = SanitizeFileName(label)

        Dim destPath As String = RunModal(
            Function() As String
                Using sfd As New SaveFileDialog()
                    sfd.Title = "Save image as"
                    sfd.DefaultExt = ext.TrimStart("."c)
                    sfd.FileName = baseName & ext
                    ' WebP is offered only for WebP images: those are copied as they are, while
                    ' the other formats are written by GDI+, which cannot write WebP.
                    sfd.Filter = "PNG Image|*.png|JPEG Image|*.jpg;*.jpeg|GIF Image|*.gif|Bitmap Image|*.bmp|" &
                                 If(ext = ".webp", "WebP Image|*.webp|", "") & "All files|*.*"
                    Select Case ext
                        Case ".jpg", ".jpeg" : sfd.FilterIndex = 2
                        Case ".gif" : sfd.FilterIndex = 3
                        Case ".bmp" : sfd.FilterIndex = 4
                        Case ".webp" : sfd.FilterIndex = 5
                        Case Else : sfd.FilterIndex = 1
                    End Select
                    If sfd.ShowDialog(Me) = DialogResult.OK Then Return sfd.FileName
                    Return Nothing
                End Using
            End Function)

        If String.IsNullOrEmpty(destPath) Then Return

        Try
            If Not String.IsNullOrEmpty(sourcePath) AndAlso File.Exists(sourcePath) AndAlso
               String.Equals(Path.GetExtension(sourcePath), Path.GetExtension(destPath), StringComparison.OrdinalIgnoreCase) Then
                File.WriteAllBytes(destPath, NoteCrypto.ReadAllBytes(sourcePath))   ' saved copy is a normal image
            ElseIf fallbackImg IsNot Nothing Then
                Dim fmt As Imaging.ImageFormat = Imaging.ImageFormat.Png
                Select Case Path.GetExtension(destPath).ToLowerInvariant()
                    Case ".jpg", ".jpeg" : fmt = Imaging.ImageFormat.Jpeg
                    Case ".gif" : fmt = Imaging.ImageFormat.Gif
                    Case ".bmp" : fmt = Imaging.ImageFormat.Bmp
                End Select
                fallbackImg.Save(destPath, fmt)
            End If
        Catch ex As Exception
            RunModal(Function() MessageBox.Show(Me, "Could not save the image:" & vbLf & ex.Message,
                                                "DockedNotes", MessageBoxButtons.OK, MessageBoxIcon.Warning))
        End Try
    End Sub

    Private Sub PickImages(card As NoteCard, at As InsertPoint)
        Dim files As String() = RunModal(
            Function()
                Using ofd As New OpenFileDialog()
                    ofd.Title = "Add image"
                    ofd.Multiselect = True
                    ofd.Filter = "Images|" & ImageCodec.DialogPattern & "|All files|*.*"
                    If ofd.ShowDialog(Me) = DialogResult.OK Then Return ofd.FileNames
                    Return New String() {}
                End Using
            End Function)
        For Each f As String In files
            If card.AddImageFromFile(f, at) Then at = at.Advance()
        Next
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            RemoveHandler SystemEvents.DisplaySettingsChanged, AddressOf OnDisplayChanged
            RemoveHandler SystemEvents.SessionSwitch, AddressOf OnSessionChanged
            RemoveHandler SystemEvents.PowerModeChanged, AddressOf OnPowerChanged
            If _tray IsNot Nothing Then
                _tray.Visible = False
                _tray.Dispose()
            End If

            _peekTab?.Dispose()

            If _autoTimer IsNot Nothing Then _autoTimer.Dispose()
            If _indexTimer IsNot Nothing Then _indexTimer.Dispose()
            If _toolbarFont IsNot Nothing Then _toolbarFont.Dispose()
            If _searchTimer IsNot Nothing Then _searchTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
