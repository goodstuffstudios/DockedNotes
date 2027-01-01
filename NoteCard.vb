Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

' =============================================================
' Custom-painted note header: accent bar, gradient, title, preview when collapsed,
' plus "add block" and "note options" buttons.
' =============================================================
Friend Class NoteHeader
    Inherits Control

    Public Event PasteRequested As EventHandler

    Public Event ToggleRequested As EventHandler
    Public Event CloseRequested As EventHandler
    Public Event AccentClicked As EventHandler
    Public Event AddClicked As EventHandler
    Public Event OptionsClicked As EventHandler
    Public Event RenameCommitted As Action(Of String)
    Public Event PriorityToggled As EventHandler

    Private ReadOnly _chevron As IconButton
    Private ReadOnly _add As IconButton
    Private ReadOnly _gear As IconButton
    Private ReadOnly _close As IconButton
    Private ReadOnly _star As StarButton
    Private ReadOnly _titleFont As Font
    Private ReadOnly _previewFont As Font
    Private _renameBox As TextBox

    Private _title As String = ""
    Private _preview As String = ""
    Private _accent As Color = Color.Goldenrod
    Private _ink As Color = Color.FromArgb(75, 65, 45)
    Private _muted As Color = Color.Gray
    Private _collapsed As Boolean
    Private _group As String = ""

    Public Event PersistentToggled As EventHandler
    Private ReadOnly _pin As IconButton


    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, True)

        Height = Dpi.S(38)
        Cursor = Cursors.Hand
        _titleFont = New Font("Segoe UI", 9.5F, FontStyle.Bold)
        _previewFont = New Font("Segoe UI", 9.0F)

        Dim side As Size = New Size(Dpi.S(26), Dpi.S(26))
        _chevron = New IconButton() With {.Glyph = GlyphKind.ChevronDown, .Tip = "Collapse / expand", .Size = side}
        _add = New IconButton() With {.Glyph = GlyphKind.Add, .Tip = "Add text or image block", .Size = side}
        _gear = New IconButton() With {.Glyph = GlyphKind.Gear, .Tip = "Note options", .Size = side}
        _close = New IconButton() With {.Glyph = GlyphKind.Close, .Tip = "Delete note", .Size = side}

        _pin = New IconButton() With {.Glyph = GlyphKind.Pin, .Tip = "Keep visible on all dates", .Size = side}
        AddHandler _pin.Click, Sub(s, e) RaiseEvent PersistentToggled(Me, EventArgs.Empty)
        Controls.Add(_pin)

        AddHandler _chevron.Click, Sub(s, e) RaiseEvent ToggleRequested(Me, EventArgs.Empty)
        ' A quick second press arrives as a double click, not a click: it must still toggle.
        AddHandler _chevron.DoubleClick, Sub(s, e) RaiseEvent ToggleRequested(Me, EventArgs.Empty)
        AddHandler _add.Click, Sub(s, e) RaiseEvent AddClicked(Me, EventArgs.Empty)
        AddHandler _gear.Click, Sub(s, e) RaiseEvent OptionsClicked(Me, EventArgs.Empty)
        AddHandler _close.Click, Sub(s, e) RaiseEvent CloseRequested(Me, EventArgs.Empty)
        _star = New StarButton() With {.Size = side}
        AddHandler _star.Toggled, Sub(s, e) RaiseEvent PriorityToggled(Me, EventArgs.Empty)
        Controls.Add(_chevron)
        Controls.Add(_star)
        Controls.Add(_add)
        Controls.Add(_gear)
        Controls.Add(_close)
        LayoutButtons()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If _renameBox Is Nothing OrElse Not _renameBox.Visible Then Focus()
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If (e.Control AndAlso e.KeyCode = Keys.V) OrElse (e.Shift AndAlso e.KeyCode = Keys.Insert) Then
            RaiseEvent PasteRequested(Me, EventArgs.Empty)
            e.Handled = True
            e.SuppressKeyPress = True
            Return
        End If
        MyBase.OnKeyDown(e)
    End Sub

    Public ReadOnly Property AddButton As IconButton
        Get
            Return _add
        End Get
    End Property

    Public ReadOnly Property OptionsButton As IconButton
        Get
            Return _gear
        End Get
    End Property

    Public Property AddEnabled As Boolean
        Get
            Return _add.Enabled
        End Get
        Set(value As Boolean)
            _add.Enabled = value
            _add.Visible = value AndAlso Width >= Dpi.S(190)
            Invalidate()
        End Set
    End Property

    Public Property Title As String
        Get
            Return _title
        End Get
        Set(value As String)
            _title = value
            Invalidate()
        End Set
    End Property

    Public Property Preview As String
        Get
            Return _preview
        End Get
        Set(value As String)
            If _preview = value Then Return
            _preview = value
            If _collapsed Then Invalidate()
        End Set
    End Property

    Public Property Accent As Color
        Get
            Return _accent
        End Get
        Set(value As Color)
            _accent = value
            If _pin IsNot Nothing Then
                _pin.ActiveBackColor = Color.FromArgb(75, _accent)
            End If
            Invalidate()
        End Set
    End Property


    Public Property Collapsed As Boolean
        Get
            Return _collapsed
        End Get
        Set(value As Boolean)
            _collapsed = value
            _chevron.Glyph = If(value, GlyphKind.ChevronRight, GlyphKind.ChevronDown)
            Invalidate()
        End Set
    End Property

    Public Property Priority As Boolean
        Get
            Return _star.Checked
        End Get
        Set(value As Boolean)
            _star.Checked = value
        End Set
    End Property

    ' Group name shown as a small tag at the right end of the title area.
    Public Property GroupName As String
        Get
            Return _group
        End Get
        Set(value As String)
            value = If(value, "")
            If _group = value Then Return
            _group = value
            Invalidate()
        End Set
    End Property

    Public Property Persistent As Boolean
        Get
            Return _pin.Active
        End Get
        Set(value As Boolean)
            _pin.Active = value
        End Set
    End Property

    Public Sub ApplyColors(ink As Color, muted As Color, hover As Color)
        _ink = ink
        _muted = muted
        For Each b As IconButton In New IconButton() {_chevron, _pin, _add, _gear, _close}
            b.GlyphColor = ink
            b.HoverBackColor = hover
        Next
        _pin.ActiveBackColor = Color.FromArgb(75, _accent)
        _star.InkColor = ink
        Invalidate()
    End Sub

    Private ReadOnly Property AccentWidth As Integer
        Get
            Return Dpi.S(5)
        End Get
    End Property

    Private Sub LayoutButtons()
        If _chevron Is Nothing OrElse _add Is Nothing OrElse _gear Is Nothing OrElse _close Is Nothing OrElse _star Is Nothing OrElse _pin Is Nothing Then Return
        Dim side As Integer = _chevron.Width
        Dim y As Integer = (Height - side) \ 2
        Dim gap As Integer = Dpi.S(2)
        _chevron.Location = New Point(AccentWidth + Dpi.S(6), y)
        _star.Location = New Point(_chevron.Right + Dpi.S(1), y)
        _pin.Location = New Point(_star.Right + Dpi.S(1), y)
        _close.Location = New Point(Width - side - Dpi.S(6), y)
        _gear.Visible = Width >= Dpi.S(150)
        _gear.Location = New Point(_close.Left - side - gap, y)
        _add.Visible = _add.Enabled AndAlso Width >= Dpi.S(190)
        _add.Location = New Point(_gear.Left - side - gap, y)
    End Sub

    Private Function TitleRect() As Rectangle
        Dim left As Integer = _pin.Right + Dpi.S(4)
        Dim rightmost As IconButton = If(_add.Visible, _add, If(_gear.Visible, _gear, _close))
        Dim right As Integer = rightmost.Left - Dpi.S(6)
        Return New Rectangle(left, 0, Math.Max(0, right - left), Height)
    End Function


    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        LayoutButtons()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        If Width <= 0 OrElse Height <= 0 Then Return

        Using br As New LinearGradientBrush(ClientRectangle, Gfx.Blend(Color.White, _accent, 0.22F),
                                            Color.White, LinearGradientMode.Horizontal)
            g.FillRectangle(br, ClientRectangle)
        End Using

        Using ab As New SolidBrush(_accent)
            g.FillRectangle(ab, 0, 0, AccentWidth, Height)
        End Using

        If Not _collapsed Then
            Using p As New Pen(Gfx.Blend(Color.White, _accent, 0.35F))
                g.DrawLine(p, 0, Height - 1, Width, Height - 1)
            End Using
        End If

        Dim rc As Rectangle = TitleRect()
        If rc.Width <= 8 Then Return
        If _renameBox IsNot Nothing AndAlso _renameBox.Visible Then Return

        Dim flags As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
                                       TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or
                                       TextFormatFlags.SingleLine
        If _group.Length > 0 Then
            Dim gs As Size = TextRenderer.MeasureText(g, _group, _previewFont,
                New Size(Integer.MaxValue, Height), TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
            Dim chipW As Integer = Math.Min(gs.Width + Dpi.S(14), Math.Max(0, rc.Width \ 2))
            If chipW > Dpi.S(30) Then
                Dim chipH As Integer = Dpi.S(18)
                Dim chip As New RectangleF(rc.Right - chipW, (Height - chipH) / 2.0F, chipW, chipH)
                Using path As GraphicsPath = Gfx.RoundedRect(chip, chipH / 2.0F)
                    Using br As New SolidBrush(Color.FromArgb(70, _accent))
                        g.FillPath(br, path)
                    End Using
                End Using
                TextRenderer.DrawText(g, _group, _previewFont, Rectangle.Round(chip), _ink,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                      TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
                rc.Width -= chipW + Dpi.S(6)
            End If
        End If
        TextRenderer.DrawText(g, _title, _titleFont, rc, _ink, flags)

        If _collapsed AndAlso _preview.Length > 0 Then
            Dim tw As Integer = TextRenderer.MeasureText(g, _title, _titleFont,
                New Size(Integer.MaxValue, Height), TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width
            Dim px As Integer = rc.Left + tw + Dpi.S(10)
            If px < rc.Right - Dpi.S(30) Then
                TextRenderer.DrawText(g, _preview, _previewFont,
                                      New Rectangle(px, 0, rc.Right - px, Height), _muted, flags)
            End If
        End If
    End Sub

    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        MyBase.OnMouseDoubleClick(e)
        If e.Button = MouseButtons.Left AndAlso e.X > AccentWidth + Dpi.S(4) Then
            RaiseEvent ToggleRequested(Me, EventArgs.Empty)
        End If
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left AndAlso e.X <= AccentWidth + Dpi.S(4) Then
            RaiseEvent AccentClicked(Me, EventArgs.Empty)
        End If
    End Sub

    Public Sub BeginRename()
        If _renameBox Is Nothing Then
            _renameBox = New TextBox() With {.BorderStyle = BorderStyle.None, .Font = _titleFont,
                                             .BackColor = Color.White, .Visible = False}
            AddHandler _renameBox.KeyDown,
                Sub(s, e)
                    If e.KeyCode = Keys.Enter Then
                        e.SuppressKeyPress = True
                        CommitRename(True)
                    ElseIf e.KeyCode = Keys.Escape Then
                        e.SuppressKeyPress = True
                        CommitRename(False)
                    End If
                End Sub
            AddHandler _renameBox.LostFocus, Sub(s, e) CommitRename(True)
            Controls.Add(_renameBox)
        End If

        Dim rc As Rectangle = TitleRect()
        _renameBox.Text = _title
        _renameBox.SetBounds(rc.Left, (Height - _renameBox.Height) \ 2, rc.Width, _renameBox.Height)
        _renameBox.Visible = True
        _renameBox.BringToFront()
        _renameBox.Focus()
        _renameBox.SelectAll()
        Invalidate()
    End Sub

    Private Sub CommitRename(save As Boolean)
        If _renameBox Is Nothing OrElse Not _renameBox.Visible Then Return
        _renameBox.Visible = False
        Dim t As String = _renameBox.Text.Trim()
        If save AndAlso t.Length > 0 AndAlso t <> _title Then
            _title = t
            RaiseEvent RenameCommitted(t)
        End If
        Invalidate()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _titleFont.Dispose()
            _previewFont.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class

' =============================================================
' A note: header + rows of blocks (rich text / images) + created-date footer.
' Inherits PanelEX so the border can never be covered by its children.
'
' Performance notes:
'  - A collapsed note does NOT create its blocks (native RichEdit controls) until it is first
'    expanded or needed. Its header preview comes from NoteMeta.Preview.
'  - While a column splitter is being dragged the card keeps its height; the stack is re-flowed
'    once when the drag ends.
' =============================================================
Friend Class NoteCard
    Inherits PanelEX

    Public Event Activated As EventHandler
    Public Event DeleteRequested As EventHandler
    Public Event MetaChanged As Action(Of NoteCard)
    Public Event MoveRequested As Action(Of NoteCard, Integer)
    Public Event PickImagesRequested As Action(Of NoteCard, InsertPoint)

    ' Priority star or group changed (the main window re-applies its arrange / filter state).
    Public Event OrganizationChanged As Action(Of NoteCard)

    ''' <summary>Set by the owner so prompts run through its dialog guard.</summary>
    Public Property Confirm As Func(Of String, Boolean)

    ' Names of all groups in use (for the Group menu) and a "type a name" prompt (title, prompt, initial text).
    Public Property GroupProvider As Func(Of IEnumerable(Of String))
    Public Property AskText As Func(Of String, String, String, String)

    Private Shared ReadOnly BackNames As String() = {"White", "Cream", "Mint", "Sky", "Rose", "Lavender", "Gray"}
    Private Shared ReadOnly BackColors As Color() = {
        Color.White, Color.FromArgb(255, 250, 228), Color.FromArgb(232, 248, 240),
        Color.FromArgb(232, 243, 255), Color.FromArgb(255, 238, 244), Color.FromArgb(243, 238, 252),
        Color.FromArgb(240, 240, 240)}
    Private Shared ReadOnly SizeNames As String() = {"Small", "Normal", "Large", "Extra large"}
    Private Shared ReadOnly SizeValues As Single() = {9.0F, 10.0F, 12.0F, 14.0F}
    Private ReadOnly _meta As NoteMeta
    Private ReadOnly _header As NoteHeader
    Private ReadOnly _body As Panel
    Private ReadOnly _list As BlockList
    Private ReadOnly _footer As Label
    Private ReadOnly _saveTimer As Timer

    Private _optMenu As ContextMenuStrip
    Private _addMenu As ContextMenuStrip
    Private _collapseItem As ToolStripMenuItem
    Private _colorItem As ToolStripMenuItem
    Private _backItem As ToolStripMenuItem
    Private _sizeItem As ToolStripMenuItem
    Private _dateItem As ToolStripMenuItem
    Private _lockItem As ToolStripMenuItem
    Private _priorityItem As ToolStripMenuItem

    Private _persistentItem As ToolStripMenuItem

    Private _groupItem As ToolStripMenuItem

    Private _theme As AppTheme
    Private _activeEditor As NoteEditor
    Private _updating As Boolean
    Private _loaded As Boolean           ' blocks have been created
    Private _freezeHeight As Boolean     ' a splitter drag is in progress
    Private _heightDirty As Boolean      ' the list changed height while the card height was being set
    Private _matchCount As Integer       ' search matches currently marked in this note

    Public Event TransferDateRequested As Action(Of NoteCard)

    Public Event ViewImageRequested As Action(Of Image, IO.MemoryStream, String, String, String)
    Public Event SaveImageRequested As Action(Of String, Image, String)

    Public Event SearchRequested As Action(Of String)



    ' =========================================================
    ' Construction
    ' =========================================================

    Public Sub New(meta As NoteMeta, theme As AppTheme)
        _meta = meta
        _theme = theme
        EnsureBlocks()

        BackColor = Color.White
        Margin = New Padding(0, 0, 0, Dpi.S(8))

        _header = New NoteHeader() With {.Dock = DockStyle.Top, .Title = meta.Title, .Collapsed = meta.Collapsed}
        _header.Accent = NotePalette.ColorFor(meta.ColorIndex)
        _header.Priority = meta.Priority
        _header.GroupName = meta.GroupName

        _header.Persistent = meta.Persistent

        _list = New BlockList() With {.Dock = DockStyle.Top, .Height = Dpi.S(30)}
        _footer = New FooterLabel() With {
            .Dock = DockStyle.Bottom, .Height = Dpi.S(20), .AutoSize = False,
            .Font = New Font("Segoe UI", 8.0F), .TextAlign = ContentAlignment.MiddleLeft,
            .Padding = New Padding(Dpi.S(14), 0, 0, 0)}
        _body = New BufferedPanel() With {
            .Dock = DockStyle.Fill, .Visible = Not meta.Collapsed,
            .Padding = New Padding(Dpi.S(8), Dpi.S(8), Dpi.S(8), Dpi.S(4))}
        _body.Controls.Add(_list)
        _body.Controls.Add(_footer)

        ' The docked header is added last so it is laid out first.
        Controls.Add(_body)
        Controls.Add(_header)

        _saveTimer = New Timer() With {.Interval = 700}
        AddHandler _saveTimer.Tick, AddressOf SaveTimer_Tick

        AddHandler _header.PasteRequested, Sub(s, e) PasteFromClipboard(InsertPoint.AtEnd)

        BuildMenus()
        WireEvents()

        ' Collapsed notes that already know their preview stay light: no editors are created.
        If Not meta.Collapsed OrElse String.IsNullOrEmpty(meta.Preview) Then
            EnsureLoaded()
            If meta.Collapsed Then RefreshPreview()
        End If

        ApplyBack()
        ApplyTextSize()
        ApplyLocked()
        ApplyFooter()
        ApplyTheme(theme)
        _header.Preview = _meta.Preview
        UpdateHeight()
    End Sub

    Private Sub EnsureBlocks()
        If _meta.Blocks Is Nothing Then _meta.Blocks = New List(Of BlockMeta)()
        ' Notes from earlier versions keep their text in one rtf named after the note id.
        If _meta.Blocks.Count = 0 Then
            _meta.Blocks.Add(New BlockMeta() With {.Kind = BlockKind.Text, .FileName = _meta.Id & ".rtf"})
        End If
        If _meta.TextSize < 6.0F OrElse _meta.TextSize > 40.0F Then _meta.TextSize = 10.0F
        If _meta.Preview Is Nothing Then _meta.Preview = ""
    End Sub

    ''' <summary>Creates the blocks (editors / pictures) the first time they are needed.</summary>
    Private Sub EnsureLoaded()
        If _loaded Then Return
        _loaded = True
        LoadBlocks()
        ApplyBack()
        ApplyLocked()
        ApplyTheme(_theme)
    End Sub

    Private Sub LoadBlocks()
        _list.LoadHosts(_meta.Blocks.Select(Function(bm) CreateHost(bm)).ToList())
        ' Loading may have repaired row ids / weights; keep the model in step with the list.
        _meta.Blocks = _list.Hosts.Select(Function(h) h.Meta).ToList()
    End Sub

    Private Sub WireEvents()
        AddHandler _list.LayoutChanged, Sub(s, e) UpdateHeight()
        AddHandler _list.OrderChanged, Sub(s, e) BlocksChanged()
        AddHandler _list.ContentDropped, AddressOf List_ContentDropped
        ' Drops on the padding around the blocks or on the footer count as drops on the list.
        _list.AcceptDropsOn(_body)
        _list.AcceptDropsOn(_footer)
        AddHandler _list.InteractionStarted, Sub(s, e) _freezeHeight = True
        AddHandler _list.InteractionEnded,
            Sub(s, e)
                _freezeHeight = False
                UpdateHeight()
                If Parent IsNot Nothing Then Parent.Invalidate(True)   ' one clean repaint after the drag
            End Sub
        AddHandler _header.ToggleRequested, Sub(s, e) ToggleCollapse()
        AddHandler _header.CloseRequested, Sub(s, e) RaiseEvent DeleteRequested(Me, EventArgs.Empty)
        AddHandler _header.AccentClicked, Sub(s, e) _colorItem.DropDown.Show(Control.MousePosition)
        AddHandler _header.AddClicked, Sub(s, e) _addMenu.Show(_header.AddButton, New Point(0, _header.AddButton.Height))
        AddHandler _header.OptionsClicked, Sub(s, e) _optMenu.Show(_header.OptionsButton, New Point(0, _header.OptionsButton.Height))
        AddHandler _header.RenameCommitted, AddressOf Header_RenameCommitted
        AddHandler _header.PriorityToggled, Sub(s, e) SetPriority(Not _meta.Priority)

        AddHandler _header.PersistentToggled, Sub(s, e) SetPersistent(Not _meta.Persistent)
    End Sub

    Private Sub BuildMenus()
        ' ---- "+" menu ----
        _addMenu = New ContextMenuStrip()
        _addMenu.Items.Add("Text block", Nothing, Sub(s, e) AddTextBlock(InsertPoint.AtEnd))
        _addMenu.Items.Add("Image from file...", Nothing, Sub(s, e) RaiseEvent PickImagesRequested(Me, InsertPoint.AtEnd))
        _addMenu.Items.Add("Image from clipboard", Nothing, Sub(s, e) PasteImageAt(InsertPoint.AtEnd))
        _addMenu.Items.Add("To-do list", Nothing, Sub(s, e) AddTodoBlock(InsertPoint.AtEnd))
        _addMenu.Items.Add("Code block", Nothing, Sub(s, e) AddFormattedBlock(BlockFormats.Code, InsertPoint.AtEnd))
        _addMenu.Items.Add("Markdown block", Nothing, Sub(s, e) AddFormattedBlock(BlockFormats.Markdown, InsertPoint.AtEnd))



        ' ---- options menu ----
        _optMenu = New ContextMenuStrip()
        _optMenu.Items.Add("Rename", Nothing, Sub(s, e) _header.BeginRename())
        _priorityItem = New ToolStripMenuItem("Priority (star)", Nothing, Sub(s, e) SetPriority(Not _meta.Priority))
        _persistentItem = New ToolStripMenuItem("Keep visible on all dates (pin)", Nothing, Sub(s, e) SetPersistent(Not _meta.Persistent))
        _groupItem = New ToolStripMenuItem("Group")
        _optMenu.Items.Add(_priorityItem)
        _optMenu.Items.Add(_persistentItem)
        _optMenu.Items.Add(_groupItem)
        _optMenu.Items.Add("Transfer to date...", Nothing,
    Sub(s, e)
        BeginInvoke(New Action(Sub() RaiseEvent TransferDateRequested(Me)))
    End Sub)

        _colorItem = New ToolStripMenuItem("Accent colour")

        _colorItem = New ToolStripMenuItem("Accent colour")
        For i As Integer = 0 To NotePalette.Names.Length - 1
            Dim idx As Integer = i
            Dim item As New ToolStripMenuItem(NotePalette.Names(i), NotePalette.Swatch(i))
            AddHandler item.Click, Sub(s, e) SetAccent(idx)
            _colorItem.DropDownItems.Add(item)
        Next
        _optMenu.Items.Add(_colorItem)

        _backItem = New ToolStripMenuItem("Background")
        For i As Integer = 0 To BackNames.Length - 1
            Dim idx As Integer = i
            Dim item As New ToolStripMenuItem(BackNames(i)) With {.Tag = idx}
            AddHandler item.Click, Sub(s, e) SetBackground(idx)
            _backItem.DropDownItems.Add(item)
        Next
        _optMenu.Items.Add(_backItem)

        _sizeItem = New ToolStripMenuItem("Text size")
        For i As Integer = 0 To SizeNames.Length - 1
            Dim idx As Integer = i
            Dim item As New ToolStripMenuItem(SizeNames(i)) With {.Tag = idx}
            AddHandler item.Click, Sub(s, e) SetTextSize(SizeValues(idx))
            _sizeItem.DropDownItems.Add(item)
        Next
        _optMenu.Items.Add(_sizeItem)

        Dim pasteItem As ToolStripItem = _optMenu.Items.Add("Paste", Nothing, Sub(s, e) PasteFromClipboard(InsertPoint.AtEnd))
        AddHandler _optMenu.Opening, Sub(s, e) pasteItem.Enabled = Not _meta.Locked AndAlso DropImport.CanPaste()

        _dateItem = New ToolStripMenuItem("Show created date", Nothing, AddressOf ToggleShowDate)
        _lockItem = New ToolStripMenuItem("Lock note (read-only)", Nothing, AddressOf ToggleLocked)
        _optMenu.Items.Add(_dateItem)
        _optMenu.Items.Add(_lockItem)
        _optMenu.Items.Add(New ToolStripSeparator())

        _collapseItem = New ToolStripMenuItem("Collapse", Nothing, Sub(s, e) ToggleCollapse())
        _optMenu.Items.Add(_collapseItem)
        _optMenu.Items.Add("Move up", Nothing, Sub(s, e) RaiseEvent MoveRequested(Me, -1))
        _optMenu.Items.Add("Move down", Nothing, Sub(s, e) RaiseEvent MoveRequested(Me, 1))
        _optMenu.Items.Add(New ToolStripSeparator())
        _optMenu.Items.Add("Delete note", Nothing, Sub(s, e) RaiseEvent DeleteRequested(Me, EventArgs.Empty))

        AddHandler _optMenu.Opening, AddressOf SyncOptionsMenu
        _header.ContextMenuStrip = _optMenu
    End Sub

    ' =========================================================
    ' Block creation / handlers
    ' =========================================================

    Private Function CreateHost(bm As BlockMeta) As BlockHost
        Dim host As New BlockHost(bm, _meta.TextSize / 10.0F, CurrentBack(), _meta.Locked)
        host.GripColor = _theme.Muted
        AddHandler host.Activated, AddressOf Host_Activated
        AddHandler host.TextEdited, AddressOf Host_TextEdited
        AddHandler host.DeleteRequested, AddressOf Host_DeleteRequested
        AddHandler host.ViewRequested, AddressOf Host_ViewRequested
        AddHandler host.SaveImageRequested, AddressOf Host_SaveImageRequested
        AddHandler host.PasteImageRequested, AddressOf Host_PasteImageRequested
        AddHandler host.MoveRequested, AddressOf Host_MoveRequested
        AddHandler host.AddRequested, AddressOf Host_AddRequested
        AddHandler host.AddFormatRequested, AddressOf Host_AddFormatRequested
        AddHandler host.ConvertRequested, AddressOf Host_ConvertRequested
        AddHandler host.UnpairRequested, AddressOf Host_UnpairRequested
        AddHandler host.MetaEdited, Sub(s, e) RaiseEvent MetaChanged(Me)
        AddHandler host.SearchRequested, Sub(text) RaiseEvent SearchRequested(text)

        AddHandler host.PasteRequested, Sub(s, e) PasteFromClipboard(_list.PointNextTo(DirectCast(s, BlockHost), False))

        If host.Todo IsNot Nothing Then host.Todo.AccentColor = _header.Accent
        Return host
    End Function

    Private Sub Host_Activated(sender As Object, e As EventArgs)
        Dim host As BlockHost = DirectCast(sender, BlockHost)
        If host.Editor IsNot Nothing Then _activeEditor = host.Editor
        RaiseEvent Activated(Me, EventArgs.Empty)
    End Sub

    Private Sub Host_TextEdited(sender As Object, e As EventArgs)
        ' Only restart the save timer here. Everything else (preview, index) is refreshed when
        ' the text is actually saved, not on every keystroke.
        _saveTimer.Stop()
        _saveTimer.Start()
    End Sub

    Private Sub Host_DeleteRequested(sender As Object, e As EventArgs)
        DeleteBlock(DirectCast(sender, BlockHost))
    End Sub

    Private Sub Host_ViewRequested(sender As Object, e As EventArgs)
        Dim host As BlockHost = DirectCast(sender, BlockHost)
        If host.Picture IsNot Nothing AndAlso host.Picture.Picture IsNot Nothing Then
            Dim stream As IO.MemoryStream = Nothing
            Dim img As Image = host.Picture.CreateViewerImage(stream)
            RaiseEvent ViewImageRequested(img, stream, _meta.Title, host.Picture.FilePath, host.Meta.Label)
        End If
    End Sub

    Private Sub Host_SaveImageRequested(sender As Object, e As EventArgs)
        Dim host As BlockHost = DirectCast(sender, BlockHost)
        If host.Picture IsNot Nothing AndAlso host.Picture.Picture IsNot Nothing Then
            RaiseEvent SaveImageRequested(host.Picture.FilePath, host.Picture.Picture, host.Meta.Label)
        End If
    End Sub

    Private Sub Host_PasteImageRequested(sender As Object, e As EventArgs)
        PasteImageAt(_list.PointNextTo(DirectCast(sender, BlockHost), False))
    End Sub

    Private Sub Host_MoveRequested(host As BlockHost, delta As Integer)
        If _meta.Locked Then Return
        _list.MoveRow(host, delta)
    End Sub

    Private Sub Host_UnpairRequested(host As BlockHost)
        If _meta.Locked Then Return
        _list.Unpair(host)
    End Sub

    Private Sub Host_AddRequested(host As BlockHost, kind As BlockKind, beside As Boolean)
        If _meta.Locked Then Return
        Dim at As InsertPoint = _list.PointNextTo(host, beside)
        If kind = BlockKind.Text Then
            AddTextBlock(at)
        ElseIf kind = BlockKind.ToDo Then
            AddTodoBlock(at)
        Else
            RaiseEvent PickImagesRequested(Me, at)
        End If
    End Sub


    Private Sub Host_AddFormatRequested(host As BlockHost, format As String, beside As Boolean)
        If _meta.Locked Then Return
        AddFormattedBlock(format, _list.PointNextTo(host, beside))
    End Sub

    ''' <summary>
    ''' Turns a text block into a code or Markdown block, or back. The block keeps its file and
    ''' its place; the file is rewritten in the new format before the block is rebuilt.
    ''' </summary>
    Private Sub Host_ConvertRequested(host As BlockHost, format As String)
        If _meta.Locked OrElse host.Editor Is Nothing Then Return
        Dim target As String = BlockFormats.Normalize(format)
        If target = host.Format Then Return
        If host.HasStyledText() AndAlso Confirm IsNot Nothing Then
            If Not Confirm.Invoke("Turn this text block into a " & BlockFormats.DisplayName(target) &
                                  "? Its colours, styles and lists become plain text.") Then Return
        End If
        Dim data As Byte() = host.ContentFor(target)
        If data Is Nothing Then Return
        Try
            Directory.CreateDirectory(AppPaths.NotesFolder)
            NoteCrypto.WriteAllBytes(AppPaths.NotePath(host.Meta.FileName), data)
        Catch ex As Exception
            Return                                      ' nothing changed
        End Try
        host.DiscardChanges()
        Dim bm As BlockMeta = host.Meta
        bm.Format = target
        If target = BlockFormats.Code AndAlso String.IsNullOrEmpty(bm.Language) Then bm.Language = CodeLanguages.LastUsed
        Dim fresh As BlockHost = CreateHost(bm)
        If host.Editor Is _activeEditor Then _activeEditor = Nothing
        _list.ReplaceHost(host, fresh)
        host.Dispose()
        BlocksChanged()
        If fresh.Editor IsNot Nothing AndAlso Not fresh.IsMarkdown Then fresh.Editor.Focus()
    End Sub

    ''' <summary>
    ''' Something dragged in from another app: each image becomes an image block and each text
    ''' file or text selection a text block, in the order they were dragged, starting at the
    ''' drop point. (Text dropped onto the text of a text block is inserted there instead;
    ''' the list handles that itself.)
    ''' </summary>
    Private Sub List_ContentDropped(items As List(Of DropItem), at As InsertPoint)
        If _meta.Locked Then Return
        For Each it As DropItem In items
            Dim added As Boolean = False
            Select Case it.Kind
                Case DropItemKind.ImageFile
                    added = AddImageFromFile(it.SourceFile, at)
                Case DropItemKind.ImageBytes
                    added = AddImageFromBytes(it.Bytes, at)
                Case DropItemKind.Text
                    ' .md files become Markdown blocks and code files code blocks
                    Dim ext As String = If(String.IsNullOrEmpty(it.SourceFile), "", Path.GetExtension(it.SourceFile))
                    Dim lang As LanguageDef = CodeLanguages.ForExtension(ext)
                    If ext.Equals(".md", StringComparison.OrdinalIgnoreCase) OrElse ext.Equals(".markdown", StringComparison.OrdinalIgnoreCase) Then
                        added = AddFormattedBlockWithText(it.Text, BlockFormats.Markdown, "", at)
                    ElseIf lang IsNot Nothing Then
                        added = AddFormattedBlockWithText(it.Text, BlockFormats.Code, lang.Id, at)
                    Else
                        added = AddTextBlockWithText(it.Text, at)
                    End If
                Case DropItemKind.ImageUrl
                    AddImageFromUrl(it.Url, at)
                    added = True
            End Select
            If added Then at = at.Advance()
        Next
    End Sub

    ''' <summary>
    ''' The drag only gave the picture's web address: download it, then add it where it was
    ''' dropped. Nothing is added if the download fails or is not a picture.
    ''' </summary>
    Private Async Sub AddImageFromUrl(url As String, at As InsertPoint)
        Dim bytes As Byte() = Await DropImport.DownloadImageAsync(url)
        If bytes Is Nothing OrElse IsDisposed Then Return
        AddImageFromBytes(bytes, at)
    End Sub

    Private Sub Header_RenameCommitted(title As String)
        _meta.Title = title
        RaiseEvent MetaChanged(Me)
    End Sub

    Private Sub BlocksChanged()
        _meta.Blocks = _list.Hosts.Select(Function(h) h.Meta).ToList()
        RefreshPreview()
        RaiseEvent MetaChanged(Me)
    End Sub

    Private Function NewBlockMeta(kind As BlockKind, extension As String) As BlockMeta
        Dim bm As New BlockMeta() With {.Kind = kind}
        bm.FileName = _meta.Id & "_" & bm.Id & extension
        Return bm
    End Function

    ''' Pastes whatever the clipboard holds as new blocks, the same way a drop would.
    Public Sub PasteFromClipboard(at As InsertPoint)
        If _meta.Locked Then Return
        Dim items As List(Of DropItem)
        Try
            items = DropImport.Extract(Clipboard.GetDataObject())
        Catch ex As Exception          ' another app is holding the clipboard
            Return
        End Try
        If _meta.Collapsed Then ToggleCollapse()      ' let them see what landed
        If items.Count = 0 Then
            PasteImageAt(at)                           ' plain bitmap fallback
        Else
            List_ContentDropped(items, at)
        End If
    End Sub

    Public Sub AddTextBlock(at As InsertPoint)
        If _meta.Locked Then Return
        EnsureLoaded()
        Dim host As BlockHost = CreateHost(NewBlockMeta(BlockKind.Text, ".rtf"))
        _list.AddHost(host, at)
        BlocksChanged()
        If host.Editor IsNot Nothing Then host.Editor.Focus()
        Dim stack As NoteStack = TryCast(Parent, NoteStack)
        If stack IsNot Nothing Then stack.BringIntoView(Me)
    End Sub

    ''' <summary>Adds an empty code or Markdown block.</summary>
    Public Sub AddFormattedBlock(format As String, at As InsertPoint)
        If _meta.Locked Then Return
        EnsureLoaded()
        Dim host As BlockHost = CreateHost(NewFormattedMeta(format, Nothing))
        _list.AddHost(host, at)
        BlocksChanged()
        If host.Editor IsNot Nothing Then host.Editor.Focus()       ' a Markdown block opens its source
        Dim stack As NoteStack = TryCast(Parent, NoteStack)
        If stack IsNot Nothing Then stack.BringIntoView(Me)
    End Sub

    ''' <summary>Adds a code or Markdown block holding dropped text.</summary>
    Public Function AddFormattedBlockWithText(text As String, format As String, language As String, at As InsertPoint) As Boolean
        If _meta.Locked OrElse String.IsNullOrEmpty(text) Then Return False
        EnsureLoaded()
        Dim host As BlockHost = CreateHost(NewFormattedMeta(format, language))
        _list.AddHost(host, at)
        host.SetInitialText(text)              ' marks the block dirty, so it is saved as usual
        BlocksChanged()
        Dim stack As NoteStack = TryCast(Parent, NoteStack)
        If stack IsNot Nothing Then stack.BringIntoView(Me)
        Return True
    End Function

    Private Function NewFormattedMeta(format As String, language As String) As BlockMeta
        Dim f As String = BlockFormats.Normalize(format)
        Dim bm As BlockMeta = NewBlockMeta(BlockKind.Text, BlockFormats.Extension(f))
        bm.Format = f
        If f = BlockFormats.Code Then bm.Language = If(language, CodeLanguages.LastUsed)
        Return bm
    End Function

    Public Sub AddTodoBlock(at As InsertPoint)
        If _meta.Locked Then Return
        EnsureLoaded()
        Dim host As BlockHost = CreateHost(NewBlockMeta(BlockKind.ToDo, ".todo"))
        _list.AddHost(host, at)
        BlocksChanged()

        Dim stack As NoteStack = TryCast(Parent, NoteStack)
        If stack IsNot Nothing Then stack.BringIntoView(Me)

        Dim t As New Timer() With {.Interval = 90}
        AddHandler t.Tick,
            Sub()
                t.Stop()
                t.Dispose()
                If Not IsDisposed AndAlso host.Todo IsNot Nothing AndAlso Not host.IsDisposed Then
                    host.Todo.FocusFirstEmptyOrEnd()
                End If
            End Sub
        t.Start()
    End Sub


    Public Function AddImageFromFile(source As String, at As InsertPoint) As Boolean
        If _meta.Locked Then Return False
        EnsureLoaded()
        Try
            Dim ext As String = Path.GetExtension(source).ToLowerInvariant()
            Dim copyAsIs As Boolean = ImageCodec.StoredAsIs.Contains(ext)
            Dim bm As BlockMeta = NewBlockMeta(BlockKind.Image, If(copyAsIs, ext, ".png"))
            Directory.CreateDirectory(AppPaths.NotesFolder)
            Dim dest As String = AppPaths.NotePath(bm.FileName)

            If copyAsIs Then
                NoteCrypto.WriteAllBytes(dest, File.ReadAllBytes(source))
            Else
                Using img As Image = ImageCodec.DecodeStill(File.ReadAllBytes(source))
                    NoteCrypto.WriteAllBytes(dest, PngBytes(img))
                End Using
            End If
            Return InsertImageBlock(bm, at)
        Catch ex As Exception
            Return False
        End Try
    End Function

    Public Function AddImageFromBitmap(bmp As Image, at As InsertPoint) As Boolean
        If _meta.Locked Then Return False
        EnsureLoaded()
        Try
            Dim bm As BlockMeta = NewBlockMeta(BlockKind.Image, ".png")
            Directory.CreateDirectory(AppPaths.NotesFolder)
            NoteCrypto.WriteAllBytes(AppPaths.NotePath(bm.FileName), PngBytes(bmp))
            Return InsertImageBlock(bm, at)
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>The image as PNG file bytes (written through NoteCrypto so it can be protected).</summary>
    Private Shared Function PngBytes(img As Image) As Byte()
        Using ms As New MemoryStream()
            img.Save(ms, Imaging.ImageFormat.Png)
            Return ms.ToArray()
        End Using
    End Function

    Public Function AddImageFromBytes(bytes As Byte(), at As InsertPoint) As Boolean
        If _meta.Locked OrElse bytes Is Nothing OrElse bytes.Length = 0 Then Return False
        EnsureLoaded()
        Try
            Dim ext As String = ImageCodec.SniffExtension(bytes)
            Dim copyAsIs As Boolean = ext.Length > 0
            Dim bm As BlockMeta = NewBlockMeta(BlockKind.Image, If(copyAsIs, ext, ".png"))
            Directory.CreateDirectory(AppPaths.NotesFolder)
            Dim dest As String = AppPaths.NotePath(bm.FileName)

            If copyAsIs Then
                NoteCrypto.WriteAllBytes(dest, bytes)
            Else
                Using img As Image = ImageCodec.DecodeStill(bytes)
                    NoteCrypto.WriteAllBytes(dest, PngBytes(img))
                End Using
            End If
            Return InsertImageBlock(bm, at)
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>Adds a new text block holding dropped text (a text file or a text selection).</summary>
    Public Function AddTextBlockWithText(text As String, at As InsertPoint) As Boolean
        If _meta.Locked OrElse String.IsNullOrEmpty(text) Then Return False
        EnsureLoaded()
        Dim host As BlockHost = CreateHost(NewBlockMeta(BlockKind.Text, ".rtf"))
        _list.AddHost(host, at)
        host.SetInitialText(text)              ' marks the block dirty, so it is saved as usual
        BlocksChanged()
        Dim stack As NoteStack = TryCast(Parent, NoteStack)
        If stack IsNot Nothing Then stack.BringIntoView(Me)
        Return True
    End Function

    Private Function InsertImageBlock(bm As BlockMeta, at As InsertPoint) As Boolean
        Dim host As BlockHost = CreateHost(bm)
        If host.Picture Is Nothing OrElse host.Picture.Picture Is Nothing Then
            host.DeleteFiles()          ' not a readable image
            host.Dispose()
            Return False
        End If
        _list.AddHost(host, at)
        BlocksChanged()
        Return True
    End Function

    Private Sub PasteImageAt(at As InsertPoint)
        If _meta.Locked OrElse Not Clipboard.ContainsImage() Then Return
        Using img As Image = Clipboard.GetImage()
            If img IsNot Nothing Then AddImageFromBitmap(img, at)
        End Using
    End Sub

    Private Sub DeleteBlock(host As BlockHost)
        If _meta.Locked Then Return
        If host.Editor IsNot Nothing AndAlso host.Editor.TextLength > 0 AndAlso Confirm IsNot Nothing Then
            If Not Confirm.Invoke("Delete this " & BlockFormats.DisplayName(host.Format) & "?") Then Return
        End If
        If host.Editor Is _activeEditor Then _activeEditor = Nothing
        host.DeleteFiles()
        _list.RemoveHost(host)
        host.Dispose()
        If _list.Hosts.Count = 0 Then
            AddTextBlock(InsertPoint.AtEnd)     ' a note always keeps one text block
        Else
            BlocksChanged()
        End If
    End Sub

    ' =========================================================
    ' Per-note customisation
    ' =========================================================

    Private Function CurrentBack() As Color
        Return If(_meta.BackColorArgb = 0, Color.White, Color.FromArgb(_meta.BackColorArgb))
    End Function

    Private Sub ApplyBack()
        Dim c As Color = CurrentBack()
        BackColor = c
        _body.BackColor = c
        _list.BackColor = c
        _footer.BackColor = c
        For Each h As BlockHost In _list.Hosts
            h.ApplyBack(c)
        Next
    End Sub

    Private Sub ApplyTextSize()
        For Each h As BlockHost In _list.Hosts
            h.SetZoom(_meta.TextSize / 10.0F)
        Next
    End Sub

    Private Sub ApplyLocked()
        _list.Locked = _meta.Locked
        _header.AddEnabled = Not _meta.Locked
        For Each h As BlockHost In _list.Hosts
            h.SetLocked(_meta.Locked)
        Next
        If _loaded Then _list.DoLayout()
    End Sub

    Private Sub ApplyFooter()
        _footer.Visible = _meta.ShowDate
        Dim t As String = "Created " & _meta.Created.ToString("ddd d MMM yyyy, HH:mm")
        If (_meta.Modified - _meta.Created).TotalMinutes > 1.0 Then
            t &= "   " & ChrW(&HB7) & "   edited " & _meta.Modified.ToString("d MMM, HH:mm")
        End If
        If _footer.Text <> t Then _footer.Text = t
    End Sub

    Private Sub SetAccent(index As Integer)
        _meta.ColorIndex = index
        _header.Accent = NotePalette.ColorFor(index)

        For Each h As BlockHost In _list.Hosts
            If h.Todo IsNot Nothing Then h.Todo.AccentColor = _header.Accent
        Next

        RaiseEvent MetaChanged(Me)
    End Sub

    Private Sub SetBackground(index As Integer)
        _meta.BackColorArgb = If(index = 0, 0, BackColors(index).ToArgb())
        ApplyBack()
        RaiseEvent MetaChanged(Me)
    End Sub

    Private Sub SetTextSize(points As Single)
        _meta.TextSize = points
        ApplyTextSize()
        _list.DoLayout()
        RaiseEvent MetaChanged(Me)
    End Sub

    ' ---- priority and group ----

    Private Sub SetPriority(value As Boolean)
        If _meta.Priority = value Then Return
        _meta.Priority = value
        _header.Priority = value
        RaiseEvent MetaChanged(Me)
        RaiseEvent OrganizationChanged(Me)
    End Sub

    Private Sub SetGroup(name As String)
        name = If(name, "").Trim()
        If String.Equals(_meta.GroupName, name, StringComparison.Ordinal) Then Return
        _meta.GroupName = name
        _header.GroupName = name
        RaiseEvent MetaChanged(Me)
        RaiseEvent OrganizationChanged(Me)
    End Sub

    Private Sub RebuildGroupMenu()
        _groupItem.DropDownItems.Clear()

        Dim none As New ToolStripMenuItem("No group", Nothing, Sub(s, e) SetGroup("")) With {
            .Checked = String.IsNullOrEmpty(_meta.GroupName)}
        _groupItem.DropDownItems.Add(none)

        If GroupProvider IsNot Nothing Then
            For Each g As String In GroupProvider.Invoke()
                Dim name As String = g
                Dim it As New ToolStripMenuItem(name, Nothing, Sub(s, e) SetGroup(name)) With {
                    .Checked = String.Equals(name, _meta.GroupName, StringComparison.OrdinalIgnoreCase)}
                _groupItem.DropDownItems.Add(it)
            Next
        End If

        _groupItem.DropDownItems.Add(New ToolStripSeparator())
        _groupItem.DropDownItems.Add("New group...", Nothing, Sub(s, e) NewGroup())
    End Sub

    Private Sub NewGroup()
        If AskText Is Nothing Then Return
        Dim name As String = AskText.Invoke("New group", "Name of the group:", _meta.GroupName)
        If Not String.IsNullOrWhiteSpace(name) Then SetGroup(name)
    End Sub

    Private Sub ToggleShowDate(sender As Object, e As EventArgs)
        _meta.ShowDate = Not _meta.ShowDate
        ApplyFooter()
        UpdateHeight()
        RaiseEvent MetaChanged(Me)
    End Sub

    Private Sub ToggleLocked(sender As Object, e As EventArgs)
        _meta.Locked = Not _meta.Locked
        ApplyLocked()
        RaiseEvent MetaChanged(Me)
    End Sub

    Private Sub SyncOptionsMenu(sender As Object, e As System.ComponentModel.CancelEventArgs)
        _priorityItem.Checked = _meta.Priority
        RebuildGroupMenu()
        _collapseItem.Text = If(_meta.Collapsed, "Expand", "Collapse")
        _dateItem.Checked = _meta.ShowDate
        _lockItem.Checked = _meta.Locked
        _persistentItem.Checked = _meta.Persistent
        For Each it As ToolStripMenuItem In _backItem.DropDownItems
            Dim idx As Integer = CInt(it.Tag)
            it.Checked = If(idx = 0, _meta.BackColorArgb = 0, _meta.BackColorArgb = BackColors(idx).ToArgb())
        Next
        For Each it As ToolStripMenuItem In _sizeItem.DropDownItems
            it.Checked = Math.Abs(SizeValues(CInt(it.Tag)) - _meta.TextSize) < 0.1F
        Next
    End Sub

    ' =========================================================
    ' Public surface used by the main window
    ' =========================================================

    Public ReadOnly Property Meta As NoteMeta
        Get
            Return _meta
        End Get
    End Property

    ''' <summary>True if the note holds any text or any image (used for delete confirmation).</summary>
    Public ReadOnly Property AnyContent As Boolean
        Get
            If Not _loaded Then
                Return Not String.IsNullOrEmpty(_meta.Preview) OrElse
                       _meta.Blocks.Any(Function(b) b.Kind = BlockKind.Image)
            End If
            Return _list.Hosts.Any(Function(h) h.Picture IsNot Nothing OrElse
                                               (h.Editor IsNot Nothing AndAlso h.Editor.TextLength > 0))
        End Get
    End Property

    Public Sub ApplyTheme(theme As AppTheme)
        _theme = theme
        BorderColor = theme.CardBorder
        _header.ApplyColors(theme.Ink, theme.Muted, theme.HoverTint)
        _footer.ForeColor = theme.Muted
        _list.AccentColor = theme.Accent
        For Each h As BlockHost In _list.Hosts
            h.GripColor = theme.Muted
        Next
    End Sub

    Private Function FirstTextHost() As BlockHost
        Return _list.Hosts.FirstOrDefault(Function(h) h.Editor IsNot Nothing)
    End Function

    Private Function CurrentEditor() As NoteEditor
        If _activeEditor IsNot Nothing AndAlso Not _activeEditor.IsDisposed Then Return _activeEditor
        Dim first As BlockHost = FirstTextHost()
        Return If(first Is Nothing, Nothing, first.Editor)
    End Function

    Public Sub ImportText(text As String)
        EnsureLoaded()
        Dim first As BlockHost = FirstTextHost()
        If first IsNot Nothing Then first.Editor.Text = text
    End Sub

    Public Function Matches(query As String) As Boolean
        If _meta.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 Then Return True
        EnsureLoaded()
        Return _list.Hosts.Any(Function(h) _
            (h.Editor IsNot Nothing AndAlso h.Editor.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) OrElse
            (h.Todo IsNot Nothing AndAlso h.Todo.ContainsText(query)))
    End Function


    ' ---- search ----

    Public ReadOnly Property MatchCount As Integer
        Get
            Return _matchCount
        End Get
    End Property

    Public Function TitleMatches(query As String) As Boolean
        Return _meta.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
    End Function

    ' Marks every occurrence of query in this note's text blocks; returns how many were found.
    Public Function ShowMatches(query As String) As Integer
        If String.IsNullOrEmpty(query) Then
            ClearMatches()
            Return 0
        End If
        EnsureLoaded()
        Dim n As Integer = 0
        For Each h As BlockHost In _list.Hosts
            n += h.ShowMatches(query)
        Next
        _matchCount = n
        Return n
    End Function

    Private Sub SetPersistent(value As Boolean)
        If _meta.Persistent = value Then Return
        _meta.Persistent = value
        _header.Persistent = value
        RaiseEvent MetaChanged(Me)
        RaiseEvent OrganizationChanged(Me)
    End Sub

    Public Sub TransferToDate(targetDate As Date)
        ' Keep the original time-of-day, change only the calendar date
        Dim tod As TimeSpan = _meta.Created.TimeOfDay
        _meta.Created = targetDate.Date.Add(tod)
        ApplyFooter()
        RaiseEvent MetaChanged(Me)
        RaiseEvent OrganizationChanged(Me)
    End Sub


    ' The "current match" mark moves on: remove it from this note before it is shown elsewhere.
    Public Sub ClearActiveMatchHighlight()
        If Not _loaded Then Return
        For Each h As BlockHost In _list.Hosts
            h.ClearActiveMatchHighlight()
        Next
    End Sub

    Public Sub ClearMatches()
        _matchCount = 0
        If Not _loaded Then Return
        For Each h As BlockHost In _list.Hosts
            h.ClearMatches()
        Next
    End Sub

    ' Selects the index-th match of this note (expanding the note if needed) and returns its screen position.
    Public Function RevealMatch(index As Integer) As Point
        If _meta.Collapsed Then ToggleCollapse()
        Dim i As Integer = index
        For Each h As BlockHost In _list.Hosts
            Dim n As Integer = h.MatchCount
            If i < n Then Return h.RevealMatch(i)
            i -= n
        Next
        Return Point.Empty
    End Function

    Private Function FirstLine() As String
        If Not _loaded Then Return _meta.Preview
        For Each h As BlockHost In _list.Hosts
            If h.Todo IsNot Nothing Then
                Dim tt As String = h.Todo.FirstText()
                If tt.Length > 0 Then Return tt
                Continue For
            End If
            If h.Editor Is Nothing Then Continue For
            For Each line As String In h.Editor.Lines
                Dim t As String = line.Trim()
                If t.Length > 0 Then Return If(t.Length > 80, t.Substring(0, 80), t)
            Next
        Next
        Return ""
    End Function

    ''' <summary>Stores the first line of text in the note data and shows it in the header.</summary>
    Private Sub RefreshPreview()
        If Not _loaded Then Return
        _meta.Preview = FirstLine()
        _header.Preview = _meta.Preview
    End Sub

    ''' <summary>Applies bold/italic/underline to the text block that was last used.</summary>
    Public Sub ToggleStyle(style As FontStyle)
        Dim ed As NoteEditor = CurrentEditor()
        If ed Is Nothing Then Return
        ed.Focus()
        ed.ToggleStyle(style)
    End Sub

    Public Sub FocusEditor()
        If _meta.Collapsed Then ToggleCollapse()
        EnsureLoaded()
        Dim ed As NoteEditor = CurrentEditor()
        If ed Is Nothing Then
            AddTextBlock(InsertPoint.AtEnd)
        Else
            ed.Focus()
        End If
    End Sub

    ' =========================================================
    ' Height, collapse
    ' =========================================================

    Private Sub UpdateHeight()
        If _freezeHeight Then Return
        If _updating Then
            _heightDirty = True          ' not lost any more: the loop below measures again
            Return
        End If

        _updating = True
        Try
            Dim pass As Integer = 0
            Do
                _heightDirty = False
                Dim chrome As Integer = BorderThickness * 2
                Dim newHeight As Integer
                If _meta.Collapsed Then
                    newHeight = _header.Height + chrome
                Else
                    Dim footerH As Integer = If(_meta.ShowDate, _footer.Height, 0)
                    newHeight = _header.Height + _body.Padding.Vertical + _list.Height + footerH + chrome
                End If
                If Height <> newHeight Then Height = newHeight
                pass += 1
            Loop While _heightDirty AndAlso pass < 4
        Finally
            _updating = False
        End Try
    End Sub


    Public Sub ToggleCollapse()
        _freezeHeight = False
        _meta.Collapsed = Not _meta.Collapsed
        If _meta.Collapsed Then RefreshPreview()

        SuspendLayout()
        _body.SuspendLayout()
        Try
            _header.Collapsed = _meta.Collapsed

            If _meta.Collapsed Then
                _body.Visible = False
                UpdateHeight()
            Else
                EnsureLoaded()
                ' Give _list the exact target width before measuring heights
                Dim targetBodyW As Integer = Math.Max(Dpi.S(40), ClientSize.Width - _body.Padding.Horizontal)
                If _list.Width <> targetBodyW Then _list.Width = targetBodyW

                _list.DoLayout()
                UpdateHeight()
                _body.Visible = True
                _list.DoLayout()
            End If
        Finally
            _body.ResumeLayout(True)
            ResumeLayout(True)
        End Try

        RaiseEvent MetaChanged(Me)

        If Not _meta.Collapsed Then
            ForceChildRedraw()
            SettleAfterExpand()
        End If
    End Sub

    ' The editors report their real sizes a moment AFTER the note is shown again. Measure once more
    ' when they have, and repaint the whole note: this is what left blocks blank (or cut off) until
    ' the note was collapsed and expanded a second time.
    Private Sub SettleAfterExpand()
        If Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(
        Sub()
            If IsDisposed OrElse _meta.Collapsed Then Return
            _list.DoLayout()
            UpdateHeight()
            ForceChildRedraw()

            Dim stack As NoteStack = TryCast(Parent, NoteStack)
            If stack IsNot Nothing Then stack.EnsureCardVisible(Me)
        End Sub))
    End Sub

    Private Sub ForceChildRedraw()
        If Not IsHandleCreated Then Return
        ' Forces native RichEdit and custom child controls to repaint into NoteStack's WS_EX_COMPOSITED buffer
        Const RDW_INVALIDATE As UInteger = &H1
        Const RDW_ERASE As UInteger = &H4
        Const RDW_ALLCHILDREN As UInteger = &H80
        Const RDW_UPDATENOW As UInteger = &H100
        RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE Or RDW_ERASE Or RDW_ALLCHILDREN Or RDW_UPDATENOW)
    End Sub

    <System.Runtime.InteropServices.DllImport("user32.dll")>
    Private Shared Function RedrawWindow(hWnd As IntPtr, lprcUpdate As IntPtr, hrgnUpdate As IntPtr, flags As UInteger) As Boolean
    End Function

    ' =========================================================
    ' Persistence
    ' =========================================================

    Private Sub SaveTimer_Tick(sender As Object, e As EventArgs)
        _saveTimer.Stop()
        SaveNow()
    End Sub

    Public Sub Flush()
        _saveTimer.Stop()
        SaveNow()
    End Sub

    Private Sub SaveNow()
        Dim saved As Boolean = False
        For Each h As BlockHost In _list.Hosts
            If h.SaveNow() Then saved = True
        Next
        If saved Then
            _meta.Modified = DateTime.Now
            ApplyFooter()
            RefreshPreview()
            RaiseEvent MetaChanged(Me)
        End If
    End Sub

    ''' <summary>Deletes every file that belongs to this note.</summary>
    Public Sub DeleteFile()
        _saveTimer.Stop()
        For Each bm As BlockMeta In _meta.Blocks.ToList()
            Try
                Dim f As String = AppPaths.NotePath(bm.FileName)
                If File.Exists(f) Then File.Delete(f)
            Catch ex As IOException
            Catch ex As UnauthorizedAccessException
            End Try
        Next
    End Sub

    ' When the note's width changes (scroll bar appeared, window resized) the text blocks re-wrap a moment
    ' later. Measure once more when they have, so the note is never left with a stale height.
    Private _settleQueued As Boolean

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        ' A note that was hidden by the filter while the list was resized is measured again when it returns.
        If Visible AndAlso _loaded AndAlso Not _meta.Collapsed AndAlso IsHandleCreated Then
            BeginInvoke(New MethodInvoker(
                Sub()
                    If IsDisposed OrElse _meta.Collapsed Then Return
                    For Each h As BlockHost In _list.Hosts
                        h.Remeasure()
                    Next
                    _list.DoLayout()
                    UpdateHeight()
                End Sub))
        End If
    End Sub


    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If _settleQueued OrElse Not _loaded OrElse _meta.Collapsed OrElse Not IsHandleCreated Then Return
        _settleQueued = True
        BeginInvoke(New MethodInvoker(
            Sub()
                _settleQueued = False
                If IsDisposed OrElse _meta.Collapsed Then Return
                For Each h As BlockHost In _list.Hosts
                    h.Remeasure()
                Next
                _list.DoLayout()
                UpdateHeight()
            End Sub))
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _saveTimer.Dispose()
            _optMenu.Dispose()
            _addMenu.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ' Double-buffered footer label: no erase flicker when the card is re-laid out.
    Friend Class FooterLabel
        Inherits Label
        Public Sub New()
            SetStyle(ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.ResizeRedraw, True)
        End Sub
    End Class

    ' Double-buffered body panel. It deliberately does NOT use WS_EX_COMPOSITED: the NoteStack
    ' is the single composited layer, and nesting composited windows causes stale pixels.
    Friend Class BufferedPanel
        Inherits Panel
        Public Sub New()
            DoubleBuffered = True
        End Sub
    End Class

End Class
