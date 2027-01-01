Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms

' =============================================================
' Rich-text editor used by text blocks.
'  - Ctrl+B / Ctrl+I / Ctrl+U are handled explicitly (Ctrl+I is the Tab control code).
'  - Pastes plain text, or asks for an image block when the clipboard holds a picture.
'  - Forwards the mouse wheel to the note list.
'  - Code, Markdown source and Markdown shortcuts: see EditorFormats.vb.
' =============================================================
Partial Friend Class NoteEditor
    Inherits RichTextBox

    Public Event PasteImageRequested As EventHandler

    ' False while a long text block is collapsed: the wheel then scrolls its own text.
    ' Otherwise the wheel is passed on to the note list.
    Public Property ForwardWheel As Boolean = True

    ' Raised when the visible part of the text scrolled (wheel, keyboard, caret, code).
    Public Event ViewScrolled As EventHandler

    Private Const WM_PAINT As Integer = &HF
    Private Const EM_GETSCROLLPOS As Integer = &H4DD
    Private Const EM_SETSCROLLPOS As Integer = &H4DE
    Private Const EM_LINESCROLL As Integer = &HB6
    Private _lastScrollY As Integer = -1

    Public Event SearchRequested As Action(Of String)

    Private Declare Unicode Function SendMessagePoint Lib "user32" Alias "SendMessageW" (hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As Point) As IntPtr
    Private Declare Unicode Function SendMessageInt Lib "user32" Alias "SendMessageW" (hWnd As IntPtr, msg As Integer, wParam As Integer, lParam As Integer) As IntPtr

    Private Const EM_SETCHARFORMAT As Integer = &H444
    Private Const SCF_SELECTION As Integer = &H1
    Private Const SCF_ALL As Integer = &H4
    Private Const CFM_COLOR As UInteger = &H40000000UI
    Private Const CFM_BACKCOLOR As UInteger = &H4000000UI
    Private Const CFE_AUTOCOLOR As UInteger = &H40000000UI
    Private Const CFE_AUTOBACKCOLOR As UInteger = &H4000000UI

    <System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet:=System.Runtime.InteropServices.CharSet.Unicode)>
    Private Structure CHARFORMAT2W
        Public cbSize As Integer
        Public dwMask As UInteger
        Public dwEffects As UInteger
        Public yHeight As Integer
        Public yOffset As Integer
        Public crTextColor As Integer
        Public bCharSet As Byte
        Public bPitchAndFamily As Byte
        <System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst:=32)>
        Public szFaceName As String
        Public wWeight As Short
        Public sSpacing As Short
        Public crBackColor As Integer
        Public lcid As Integer
        Public dwReserved As Integer
        Public sStyle As Short
        Public wKerning As Short
        Public bUnderlineType As Byte
        Public bAnimation As Byte
        Public bRevAuthor As Byte
        Public bReserved1 As Byte
    End Structure

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SendMessageW", CharSet:=System.Runtime.InteropServices.CharSet.Unicode)>
    Private Shared Function SendMessageCharFormat(hWnd As IntPtr, msg As Integer, wParam As Integer, ByRef lParam As CHARFORMAT2W) As IntPtr
    End Function


    Private Sub ResetCharColors(scope As Integer)
        If Not IsHandleCreated Then Return
        Dim cf As New CHARFORMAT2W()
        cf.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(cf)
        cf.dwMask = CFM_COLOR Or CFM_BACKCOLOR
        cf.dwEffects = CFE_AUTOCOLOR Or CFE_AUTOBACKCOLOR
        SendMessageCharFormat(Handle, EM_SETCHARFORMAT, scope, cf)
    End Sub

    ' Vertical scroll offset of the text in pixels.

    Public Sub New()

        MyBase.New()

        BuildEditorMenu()

    End Sub

    Public Property ScrollY As Integer
        Get
            If Not IsHandleCreated Then Return 0
            Dim p As Point
            SendMessagePoint(Handle, EM_GETSCROLLPOS, IntPtr.Zero, p)
            Return p.Y
        End Get
        Set(value As Integer)
            If Not IsHandleCreated Then Return
            Dim p As New Point(0, Math.Max(0, value))
            SendMessagePoint(Handle, EM_SETSCROLLPOS, IntPtr.Zero, p)
            NotifyScrolled()
        End Set
    End Property

    Friend Sub NotifyScrolled()
        Dim y As Integer = ScrollY
        If y = _lastScrollY Then Return
        _lastScrollY = y
        RaiseEvent ViewScrolled(Me, EventArgs.Empty)
    End Sub

    Private Sub ScrollByWheel(wParam As IntPtr)
        Dim delta As Integer = CInt((wParam.ToInt64() >> 16) And &HFFFFL)
        If delta > 32767 Then delta -= 65536
        If delta = 0 OrElse Not IsHandleCreated Then Return
        SendMessageInt(Handle, EM_LINESCROLL, 0, If(delta > 0, -3, 3))
        NotifyScrolled()
    End Sub

    ' Raised after colour / highlight / style changes (they are edits of the note even though the
    ' text itself did not change), so the block gets saved.
    Public Event FormatEdited As EventHandler

    ' ---- colours ----

    ' The main window sets this so colour dialogs run through its dialog guard (auto-hide and
    ' z-order logic stay out of the way while a dialog is open).
    Friend Shared Property DialogRunner As Func(Of Func(Of Color?), Color?)

    ' Default text colour = the editor's own ink colour; Color.Empty highlight = no highlight.
    Friend Sub SetTextColor(col As Color)
        If [ReadOnly] Then Return
        SelectionColor = If(col.IsEmpty, ForeColor, col)
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
    End Sub

    Friend Sub SetHighlightColor(col As Color)
        If [ReadOnly] Then Return
        If col.IsEmpty Then
            Dim cf As New CHARFORMAT2W()
            cf.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(cf)
            cf.dwMask = CFM_BACKCOLOR
            cf.dwEffects = CFE_AUTOBACKCOLOR
            SendMessageCharFormat(Handle, EM_SETCHARFORMAT, SCF_SELECTION, cf)
        Else
            SelectionBackColor = col
        End If
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
    End Sub

    Friend Sub ClearAllFormatting()
        If [ReadOnly] OrElse TextLength = 0 Then Return
        ResetCharColors(SCF_ALL)
        Invalidate()
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
    End Sub


    ' "Custom..." entries. The dialog is opened AFTER the context menu has finished closing
    ' (opening it from inside the click starts it with a dying menu as owner), with the main
    ' window as owner, starting from the colour of the current selection. The selection is
    ' remembered and put back before the colour is applied, because the editor loses focus
    ' while the dialog is up.
    Private Sub PickCustomColor(background As Boolean)
        If [ReadOnly] Then Return
        Dim s0 As Integer = SelectionStart
        Dim l0 As Integer = SelectionLength
        Dim initial As Color = If(background, SelectionBackColor, SelectionColor)
        If initial.IsEmpty OrElse initial.A = 0 Then initial = If(background, Color.FromArgb(255, 245, 150), ForeColor)

        BeginInvoke(New MethodInvoker(
            Sub()
                Dim show As Func(Of Color?) = Function() ShowColorDialog(initial)
                Dim picked As Color? = If(DialogRunner IsNot Nothing, DialogRunner.Invoke(show), show.Invoke())
                If Not picked.HasValue Then Return
                Me.Select(s0, l0)
                If background Then
                    SetHighlightColor(picked.Value)
                Else
                    SetTextColor(picked.Value)
                End If
            End Sub))
    End Sub

    ' Our own picker (see ColorPickerForm): the standard Windows colour dialog did not react to
    ' clicks in its colour mixer inside this app, so it always came back black.
    Private Function ShowColorDialog(initial As Color) As Color?
        Using dlg As New ColorPickerForm(initial)
            Dim owner As Form = FindForm()
            Dim result As DialogResult = If(owner IsNot Nothing, dlg.ShowDialog(owner), dlg.ShowDialog())
            If result = DialogResult.OK Then Return dlg.SelectedColor
        End Using
        Return Nothing
    End Function

    ' ---- editor context menu ----

    Private Sub BuildEditorMenu()

        Dim m As New ContextMenuStrip()

        Dim txtColorMenu As New ToolStripMenuItem("Text Color")
        Dim txtColors As (String, Color)() = {
    ("Default", Color.Empty),
    ("Red", Color.FromArgb(200, 45, 45)),
    ("Blue", Color.FromArgb(30, 100, 200)),
    ("Green", Color.FromArgb(35, 135, 65)),
    ("Orange", Color.FromArgb(210, 105, 20)),
    ("Purple", Color.FromArgb(130, 60, 180)),
    ("Gray", Color.FromArgb(120, 120, 120))
}

        For Each item In txtColors
            Dim col As Color = item.Item2
            txtColorMenu.DropDownItems.Add(item.Item1, Nothing, Sub() SetTextColor(col))
        Next
        txtColorMenu.DropDownItems.Add(New ToolStripSeparator())
        txtColorMenu.DropDownItems.Add("Custom...", Nothing, Sub() PickCustomColor(False))
        m.Items.Add(txtColorMenu)
        _richOnlyItems.Add(txtColorMenu)

        Dim hlColorMenu As New ToolStripMenuItem("Highlight")
        Dim hlColors As (String, Color)() = {
    ("None", Color.Empty),
    ("Yellow", Color.FromArgb(255, 245, 150)),
    ("Green", Color.FromArgb(185, 245, 195)),
    ("Cyan", Color.FromArgb(180, 238, 255)),
    ("Pink", Color.FromArgb(255, 205, 225)),
    ("Lavender", Color.FromArgb(225, 205, 255))
}
        For Each item In hlColors
            Dim col As Color = item.Item2
            hlColorMenu.DropDownItems.Add(item.Item1, Nothing, Sub() SetHighlightColor(col))
        Next
        hlColorMenu.DropDownItems.Add(New ToolStripSeparator())
        hlColorMenu.DropDownItems.Add("Custom...", Nothing, Sub() PickCustomColor(True))
        m.Items.Add(hlColorMenu)
        _richOnlyItems.Add(hlColorMenu)

        _richOnlyItems.Add(m.Items.Add("Clear all colors and highlights",
        Nothing,
        Sub() ClearAllFormatting()))

        m.Items.Add("Undo",
        Nothing,
        Sub() DoUndo())

        m.Items.Add("Redo",
        Nothing,
        Sub() DoRedo())

        m.Items.Add(New ToolStripSeparator())

        m.Items.Add("Cut",
        Nothing,
        Sub() Cut())

        m.Items.Add("Copy",
        Nothing,
        Sub() Copy())

        m.Items.Add("Paste",
        Nothing,
        Sub() PasteFromMenu())

        m.Items.Add(New ToolStripSeparator())

        _boldItem = m.Items.Add("Bold",
        Nothing,
        Sub() ToggleStyle(FontStyle.Bold))

        _italicItem = m.Items.Add("Italic",
        Nothing,
        Sub() ToggleStyle(FontStyle.Italic))

        _richOnlyItems.Add(m.Items.Add("Underline",
        Nothing,
        Sub() ToggleStyle(FontStyle.Underline)))

        m.Items.Add(New ToolStripSeparator())

        m.Items.Add("Search Selection",
        Nothing,
        Sub()

            Dim s As String = SelectedText.Trim()

            If s.Length > 0 Then
                RaiseEvent SearchRequested(s)
            End If

        End Sub)

        m.Items.Add(New ToolStripSeparator())

        m.Items.Add("Select All",
        Nothing,
        Sub() SelectAll())

        AddHandler m.Opening, Sub(s, e) SyncFormatMenu()
        ContextMenuStrip = m

    End Sub

    ' ---- search highlighting ----
    ' Matches are painted ON TOP of the text, after the control has drawn itself. The document is
    ' never touched: nothing can be left behind after a search, nothing search-related can end
    ' up in a saved note, and it cannot get mixed up with the colours you apply yourself.

    <System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)>
    Private Structure RectI
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    Private Declare Auto Function GetUpdateRect Lib "user32" (hWnd As IntPtr, ByRef lpRect As RectI, bErase As Boolean) As Boolean

    Private ReadOnly _matches As New List(Of Integer)()
    Private _matchLen As Integer
    Private _activeMatchIndex As Integer = -1
    Private _hlActive As Boolean

    Private Shared ReadOnly PassiveMatchColor As Color = Color.FromArgb(120, 255, 214, 50)   ' translucent yellow
    Private Shared ReadOnly ActiveMatchColor As Color = Color.FromArgb(170, 255, 135, 25)    ' translucent orange

    ' Kept for callers: marking matches never edits the note any more.
    Public ReadOnly Property HighlightBusy As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property HasHighlights As Boolean
        Get
            Return _hlActive
        End Get
    End Property

    Public ReadOnly Property MatchCount As Integer
        Get
            Return _matches.Count
        End Get
    End Property

    Public Function ShowMatches(query As String) As Integer
        ClearMatches()
        If String.IsNullOrEmpty(query) OrElse TextLength = 0 OrElse Not IsHandleCreated Then Return 0

        Dim txt As String = Text
        Dim pos As Integer = 0
        Do
            pos = txt.IndexOf(query, pos, StringComparison.OrdinalIgnoreCase)
            If pos < 0 OrElse _matches.Count >= 1000 Then Exit Do
            _matches.Add(pos)
            pos += query.Length
        Loop

        _matchLen = query.Length
        _activeMatchIndex = -1
        _hlActive = _matches.Count > 0
        If _hlActive Then Invalidate()
        Return _matches.Count
    End Function

    Public Sub ClearMatches()
        If Not _hlActive AndAlso _matches.Count = 0 Then Return
        _matches.Clear()
        _activeMatchIndex = -1
        _hlActive = False
        If IsHandleCreated Then Invalidate()
    End Sub

    Public Sub ClearActiveMatchHighlight()
        If _activeMatchIndex < 0 Then Return
        _activeMatchIndex = -1
        If IsHandleCreated Then Invalidate()
    End Sub

    ' Moves the text so the match is visible, marks it as the active one, and returns its position on screen.
    Public Function RevealMatch(index As Integer) As Point
        If index < 0 OrElse index >= _matches.Count OrElse Not IsHandleCreated Then Return Point.Empty
        _activeMatchIndex = index
        Me.Select(_matches(index), 0)          ' caret at the match: scrolls there without a selection colour clashing with the mark
        ScrollToCaret()
        Invalidate()
        NotifyScrolled()
        Return PointToScreen(GetPositionFromCharIndex(_matches(index)))
    End Function

    ' Positions stored for the old text are meaningless after an edit.
    Protected Overrides Sub OnTextChanged(e As EventArgs)
        If _colouring Then Return           ' syntax colours are not an edit
        MyBase.OnTextChanged(e)
        If _hlActive Then ClearMatches()
        AfterTextChanged()
    End Sub

    Private Sub PaintMatches(clip As Rectangle)
        If _matches.Count = 0 OrElse clip.Width <= 0 OrElse clip.Height <= 0 Then Return

        Dim firstVisible As Integer = GetCharIndexFromPosition(New Point(0, 0))
        Dim lastVisible As Integer = GetCharIndexFromPosition(New Point(Math.Max(0, ClientSize.Width - 1),
                                                                        Math.Max(0, ClientSize.Height - 1)))
        Dim lineH As Integer = Math.Max(8, CInt(Math.Ceiling(Font.Height * ZoomFactor)))

        Using g As Graphics = Graphics.FromHwnd(Handle)
            g.SetClip(clip)
            Using passive As New SolidBrush(PassiveMatchColor), active As New SolidBrush(ActiveMatchColor)
                For i As Integer = 0 To _matches.Count - 1
                    Dim st As Integer = _matches(i)
                    If st > lastVisible OrElse st + _matchLen < firstVisible Then Continue For

                    Dim p1 As Point = GetPositionFromCharIndex(st)
                    Dim p2 As Point = GetPositionFromCharIndex(st + _matchLen)
                    Dim w As Integer
                    If p2.Y = p1.Y AndAlso p2.X > p1.X Then
                        w = p2.X - p1.X
                    Else
                        w = Math.Max(Dpi.S(6), ClientSize.Width - p1.X)      ' the match wraps: mark to the end of the line
                    End If
                    g.FillRectangle(If(i = _activeMatchIndex, active, passive), p1.X, p1.Y, w, lineH)
                Next
            End Using
        End Using
    End Sub

    Friend Sub ToggleStyle(style As FontStyle)
        If [ReadOnly] Then Return
        If _plainMode Then
            WrapForStyle(style)             ' Markdown source: ** or * around the selection; code: nothing
            Return
        End If
        Dim current As Font = If(SelectionFont, Font)
        Dim wasOn As Boolean = (current.Style And style) = style
        Dim newStyle As FontStyle = If(wasOn, current.Style And Not style, current.Style Or style)
        Using f As New Font(current, newStyle)
            SelectionFont = f
        End Using
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If HandleFormatKeys(keyData) Then Return True
        If Not [ReadOnly] Then
            Select Case keyData
                Case Keys.Control Or Keys.B
                    ToggleStyle(FontStyle.Bold)
                    Return True
                Case Keys.Control Or Keys.I
                    ToggleStyle(FontStyle.Italic)
                    Return True
                Case Keys.Control Or Keys.U
                    ToggleStyle(FontStyle.Underline)
                    Return True
                Case Keys.Control Or Keys.V, Keys.Shift Or Keys.Insert
                    If Clipboard.ContainsImage() AndAlso Not Clipboard.ContainsText() Then
                        RaiseEvent PasteImageRequested(Me, EventArgs.Empty)
                        Return True
                    End If
                    If Clipboard.ContainsText() Then
                        Paste(DataFormats.GetFormat(DataFormats.UnicodeText))
                        Return True
                    End If
            End Select
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Protected Overrides Sub WndProc(ByRef m As Message)
        If _plainMode Then NoteEditMessage(m.Msg)     ' where typed or pasted text goes in (syntax colours)
        If m.Msg = NativeMethods.WM_MOUSEWHEEL Then
            If ForwardWheel Then
                Dim host As Control = Parent
                Do While host IsNot Nothing AndAlso Not TypeOf host Is NoteStack
                    host = host.Parent
                Loop
                If host IsNot Nothing Then
                    NativeMethods.SendMessage(host.Handle, m.Msg, m.WParam, m.LParam)
                    Return
                End If
            Else
                ScrollByWheel(m.WParam)       ' a collapsed / capped long block scrolls its own text
                Return
            End If
        End If
        If m.Msg = WM_PAINT AndAlso _hlActive Then
            ' Remember which part is being repainted, let the control draw, then lay the marks over just that part.
            Dim ur As RectI
            Dim hasUpdate As Boolean = GetUpdateRect(Handle, ur, False)
            MyBase.WndProc(m)
            PaintMatches(If(hasUpdate, Rectangle.FromLTRB(ur.Left, ur.Top, ur.Right, ur.Bottom), ClientRectangle))
            NotifyScrolled()
            Return
        End If
        MyBase.WndProc(m)
        If m.Msg = WM_PAINT Then NotifyScrolled()
    End Sub

End Class

Friend Structure TodoLine
    Public Start As Integer
    Public Length As Integer

    Public Sub New(start As Integer, length As Integer)
        Me.Start = start
        Me.Length = length
    End Sub
End Structure

Friend Structure TodoMatch
    Public Item As Integer
    Public Start As Integer

    Public Sub New(item As Integer, start As Integer)
        Me.Item = item
        Me.Start = start
    End Sub
End Structure

Friend Class TodoItem
    Private _text As String = ""

    Public Property Checked As Boolean

    ''' <summary>Item text. Line breaks inside an item are always a single vbLf here.</summary>
    Public Property Text As String
        Get
            Return _text
        End Get
        Set(value As String)
            _text = If(value, "")
            Lines = Nothing
        End Set
    End Property

    ''' <summary>Color.Empty = default ink colour.</summary>
    Public Property TextColor As Color = Color.Empty
    ''' <summary>Color.Empty = no highlight.</summary>
    Public Property HighlightColor As Color = Color.Empty

    ' layout cache, owned by TodoView
    Friend Lines As List(Of TodoLine)
    Friend Top As Integer
    Friend Height As Integer
End Class

''' <summary>Multiline edit box of one to-do row. Forwards the mouse wheel to the note list.</summary>
Friend NotInheritable Class TodoTextBox
    Inherits TextBox

    Private Const EM_GETLINECOUNT As Integer = &HBA

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendMessageInt(hWnd As IntPtr, msg As Integer, wParam As Integer, lParam As Integer) As Integer
    End Function

    ''' <summary>Number of visual (wrapped) lines, or -1 while there is no window handle.</summary>
    Public Function VisualLineCount() As Integer
        If Not IsHandleCreated Then Return -1
        Return SendMessageInt(Handle, EM_GETLINECOUNT, 0, 0)
    End Function

    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = NativeMethods.WM_MOUSEWHEEL Then
            Dim host As Control = Parent
            Do While host IsNot Nothing AndAlso Not TypeOf host Is NoteStack
                host = host.Parent
            Loop
            If host IsNot Nothing Then
                NativeMethods.SendMessage(host.Handle, m.Msg, m.WParam, m.LParam)
                Return
            End If
        End If
        MyBase.WndProc(m)
    End Sub
End Class

' =============================================================
' Interactive checklist / to-do list block (stored as .todo lines).
' Rows are painted by this control; the row being edited is a real multiline TextBox.
' =============================================================
Friend Class TodoView
    Inherits Control

    Public Event HeightChanged As EventHandler
    Public Event Edited As EventHandler
    Public Event Activated As EventHandler
    Public Event SearchRequested As Action(Of String)

    Private Const WM_CONTEXTMENU As Integer = &H7B
    ' Char versions: String.IndexOf("vbLf") is culture sensitive and can miss a bare LF next to a CR.
    Private Shared ReadOnly LfCh As Char = ChrW(10)
    Private Shared ReadOnly CrCh As Char = ChrW(13)

    Private Shared ReadOnly MeasureFlags As TextFormatFlags =
        TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine
    Private Shared ReadOnly HugeSize As New Size(Integer.MaxValue, Integer.MaxValue)
    Private Shared ReadOnly PassiveMatchColor As Color = Color.FromArgb(120, 255, 214, 50)
    Private Shared ReadOnly ActiveMatchColor As Color = Color.FromArgb(170, 255, 135, 25)
    Private Shared ReadOnly DeleteHoverColor As Color = Color.FromArgb(200, 45, 45)

    Private Shared ReadOnly TextPalette As (String, Color)() = {
        ("Default", Color.Empty),
        ("Red", Color.FromArgb(200, 45, 45)),
        ("Blue", Color.FromArgb(30, 100, 200)),
        ("Green", Color.FromArgb(35, 135, 65)),
        ("Orange", Color.FromArgb(210, 105, 20)),
        ("Purple", Color.FromArgb(130, 60, 180)),
        ("Gray", Color.FromArgb(120, 120, 120))}

    Private Shared ReadOnly HighlightPalette As (String, Color)() = {
        ("None", Color.Empty),
        ("Yellow", Color.FromArgb(255, 245, 150)),
        ("Green", Color.FromArgb(185, 245, 195)),
        ("Cyan", Color.FromArgb(180, 238, 255)),
        ("Pink", Color.FromArgb(255, 205, 225)),
        ("Lavender", Color.FromArgb(225, 205, 255))}

    Private Shared ReadOnly LineRx As New System.Text.RegularExpressions.Regex(
        "^\[([ xX])((?:\|[TH]=[0-9A-Fa-f]{6})*)\] ?(.*)$")

    Private ReadOnly _items As New List(Of TodoItem)()
    Private ReadOnly _editBox As TodoTextBox
    Private _editMenu As ContextMenuStrip

    Private _editingIndex As Integer = -1
    Private _hoverIndex As Integer = -1
    Private _hoverDelete As Boolean
    Private _locked As Boolean
    Private _zoom As Single = 1.0F

    Private _fontNormal As Font
    Private _fontStrike As Font
    Private _lineH As Integer
    Private _barW As Integer

    ' layout
    Private _layoutWidth As Integer = -1
    Private _textW As Integer
    Private _totalH As Integer
    Private _reportedH As Integer = -1
    Private _editLines As Integer = 1

    ' guards
    Private _switchingRow As Boolean
    Private _loadingEdit As Boolean
    Private _menuOpen As Boolean
    Private _dialogOpen As Boolean

    Private ReadOnly _inkColor As Color = Color.FromArgb(55, 50, 40)
    Private _accentColor As Color = Color.Goldenrod

    ' search
    Private ReadOnly _matches As New List(Of TodoMatch)()
    Private _matchLen As Integer
    Private _activeMatchIndex As Integer = -1

    Public Sub New(fileName As String, zoom As Single, back As Color, locked As Boolean)
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        ' Not selectable: a click must never move the focus to the list itself and take it
        ' away from the edit box for a moment.
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False

        BackColor = back
        _zoom = Math.Max(0.6F, zoom)
        _locked = locked

        _editBox = New TodoTextBox() With {
            .BorderStyle = BorderStyle.None,
            .Multiline = True,
            .WordWrap = True,
            .AcceptsReturn = True,
            .ScrollBars = ScrollBars.None,
            .BackColor = back,
            .ForeColor = _inkColor,
            .Visible = False
        }
        BuildFonts()
        _editBox.Font = _fontNormal
        BuildEditMenu()

        AddHandler _editBox.TextChanged, AddressOf EditBox_TextChanged
        AddHandler _editBox.KeyDown, AddressOf EditBox_KeyDown
        AddHandler _editBox.LostFocus, AddressOf EditBox_LostFocus
        AddHandler _editBox.Enter, Sub(s, e) RaiseEvent Activated(Me, EventArgs.Empty)
        Controls.Add(_editBox)

        LoadFromFile(fileName)
        If _items.Count = 0 Then _items.Add(New TodoItem())
    End Sub

    ' =========================================================
    ' Metrics
    ' =========================================================

    Private Sub BuildFonts()
        Dim oldNormal As Font = _fontNormal
        Dim oldStrike As Font = _fontStrike

        _fontNormal = New Font("Segoe UI", 10.0F * _zoom)
        _fontStrike = New Font("Segoe UI", 10.0F * _zoom, FontStyle.Strikeout)
        _lineH = Math.Max(8, TextRenderer.MeasureText("Ag", _fontNormal, HugeSize, MeasureFlags).Height)
        _barW = TextRenderer.MeasureText("||", _fontNormal, HugeSize, MeasureFlags).Width

        ' The edit box must never keep pointing at a font that is about to be disposed.
        If _editBox IsNot Nothing Then
            _editBox.Font = If(EditingItemChecked(), _fontStrike, _fontNormal)
        End If
        If oldNormal IsNot Nothing Then oldNormal.Dispose()
        If oldStrike IsNot Nothing Then oldStrike.Dispose()
    End Sub

    Private Function EditingItemChecked() As Boolean
        Return _editingIndex >= 0 AndAlso _editingIndex < _items.Count AndAlso _items(_editingIndex).Checked
    End Function

    Private ReadOnly Property RowHeight As Integer
        Get
            Return Math.Max(Dpi.S(24), CInt(Dpi.S(24) * _zoom))
        End Get
    End Property

    Private ReadOnly Property PadV As Integer
        Get
            Return Math.Max(Dpi.S(2), (RowHeight - _lineH) \ 2)
        End Get
    End Property

    Private ReadOnly Property BoxSize As Integer
        Get
            Return Math.Max(Dpi.S(14), CInt(Dpi.S(14) * _zoom))
        End Get
    End Property

    Private ReadOnly Property DeleteSize As Integer
        Get
            Return Math.Max(Dpi.S(16), CInt(Dpi.S(16) * Math.Min(_zoom, 1.5F)))
        End Get
    End Property

    Private ReadOnly Property TextLeft As Integer
        Get
            Return BoxSize + Dpi.S(10)
        End Get
    End Property

    ' Room kept free on the right for the delete button.
    Private ReadOnly Property RightReserve As Integer
        Get
            Return If(_locked, Dpi.S(4), DeleteSize + Dpi.S(8))
        End Get
    End Property

    Public ReadOnly Property PreferredHeight As Integer
        Get
            If _layoutWidth < 0 Then Relayout(Width)
            Return _totalH
        End Get
    End Property

    ''' <summary>Height this list needs when it is w pixels wide (text wraps, so it depends on the width).</summary>
    Public Function HeightFor(w As Integer) As Integer
        If w <> _layoutWidth Then Relayout(w)
        Return _totalH
    End Function

    Public Property AccentColor As Color
        Get
            Return _accentColor
        End Get
        Set(value As Color)
            _accentColor = value
            Invalidate()
        End Set
    End Property

    ' =========================================================
    ' Text measuring / word wrap (one code path for painting, hit testing and search marks)
    ' =========================================================

    Private Function TextW(s As String) As Integer
        If s.Length = 0 Then Return 0
        ' The bars keep trailing spaces in the measurement.
        Dim w As Integer = TextRenderer.MeasureText("|" & s & "|", _fontNormal, HugeSize, MeasureFlags).Width - _barW
        Return Math.Max(0, w)
    End Function

    Private Function LinesOf(it As TodoItem) As List(Of TodoLine)
        If it.Lines Is Nothing Then it.Lines = WrapLines(it.Text, _textW)
        Return it.Lines
    End Function

    Private Function WrapLines(text As String, width As Integer) As List(Of TodoLine)
        Dim res As New List(Of TodoLine)()
        Dim p As Integer = 0
        Do
            Dim nl As Integer = text.IndexOf(LfCh, p)
            Dim pEnd As Integer = If(nl < 0, text.Length, nl)
            WrapParagraph(text, p, pEnd, width, res)
            If nl < 0 Then Exit Do
            p = nl + 1
        Loop
        Return res
    End Function

    Private Sub WrapParagraph(text As String, s As Integer, e As Integer, width As Integer, res As List(Of TodoLine))
        Dim lineStart As Integer = s
        Dim i As Integer = s
        While i < e
            Dim wordEnd As Integer = i
            While wordEnd < e AndAlso text(wordEnd) <> " "c
                wordEnd += 1
            End While
            Dim nextStart As Integer = wordEnd
            While nextStart < e AndAlso text(nextStart) = " "c
                nextStart += 1
            End While

            If TextW(text.Substring(lineStart, wordEnd - lineStart)) <= width Then
                i = nextStart                                   ' the word fits on this line
            ElseIf i > lineStart Then
                res.Add(New TodoLine(lineStart, i - lineStart)) ' wrap before this word
                lineStart = i
            Else
                Dim k As Integer = FitChars(text, lineStart, wordEnd, width)   ' one word wider than the row
                res.Add(New TodoLine(lineStart, k))
                lineStart += k
                i = lineStart
            End If
        End While
        res.Add(New TodoLine(lineStart, e - lineStart))
    End Sub

    ' Largest number of characters of text(start..limit) that fit in width (at least 1).
    Private Function FitChars(text As String, start As Integer, limit As Integer, width As Integer) As Integer
        Dim lo As Integer = 1
        Dim hi As Integer = limit - start
        While lo < hi
            Dim mid As Integer = (lo + hi + 1) \ 2
            If TextW(text.Substring(start, mid)) <= width Then lo = mid Else hi = mid - 1
        End While
        Return Math.Max(1, lo)
    End Function

    Private Function EditLineCount() As Integer
        Dim n As Integer = _editBox.VisualLineCount()
        If n >= 1 Then Return n
        Return Math.Max(1, WrapLines(FromBox(_editBox.Text), _textW).Count)
    End Function

    Private Shared Function ToBox(s As String) As String
        Return s.Replace(ControlChars.Lf, ControlChars.CrLf)
    End Function

    Private Shared Function FromBox(s As String) As String
        Return s.Replace(ControlChars.CrLf, ControlChars.Lf).Replace(ControlChars.Cr, ControlChars.Lf)
    End Function

    ''' <summary>Recomputes where every row is. Cheap when nothing changed (wrapped lines are cached per item).</summary>
    Private Sub Relayout(w As Integer)
        If w <= 0 Then w = Dpi.S(120)       ' not placed yet

        Dim newTextW As Integer = Math.Max(Dpi.S(30), w - TextLeft - RightReserve)
        If newTextW <> _textW Then
            For Each it As TodoItem In _items
                it.Lines = Nothing
            Next
        End If
        _layoutWidth = w
        _textW = newTextW

        Dim editing As Boolean = _editingIndex >= 0 AndAlso _editingIndex < _items.Count AndAlso _editBox.Visible
        If editing Then
            If _editBox.Width <> _textW Then _editBox.Width = _textW
            _editLines = EditLineCount()
        End If

        Dim y As Integer = 0
        For i As Integer = 0 To _items.Count - 1
            Dim it As TodoItem = _items(i)
            Dim n As Integer = If(editing AndAlso i = _editingIndex, _editLines, LinesOf(it).Count)
            it.Top = y
            it.Height = Math.Max(RowHeight, n * _lineH + 2 * PadV)
            y += it.Height
        Next
        _totalH = y + Dpi.S(4)
    End Sub

    Private Sub NotifyHeight()
        If _totalH = _reportedH Then Return
        _reportedH = _totalH
        RaiseEvent HeightChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Puts the edit box exactly over the row being edited (two passes: its own height feeds the layout).</summary>
    Private Sub SyncEditGeometry()
        If _editingIndex < 0 OrElse _editingIndex >= _items.Count Then Return
        For pass As Integer = 1 To 2
            Relayout(_layoutWidth)
            Dim it As TodoItem = _items(_editingIndex)
            _editBox.SetBounds(TextLeft, it.Top + PadV, _textW, Math.Max(_lineH, _editLines * _lineH))
        Next
    End Sub

    Private Function RowAtY(y As Integer) As Integer
        For i As Integer = 0 To _items.Count - 1
            If y >= _items(i).Top AndAlso y < _items(i).Top + _items(i).Height Then Return i
        Next
        Return -1
    End Function

    Private Function CheckboxRect(index As Integer) As Rectangle
        Dim bs As Integer = BoxSize
        Return New Rectangle(Dpi.S(2), _items(index).Top + PadV + (_lineH - bs) \ 2, bs, bs)
    End Function

    Private Function DeleteRect(index As Integer) As Rectangle
        Dim ds As Integer = DeleteSize
        Return New Rectangle(Width - ds - Dpi.S(4), _items(index).Top + PadV + (_lineH - ds) \ 2, ds, ds)
    End Function

    ' =========================================================
    ' Public surface used by BlockHost / NoteCard
    ' =========================================================

    Public Sub SetLocked(locked As Boolean)
        If _locked = locked Then Return
        If locked Then CommitEdit()
        _locked = locked
        For Each it As TodoItem In _items
            it.Lines = Nothing
        Next
        Relayout(_layoutWidth)
        Invalidate()
        NotifyHeight()
    End Sub

    Public Sub ApplyBack(back As Color)
        BackColor = back
        If _editingIndex >= 0 AndAlso _editingIndex < _items.Count Then
            StyleEditBox(_items(_editingIndex))
        Else
            _editBox.BackColor = back
        End If
        Invalidate()
    End Sub

    Public Sub SetZoom(zoom As Single)
        If Math.Abs(_zoom - zoom) < 0.01F Then Return
        _zoom = Math.Max(0.6F, zoom)
        BuildFonts()
        For Each it As TodoItem In _items
            it.Lines = Nothing
        Next
        If _editingIndex >= 0 Then
            SyncEditGeometry()
        Else
            Relayout(_layoutWidth)
        End If
        Invalidate()
        NotifyHeight()
    End Sub

    Public ReadOnly Property HasContent As Boolean
        Get
            Return _items.Any(Function(it) Not String.IsNullOrWhiteSpace(it.Text))
        End Get
    End Property

    Public Function GetPlainText() As String
        Return String.Join(Environment.NewLine, _items.Select(Function(it) it.Text))
    End Function

    ''' <summary>True when any single item contains the text (a search can no longer match across two items).</summary>
    Public Function ContainsText(query As String) As Boolean
        If String.IsNullOrEmpty(query) Then Return False
        Return _items.Any(Function(it) it.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
    End Function

    ''' <summary>First non-empty line of the list (for the collapsed note preview).</summary>
    Public Function FirstText() As String
        For Each it As TodoItem In _items
            For Each line As String In it.Text.Split(LfCh)
                Dim t As String = line.Trim()
                If t.Length > 0 Then Return If(t.Length > 80, t.Substring(0, 80), t)
            Next
        Next
        Return ""
    End Function

    ' =========================================================
    ' Persistence
    ' =========================================================

    Private Sub LoadFromFile(path As String)
        _items.Clear()
        If Not File.Exists(path) Then Return
        Try
            For Each line As String In NoteCrypto.ReadAllLines(path)
                Dim m As System.Text.RegularExpressions.Match = LineRx.Match(line)
                If m.Success Then
                    Dim it As New TodoItem() With {
                        .Checked = (m.Groups(1).Value <> " "),
                        .Text = m.Groups(3).Value.Replace(ChrW(&H2028), ControlChars.Lf)}
                    For Each token As String In m.Groups(2).Value.Split("|"c)
                        If token.Length <> 8 Then Continue For
                        Dim col As Color = ParseHex(token.Substring(2))
                        If token(0) = "T"c Then it.TextColor = col Else it.HighlightColor = col
                    Next
                    _items.Add(it)
                ElseIf line.Trim().Length > 0 Then
                    _items.Add(New TodoItem() With {.Text = line})
                End If
            Next
        Catch ex As Exception
            ' A damaged file just gives fewer items.
        End Try
    End Sub

    Private Shared Function ParseHex(hex As String) As Color
        Return Color.FromArgb(255,
                              Convert.ToInt32(hex.Substring(0, 2), 16),
                              Convert.ToInt32(hex.Substring(2, 2), 16),
                              Convert.ToInt32(hex.Substring(4, 2), 16))
    End Function

    Private Shared Function ToHex(c As Color) As String
        Return c.R.ToString("X2") & c.G.ToString("X2") & c.B.ToString("X2")
    End Function

    ''' <summary>
    ''' Writes the list. It never touches the edit box: this runs from the autosave timer while the
    ''' user is typing, and the old version hid the edit box here (that was the "lost caret").
    ''' </summary>
    Public Sub SaveToFile(path As String)
        SyncEditText()
        Dim lines As IEnumerable(Of String) = _items.Select(
            Function(it)
                Dim flags As String = ""
                If Not it.TextColor.IsEmpty Then flags &= "|T=" & ToHex(it.TextColor)
                If Not it.HighlightColor.IsEmpty Then flags &= "|H=" & ToHex(it.HighlightColor)
                Return "[" & If(it.Checked, "x", " ") & flags & "] " & it.Text.Replace(ControlChars.Lf, ChrW(&H2028))
            End Function)
        NoteCrypto.WriteAllLines(path, lines)
    End Sub

    ' =========================================================
    ' Inline editing
    ' =========================================================

    Public Sub FocusFirstEmptyOrEnd()
        If _locked Then Return
        Dim idx As Integer = _items.FindIndex(Function(it) String.IsNullOrEmpty(it.Text))
        If idx < 0 Then idx = _items.Count - 1
        BeginEdit(idx, -1)
    End Sub

    Private Sub StyleEditBox(it As TodoItem)
        _editBox.ForeColor = If(it.TextColor.IsEmpty, _inkColor, it.TextColor)
        _editBox.BackColor = If(it.HighlightColor.IsEmpty, BackColor, it.HighlightColor)
        Dim f As Font = If(it.Checked, _fontStrike, _fontNormal)
        If Not Object.ReferenceEquals(_editBox.Font, f) Then _editBox.Font = f
    End Sub

    ' caretPos is a position inside the edit box text (-1 = end).
    Private Sub BeginEdit(index As Integer, Optional caretPos As Integer = -1)
        If _locked OrElse index < 0 OrElse index >= _items.Count Then Return
        If _editingIndex = index AndAlso _editBox.Visible Then
            _editBox.Focus()
            If caretPos >= 0 AndAlso caretPos <= _editBox.TextLength Then _editBox.SelectionStart = caretPos
            Return
        End If

        _switchingRow = True
        Try
            SyncEditText()                                  ' keep what was typed in the previous row

            Dim it As TodoItem = _items(index)
            _editingIndex = index
            _loadingEdit = True
            Try
                StyleEditBox(it)
                _editBox.Text = ToBox(it.Text)
            Finally
                _loadingEdit = False
            End Try

            _editBox.Width = Math.Max(Dpi.S(30), _textW)
            _editBox.Visible = True                         ' creates the window, so lines can be counted
            _editBox.BringToFront()
            SyncEditGeometry()
        Finally
            _switchingRow = False
        End Try

        NotifyHeight()
        SyncEditGeometry()                                  ' the list may have been resized by NotifyHeight
        _editBox.Focus()
        If caretPos >= 0 AndAlso caretPos <= _editBox.TextLength Then
            _editBox.SelectionStart = caretPos
        Else
            _editBox.SelectionStart = _editBox.TextLength
        End If
        _editBox.SelectionLength = 0
        Invalidate()
    End Sub

    ' Click on another row: put the caret where the mouse was.
    Private Sub BeginEditAt(index As Integer, pt As Point)
        BeginEdit(index, -1)
        If _editingIndex <> index Then Return
        Dim p As New Point(pt.X - _editBox.Left, pt.Y - _editBox.Top)
        If p.Y < 0 OrElse _editBox.TextLength = 0 Then Return
        Dim ci As Integer = _editBox.GetCharIndexFromPosition(p)
        If ci = _editBox.TextLength - 1 AndAlso p.X > _editBox.GetPositionFromCharIndex(ci).X + _lineH \ 3 Then ci += 1
        _editBox.SelectionStart = Math.Max(0, Math.Min(ci, _editBox.TextLength))
    End Sub

    Private Sub SyncEditText()
        If _editingIndex < 0 OrElse _editingIndex >= _items.Count Then Return
        Dim t As String = FromBox(_editBox.Text)
        If _items(_editingIndex).Text <> t Then _items(_editingIndex).Text = t
    End Sub

    Private Sub CommitEdit()
        If _switchingRow OrElse _editingIndex < 0 Then Return
        SyncEditText()
        _editingIndex = -1
        _editBox.Visible = False
        Relayout(_layoutWidth)
        Invalidate()
        NotifyHeight()
    End Sub

    Private Sub RefocusEdit()
        If IsDisposed OrElse _editingIndex < 0 OrElse Not _editBox.Visible Then Return
        _editBox.Focus()
    End Sub

    Private Sub EditBox_TextChanged(sender As Object, e As EventArgs)
        If _loadingEdit OrElse _editingIndex < 0 OrElse _editingIndex >= _items.Count Then Return
        _items(_editingIndex).Text = FromBox(_editBox.Text)
        If _matches.Count > 0 Then ClearMatches()          ' positions of the old text are meaningless now
        SyncEditGeometry()                                  ' wrapped to a new line count?
        NotifyHeight()
        SyncEditGeometry()
        Invalidate()
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    ' Losing the focus is only believed when it really went to another input. Anything else (a
    ' relayout, a closing menu, ...) must not end the edit: the box takes the focus back.
    Private Sub EditBox_LostFocus(sender As Object, e As EventArgs)
        If _switchingRow OrElse _menuOpen OrElse _dialogOpen OrElse Not IsHandleCreated Then Return
        BeginInvoke(New MethodInvoker(AddressOf CheckEditFocus))
    End Sub

    Private Sub CheckEditFocus()
        If IsDisposed OrElse _editingIndex < 0 OrElse Not _editBox.Visible Then Return
        If _editBox.Focused OrElse _menuOpen OrElse _dialogOpen OrElse _switchingRow Then Return

        Dim f As Form = FindForm()
        ' The window itself went inactive: Windows gives the box the focus again when it comes back.
        If f Is Nothing OrElse Not f.ContainsFocus Then Return

        If TypeOf f.ActiveControl Is TextBoxBase Then
            CommitEdit()                                    ' the user went to another text field
        ElseIf Control.MouseButtons = MouseButtons.None Then
            _editBox.Focus()
        End If
    End Sub

    Private Sub EditBox_KeyDown(sender As Object, e As KeyEventArgs)
        If _editingIndex < 0 Then Return
        Dim idx As Integer = _editingIndex

        If e.KeyCode = Keys.Enter AndAlso Not e.Shift AndAlso Not e.Control Then
            ' Enter = new item. (Shift+Enter is left alone: it adds a line inside the item.)
            e.SuppressKeyPress = True
            e.Handled = True
            SplitItem(idx)

        ElseIf e.KeyCode = Keys.Back AndAlso _editBox.SelectionStart = 0 AndAlso
               _editBox.SelectionLength = 0 AndAlso idx > 0 Then
            e.SuppressKeyPress = True
            e.Handled = True
            JoinWithPrevious(idx)

        ElseIf e.KeyCode = Keys.Delete AndAlso _editBox.SelectionStart = _editBox.TextLength AndAlso
               _editBox.SelectionLength = 0 AndAlso idx < _items.Count - 1 Then
            e.SuppressKeyPress = True
            e.Handled = True
            JoinWithNext(idx)

        ElseIf e.KeyCode = Keys.Up AndAlso Not e.Shift AndAlso idx > 0 AndAlso
               _editBox.GetLineFromCharIndex(_editBox.SelectionStart) = 0 Then
            e.SuppressKeyPress = True
            Dim prev As String = ToBox(_items(idx - 1).Text)
            Dim col As Integer = _editBox.SelectionStart
            BeginEdit(idx - 1, Math.Min(prev.Length, prev.LastIndexOf(LfCh) + 1 + col))

        ElseIf e.KeyCode = Keys.Down AndAlso Not e.Shift AndAlso idx < _items.Count - 1 AndAlso
               _editBox.GetLineFromCharIndex(_editBox.SelectionStart) >= _editBox.GetLineFromCharIndex(_editBox.TextLength) Then
            e.SuppressKeyPress = True
            Dim nextText As String = ToBox(_items(idx + 1).Text)
            Dim line As Integer = _editBox.GetLineFromCharIndex(_editBox.SelectionStart)
            Dim col As Integer = _editBox.SelectionStart - _editBox.GetFirstCharIndexFromLine(line)
            Dim cr As Integer = nextText.IndexOf(CrCh)
            BeginEdit(idx + 1, Math.Min(If(cr < 0, nextText.Length, cr), col))

        ElseIf e.KeyCode = Keys.A AndAlso e.Control Then
            e.SuppressKeyPress = True
            _editBox.SelectAll()

        ElseIf e.KeyCode = Keys.Escape Then
            e.SuppressKeyPress = True
            CommitEdit()
        End If
    End Sub

    Private Sub SplitItem(idx As Integer)
        Dim t As String = _editBox.Text
        Dim s As Integer = _editBox.SelectionStart
        Dim before As String = FromBox(t.Substring(0, s))
        Dim after As String = FromBox(t.Substring(Math.Min(t.Length, s + _editBox.SelectionLength)))

        Dim cur As TodoItem = _items(idx)
        cur.Text = before
        _items.Insert(idx + 1, New TodoItem() With {
            .Text = after, .TextColor = cur.TextColor, .HighlightColor = cur.HighlightColor})

        ClearMatches()
        _editingIndex = -1                                  ' the text was just stored; nothing to sync
        BeginEdit(idx + 1, 0)
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    Private Sub JoinWithPrevious(idx As Integer)
        Dim prev As TodoItem = _items(idx - 1)
        Dim joinPos As Integer = ToBox(prev.Text).Length
        prev.Text = prev.Text & FromBox(_editBox.Text)
        _items.RemoveAt(idx)

        ClearMatches()
        _editingIndex = -1
        BeginEdit(idx - 1, joinPos)
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    Private Sub JoinWithNext(idx As Integer)
        Dim cur As TodoItem = _items(idx)
        cur.Text = FromBox(_editBox.Text)
        Dim joinPos As Integer = ToBox(cur.Text).Length
        cur.Text = cur.Text & _items(idx + 1).Text
        _items.RemoveAt(idx + 1)

        ClearMatches()
        _editingIndex = -1
        BeginEdit(idx, joinPos)
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    Private Sub DeleteItem(idx As Integer)
        If _locked OrElse idx < 0 OrElse idx >= _items.Count Then Return

        If _editingIndex >= 0 Then
            _editingIndex = -1
            _editBox.Visible = False
        End If
        ClearMatches()

        If _items.Count = 1 Then
            Dim only As TodoItem = _items(0)         ' the list always keeps one (empty) row
            only.Text = ""
            only.Checked = False
            only.TextColor = Color.Empty
            only.HighlightColor = Color.Empty
        Else
            _items.RemoveAt(idx)
        End If

        Relayout(_layoutWidth)
        Dim p As Point = PointToClient(Control.MousePosition)
        _hoverIndex = RowAtY(p.Y)
        _hoverDelete = False
        Invalidate()
        NotifyHeight()
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    ' =========================================================
    ' Colours + edit menu
    ' =========================================================

    Private Sub BuildEditMenu()
        Dim m As New ContextMenuStrip()

        m.Items.Add("Undo", Nothing, Sub() If _editBox.CanUndo Then _editBox.Undo())
        m.Items.Add(New ToolStripSeparator())

        Dim txtMenu As New ToolStripMenuItem("Text Color")
        For Each entry In TextPalette
            Dim col As Color = entry.Item2
            txtMenu.DropDownItems.Add(entry.Item1, Nothing, Sub() ApplyColor(_editingIndex, False, col))
        Next
        txtMenu.DropDownItems.Add(New ToolStripSeparator())
        txtMenu.DropDownItems.Add("Custom...", Nothing, Sub() PickCustomColor(False))
        m.Items.Add(txtMenu)

        Dim hlMenu As New ToolStripMenuItem("Highlight")
        For Each entry In HighlightPalette
            Dim col As Color = entry.Item2
            hlMenu.DropDownItems.Add(entry.Item1, Nothing, Sub() ApplyColor(_editingIndex, True, col))
        Next
        hlMenu.DropDownItems.Add(New ToolStripSeparator())
        hlMenu.DropDownItems.Add("Custom...", Nothing, Sub() PickCustomColor(True))
        m.Items.Add(hlMenu)

        m.Items.Add("Clear colors of this item", Nothing,
                    Sub()
                        ApplyColor(_editingIndex, False, Color.Empty)
                        ApplyColor(_editingIndex, True, Color.Empty)
                    End Sub)
        m.Items.Add(New ToolStripSeparator())
        m.Items.Add("Cut", Nothing, Sub() _editBox.Cut())
        m.Items.Add("Copy", Nothing, Sub() _editBox.Copy())
        m.Items.Add("Paste", Nothing, Sub() _editBox.Paste())
        m.Items.Add(New ToolStripSeparator())
        m.Items.Add("Search Selection", Nothing,
                    Sub()
                        Dim s As String = _editBox.SelectedText.Trim()
                        If s.Length > 0 Then RaiseEvent SearchRequested(s)
                    End Sub)
        m.Items.Add("Select All", Nothing, Sub() _editBox.SelectAll())
        m.Items.Add(New ToolStripSeparator())
        m.Items.Add("Delete item", Nothing, Sub() DeleteItem(_editingIndex))

        AddHandler m.Opened, Sub(s, e) _menuOpen = True
        AddHandler m.Closed,
            Sub(s, e)
                _menuOpen = False
                If IsHandleCreated Then BeginInvoke(New MethodInvoker(AddressOf RefocusEdit))
            End Sub

        _editMenu = m
        _editBox.ContextMenuStrip = m
    End Sub

    Private Sub ApplyColor(idx As Integer, background As Boolean, col As Color)
        If idx < 0 OrElse idx >= _items.Count Then Return
        Dim it As TodoItem = _items(idx)
        If background Then it.HighlightColor = col Else it.TextColor = col
        If idx = _editingIndex Then StyleEditBox(it)
        Invalidate()
        RaiseEvent Edited(Me, EventArgs.Empty)
    End Sub

    ' Opened after the menu has finished closing; the same colour dialog (and dialog guard) as the text blocks.
    Private Sub PickCustomColor(background As Boolean)
        Dim idx As Integer = _editingIndex
        If idx < 0 OrElse idx >= _items.Count Then Return
        Dim it As TodoItem = _items(idx)
        Dim initial As Color = If(background, it.HighlightColor, it.TextColor)
        If initial.IsEmpty Then initial = If(background, Color.FromArgb(255, 245, 150), _inkColor)

        _dialogOpen = True
        BeginInvoke(New MethodInvoker(
            Sub()
                Dim picked As Color? = Nothing
                Try
                    Dim show As Func(Of Color?) = Function() ShowColorDialog(initial)
                    picked = If(NoteEditor.DialogRunner IsNot Nothing, NoteEditor.DialogRunner.Invoke(show), show.Invoke())
                Finally
                    _dialogOpen = False
                End Try
                If IsDisposed Then Return
                If picked.HasValue Then ApplyColor(idx, background, picked.Value)
                RefocusEdit()
            End Sub))
    End Sub

    Private Function ShowColorDialog(initial As Color) As Color?
        Using dlg As New ColorPickerForm(initial)
            Dim owner As Form = FindForm()
            Dim result As DialogResult = If(owner IsNot Nothing, dlg.ShowDialog(owner), dlg.ShowDialog())
            If result = DialogResult.OK Then Return dlg.SelectedColor
        End Using
        Return Nothing
    End Function

    ' Right-click on an item's text: start editing it and show the item menu. Anywhere else
    ' (checkbox, empty area) the click goes on to the block menu of the BlockHost as before.
    Protected Overrides Sub WndProc(ByRef m As Message)
        If m.Msg = WM_CONTEXTMENU AndAlso Not _locked AndAlso m.LParam.ToInt64() <> -1L Then
            Dim sp As New Point(NativeMethods.SignedLoWord(m.LParam), NativeMethods.SignedHiWord(m.LParam))
            Dim pt As Point = PointToClient(sp)
            Dim idx As Integer = RowAtY(pt.Y)
            If idx >= 0 AndAlso pt.X >= TextLeft - Dpi.S(2) AndAlso pt.X < Width - RightReserve + Dpi.S(4) Then
                BeginEdit(idx, -1)
                If _editingIndex = idx Then _editMenu.Show(sp)
                Return
            End If
        End If
        MyBase.WndProc(m)
    End Sub

    ' =========================================================
    ' Mouse
    ' =========================================================

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim idx As Integer = RowAtY(e.Y)
        Dim overDelete As Boolean = idx >= 0 AndAlso Not _locked AndAlso DeleteRect(idx).Contains(e.Location)
        If idx <> _hoverIndex OrElse overDelete <> _hoverDelete Then
            _hoverIndex = idx
            _hoverDelete = overDelete
            Invalidate()
        End If
        If idx >= 0 AndAlso Not _locked Then
            Cursor = If(overDelete OrElse CheckboxRect(idx).Contains(e.Location), Cursors.Hand, Cursors.IBeam)
        Else
            Cursor = Cursors.Default
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If _hoverIndex <> -1 OrElse _hoverDelete Then
            _hoverIndex = -1
            _hoverDelete = False
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        RaiseEvent Activated(Me, EventArgs.Empty)
        If e.Button <> MouseButtons.Left OrElse _locked Then Return
        If _layoutWidth <> Width Then Relayout(Width)

        Dim idx As Integer = RowAtY(e.Y)
        If idx < 0 Then
            BeginEdit(_items.Count - 1, -1)
            Return
        End If

        If DeleteRect(idx).Contains(e.Location) Then
            DeleteItem(idx)
            Return
        End If

        ' Slightly larger hit target around the checkbox.
        Dim hitBox As Rectangle = CheckboxRect(idx)
        hitBox.Inflate(Dpi.S(4), Dpi.S(4))
        If hitBox.Contains(e.Location) Then
            Dim it As TodoItem = _items(idx)
            it.Checked = Not it.Checked
            If idx = _editingIndex Then StyleEditBox(it)
            Invalidate()
            RaiseEvent Edited(Me, EventArgs.Empty)
        Else
            BeginEditAt(idx, e.Location)
        End If
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If Width <= 0 Then Return
        If _editingIndex >= 0 Then SyncEditGeometry() Else Relayout(Width)
        Invalidate()
    End Sub

    ' =========================================================
    ' Search (same behaviour as NoteEditor: every occurrence, marked behind the text)
    ' =========================================================

    Public ReadOnly Property MatchCount As Integer
        Get
            Return _matches.Count
        End Get
    End Property

    Public Function ShowMatches(query As String) As Integer
        ClearMatches()
        If String.IsNullOrEmpty(query) Then Return 0

        For i As Integer = 0 To _items.Count - 1
            Dim txt As String = _items(i).Text
            Dim pos As Integer = 0
            Do
                pos = txt.IndexOf(query, pos, StringComparison.OrdinalIgnoreCase)
                If pos < 0 OrElse _matches.Count >= 1000 Then Exit Do
                _matches.Add(New TodoMatch(i, pos))
                pos += query.Length
            Loop
        Next

        _matchLen = query.Length
        _activeMatchIndex = -1
        If _matches.Count > 0 Then Invalidate()
        Return _matches.Count
    End Function

    Public Sub ClearMatches()
        If _matches.Count = 0 Then Return
        _matches.Clear()
        _activeMatchIndex = -1
        Invalidate()
    End Sub

    Public Sub ClearActiveMatchHighlight()
        If _activeMatchIndex < 0 Then Return
        _activeMatchIndex = -1
        Invalidate()
    End Sub

    ' Marks the match as the active one and returns its position on screen.
    Public Function RevealMatch(index As Integer) As Point
        If index < 0 OrElse index >= _matches.Count OrElse Not IsHandleCreated Then Return Point.Empty
        _activeMatchIndex = index
        Invalidate()

        If _layoutWidth <> Width Then Relayout(Width)
        Dim m As TodoMatch = _matches(index)
        Dim it As TodoItem = _items(m.Item)
        Dim lines As List(Of TodoLine) = LinesOf(it)
        Dim li As Integer = 0
        For k As Integer = 0 To lines.Count - 1
            If m.Start >= lines(k).Start Then li = k
        Next
        Dim ln As TodoLine = lines(li)
        Dim x As Integer = TextLeft + TextW(it.Text.Substring(ln.Start, Math.Min(ln.Length, Math.Max(0, m.Start - ln.Start))))
        Dim y As Integer = it.Top + PadV + li * _lineH + _lineH \ 2
        Return PointToScreen(New Point(x, y))
    End Function

    ' =========================================================
    ' Painting
    ' =========================================================

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = SmoothingMode.AntiAlias
        If _layoutWidth <> Width AndAlso Width > 0 Then Relayout(Width)

        Dim clip As Rectangle = e.ClipRectangle
        Dim tl As Integer = TextLeft

        For i As Integer = 0 To _items.Count - 1
            Dim it As TodoItem = _items(i)
            If it.Top + it.Height < clip.Top Then Continue For
            If it.Top > clip.Bottom Then Exit For

            Dim editingThis As Boolean = (i = _editingIndex AndAlso _editBox.Visible)

            ' Subtle row hover tint
            If i = _hoverIndex AndAlso Not _locked Then
                Using hoverBr As New SolidBrush(Color.FromArgb(14, _inkColor))
                    g.FillRectangle(hoverBr, 0, it.Top, Width, it.Height)
                End Using
            End If

            DrawCheckbox(g, i)

            ' Text (the edit box paints the row that is being edited)
            If Not editingThis Then
                Dim lines As List(Of TodoLine) = LinesOf(it)
                Dim placeholder As Boolean = String.IsNullOrEmpty(it.Text) AndAlso _items.Count = 1 AndAlso Not _locked
                Dim baseCol As Color = If(it.TextColor.IsEmpty, _inkColor, it.TextColor)
                Dim col As Color = If(String.IsNullOrEmpty(it.Text), Color.FromArgb(120, _inkColor),
                                      If(it.Checked, Color.FromArgb(135, baseCol), baseCol))
                Dim f As Font = If(it.Checked, _fontStrike, _fontNormal)

                For li As Integer = 0 To lines.Count - 1
                    Dim ln As TodoLine = lines(li)
                    Dim y As Integer = it.Top + PadV + li * _lineH
                    Dim s As String = it.Text.Substring(ln.Start, ln.Length)

                    If Not it.HighlightColor.IsEmpty AndAlso s.Length > 0 Then
                        Using hb As New SolidBrush(it.HighlightColor)
                            g.FillRectangle(hb, tl - 1, y, TextW(s.TrimEnd()) + 3, _lineH)
                        End Using
                    End If

                    Dim drawn As String = If(placeholder AndAlso li = 0, "To-do item...", s)
                    If drawn.Length > 0 Then
                        TextRenderer.DrawText(g, drawn, f, New Rectangle(tl, y, Math.Max(10, Width - tl), _lineH), col,
                                              TextFormatFlags.Left Or TextFormatFlags.Top Or TextFormatFlags.NoPadding Or
                                              TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
                    End If
                Next

                PaintMatchMarks(g, i, it, lines, tl)
            End If

            If Not _locked AndAlso (i = _hoverIndex OrElse editingThis) Then DrawDeleteButton(g, i)
        Next
    End Sub

    Private Sub DrawCheckbox(g As Graphics, i As Integer)
        Dim it As TodoItem = _items(i)
        Dim cb As Rectangle = CheckboxRect(i)
        Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(cb.X, cb.Y, cb.Width, cb.Height), Dpi.S(3))
            If it.Checked Then
                Using fillBr As New SolidBrush(_accentColor)
                    g.FillPath(fillBr, path)
                End Using
                Using chkPen As New Pen(Color.White, Math.Max(1.6F, 1.6F * _zoom))
                    chkPen.StartCap = LineCap.Round
                    chkPen.EndCap = LineCap.Round
                    chkPen.LineJoin = LineJoin.Round
                    g.DrawLines(chkPen, New PointF() {
                        New PointF(cb.X + cb.Width * 0.24F, cb.Y + cb.Height * 0.52F),
                        New PointF(cb.X + cb.Width * 0.44F, cb.Y + cb.Height * 0.72F),
                        New PointF(cb.X + cb.Width * 0.78F, cb.Y + cb.Height * 0.28F)})
                End Using
            Else
                Using borderPen As New Pen(Color.FromArgb(140, _inkColor), 1.3F)
                    g.DrawPath(borderPen, path)
                End Using
            End If
        End Using
    End Sub

    Private Sub DrawDeleteButton(g As Graphics, i As Integer)
        Dim r As Rectangle = DeleteRect(i)
        Dim hot As Boolean = _hoverDelete AndAlso i = _hoverIndex
        If hot Then
            Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), r.Width * 0.24F)
                Using br As New SolidBrush(Color.FromArgb(40, DeleteHoverColor))
                    g.FillPath(br, path)
                End Using
            End Using
        End If
        Dim inkCol As Color = If(hot, DeleteHoverColor, Color.FromArgb(150, _inkColor))
        Using pen As New Pen(inkCol, Math.Max(1.5F, 1.6F * Dpi.Factor))
            pen.StartCap = LineCap.Round
            pen.EndCap = LineCap.Round
            Dim cx As Single = r.X + r.Width / 2.0F
            Dim cy As Single = r.Y + r.Height / 2.0F
            Dim d As Single = r.Width * 0.22F
            g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d)
            g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d)
        End Using
    End Sub

    ' Translucent marks laid over the text of the matches (orange = the active one), like NoteEditor.
    Private Sub PaintMatchMarks(g As Graphics, itemIndex As Integer, it As TodoItem, lines As List(Of TodoLine), tl As Integer)
        If _matches.Count = 0 Then Return
        Using passive As New SolidBrush(PassiveMatchColor), active As New SolidBrush(ActiveMatchColor)
            For k As Integer = 0 To _matches.Count - 1
                Dim mt As TodoMatch = _matches(k)
                If mt.Item <> itemIndex Then Continue For
                Dim ms As Integer = mt.Start
                Dim me2 As Integer = mt.Start + _matchLen
                For li As Integer = 0 To lines.Count - 1
                    Dim ln As TodoLine = lines(li)
                    Dim s As Integer = Math.Max(ms, ln.Start)
                    Dim en As Integer = Math.Min(me2, ln.Start + ln.Length)
                    If en <= s Then Continue For
                    Dim x1 As Integer = tl + TextW(it.Text.Substring(ln.Start, s - ln.Start))
                    Dim x2 As Integer = tl + TextW(it.Text.Substring(ln.Start, en - ln.Start))
                    g.FillRectangle(If(k = _activeMatchIndex, active, passive),
                                    x1, it.Top + PadV + li * _lineH, Math.Max(Dpi.S(3), x2 - x1), _lineH)
                Next
            Next
        End Using
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If _editBox IsNot Nothing Then _editBox.Dispose()
            If _editMenu IsNot Nothing Then _editMenu.Dispose()
            If _fontNormal IsNot Nothing Then _fontNormal.Dispose()
            If _fontStrike IsNot Nothing Then _fontStrike.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class

' =============================================================
' Image shown inside an image block (loaded without locking the file).
' =============================================================
Friend Class ImageView
    Inherits Control

    Public Event OpenRequested As EventHandler

    Private _img As Image
    Private _stream As MemoryStream
    Private _animating As Boolean
    ' Animated WebP: frames decoded up front and played by a UI timer (GDI+ can't animate WebP).
    Private _frames As Bitmap()
    Private _delays As Integer()
    Private _frameIndex As Integer
    Private _frameTimer As System.Windows.Forms.Timer
    Private ReadOnly _filePath As String

    ' [NEW] Drag-out tracking fields
    Private _dragArmed As Boolean
    Private _dragStart As Point

    Public Sub New(fileName As String)
        _filePath = fileName
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        Cursor = Cursors.Hand
        Try
            ' ImageCodec reads WebP too. Animated GIFs keep their stream open (_stream),
            ' animated WebP comes back As a list Of frames, And static images as a plain Bitmap.
            Dim decoded As DecodedImage = ImageCodec.Decode(NoteCrypto.ReadAllBytes(fileName))
            _img = decoded.Picture
            _stream = decoded.Stream
            _frames = decoded.Frames
            _delays = decoded.Delays
        Catch ex As Exception
            _img = Nothing
            _stream = Nothing
            _frames = Nothing
            _delays = Nothing
        End Try
    End Sub

    ' [NEW] Exposes the backing file path for Save As and external drag-out
    Public ReadOnly Property FilePath As String
        Get
            Return _filePath
        End Get
    End Property

    Public ReadOnly Property Picture As Image
        Get
            Return _img
        End Get
    End Property

    Public Function HeightFor(width As Integer) As Integer
        If _img Is Nothing Then Return Dpi.S(56)
        Dim scale As Single = Math.Min(1.0F, width / CSng(Math.Max(1, _img.Width)))
        Dim h As Integer = CInt(_img.Height * scale)
        Return Math.Max(Dpi.S(32), Math.Min(Dpi.S(400), h))
    End Function

    Private Sub UpdateAnimationState()
        If _frames IsNot Nothing Then
            UpdateFrameTimer()
            Return
        End If
        Dim shouldAnimate As Boolean = (_img IsNot Nothing AndAlso ImageAnimator.CanAnimate(_img) AndAlso Visible AndAlso Not IsDisposed)
        If shouldAnimate AndAlso Not _animating Then
            ImageAnimator.Animate(_img, AddressOf OnFrameChanged)
            _animating = True
        ElseIf Not shouldAnimate AndAlso _animating Then
            ImageAnimator.StopAnimate(_img, AddressOf OnFrameChanged)
            _animating = False
        End If
    End Sub

    Private Sub UpdateFrameTimer()
        Dim shouldPlay As Boolean = (_frames IsNot Nothing AndAlso _frames.Length > 1 AndAlso Visible AndAlso Not IsDisposed AndAlso IsHandleCreated)
        If shouldPlay Then
            If _frameTimer Is Nothing Then
                _frameTimer = New System.Windows.Forms.Timer()
                AddHandler _frameTimer.Tick, AddressOf FrameTimer_Tick
            End If
            If Not _frameTimer.Enabled Then
                _frameTimer.Interval = Math.Max(20, _delays(_frameIndex))
                _frameTimer.Start()
            End If
        ElseIf _frameTimer IsNot Nothing Then
            _frameTimer.Stop()
        End If
    End Sub

    Private Sub FrameTimer_Tick(sender As Object, e As EventArgs)
        If _frames Is Nothing OrElse IsDisposed Then Return
        _frameIndex = (_frameIndex + 1) Mod _frames.Length
        _frameTimer.Interval = Math.Max(20, _delays(_frameIndex))
        Invalidate()
    End Sub

    Private Sub OnFrameChanged(sender As Object, e As EventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        ' ImageAnimator fires on a background thread; marshal safely to the UI thread
        BeginInvoke(New MethodInvoker(
            Sub()
                If Not IsDisposed AndAlso Visible Then Invalidate()
            End Sub))
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        UpdateAnimationState()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UpdateAnimationState()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        If Width <= 2 OrElse Height <= 2 Then Return
        g.SmoothingMode = SmoothingMode.AntiAlias

        If _img Is Nothing Then
            TextRenderer.DrawText(g, "Image not found", Font, ClientRectangle, Color.Gray,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter)
            Return
        End If

        If _animating Then
            ImageAnimator.UpdateFrames(_img)
        End If

        Dim shown As Image = If(_frames IsNot Nothing, _frames(_frameIndex), _img)
        Dim scale As Single = Math.Min(1.0F, Math.Min(Width / CSng(_img.Width), Height / CSng(_img.Height)))
        Dim dw As Single = _img.Width * scale
        Dim dh As Single = _img.Height * scale
        Dim rect As New RectangleF(0, 0, dw, dh)

        g.InterpolationMode = InterpolationMode.HighQualityBicubic
        Using path As GraphicsPath = Gfx.RoundedRect(rect, Dpi.S(6))
            Dim st As GraphicsState = g.Save()
            g.SetClip(path)
            g.DrawImage(shown, rect)
            g.Restore(st)
            Using pen As New Pen(Color.FromArgb(50, 0, 0, 0))
                g.DrawPath(pen, path)
            End Using
        End Using
    End Sub

    ' [NEW] Drag-out initiation on mouse down / drag threshold move
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button = MouseButtons.Left AndAlso _img IsNot Nothing Then
            _dragArmed = True
            _dragStart = e.Location
        End If
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _dragArmed AndAlso e.Button = MouseButtons.Left AndAlso _img IsNot Nothing Then
            Dim d As Size = SystemInformation.DragSize
            If Math.Abs(e.X - _dragStart.X) >= d.Width OrElse Math.Abs(e.Y - _dragStart.Y) >= d.Height Then
                _dragArmed = False
                StartExternalDrag()
            End If
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _dragArmed = False
    End Sub

    Private Sub StartExternalDrag()
        If _img Is Nothing Then Return
        Dim data As New DataObject()
        ' A protected image is offered as a plain temp copy (emptied when DockedNotes closes).
        Dim dropPath As String = NoteCrypto.ExportCopy(_filePath)
        If dropPath IsNot Nothing Then
            data.SetData(DataFormats.FileDrop, New String() {dropPath})
        End If
        data.SetData(DataFormats.Bitmap, _img)
        data.SetData(DropImport.InternalFormat, "1")     ' dropping it back on a note adds nothing
        DoDragDrop(data, DragDropEffects.Copy)
    End Sub

    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        MyBase.OnMouseDoubleClick(e)
        _dragArmed = False
        If e.Button = MouseButtons.Left Then RaiseEvent OpenRequested(Me, EventArgs.Empty)
    End Sub

    Public Function CreateViewerImage(ByRef backingStream As MemoryStream) As Image
        backingStream = Nothing
        If _img Is Nothing Then Return Nothing
        If _stream IsNot Nothing Then
            ' Create an independent Image + MemoryStream so PictureBox and ImageView never collide on GDI+ frames
            backingStream = New MemoryStream(_stream.ToArray())
            Return Image.FromStream(backingStream)
        End If
        ' Static images and animated WebP: the viewer shows the note's own (first) frame and never disposes it.
        Return _img
    End Function

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If _animating AndAlso _img IsNot Nothing Then
                ImageAnimator.StopAnimate(_img, AddressOf OnFrameChanged)
                _animating = False
            End If
            If _frameTimer IsNot Nothing Then
                _frameTimer.Stop()
                RemoveHandler _frameTimer.Tick, AddressOf FrameTimer_Tick
                _frameTimer.Dispose()
                _frameTimer = Nothing
            End If
            If _frames IsNot Nothing Then
                For Each f As Bitmap In _frames
                    f.Dispose()               ' _img is _frames(0)
                Next
                _frames = Nothing
            End If
            If _img IsNot Nothing Then
                _img.Dispose()
                _img = Nothing
            End If
            If _stream IsNot Nothing Then
                _stream.Dispose()
                _stream = Nothing
            End If
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class


' =============================================================
' Where a new block goes: position in the flat block list + the row it joins.
' =============================================================
Friend Structure InsertPoint

    Public ReadOnly Index As Integer
    Public ReadOnly RowId As String

    Public Sub New(index As Integer, rowId As String)
        Me.Index = index
        Me.RowId = If(rowId, "")
    End Sub

    ''' <summary>Append as a new full-width row.</summary>
    Public Shared ReadOnly AtEnd As New InsertPoint(-1, "")

    ''' <summary>The slot after this one (used when several blocks are inserted in a row).</summary>
    Public Function Advance() As InsertPoint
        Return New InsertPoint(If(Index >= 0, Index + 1, Index), RowId)
    End Function

End Structure

' =============================================================
' Show more / Show less bar above and below a long text block. A real child control,
' so it has its own hand cursor and its own click (no hover bookkeeping in the host).
' =============================================================
Friend Class ExpandBar
    Inherits Control

    Public Event BarClicked As EventHandler

    Private _hot As Boolean
    Private _up As Boolean
    Private _ink As Color = Color.Gray
    Private ReadOnly _font As New Font("Segoe UI", 8.0F)

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        ' Without this a quick second press arrives as a "double click" and never raises Click,
        ' so it looked like the button did nothing unless you paused between presses.
        SetStyle(ControlStyles.StandardDoubleClick, False)
        TabStop = False
        Cursor = Cursors.Hand
    End Sub

    ' True while the block is expanded ("Show less").
    Public Property PointsUp As Boolean
        Get
            Return _up
        End Get
        Set(value As Boolean)
            If _up = value Then Return
            _up = value
            Invalidate()
        End Set
    End Property

    Public Property InkColor As Color
        Get
            Return _ink
        End Get
        Set(value As Color)
            _ink = value
            Invalidate()
        End Set
    End Property

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hot = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left Then RaiseEvent BarClicked(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        If Width < 20 OrElse Height < 6 Then Return

        Using br As New SolidBrush(Color.FromArgb(If(_hot, 55, 22), _ink))
            g.FillRectangle(br, ClientRectangle)
        End Using

        Dim text As String = If(_up, "Show less", "Show more")
        Dim sz As Size = TextRenderer.MeasureText(g, text, _font, New Size(Integer.MaxValue, Height),
                                                  TextFormatFlags.NoPadding)
        Dim d As Integer = Dpi.S(3)
        Dim total As Integer = sz.Width + d * 2 + Dpi.S(6)
        Dim x0 As Integer = (Width - total) \ 2
        Dim cy As Integer = Height \ 2

        g.SmoothingMode = SmoothingMode.AntiAlias
        Using pen As New Pen(_ink, 1.6F)
            If _up Then
                g.DrawLines(pen, New Point() {New Point(x0, cy + d \ 2), New Point(x0 + d, cy - d \ 2), New Point(x0 + 2 * d, cy + d \ 2)})
            Else
                g.DrawLines(pen, New Point() {New Point(x0, cy - d \ 2), New Point(x0 + d, cy + d \ 2), New Point(x0 + 2 * d, cy - d \ 2)})
            End If
        End Using
        TextRenderer.DrawText(g, text, _font, New Rectangle(x0 + 2 * d + Dpi.S(6), 0, sz.Width + 2, Height),
                              _ink, TextFormatFlags.NoPadding Or TextFormatFlags.VerticalCenter)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _font.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class

' =============================================================
' Slim scrollbar for a text block, painted and driven by us. The native scrollbar of a
' RichEdit is drawn by Windows outside our paint path: inside the composited note list its
' thumb does not follow the pointer while dragging.
' =============================================================
Friend Class EditorScrollBar
    Inherits Control

    ' Raised when the user moves the thumb / clicks the track; argument = new offset in pixels.
    Public Event Scrolled As Action(Of Integer)

    Private _content As Integer = 1
    Private _view As Integer = 1
    Private _value As Integer
    Private _dragging As Boolean
    Private _grab As Integer
    Private _hot As Boolean
    Private _ink As Color = Color.Gray

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
    End Sub

    Public Property InkColor As Color
        Get
            Return _ink
        End Get
        Set(value As Color)
            _ink = value
            Invalidate()
        End Set
    End Property

    Private ReadOnly Property MaxValue As Integer
        Get
            Return Math.Max(0, _content - _view)
        End Get
    End Property

    ' content = total text height, view = visible height, value = current scroll offset.
    Public Sub SetMetrics(content As Integer, view As Integer, value As Integer)
        content = Math.Max(1, content)
        view = Math.Max(1, view)
        If _dragging Then
            ' The thumb is the source of truth while it is being dragged.
            _content = content
            _view = view
            Return
        End If
        Dim maxV As Integer = Math.Max(0, content - view)
        value = Math.Max(0, Math.Min(maxV, value))
        If content = _content AndAlso view = _view AndAlso value = _value Then Return
        _content = content
        _view = view
        _value = value
        Invalidate()
    End Sub

    Private ReadOnly Property TrackTop As Integer
        Get
            Return Dpi.S(2)
        End Get
    End Property

    Private Function TrackHeight() As Integer
        Return Math.Max(1, Height - 2 * TrackTop)
    End Function

    Private Function ThumbHeight() As Integer
        Dim t As Integer = TrackHeight()
        Return Math.Min(t, Math.Max(Dpi.S(24), CInt(t * (_view / CDbl(_content)))))
    End Function

    Private Function ThumbTop() As Integer
        Dim range As Integer = TrackHeight() - ThumbHeight()
        If MaxValue = 0 OrElse range <= 0 Then Return TrackTop
        Return TrackTop + CInt(range * (_value / CDbl(MaxValue)))
    End Function

    Private Sub SetByUser(v As Integer)
        v = Math.Max(0, Math.Min(MaxValue, v))
        If v = _value Then Return
        _value = v
        Invalidate()
        RaiseEvent Scrolled(v)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hot = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim top As Integer = ThumbTop()
        If e.Y >= top AndAlso e.Y < top + ThumbHeight() Then
            _dragging = True
            _grab = e.Y - top
            Invalidate()
        ElseIf e.Y < top Then
            SetByUser(_value - CInt(_view * 0.9))
        Else
            SetByUser(_value + CInt(_view * 0.9))
        End If
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If Not _dragging Then Return
        Dim range As Integer = TrackHeight() - ThumbHeight()
        If range <= 0 Then Return
        Dim frac As Double = (e.Y - _grab - TrackTop) / CDbl(range)
        frac = Math.Max(0.0R, Math.Min(1.0R, frac))
        SetByUser(CInt(frac * MaxValue))
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If Not _dragging Then Return
        _dragging = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        If Width < 3 OrElse Height < 10 Then Return
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim active As Boolean = _hot OrElse _dragging
        Dim tw As Integer = If(active, Dpi.S(6), Dpi.S(4))
        Dim x As Integer = (Width - tw) \ 2

        Using br As New SolidBrush(Color.FromArgb(18, _ink))
            g.FillRectangle(br, x, TrackTop, tw, TrackHeight())
        End Using

        Dim r As New RectangleF(x, ThumbTop(), tw, ThumbHeight())
        Using path As GraphicsPath = Gfx.RoundedRect(r, tw / 2.0F)
            Using br As New SolidBrush(Color.FromArgb(If(active, 190, 120), _ink))
                g.FillPath(br, path)
            End Using
        End Using
    End Sub

End Class

' =============================================================
' One block of a note: a drag grip + either a text editor or an image.
' =============================================================
Partial Friend Class BlockHost
    Inherits Control

    Private Const ReadOnlyTag As String = "ro"

    Public Event HeightChanged As EventHandler
    Public Event Activated As EventHandler
    Public Event TextEdited As EventHandler

    Public Event PasteRequested As EventHandler
    Private _pasteItem As ToolStripMenuItem


    Public Event SearchRequested As Action(Of String)

    ' The block's saved data changed without its text changing (e.g. an image label).
    Public Event MetaEdited As EventHandler

    Public Event DeleteRequested As EventHandler
    Public Event ViewRequested As EventHandler
    Public Event SaveImageRequested As EventHandler
    Public Event PasteImageRequested As EventHandler
    Public Event MoveRequested As Action(Of BlockHost, Integer)
    Public Event AddRequested As Action(Of BlockHost, BlockKind, Boolean)   ' host, kind, beside
    Public Event UnpairRequested As Action(Of BlockHost)

    Public Event VisualDragStarted As Action(Of BlockHost, Point)

    Private ReadOnly _meta As BlockMeta
    Private ReadOnly _gripWidth As Integer = Dpi.S(14)
    Private _editor As NoteEditor
    Private _picture As ImageView
    Private _todo As TodoView
    Private _menu As ContextMenuStrip
    Private _unpairItem As ToolStripMenuItem
    Private _addBeside As ToolStripMenuItem
    Private _contentH As Integer
    Private _dirty As Boolean
    Private _locked As Boolean
    Private _dragArmed As Boolean
    Private _dragStart As Point
    Private _hoverGrip As Boolean
    Private _gripColor As Color = Color.Gray

    ' long-text collapse / expand
    Private _expanded As Boolean
    Private _wasLong As Boolean
    Private _topBar As ExpandBar
    Private _botBar As ExpandBar
    Private _sb As EditorScrollBar

    ' image label
    Private _labelBox As TextBox
    Private _labelItem As ToolStripMenuItem
    Private _removeLabelItem As ToolStripMenuItem
    Private ReadOnly _labelFont As New Font("Segoe UI", 8.0F, FontStyle.Italic)
    Private _labelClickFilter As IMessageFilter


    Private Const EM_REQUESTRESIZE As Integer = &H41A
    Private _lastWidth As Integer = -1
    Private _remeasureQueued As Boolean

    Public Sub New(meta As BlockMeta, zoom As Single, back As Color, locked As Boolean)
        _meta = meta
        _locked = locked
        If _meta.WidthWeight <= 0.05F OrElse Single.IsNaN(_meta.WidthWeight) Then _meta.WidthWeight = 1.0F

        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        BackColor = back
        AllowDrop = True
        _contentH = Dpi.S(24)

        If meta.Kind = BlockKind.Image Then
            CreatePicture(back)
        ElseIf meta.Kind = BlockKind.ToDo Then
            CreateTodo(back, zoom)
        Else
            CreateEditor(back, zoom)
        End If


        BuildMenu()
        ContextMenuStrip = _menu
        If _picture IsNot Nothing Then _picture.ContextMenuStrip = _menu
    End Sub

    Private Sub CreatePicture(back As Color)
        _picture = New ImageView(AppPaths.NotePath(_meta.FileName)) With {.BackColor = back}
        AddHandler _picture.OpenRequested, Sub(s, e) RaiseEvent ViewRequested(Me, EventArgs.Empty)
        Controls.Add(_picture)
    End Sub

    Private Sub CreateEditor(back As Color, zoom As Single)
        _editor = New NoteEditor() With {
            .BorderStyle = BorderStyle.None, .BackColor = back, .ForeColor = Color.FromArgb(55, 50, 40),
            .Font = New Font("Segoe UI", 10.0F), .WordWrap = True, .AcceptsTab = True, .DetectUrls = False,
            .ScrollBars = RichTextBoxScrollBars.None, .HideSelection = False, .[ReadOnly] = _locked}
        If IsPlainFormat Then
            SetUpPlainEditor(back)             ' code or Markdown block (EditorFormats.vb)
        Else
            LoadText()
        End If
        If Math.Abs(zoom - 1.0F) > 0.01F Then _editor.ZoomFactor = zoom

        AddHandler _editor.ContentsResized,
        Sub(s, e)
            _contentH = e.NewRectangle.Height
            Dim longNow As Boolean = IsLong
            Dim transitioned As Boolean = (longNow <> _wasLong)
            _wasLong = longNow
            If Not longNow Then _expanded = False

            ' 1. Let BlockList resize this BlockHost FIRST so Height is up to date
            RaiseEvent HeightChanged(Me, EventArgs.Empty)

            ' 2. Now lay out bars and scrollbar using the updated Height
            If transitioned Then
                LayoutChildren()
                Invalidate()
            Else
                UpdateScrollBar()
            End If
        End Sub
        AddHandler _editor.SelectionChanged,
        Sub(s, e)
            _editor.NotifyScrolled()
            UpdateScrollBar()
        End Sub
        AddHandler _editor.TextChanged,
            Sub(s, e)
                If _suppressDirty Then Return          ' a Markdown block switching between preview and source
                _dirty = True
                RaiseEvent TextEdited(Me, EventArgs.Empty)
            End Sub
        AddHandler _editor.FormatEdited,
            Sub(s, e)
                If _suppressDirty Then Return
                _dirty = True
                RaiseEvent TextEdited(Me, EventArgs.Empty)
            End Sub
        AddHandler _editor.Enter, Sub(s, e) RaiseEvent Activated(Me, EventArgs.Empty)
        AddHandler _editor.MouseDown, Sub(s, e) RaiseEvent Activated(Me, EventArgs.Empty)
        AddHandler _editor.PasteImageRequested, Sub(s, e) RaiseEvent PasteImageRequested(Me, EventArgs.Empty)
        AddHandler _editor.ViewScrolled, Sub(s, e) UpdateScrollBar()

        AddHandler _editor.SearchRequested,
        Sub(text)

            RaiseEvent SearchRequested(text)

        End Sub



        _sb = New EditorScrollBar() With {.BackColor = back, .InkColor = _gripColor, .Visible = False}
        AddHandler _sb.Scrolled, Sub(v) _editor.ScrollY = v

        _topBar = New ExpandBar() With {.BackColor = back, .InkColor = _gripColor, .Visible = False}
        _botBar = New ExpandBar() With {.BackColor = back, .InkColor = _gripColor, .Visible = False}
        AddHandler _topBar.BarClicked, Sub(s, e) ToggleExpanded(False)
        AddHandler _botBar.BarClicked, Sub(s, e) ToggleExpanded(True)

        Controls.Add(_editor)
        Controls.Add(_sb)
        Controls.Add(_topBar)
        Controls.Add(_botBar)
    End Sub

    Private Sub CreateTodo(back As Color, zoom As Single)
        _todo = New TodoView(AppPaths.NotePath(_meta.FileName), zoom, back, _locked)
        AddHandler _todo.HeightChanged, Sub(s, e) RaiseEvent HeightChanged(Me, EventArgs.Empty)
        AddHandler _todo.Edited,
        Sub(s, e)
            _dirty = True
            RaiseEvent TextEdited(Me, EventArgs.Empty)
        End Sub
        AddHandler _todo.Activated, Sub(s, e) RaiseEvent Activated(Me, EventArgs.Empty)
        AddHandler _todo.SearchRequested, Sub(text) RaiseEvent SearchRequested(text)
        Controls.Add(_todo)
    End Sub


    Private Sub LoadText()
        Dim path As String = AppPaths.NotePath(_meta.FileName)
        If Not IO.File.Exists(path) Then Return
        ' Force handle creation BEFORE LoadFile so RichEdit parses RTF even when the card is collapsed
        Dim h As IntPtr = _editor.Handle
        Dim data As Byte()
        Try
            data = NoteCrypto.ReadAllBytes(path)        ' decrypts a protected note; plain files come back as they are
        Catch ex As NoteUnreadableException
            ' Protected under another Windows account or password, or damaged. The file is left as it is
            ' and NoteCrypto won't save over it.
            _editor.Text = "(This block couldn't be decrypted. Its file was left untouched.)"
            Return
        Catch ex As Exception
            _editor.Clear()
            Return
        End Try
        Try
            Using ms As New IO.MemoryStream(data)
                _editor.LoadFile(ms, RichTextBoxStreamType.RichText)
            End Using
        Catch ex As Exception
            Try
                Using reader As New IO.StreamReader(New IO.MemoryStream(data), System.Text.Encoding.UTF8, True)
                    _editor.Text = reader.ReadToEnd()
                End Using
            Catch ex2 As Exception
                _editor.Clear()
            End Try
        End Try
    End Sub

    ' ---- public surface ----

    Public ReadOnly Property Todo As TodoView
        Get
            Return _todo
        End Get
    End Property

    Public ReadOnly Property Meta As BlockMeta
        Get
            Return _meta
        End Get
    End Property

    Public ReadOnly Property Editor As NoteEditor
        Get
            Return _editor
        End Get
    End Property

    Public ReadOnly Property Picture As ImageView
        Get
            Return _picture
        End Get
    End Property

    Public Property GripColor As Color
        Get
            Return _gripColor
        End Get
        Set(value As Color)
            _gripColor = value
            If _topBar IsNot Nothing Then _topBar.InkColor = value
            If _botBar IsNot Nothing Then _botBar.InkColor = value
            If _sb IsNot Nothing Then _sb.InkColor = value
            If _strip IsNot Nothing Then _strip.InkColor = value
            Invalidate()
        End Set
    End Property

    Public ReadOnly Property PreferredHeight As Integer
        Get
            Dim w As Integer = Math.Max(Dpi.S(40), Width - _gripWidth - Dpi.S(2))
            If _picture IsNot Nothing Then Return _picture.HeightFor(w) + Dpi.S(2) + If(HasLabel, LabelH, 0)
            If _todo IsNot Nothing Then Return _todo.HeightFor(w) + Dpi.S(2)
            If IsLong Then
                ' bars above and below; the text area is fixed when collapsed and capped when expanded
                Dim body As Integer = If(_expanded,
                                         Math.Min(ExpandedMax, Math.Max(Dpi.S(26), _contentH + Dpi.S(4))),
                                         CollapsedBody + Dpi.S(4))
                Return body + 2 * BarHeight + StripH
            End If
            Return Math.Max(Dpi.S(26), _contentH + Dpi.S(4)) + StripH
        End Get
    End Property

    Public Sub SetLocked(locked As Boolean)
        _locked = locked
        If _editor IsNot Nothing Then _editor.[ReadOnly] = locked
        If _todo IsNot Nothing Then _todo.SetLocked(locked)
        ApplyFormatLock(locked)
    End Sub

    Public Sub ApplyBack(back As Color)
        BackColor = back
        If _editor IsNot Nothing Then _editor.BackColor = back
        If _picture IsNot Nothing Then _picture.BackColor = back
        If _todo IsNot Nothing Then _todo.ApplyBack(back)
        If _sb IsNot Nothing Then _sb.BackColor = back
        If _topBar IsNot Nothing Then _topBar.BackColor = back
        If _botBar IsNot Nothing Then _botBar.BackColor = back
        ApplyFormatBack(back)
        Invalidate()
    End Sub

    Public Sub SetZoom(zoom As Single)
        If _editor IsNot Nothing AndAlso Math.Abs(_editor.ZoomFactor - zoom) > 0.01F Then _editor.ZoomFactor = zoom
        If _todo IsNot Nothing Then _todo.SetZoom(zoom)
    End Sub


    Public Function SaveNow() As Boolean
        If Not _dirty Then Return False
        If _editor Is Nothing AndAlso _todo Is Nothing Then Return False

        Try
            IO.Directory.CreateDirectory(AppPaths.NotesFolder)
            Dim path As String = AppPaths.NotePath(_meta.FileName)

            If _editor IsNot Nothing AndAlso IsPlainFormat Then
                ' Code and Markdown: UTF-8 text, written in the current protection mode.
                NoteCrypto.WriteAllBytes(path, BlockFormats.EncodeText(PlainContent()))
            ElseIf _editor IsNot Nothing Then
                ' Same RTF bytes as SaveFile(path), written in the current protection mode.
                Using ms As New IO.MemoryStream()
                    _editor.SaveFile(ms, RichTextBoxStreamType.RichText)
                    NoteCrypto.WriteAllBytes(path, ms.ToArray())
                End Using
            ElseIf _todo IsNot Nothing Then
                _todo.SaveToFile(path)
            End If

            _dirty = False
            Return True
        Catch ex As IOException
            ' Temporary lock: the next edit retries.
        Catch ex As UnauthorizedAccessException
            ' No permission: keep in memory.
        End Try

        Return False
    End Function

    Public Sub DeleteFiles()
        _dirty = False
        Try
            Dim path As String = AppPaths.NotePath(_meta.FileName)
            If IO.File.Exists(path) Then IO.File.Delete(path)
        Catch ex As IOException
        Catch ex As UnauthorizedAccessException
        End Try
    End Sub

    ' ---- search ----

    Public ReadOnly Property MatchCount As Integer
        Get
            If _editor IsNot Nothing Then Return _editor.MatchCount
            If _todo IsNot Nothing Then Return _todo.MatchCount
            Return 0
        End Get
    End Property

    Public Function ShowMatches(query As String) As Integer
        If _editor IsNot Nothing Then Return _editor.ShowMatches(query)
        If _todo IsNot Nothing Then Return _todo.ShowMatches(query)
        Return 0
    End Function

    Public Sub ClearMatches()
        If _editor IsNot Nothing Then _editor.ClearMatches()
        If _todo IsNot Nothing Then _todo.ClearMatches()
    End Sub

    Public Sub ClearActiveMatchHighlight()
        If _editor IsNot Nothing Then _editor.ClearActiveMatchHighlight()
        If _todo IsNot Nothing Then _todo.ClearActiveMatchHighlight()
    End Sub

    Public Function RevealMatch(index As Integer) As Point
        If _editor IsNot Nothing Then Return _editor.RevealMatch(index)
        If _todo IsNot Nothing Then Return _todo.RevealMatch(index)
        Return Point.Empty
    End Function

    ' ---- image label ----

    Private ReadOnly Property LabelH As Integer
        Get
            Return Dpi.S(20)
        End Get
    End Property

    Private ReadOnly Property HasLabel As Boolean
        Get
            If _picture Is Nothing Then Return False
            Return Not String.IsNullOrEmpty(_meta.Label) OrElse (_labelBox IsNot Nothing AndAlso _labelBox.Visible)
        End Get
    End Property

    Private Function LabelRect() As Rectangle
        Return New Rectangle(_gripWidth, Math.Max(0, Height - LabelH),
                             Math.Max(10, Width - _gripWidth - Dpi.S(2)), LabelH)
    End Function

    Private Sub BeginLabelEdit()
        If _picture Is Nothing OrElse _locked Then Return
        If _labelBox Is Nothing Then
            _labelBox = New TextBox() With {
                .BorderStyle = BorderStyle.FixedSingle, .Font = New Font("Segoe UI", 8.5F),
                .MaxLength = 80, .Visible = False}
            AddHandler _labelBox.KeyDown,
                Sub(s, e)
                    If e.KeyCode = Keys.Enter Then
                        e.SuppressKeyPress = True
                        EndLabelEdit(True)
                    ElseIf e.KeyCode = Keys.Escape Then
                        e.SuppressKeyPress = True
                        EndLabelEdit(False)
                    End If
                End Sub
            AddHandler _labelBox.LostFocus, Sub(s, e) EndLabelEdit(True)
            Controls.Add(_labelBox)
        End If
        _labelBox.Text = _meta.Label
        _labelBox.Visible = True
        RaiseEvent HeightChanged(Me, EventArgs.Empty)       ' the list gives the label strip its room
        LayoutChildren()
        _labelBox.BringToFront()
        _labelBox.Focus()
        _labelBox.SelectAll()
        Invalidate()

        ' Clicks on the picture, the grip or empty space don't take focus, so LostFocus never
        ' fires for them. Watch for any click outside the box while editing and end the edit.
        If _labelClickFilter Is Nothing Then
            _labelClickFilter = New OutsideClickFilter(_labelBox, Sub() EndLabelEdit(True))
            Application.AddMessageFilter(_labelClickFilter)
        End If
    End Sub

    Private Sub StopLabelClickWatch()
        If _labelClickFilter Is Nothing Then Return
        Application.RemoveMessageFilter(_labelClickFilter)
        _labelClickFilter = Nothing
    End Sub

    Private Sub EndLabelEdit(commit As Boolean)
        StopLabelClickWatch()
        If _labelBox Is Nothing OrElse Not _labelBox.Visible Then Return
        Dim t As String = _labelBox.Text.Trim()
        _labelBox.Visible = False
        If commit AndAlso t <> _meta.Label Then
            _meta.Label = t
            RaiseEvent MetaEdited(Me, EventArgs.Empty)
        End If
        RaiseEvent HeightChanged(Me, EventArgs.Empty)       ' the strip disappears again when there is no label
        LayoutChildren()
        Invalidate()
    End Sub

    Private Sub RemoveLabel()
        If _picture Is Nothing OrElse String.IsNullOrEmpty(_meta.Label) Then Return
        _meta.Label = ""
        RaiseEvent MetaEdited(Me, EventArgs.Empty)
        RaiseEvent HeightChanged(Me, EventArgs.Empty)
        LayoutChildren()
        Invalidate()
    End Sub

    ' ---- long-text collapse / expand ----

    Private ReadOnly Property BarHeight As Integer
        Get
            Return Dpi.S(16)
        End Get
    End Property

    ' Visible text area of a collapsed long block.
    Private ReadOnly Property CollapsedBody As Integer
        Get
            Return Dpi.S(150)
        End Get
    End Property

    Private ReadOnly Property ScrollWidth As Integer
        Get
            Return Dpi.S(10)
        End Get
    End Property

    ' Largest text area an expanded block may take. Windows cannot show a control taller than
    ' about 32,767 px, and a block taller than the screen is no use anyway: beyond this the
    ' text scrolls inside the block (custom scrollbar on the right).
    Private ReadOnly Property ExpandedMax As Integer
        Get
            Dim h As Integer = Dpi.S(700)
            Dim scr As Screen = Screen.PrimaryScreen
            If scr IsNot Nothing Then h = scr.WorkingArea.Height
            Return Math.Max(Dpi.S(260), CInt(h * 0.7))
        End Get
    End Property

    Private ReadOnly Property IsLong As Boolean
        Get
            Return _editor IsNot Nothing AndAlso _contentH > CollapsedBody + Dpi.S(24)
        End Get
    End Property

    Private Sub LayoutChildren()
        Dim w As Integer = Math.Max(10, Width - _gripWidth - Dpi.S(2))

        If _editor Is Nothing Then
            If _picture IsNot Nothing Then
                Dim lh As Integer = If(HasLabel AndAlso Height >= Dpi.S(50), LabelH, 0)
                _picture.SetBounds(_gripWidth, 0, w, Math.Max(10, Height - lh))
                If _labelBox IsNot Nothing AndAlso _labelBox.Visible Then
                    _labelBox.SetBounds(_gripWidth, Math.Max(0, Height - LabelH + 1), w, LabelH - 2)
                End If
            ElseIf _todo IsNot Nothing Then
                _todo.SetBounds(_gripWidth, 0, w, Math.Max(Dpi.S(24), Height))
            End If
            Return
        End If

        If _sb Is Nothing Then Return

        ' A code block's language strip sits on top; everything else is laid out below it.
        Dim top As Integer = StripH
        If _strip IsNot Nothing Then _strip.SetBounds(_gripWidth, 0, w, top)
        ' While another block is being dragged every row is squeezed small: no bars then.
        Dim showBars As Boolean = IsLong AndAlso Height >= Dpi.S(70) + top
        Dim barH As Integer = If(showBars, BarHeight, 0)
        ' The scrollbar's width is reserved for any long block (visible or not) so the text
        ' never re-wraps just because the scrollbar appears.
        Dim sbW As Integer = If(IsLong, ScrollWidth, 0)
        Dim viewH As Integer = Math.Max(10, Height - top - 2 * barH)
        If showBars Then
            ' Each block sizes ITSELF. A taller neighbour in the same row must not stretch this block's
            ' text area: that made its Show more / Show less look like they belonged to the other block.
            Dim own As Integer = If(_expanded,
                                    Math.Min(ExpandedMax, Math.Max(Dpi.S(26), _contentH + Dpi.S(4))),
                                    CollapsedBody + Dpi.S(4))
            viewH = Math.Max(10, Math.Min(own, Height - top - 2 * barH))
        End If

        _editor.SetBounds(_gripWidth, top + barH, Math.Max(10, w - sbW), viewH)
        _sb.SetBounds(_gripWidth + w - sbW, top + barH, sbW, viewH)

        _topBar.SetBounds(_gripWidth, top, w, BarHeight)
        _botBar.SetBounds(_gripWidth, top + barH + viewH, w, BarHeight)
        _topBar.PointsUp = _expanded
        _botBar.PointsUp = _expanded
        _topBar.Visible = showBars
        _botBar.Visible = showBars

        UpdateScrollBar()
    End Sub

    ' Syncs the custom scrollbar and the wheel behaviour with the editor.
    Private Sub UpdateScrollBar()
        If _editor Is Nothing OrElse _sb Is Nothing Then Return
        Dim view As Integer = _editor.ClientSize.Height
        Dim scrollable As Boolean = IsLong AndAlso _contentH > view + Dpi.S(2)

        If _sb.Visible <> scrollable Then _sb.Visible = scrollable
        If scrollable Then _sb.SetMetrics(_contentH, view, _editor.ScrollY)

        ' The wheel scrolls the block's own text while there is something to scroll in it;
        ' otherwise it is passed on to the note list.
        _editor.ForwardWheel = Not scrollable
    End Sub

    Private Sub ToggleExpanded(fromBottom As Boolean)
        Dim stack As NoteStack = FindStack()

        ' Show less from the bottom bar: remember where that bar is now, so it stays under the pointer.
        Dim anchorY As Integer = Integer.MinValue
        If stack IsNot Nothing AndAlso _expanded AndAlso fromBottom Then anchorY = stack.ClientYOf(Me, ShownBottom)

        _expanded = Not _expanded
        LayoutChildren()
        Invalidate()
        RaiseEvent HeightChanged(Me, EventArgs.Empty)      ' the list re-lays out synchronously
        If _editor IsNot Nothing Then _editor.ScrollY = 0
        UpdateScrollBar()

        If stack Is Nothing OrElse Not IsHandleCreated Then Return

        ' Scroll now, before anything is painted, so the list never shows an in-between position.
        ' Show more: the whole block comes into view (its top if it is taller than the list).
        ' Show less: the bar stays put, and the collapsed block is never left cut off.
        If anchorY <> Integer.MinValue Then stack.KeepAt(Me, ShownBottom, anchorY)
        stack.RevealSpan(Me, 0, ShownBottom)

        ' The list can still settle afterwards: a scroll bar appearing narrows the cards (queued),
        ' and the text then re-wraps (queued again). Check once more after both have run.
        Dim wanted As Boolean = _expanded
        BeginInvoke(New MethodInvoker(
            Sub()
                If IsDisposed Then Return
                BeginInvoke(New MethodInvoker(
                    Sub()
                        If IsDisposed OrElse _expanded <> wanted Then Return
                        stack.RevealSpan(Me, 0, ShownBottom)
                    End Sub))
            End Sub))
    End Sub

    Private Function FindStack() As NoteStack
        Dim p As Control = Parent
        Do While p IsNot Nothing
            Dim st As NoteStack = TryCast(p, NoteStack)
            If st IsNot Nothing Then Return st
            p = p.Parent
        Loop
        Return Nothing
    End Function

    ' Bottom of what this block actually shows (its own bars), even when a taller neighbour stretches the row.
    Private ReadOnly Property ShownBottom As Integer
        Get
            If _botBar IsNot Nothing AndAlso _botBar.Visible Then Return _botBar.Bottom
            Return Height
        End Get
    End Property

    ' ---- layout ----

    ''' <summary>Makes the editor report its real content size again (raises ContentsResized).</summary>
    Public Sub Remeasure()
        If _editor Is Nothing OrElse Not _editor.IsHandleCreated Then Return
        NativeMethods.SendMessage(_editor.Handle, EM_REQUESTRESIZE, IntPtr.Zero, IntPtr.Zero)
    End Sub

    Private Sub QueueRemeasure()
        If _remeasureQueued OrElse _editor Is Nothing OrElse Not IsHandleCreated Then Return
        _remeasureQueued = True
        BeginInvoke(New MethodInvoker(
            Sub()
                _remeasureQueued = False
                If Not IsDisposed Then Remeasure()
            End Sub))
    End Sub


    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        LayoutChildren()
        If Width <> _lastWidth Then
            _lastWidth = Width
            QueueRemeasure()                    ' the text re-wraps at the new width
        End If
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        If Visible Then
            LayoutChildren()                    ' becoming visible again (note expanded): re-place the children
            QueueRemeasure()                    ' and the size measured while hidden may be stale
        End If
    End Sub


    ' ---- grip painting + drag ----

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim col As Color = If(_hoverGrip, Color.FromArgb(230, _gripColor), Color.FromArgb(110, _gripColor))
        Using br As New SolidBrush(col)
            Dim d As Single = Dpi.S(3)
            Dim cx As Single = _gripWidth / 2.0F
            For row As Integer = 0 To 2
                Dim y As Single = Dpi.S(7) + row * Dpi.S(6)
                g.FillEllipse(br, cx - d - 1.0F, y, d, d)
                g.FillEllipse(br, cx + 1.0F, y, d, d)
            Next
        End Using

        If _picture IsNot Nothing AndAlso Not String.IsNullOrEmpty(_meta.Label) AndAlso
           Not (_labelBox IsNot Nothing AndAlso _labelBox.Visible) AndAlso Height >= Dpi.S(50) Then
            TextRenderer.DrawText(g, _meta.Label, _labelFont, LabelRect(), _gripColor,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                  TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
        End If
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        Cursor = If(_locked, Cursors.Default, Cursors.SizeAll)
    End Sub


    ' ---- grip painting + visual drag initiation ----

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)

        Dim over As Boolean = e.X < _gripWidth

        If over <> _hoverGrip Then
            _hoverGrip = over
            Invalidate()
        End If

        If _dragArmed AndAlso e.Button = MouseButtons.Left AndAlso Not _locked Then

            Dim d As Size = SystemInformation.DragSize

            If Math.Abs(e.X - _dragStart.X) >= d.Width OrElse
           Math.Abs(e.Y - _dragStart.Y) >= d.Height Then

                _dragArmed = False

                ' Notify the owning BlockList.
                ' The BlockList will take over mouse capture and movement.
                RaiseEvent VisualDragStarted(Me, Control.MousePosition)

            End If
        End If
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)

        If e.Button = MouseButtons.Left AndAlso
       e.X < _gripWidth AndAlso Not _locked Then

            _dragArmed = True
            _dragStart = e.Location
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _dragArmed = False
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left AndAlso _picture IsNot Nothing AndAlso Not _locked AndAlso
           HasLabel AndAlso LabelRect().Contains(e.Location) Then BeginLabelEdit()
    End Sub


    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hoverGrip = False
        Invalidate()
    End Sub

    ''' <summary>Lets the owning list receive drops that land on this block or its content.</summary>
    Friend Sub HookDrag(enter As DragEventHandler, over As DragEventHandler,
                        drop As DragEventHandler, leave As EventHandler)
        For Each c As Control In New Control() {Me, _editor, _picture, _sb, _topBar, _botBar, _strip}
            If c Is Nothing Then Continue For
            c.AllowDrop = True
            AddHandler c.DragEnter, enter
            AddHandler c.DragOver, over
            AddHandler c.DragDrop, drop
            AddHandler c.DragLeave, leave
        Next
    End Sub

    ''' <summary>
    ''' For text dropped from outside: the character position under a screen point, and the
    ''' caret line there (in screen coordinates) for the drop indicator. False when this is not
    ''' an editable text block or the point is not over its text area.
    ''' </summary>
    Friend Function TryGetDropCaret(screenPt As Point, ByRef index As Integer, ByRef caret As Rectangle) As Boolean
        If _editor Is Nothing OrElse _locked OrElse Not _editor.Visible OrElse Not _editor.IsHandleCreated Then Return False
        If IsMarkdown AndAlso Not _mdEditing Then Return False     ' the preview isn't the text: drop a new block instead
        Dim p As Point = _editor.PointToClient(screenPt)
        If Not _editor.ClientRectangle.Contains(p) Then Return False

        Dim n As Integer = _editor.TextLength
        Dim lineH As Integer = Math.Max(Dpi.S(12), CInt(_editor.Font.Height * _editor.ZoomFactor))
        Dim i As Integer = 0
        Dim at As Point = Point.Empty
        If n > 0 Then
            i = _editor.GetCharIndexFromPosition(p)
            at = _editor.GetPositionFromCharIndex(i)
            ' Right half of a character, or past the end of the last line: drop after it.
            Dim nextPos As Point = _editor.GetPositionFromCharIndex(Math.Min(i + 1, n))
            If i + 1 <= n AndAlso nextPos.Y = at.Y AndAlso nextPos.X > at.X AndAlso p.X > (at.X + nextPos.X) \ 2 Then
                i += 1
                at = nextPos
            ElseIf i = n - 1 AndAlso p.Y > at.Y + lineH Then
                i = n
                at = New Point(0, at.Y + lineH)
            End If
        End If
        index = i
        caret = _editor.RectangleToScreen(New Rectangle(Math.Max(0, at.X - 1), at.Y, Math.Max(2, Dpi.S(2)), lineH))
        Return True
    End Function

    ''' <summary>Inserts dropped text at a character position, as if it had been typed there.</summary>
    Friend Sub InsertTextAt(index As Integer, text As String)
        If _editor Is Nothing OrElse _locked OrElse String.IsNullOrEmpty(text) Then Return
        _editor.Select(Math.Max(0, Math.Min(index, _editor.TextLength)), 0)
        _editor.SelectedText = text          ' raises TextChanged, so the block saves as usual
    End Sub

    ''' <summary>Fills a new, empty text block with dropped text.</summary>
    Friend Sub SetInitialText(text As String)
        If _editor Is Nothing OrElse String.IsNullOrEmpty(text) Then Return
        If IsPlainFormat Then
            SetInitialPlainText(text)
            Return
        End If
        _editor.Text = text
        _editor.Select(0, 0)
    End Sub

    ' ---- context menu ----

    Private Function AddItem(text As String, onClick As Action, Optional alwaysEnabled As Boolean = False) As ToolStripMenuItem
        Dim it As New ToolStripMenuItem(text)
        If alwaysEnabled Then it.Tag = ReadOnlyTag
        AddHandler it.Click, Sub(s, e) onClick()
        _menu.Items.Add(it)
        Return it
    End Function

    ''' <summary>
    ''' Ends an inline edit when the user clicks anywhere in the app outside the edit box.
    ''' The click itself still goes through; the edit ends right after it.
    ''' </summary>
    Private NotInheritable Class OutsideClickFilter
        Implements IMessageFilter

        Private Const WM_LBUTTONDOWN As Integer = &H201
        Private Const WM_RBUTTONDOWN As Integer = &H204
        Private Const WM_MBUTTONDOWN As Integer = &H207
        Private Const WM_NCLBUTTONDOWN As Integer = &HA1
        Private Const WM_NCRBUTTONDOWN As Integer = &HA4

        Private ReadOnly _box As Control
        Private ReadOnly _onOutside As Action
        Private _pending As Boolean

        Public Sub New(box As Control, onOutside As Action)
            _box = box
            _onOutside = onOutside
        End Sub

        Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
            Select Case m.Msg
                Case WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_MBUTTONDOWN, WM_NCLBUTTONDOWN, WM_NCRBUTTONDOWN
                    If _pending OrElse _box.IsDisposed OrElse Not _box.IsHandleCreated Then Return False
                    If m.HWnd = _box.Handle Then Return False
                    _pending = True
                    ' Not from inside the filter: ending the edit removes this filter.
                    _box.BeginInvoke(_onOutside)
            End Select
            Return False
        End Function
    End Class

    Private Sub BuildMenu()
        _menu = New ContextMenuStrip()

        If _picture IsNot Nothing Then
            AddItem("View full size", Sub() RaiseEvent ViewRequested(Me, EventArgs.Empty), True)
            AddItem("Copy image",
                    Sub()
                        If _picture.Picture IsNot Nothing Then Clipboard.SetImage(_picture.Picture)
                    End Sub, True)
            ' [NEW] Save image as... option (available even when note is locked)
            AddItem("Save image as...", Sub() RaiseEvent SaveImageRequested(Me, EventArgs.Empty), True)
            _labelItem = AddItem("Add label...", Sub() BeginLabelEdit())
            _removeLabelItem = AddItem("Remove label", Sub() RemoveLabel())
            _menu.Items.Add(New ToolStripSeparator())
        End If

        AddItem("Move row up", Sub() RaiseEvent MoveRequested(Me, -1))
        AddItem("Move row down", Sub() RaiseEvent MoveRequested(Me, 1))
        _unpairItem = AddItem("Move to its own row", Sub() RaiseEvent UnpairRequested(Me))
        _menu.Items.Add(New ToolStripSeparator())

        AddKindsMenu("Add below", False)
        _addBeside = AddKindsMenu("Add to the right", True)
        _pasteItem = AddItem("Paste below", Sub() RaiseEvent PasteRequested(Me, EventArgs.Empty))
        If _editor IsNot Nothing Then BuildFormatMenuItems()       ' Turn into text / code / Markdown


        _menu.Items.Add(New ToolStripSeparator())
        AddItem("Delete block", Sub() RaiseEvent DeleteRequested(Me, EventArgs.Empty))

        AddHandler _menu.Opening, AddressOf Menu_Opening
    End Sub

    Private Sub Menu_Opening(sender As Object, e As System.ComponentModel.CancelEventArgs)
        Dim list As BlockList = TryCast(Parent, BlockList)
        Dim canBeside As Boolean = (list Is Nothing) OrElse list.CanAddBeside(Me)
        If _labelItem IsNot Nothing Then
            Dim has As Boolean = Not String.IsNullOrEmpty(_meta.Label)
            _labelItem.Text = If(has, "Edit label...", "Add label...")
            _removeLabelItem.Visible = has
        End If
        _unpairItem.Visible = Not String.IsNullOrEmpty(_meta.RowId)
        _addBeside.Visible = canBeside
        For Each it As ToolStripItem In _menu.Items
            Dim alwaysOn As Boolean = TypeOf it.Tag Is String AndAlso CStr(it.Tag) = ReadOnlyTag
            it.Enabled = alwaysOn OrElse Not _locked
        Next
        _pasteItem.Enabled = Not _locked AndAlso DropImport.CanPaste()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            StopLabelClickWatch()
            If _menu IsNot Nothing Then _menu.Dispose()
            _labelFont.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class

' =============================================================
' Draggable column divider between two side-by-side blocks. A real child control,
' so it paints, hovers and captures the mouse on its own (no hit-testing in the list).
' =============================================================
Friend Class SplitHandle
    Inherits Control

    Public Event DragStarted As EventHandler
    Public Event DragMoved As Action(Of SplitHandle, Integer)
    Public Event DragEnded As EventHandler
    Public Event ResetRequested As EventHandler

    Private _dragging As Boolean
    Private _startScreenX As Integer
    Private _hover As Boolean

    Public Property LeftHost As BlockHost
    Public Property RightHost As BlockHost
    Public Property AccentColor As Color = Color.Goldenrod

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        Cursor = Cursors.VSplit
        TabStop = False
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        If Width < 2 OrElse Height < 6 Then Return
        Dim active As Boolean = _hover OrElse _dragging
        Dim thickness As Integer = If(active, Dpi.S(2), 1)
        Dim x As Integer = (Width - thickness) \ 2
        Dim col As Color = If(active, AccentColor, Color.FromArgb(40, 0, 0, 0))
        Using br As New SolidBrush(col)
            g.FillRectangle(br, x, Dpi.S(2), thickness, Height - Dpi.S(4))
        End Using
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hover = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        _dragging = True
        _startScreenX = Control.MousePosition.X   ' screen coordinates: stable while the handle moves
        RaiseEvent DragStarted(Me, EventArgs.Empty)
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _dragging Then RaiseEvent DragMoved(Me, Control.MousePosition.X - _startScreenX)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If Not _dragging Then Return
        _dragging = False
        RaiseEvent DragEnded(Me, EventArgs.Empty)
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        MyBase.OnMouseDoubleClick(e)
        If e.Button = MouseButtons.Left Then RaiseEvent ResetRequested(Me, EventArgs.Empty)
    End Sub

End Class

' =============================================================
' Vertical stack of rows. Blocks that share a RowId sit side by side (max 3) with
' draggable column splitters. Supports 4-way drag-and-drop docking and image-file drops.
'
' Invariant (kept by NormalizeRows): a RowId is only used by ONE contiguous run of
' 2-3 blocks; a block alone in its run is a plain full-width row with RowId = "".
'
' Visual block dragging (grip drag):
'  - A small fixed-size ghost follows the cursor.
'  - While dragging, every row is shrunk to a compact height so all targets are uniform.
'  - The cursor position inside a target decides the action (no modifier key needed):
'      middle           -> live swap with the target
'      top/bottom band  -> new row above / below the target
'      right band       -> new column to the right of the target
'      left band        -> new column to the left of the target (just inside the grip)
'  - Esc cancels and restores the original arrangement.
' =============================================================
Friend Class BlockList
    Inherits Control

    Public Event LayoutChanged As EventHandler
    Public Event OrderChanged As EventHandler
    ' Images, text files or text dragged in from another app, to add as new blocks at a point.
    Public Event ContentDropped As Action(Of List(Of DropItem), InsertPoint)

    ' Raised around a splitter drag so the owner can hold its height steady meanwhile.
    Public Event InteractionStarted As EventHandler
    Public Event InteractionEnded As EventHandler

    ' =========================================================
    ' Visual block dragging
    ' =========================================================

    Private _dragHost As BlockHost
    Private _dragGhost As DragGhost

    Private _dragOriginalBounds As Rectangle

    Private _dragTarget As BlockHost
    Private _dragTargetSide As DropSide

    Private _dragHasTarget As Boolean
    Private _visualDragging As Boolean

    Private _dragStay As Boolean          ' cursor is over the dragged block's own slot / a swap zone
    Private _dragSwapped As Boolean       ' at least one live swap happened this drag
    Private _swapLock As BlockHost        ' target just swapped; no re-swap until the cursor leaves it

    Private _compact As Boolean           ' rows are shrunk to CompactHeight while a drag is active
    Private ReadOnly _final As New Dictionary(Of BlockHost, Rectangle)()   ' laid-out bounds (ignores slide animation)


    Private Structure SlotInfo
        Public Host As BlockHost
        Public RowId As String
        Public Weight As Single
    End Structure
    Private _dragSnapshot As New List(Of SlotInfo)()

    ' sliding animation for blocks that move while another is dragged
    Private ReadOnly _slide As New Dictionary(Of BlockHost, Point)()
    Private ReadOnly _slideTimer As New Timer() With {.Interval = 15}

    Private Enum DropSide
        Above
        Below
        Left
        Right
    End Enum

    Private Const MaxColumns As Integer = 3
    Private Const GripZone As Integer = 14            ' same as BlockHost's grip width (DIP)

    Private ReadOnly Property CompactHeight As Integer
        Get
            Return Dpi.S(40)
        End Get
    End Property

    Private ReadOnly Property GhostSize As Size
        Get
            Return New Size(Dpi.S(120), Dpi.S(36))
        End Get
    End Property

    Private ReadOnly _hosts As New List(Of BlockHost)()
    Private ReadOnly _handles As New List(Of SplitHandle)()
    Private ReadOnly _indicator As New Panel()
    ' What the current outside drag carries (worked out once per drag, not on every DragOver).
    Private _peekData As IDataObject
    Private _peekContent As DropContent
    Private _layouting As Boolean
    Private _again As Boolean
    Private _accent As Color = Color.Goldenrod

    ' splitter drag state
    Private _dragLeftW As Integer
    Private _dragRightW As Integer
    Private _dragLeftWeight As Single
    Private _dragRightWeight As Single

    Public Property Locked As Boolean

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer, True)
        AllowDrop = True
        TabStop = False
        _indicator.Visible = False
        _indicator.BackColor = _accent
        AddHandler _slideTimer.Tick, AddressOf SlideTick
        Controls.Add(_indicator)
    End Sub

    Private ReadOnly Property RowGap As Integer
        Get
            Return Dpi.S(6)
        End Get
    End Property

    Private ReadOnly Property ColGap As Integer
        Get
            Return Dpi.S(8)
        End Get
    End Property

    Private ReadOnly Property MinColumn As Integer
        Get
            Return Dpi.S(60)
        End Get
    End Property

    Public Property AccentColor As Color
        Get
            Return _accent
        End Get
        Set(value As Color)
            _accent = value
            _indicator.BackColor = value
            For Each h As SplitHandle In _handles
                h.AccentColor = value
            Next
        End Set
    End Property

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        If Visible AndAlso Not _visualDragging Then
            DoLayout()
            For Each h As BlockHost In _hosts
                h.Invalidate(True)
            Next
        End If
    End Sub
    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _slideTimer.Stop()
            _slideTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ' ---- live swap ----

    Private Sub SwapHosts(a As BlockHost, b As BlockHost)
        Dim i As Integer = _hosts.IndexOf(a)
        Dim j As Integer = _hosts.IndexOf(b)
        If i < 0 OrElse j < 0 OrElse i = j Then Return

        _hosts(i) = b
        _hosts(j) = a

        ' The slot (row membership + column weight) stays; only the occupants change.
        Dim rid As String = a.Meta.RowId
        a.Meta.RowId = b.Meta.RowId
        b.Meta.RowId = rid
        Dim w As Single = a.Meta.WidthWeight
        a.Meta.WidthWeight = b.Meta.WidthWeight
        b.Meta.WidthWeight = w

        DoLayout()
    End Sub

    ' ---- final (laid-out) positions: independent of the slide animation ----

    Private Function Slot(h As BlockHost) As Rectangle
        Dim r As Rectangle
        Return If(_final.TryGetValue(h, r), r, h.Bounds)
    End Function

    ''' <summary>The block under a (clamped) point, using final layout positions.</summary>
    Private Function HitBlock(q As Point) As BlockHost
        Dim rows As List(Of Row) = BuildRows()
        If rows.Count = 0 Then Return Nothing

        For Each r As Row In rows
            If q.Y < Slot(r.Members(0)).Bottom + RowGap \ 2 Then
                For Each m As BlockHost In r.Members
                    If q.X < Slot(m).Right + ColGap \ 2 Then Return m
                Next
                Return r.Members(r.Members.Count - 1)
            End If
        Next

        Dim lastRow As Row = rows(rows.Count - 1)
        Return lastRow.Members(lastRow.Members.Count - 1)
    End Function

    ''' <summary>Nothing = swap (middle of the block); otherwise the side to dock on.</summary>
    Private Function Classify(q As Point, t As BlockHost, allowColumns As Boolean) As DropSide?
        Dim r As Rectangle = Slot(t)
        Dim bx As Integer = Math.Min(Dpi.S(30), r.Width \ 4)
        Dim by As Integer = Math.Max(Dpi.S(6), r.Height \ 5)
        Dim grip As Integer = Dpi.S(GripZone)

        If allowColumns Then
            If q.X >= r.Right - bx Then Return DropSide.Right
            If q.X >= r.Left + grip AndAlso q.X < r.Left + grip + bx Then Return DropSide.Left
        End If

        If q.Y < r.Top + by Then Return DropSide.Above
        If q.Y >= r.Bottom - by Then Return DropSide.Below
        Return Nothing
    End Function

    ''' <summary>How many other blocks share the target's row (not counting the dragged one).</summary>
    Private Function RowOthers(t As BlockHost, dragged As BlockHost) As Integer
        Dim rid As String = t.Meta.RowId
        If rid.Length = 0 Then Return If(t Is dragged, 0, 1)
        Return _hosts.Where(Function(h) h.Meta.RowId = rid AndAlso h IsNot dragged).Count()
    End Function

    ' ---- placement with optional sliding ----

    Private Sub PlaceHost(h As BlockHost, x As Integer, y As Integer, w As Integer, ht As Integer)
        _final(h) = New Rectangle(x, y, w, ht)

        If _visualDragging AndAlso h IsNot _dragHost AndAlso h.Visible Then
            If h.Width <> w OrElse h.Height <> ht Then h.Size = New Size(w, ht)
            Dim t As New Point(x, y)
            If h.Location <> t Then
                _slide(h) = t
                If Not _slideTimer.Enabled Then _slideTimer.Start()
            Else
                _slide.Remove(h)
            End If
        Else
            _slide.Remove(h)
            h.SetBounds(x, y, w, ht)
        End If
    End Sub

    Private Sub SlideTick(sender As Object, e As EventArgs)
        If _slide.Count = 0 Then
            _slideTimer.Stop()
            Return
        End If
        For Each kv As KeyValuePair(Of BlockHost, Point) In _slide.ToList()
            Dim h As BlockHost = kv.Key
            Dim t As Point = kv.Value
            Dim dx As Integer = t.X - h.Left
            Dim dy As Integer = t.Y - h.Top
            If Math.Abs(dx) <= 2 AndAlso Math.Abs(dy) <= 2 Then
                h.Location = t
                _slide.Remove(h)
            Else
                Dim sx As Integer = If(dx = 0, 0, Math.Sign(dx) * Math.Max(1, CInt(Math.Abs(dx) * 0.35)))
                Dim sy As Integer = If(dy = 0, 0, Math.Sign(dy) * Math.Max(1, CInt(Math.Abs(dy) * 0.35)))
                h.Location = New Point(h.Left + sx, h.Top + sy)
            End If
        Next
    End Sub

    Private Sub StopSliding()
        _slideTimer.Stop()
        _slide.Clear()
    End Sub

    Protected Overrides Sub OnBackColorChanged(e As EventArgs)
        MyBase.OnBackColorChanged(e)
        For Each h As SplitHandle In _handles
            h.BackColor = BackColor
        Next
    End Sub

    ' =========================================================
    ' Block collection
    ' =========================================================

    Public ReadOnly Property Hosts As IReadOnlyList(Of BlockHost)
        Get
            Return _hosts
        End Get
    End Property

    Public Function IndexOf(host As BlockHost) As Integer
        Return _hosts.IndexOf(host)
    End Function

    Private Function CountInRow(rowId As String) As Integer
        If String.IsNullOrEmpty(rowId) Then Return 1
        Return _hosts.Where(Function(h) h.Meta.RowId = rowId).Count()
    End Function

    ''' <summary>True if another block may be placed beside this one.</summary>
    Public Function CanAddBeside(host As BlockHost) As Boolean
        Return CountInRow(host.Meta.RowId) < MaxColumns
    End Function

    ''' <summary>Loads the saved blocks in one go. Rows are normalised once at the end,
    ''' not per block, otherwise the first member of a row looks "alone" and loses its RowId.</summary>
    Public Sub LoadHosts(hosts As IEnumerable(Of BlockHost))
        For Each h As BlockHost In hosts
            Attach(h)
            _hosts.Add(h)
        Next
        NormalizeRows()
        DoLayout()
    End Sub

    Public Sub AddHost(host As BlockHost, at As InsertPoint)
        Dim index As Integer = at.Index
        Dim rowId As String = at.RowId
        If index < 0 OrElse index > _hosts.Count Then index = _hosts.Count

        If rowId.Length > 0 AndAlso CountInRow(rowId) >= MaxColumns Then
            ' Row is full: continue underneath it instead.
            index = LastIndexOfRowId(rowId) + 1
            rowId = ""
        ElseIf rowId.Length = 0 AndAlso index > 0 AndAlso index < _hosts.Count Then
            ' Never split an existing row in the middle.
            Dim before As String = _hosts(index - 1).Meta.RowId
            If before.Length > 0 AndAlso before = _hosts(index).Meta.RowId Then
                index = LastIndexOfRowId(before) + 1
            End If
        End If

        host.Meta.RowId = rowId
        host.Meta.WidthWeight = 1.0F
        Attach(host)
        _hosts.Insert(index, host)
        If rowId.Length > 0 Then ResetWeights(rowId)
        NormalizeRows()
        DoLayout()
    End Sub

    Public Sub RemoveHost(host As BlockHost)
        _hosts.Remove(host)
        _final.Remove(host)
        _slide.Remove(host)
        Controls.Remove(host)
        NormalizeRows()
        DoLayout()
    End Sub

    ''' <summary>Puts a new host in the place of an old one (a block turned into another format).</summary>
    Public Sub ReplaceHost(oldHost As BlockHost, newHost As BlockHost)
        Dim i As Integer = _hosts.IndexOf(oldHost)
        If i < 0 Then Return
        _final.Remove(oldHost)
        _slide.Remove(oldHost)
        Controls.Remove(oldHost)
        Attach(newHost)
        _hosts(i) = newHost
        DoLayout()
    End Sub

    Private Sub Attach(host As BlockHost)

        host.HookDrag(AddressOf List_DragEnterOver,
                  AddressOf List_DragEnterOver,
                  AddressOf List_DragDrop,
                  AddressOf List_DragLeave)

        AddHandler host.VisualDragStarted, AddressOf Host_VisualDragStarted

        AddHandler host.HeightChanged,
        Sub(s, e) DoLayout()

        Controls.Add(host)

    End Sub

    ' =========================================================
    ' Rows
    ' =========================================================

    Private Class Row
        Public ReadOnly Members As New List(Of BlockHost)()
    End Class

    Private Function BuildRows() As List(Of Row)
        Dim rows As New List(Of Row)()
        Dim i As Integer = 0
        While i < _hosts.Count
            Dim row As New Row()
            row.Members.Add(_hosts(i))
            Dim rid As String = _hosts(i).Meta.RowId
            While rid.Length > 0 AndAlso i + 1 < _hosts.Count AndAlso _hosts(i + 1).Meta.RowId = rid
                i += 1
                row.Members.Add(_hosts(i))
            End While
            rows.Add(row)
            i += 1
        End While
        Return rows
    End Function

    Private Shared Function NewRowId() As String
        Return Guid.NewGuid().ToString("N").Substring(0, 8)
    End Function

    Private Function FirstIndexOfRow(index As Integer) As Integer
        Dim rid As String = _hosts(index).Meta.RowId
        If rid.Length = 0 Then Return index
        While index > 0 AndAlso _hosts(index - 1).Meta.RowId = rid
            index -= 1
        End While
        Return index
    End Function

    Private Function LastIndexOfRow(index As Integer) As Integer
        Dim rid As String = _hosts(index).Meta.RowId
        If rid.Length = 0 Then Return index
        While index + 1 < _hosts.Count AndAlso _hosts(index + 1).Meta.RowId = rid
            index += 1
        End While
        Return index
    End Function

    Private Function LastIndexOfRowId(rowId As String) As Integer
        For i As Integer = _hosts.Count - 1 To 0 Step -1
            If _hosts(i).Meta.RowId = rowId Then Return i
        Next
        Return _hosts.Count - 1
    End Function

    Private Sub ResetWeights(rowId As String)
        For Each h As BlockHost In _hosts
            If h.Meta.RowId = rowId Then h.Meta.WidthWeight = 1.0F
        Next
    End Sub

    Private Function EnsureRowId(host As BlockHost) As String
        If host.Meta.RowId.Length = 0 Then
            host.Meta.RowId = NewRowId()
            host.Meta.WidthWeight = 1.0F
        End If
        Return host.Meta.RowId
    End Function

    ''' <summary>Restores the invariant described on the class.</summary>
    Public Sub NormalizeRows()
        Dim used As New HashSet(Of String)(StringComparer.Ordinal)
        Dim i As Integer = 0
        While i < _hosts.Count
            Dim h As BlockHost = _hosts(i)
            If h.Meta.RowId Is Nothing Then h.Meta.RowId = ""
            Dim rid As String = h.Meta.RowId

            If rid.Length = 0 Then
                h.Meta.WidthWeight = 1.0F
                i += 1
                Continue While
            End If

            Dim j As Integer = i
            While j + 1 < _hosts.Count AndAlso _hosts(j + 1).Meta.RowId = rid
                j += 1
            End While

            If used.Contains(rid) Then
                ' The same id was reused by a later, separate run: give this run its own id.
                rid = NewRowId()
                For k As Integer = i To j
                    _hosts(k).Meta.RowId = rid
                Next
            End If
            used.Add(rid)

            If j - i + 1 > MaxColumns Then
                ' Too many columns: the overflow becomes its own row.
                Dim overflow As String = NewRowId()
                For k As Integer = i + MaxColumns To j
                    _hosts(k).Meta.RowId = overflow
                Next
                j = i + MaxColumns - 1
            End If

            If j = i Then
                h.Meta.RowId = ""
                h.Meta.WidthWeight = 1.0F
            Else
                For k As Integer = i To j
                    If _hosts(k).Meta.WidthWeight <= 0.05F OrElse Single.IsNaN(_hosts(k).Meta.WidthWeight) Then
                        _hosts(k).Meta.WidthWeight = 1.0F
                    End If
                Next
            End If
            i = j + 1
        End While
    End Sub

    ''' <summary>Where to insert a new block next to an existing one.</summary>
    Public Function PointNextTo(host As BlockHost, beside As Boolean) As InsertPoint
        Dim idx As Integer = _hosts.IndexOf(host)
        If beside AndAlso CanAddBeside(host) Then
            Return New InsertPoint(idx + 1, EnsureRowId(host))
        End If
        Return New InsertPoint(LastIndexOfRow(idx) + 1, "")
    End Function

    ''' <summary>Moves the whole row containing host up (-1) or down (+1).</summary>
    Public Sub MoveRow(host As BlockHost, delta As Integer)
        Dim rows As List(Of Row) = BuildRows()
        Dim r As Integer = rows.FindIndex(Function(x) x.Members.Contains(host))
        Dim target As Integer = r + delta
        If r < 0 OrElse target < 0 OrElse target >= rows.Count Then Return

        Dim moving As Row = rows(r)
        rows.RemoveAt(r)
        rows.Insert(target, moving)
        _hosts.Clear()
        For Each row As Row In rows
            _hosts.AddRange(row.Members)
        Next
        DoLayout()
        RaiseEvent OrderChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Takes a block out of its shared row and puts it in a row of its own below it.</summary>
    Public Sub Unpair(host As BlockHost)
        Dim oldRow As String = host.Meta.RowId
        If oldRow.Length = 0 Then Return
        _hosts.Remove(host)
        host.Meta.RowId = ""
        host.Meta.WidthWeight = 1.0F
        _hosts.Insert(LastIndexOfRowId(oldRow) + 1, host)
        NormalizeRows()
        DoLayout()
        RaiseEvent OrderChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>Re-docks a dragged block relative to a target block.</summary>
    Private Sub MoveBlock(dragged As BlockHost, target As BlockHost, side As DropSide)
        If dragged Is target Then Return
        _hosts.Remove(dragged)
        Dim ti As Integer = _hosts.IndexOf(target)
        Dim rowId As String = ""
        Dim insertAt As Integer

        Select Case side
            Case DropSide.Left
                rowId = EnsureRowId(target)
                insertAt = ti
            Case DropSide.Right
                rowId = EnsureRowId(target)
                insertAt = ti + 1
            Case DropSide.Above
                insertAt = FirstIndexOfRow(ti)
            Case Else
                insertAt = LastIndexOfRow(ti) + 1
        End Select

        dragged.Meta.RowId = rowId
        dragged.Meta.WidthWeight = 1.0F
        _hosts.Insert(insertAt, dragged)
        If rowId.Length > 0 Then ResetWeights(rowId)
        NormalizeRows()
        dragged.Visible = True
        DoLayout()
        RaiseEvent OrderChanged(Me, EventArgs.Empty)
    End Sub

    ' =========================================================
    ' Layout
    ' ========================================================= 

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        DoLayout()
    End Sub

    Private Sub SetRedraw(enabled As Boolean)
        If IsHandleCreated Then
            NativeMethods.SendMessage(Handle, NativeMethods.WM_SETREDRAW, New IntPtr(If(enabled, 1, 0)), IntPtr.Zero)
        End If
    End Sub

    Public Sub DoLayout()
        If _layouting Then
            _again = True
            Return
        End If

        _layouting = True
        Dim before As Integer = Height
        Try
            Dim pass As Integer = 0
            Do
                _again = False
                pass += 1
                LayoutPass()
            Loop While _again AndAlso pass < 4
        Finally
            _layouting = False
            Invalidate()                 ' children repaint themselves; no forced full-tree repaint
        End Try
        ' Only tell the owner when the height really changed (it re-flows the whole stack).
        If Height <> before Then RaiseEvent LayoutChanged(Me, EventArgs.Empty)
    End Sub

    Private Sub LayoutPass()
        Dim rows As List(Of Row) = BuildRows()
        Dim y As Integer = 0
        Dim handleIndex As Integer = 0

        For Each row As Row In rows
            Dim cols As Integer = row.Members.Count
            Dim widths As Integer() = ColumnWidths(row.Members, Width - ColGap * (cols - 1))

            ' Width first: an image's preferred height depends on its width.
            Dim rowH As Integer = 0
            For c As Integer = 0 To cols - 1
                If row.Members(c).Width <> widths(c) Then row.Members(c).Width = widths(c)
                rowH = Math.Max(rowH, row.Members(c).PreferredHeight)
            Next

            ' While dragging, every row is the same small height: uniform, easy targets.
            If _compact Then rowH = Math.Min(rowH, CompactHeight)

            Dim x As Integer = 0
            For c As Integer = 0 To cols - 1
                PlaceHost(row.Members(c), x, y, widths(c), rowH)
                x += widths(c)
                If c < cols - 1 Then
                    PlaceHandle(handleIndex, row.Members(c), row.Members(c + 1), x, y, rowH)
                    handleIndex += 1
                    x += ColGap
                End If
            Next
            y += rowH + RowGap
        Next

        If rows.Count > 0 Then y -= RowGap
        TrimHandles(handleIndex)
        If Height <> y Then Height = Math.Max(0, y)
    End Sub

    Private Function ColumnWidths(members As List(Of BlockHost), available As Integer) As Integer()
        Dim n As Integer = members.Count
        available = Math.Max(MinColumn * n, available)
        Dim totalWeight As Single = 0.0F
        For Each m As BlockHost In members
            totalWeight += m.Meta.WidthWeight
        Next

        Dim result(n - 1) As Integer
        Dim used As Integer = 0
        For c As Integer = 0 To n - 1
            If c = n - 1 Then
                result(c) = Math.Max(MinColumn, available - used)
            Else
                result(c) = Math.Max(MinColumn, CInt(Math.Round(available * (members(c).Meta.WidthWeight / totalWeight))))
            End If
            used += result(c)
        Next
        Return result
    End Function

    Private Sub PlaceHandle(index As Integer, left As BlockHost, right As BlockHost,
                            x As Integer, y As Integer, h As Integer)
        Dim handle As SplitHandle
        If index < _handles.Count Then
            handle = _handles(index)
        Else
            handle = New SplitHandle() With {.AccentColor = _accent, .BackColor = BackColor}
            AddHandler handle.DragStarted, AddressOf Handle_DragStarted
            AddHandler handle.DragMoved, AddressOf Handle_DragMoved
            AddHandler handle.DragEnded, AddressOf Handle_DragEnded
            AddHandler handle.ResetRequested, AddressOf Handle_Reset
            _handles.Add(handle)
            Controls.Add(handle)
        End If
        handle.LeftHost = left
        handle.RightHost = right
        handle.Enabled = Not Locked
        handle.SetBounds(x, y, ColGap, h)
        handle.Visible = Not _compact
    End Sub

    Private Sub TrimHandles(used As Integer)
        For i As Integer = _handles.Count - 1 To used Step -1
            Dim h As SplitHandle = _handles(i)
            _handles.RemoveAt(i)
            Controls.Remove(h)
            h.Dispose()
        Next
    End Sub

    ' =========================================================
    ' Column splitters
    ' =========================================================

    Private Sub Handle_DragStarted(sender As Object, e As EventArgs)
        Dim h As SplitHandle = DirectCast(sender, SplitHandle)

        RaiseEvent InteractionStarted(Me, EventArgs.Empty)

        _dragLeftW = h.LeftHost.Width
        _dragRightW = h.RightHost.Width
        _dragLeftWeight = h.LeftHost.Meta.WidthWeight
        _dragRightWeight = h.RightHost.Meta.WidthWeight
    End Sub

    Private Sub Handle_DragMoved(h As SplitHandle, dx As Integer)
        Dim total As Integer = _dragLeftW + _dragRightW
        If total < MinColumn * 2 Then Return
        Dim newLeft As Integer = Math.Max(MinColumn, Math.Min(total - MinColumn, _dragLeftW + dx))
        Dim weightSum As Single = _dragLeftWeight + _dragRightWeight
        Dim leftWeight As Single = weightSum * newLeft / total
        Dim rightWeight As Single = weightSum - leftWeight
        If Math.Abs(h.LeftHost.Meta.WidthWeight - leftWeight) < 0.001F Then Return
        h.LeftHost.Meta.WidthWeight = leftWeight
        h.RightHost.Meta.WidthWeight = rightWeight
        DoLayout()
    End Sub

    Private Sub Handle_DragEnded(sender As Object, e As EventArgs)

        RaiseEvent InteractionEnded(Me, EventArgs.Empty)
        RaiseEvent OrderChanged(Me, EventArgs.Empty)     ' persists the new weights
    End Sub

    Private Sub Handle_Reset(sender As Object, e As EventArgs)
        Dim h As SplitHandle = DirectCast(sender, SplitHandle)
        Dim avg As Single = (h.LeftHost.Meta.WidthWeight + h.RightHost.Meta.WidthWeight) / 2.0F
        h.LeftHost.Meta.WidthWeight = avg
        h.RightHost.Meta.WidthWeight = avg
        DoLayout()
        RaiseEvent OrderChanged(Me, EventArgs.Empty)
    End Sub

    ' =========================================================
    ' Drag and drop (blocks moved inside the note; images, text files and text from outside)
    ' =========================================================

    Private Function DraggedBlock(e As DragEventArgs) As BlockHost
        If Not e.Data.GetDataPresent(GetType(BlockHost)) Then Return Nothing
        Dim h As BlockHost = TryCast(e.Data.GetData(GetType(BlockHost)), BlockHost)
        Return If(h IsNot Nothing AndAlso _hosts.Contains(h), h, Nothing)
    End Function

    ''' <summary>What an outside drag would add (cached for the drag in progress).</summary>
    Private Function OutsideContent(e As DragEventArgs) As DropContent
        If e.Data IsNot _peekData Then
            _peekData = e.Data
            _peekContent = DropImport.Peek(e.Data)
        End If
        Return _peekContent
    End Function

    ''' <summary>
    ''' For a drag that carries only text: the text block and character position it would be
    ''' inserted at. False when the pointer is not over a text block's text, or is in a side
    ''' zone (dropping there creates a new block beside it instead).
    ''' </summary>
    Private Function TextTarget(screenPt As Point, ByRef host As BlockHost, ByRef index As Integer,
                                ByRef caret As Rectangle) As Boolean
        Dim client As Point = PointToClient(screenPt)
        Dim located As BlockHost = Nothing
        Dim side As DropSide
        If Not Locate(client, Nothing, located, side) Then Return False
        If side = DropSide.Left OrElse side = DropSide.Right Then Return False
        For Each candidate As BlockHost In _hosts
            If candidate.Visible AndAlso candidate.Editor IsNot Nothing AndAlso
               candidate.Bounds.Contains(client) AndAlso
               candidate.TryGetDropCaret(screenPt, index, caret) Then
                host = candidate
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>
    ''' Works out which block the cursor is over and which side of it a drop would dock to.
    ''' Returns False when the cursor is below the last row (= append as a new row).
    ''' Used for images, files and text dropped from outside the app.
    ''' </summary>
    Private Function Locate(clientPoint As Point, dragged As BlockHost,
                            ByRef host As BlockHost, ByRef side As DropSide) As Boolean
        For Each row As Row In BuildRows()
            Dim first As BlockHost = row.Members(0)
            If clientPoint.Y >= first.Bottom + RowGap \ 2 Then Continue For

            Dim target As BlockHost = HostAtX(row, clientPoint.X)
            Dim others As Integer = row.Members.Where(Function(m) m IsNot dragged).Count()
            If target Is dragged Then target = row.Members.FirstOrDefault(Function(m) m IsNot dragged)
            If target Is Nothing Then target = dragged

            If target IsNot dragged AndAlso others < MaxColumns Then
                Dim zone As Integer = Math.Min(Dpi.S(44), target.Width \ 4)
                If clientPoint.X < target.Left + zone Then
                    host = target
                    side = DropSide.Left
                    Return True
                ElseIf clientPoint.X >= target.Right - zone Then
                    host = target
                    side = DropSide.Right
                    Return True
                End If
            End If

            host = target
            side = If(clientPoint.Y < first.Top + first.Height \ 2, DropSide.Above, DropSide.Below)
            Return True
        Next
        Return False
    End Function

    Private Shared Function HostAtX(row As Row, x As Integer) As BlockHost
        For Each m As BlockHost In row.Members
            If x < m.Right + 4 Then Return m
        Next
        Return row.Members(row.Members.Count - 1)
    End Function

    Private Sub ShowIndicator(host As BlockHost, side As DropSide)
        Dim hr As Rectangle = Slot(host)
        Dim t As Integer = Math.Max(2, Dpi.S(3))
        Dim r As Rectangle
        Select Case side
            Case DropSide.Left
                r = New Rectangle(Math.Max(0, hr.Left - t), hr.Top, t, hr.Height)
            Case DropSide.Right
                r = New Rectangle(Math.Min(Width - t, hr.Right - 1), hr.Top, t, hr.Height)
            Case DropSide.Above
                r = New Rectangle(0, Math.Max(0, hr.Top - RowGap \ 2 - t \ 2), Width, t)
            Case Else
                r = New Rectangle(0, Math.Min(Height - t, hr.Bottom + RowGap \ 2 - t \ 2), Width, t)
        End Select
        _indicator.Bounds = r
        _indicator.Visible = True
        _indicator.BringToFront()
    End Sub


    ' =========================================================
    ' Mouse handling while the floating preview is active
    ' =========================================================

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)

        MyBase.OnMouseMove(e)

        If _visualDragging Then
            UpdateVisualDrag(Control.MousePosition)
        End If

    End Sub


    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)

        MyBase.OnMouseUp(e)

        If _visualDragging AndAlso e.Button = MouseButtons.Left Then
            EndVisualDrag(Control.MousePosition)
        End If

    End Sub


    Protected Overrides Function ProcessCmdKey(
    ByRef msg As Message,
    keyData As Keys
) As Boolean

        If _visualDragging AndAlso keyData = Keys.Escape Then
            CancelVisualDrag()
            Return True
        End If

        Return MyBase.ProcessCmdKey(msg, keyData)

    End Function


    Private Sub ShowEndIndicator()
        If _hosts.Count = 0 Then Return
        Dim t As Integer = Math.Max(2, Dpi.S(3))
        _indicator.Bounds = New Rectangle(0, Math.Max(0, Height - t), Width, t)
        _indicator.Visible = True
        _indicator.BringToFront()
    End Sub

    Private Sub List_DragEnterOver(sender As Object, e As DragEventArgs)
        Dim dragged As BlockHost = DraggedBlock(e)
        Dim content As DropContent = If(dragged Is Nothing, OutsideContent(e), DropContent.None)
        If Locked OrElse (dragged Is Nothing AndAlso content = DropContent.None) Then
            e.Effect = DragDropEffects.None
            _indicator.Visible = False
            Return
        End If
        ' Copy, never Move, for outside drags: a Move would make the source app delete its text.
        e.Effect = If(dragged IsNot Nothing, DragDropEffects.Move, DragDropEffects.Copy)

        ' Text over a text block's text goes in at the character under the pointer.
        If content = DropContent.Text Then
            Dim target As BlockHost = Nothing
            Dim idx As Integer
            Dim caret As Rectangle
            If TextTarget(New Point(e.X, e.Y), target, idx, caret) Then
                _indicator.Bounds = RectangleToClient(caret)
                _indicator.Visible = True
                _indicator.BringToFront()
                Return
            End If
        End If

        Dim host As BlockHost = Nothing
        Dim side As DropSide
        If Locate(PointToClient(New Point(e.X, e.Y)), dragged, host, side) Then
            ShowIndicator(host, side)
        Else
            ShowEndIndicator()
        End If
    End Sub

    Private Sub List_DragLeave(sender As Object, e As EventArgs)
        ' Moving between child controls raises DragLeave too; only hide when truly outside.
        If Not ClientRectangle.Contains(PointToClient(Control.MousePosition)) Then
            _indicator.Visible = False
            _peekData = Nothing
        End If
    End Sub

    Private Sub List_DragDrop(sender As Object, e As DragEventArgs)
        _indicator.Visible = False
        _peekData = Nothing
        If Locked Then Return

        Dim screenPt As New Point(e.X, e.Y)
        Dim dragged As BlockHost = DraggedBlock(e)
        Dim host As BlockHost = Nothing
        Dim side As DropSide
        Dim found As Boolean = Locate(PointToClient(screenPt), dragged, host, side)

        If dragged IsNot Nothing Then
            If found Then
                MoveBlock(dragged, host, side)
            Else
                MoveToEnd(dragged)
            End If
            Return
        End If

        ' From another app. Read everything now, while the source still holds the data.
        Dim items As List(Of DropItem) = DropImport.Extract(e.Data)
        If items.Count = 0 Then Return

        If items.All(Function(it) it.Kind = DropItemKind.Text) Then
            Dim target As BlockHost = Nothing
            Dim idx As Integer
            Dim caret As Rectangle
            If TextTarget(screenPt, target, idx, caret) Then
                target.InsertTextAt(idx, String.Join(Environment.NewLine & Environment.NewLine,
                                                     items.Select(Function(it) it.Text)))
                Return
            End If
        End If

        ' Add the blocks once the drop has returned, so the source app is not kept waiting.
        Dim at As InsertPoint = If(found, PointFor(host, side), InsertPoint.AtEnd)
        BeginInvoke(New Action(Sub() RaiseEvent ContentDropped(items, at)))
    End Sub

    ''' <summary>
    ''' Lets another control (the padding around the list, the footer) take drops as if they
    ''' landed on the list: above the first block, below the last, and so on.
    ''' </summary>
    Friend Sub AcceptDropsOn(c As Control)
        c.AllowDrop = True
        AddHandler c.DragEnter, AddressOf List_DragEnterOver
        AddHandler c.DragOver, AddressOf List_DragEnterOver
        AddHandler c.DragDrop, AddressOf List_DragDrop
        AddHandler c.DragLeave, AddressOf List_DragLeave
    End Sub

    Private Sub MoveToEnd(dragged As BlockHost)
        If _hosts.Count = 0 Then Return
        If _hosts(_hosts.Count - 1) Is dragged AndAlso dragged.Meta.RowId.Length = 0 Then Return
        _hosts.Remove(dragged)
        dragged.Meta.RowId = ""
        dragged.Meta.WidthWeight = 1.0F
        _hosts.Add(dragged)
        NormalizeRows()
        dragged.Visible = True
        DoLayout()
        RaiseEvent OrderChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>The InsertPoint equivalent of dropping on a given side of a block.</summary>
    Private Function PointFor(host As BlockHost, side As DropSide) As InsertPoint
        Dim idx As Integer = _hosts.IndexOf(host)
        Select Case side
            Case DropSide.Left
                Return New InsertPoint(idx, EnsureRowId(host))
            Case DropSide.Right
                Return New InsertPoint(idx + 1, EnsureRowId(host))
            Case DropSide.Above
                Return New InsertPoint(FirstIndexOfRow(idx), "")
            Case Else
                Return New InsertPoint(LastIndexOfRow(idx) + 1, "")
        End Select
    End Function

    Protected Overrides Sub OnDragEnter(drgevent As DragEventArgs)
        List_DragEnterOver(Me, drgevent)
    End Sub

    Protected Overrides Sub OnDragOver(drgevent As DragEventArgs)
        List_DragEnterOver(Me, drgevent)
    End Sub

    Protected Overrides Sub OnDragLeave(e As EventArgs)
        List_DragLeave(Me, e)
    End Sub

    Protected Overrides Sub OnDragDrop(drgevent As DragEventArgs)
        List_DragDrop(Me, drgevent)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(BackColor)

        If _visualDragging AndAlso _dragHost IsNot Nothing Then
            Dim r As Rectangle = _dragHost.Bounds
            r.Inflate(-1, -1)
            If r.Width > 4 AndAlso r.Height > 4 Then
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
                Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), Dpi.S(6))
                    Using br As New SolidBrush(Color.FromArgb(28, _accent))
                        e.Graphics.FillPath(br, path)
                    End Using
                    Using pen As New Pen(Color.FromArgb(150, _accent), 1.5F)
                        pen.DashStyle = DashStyle.Dash
                        e.Graphics.DrawPath(pen, path)
                    End Using
                End Using
            End If
        End If
    End Sub


    ' =========================================================
    ' Visual drag lifecycle
    ' =========================================================

    Private Sub Host_VisualDragStarted(host As BlockHost, screenPoint As Point)

        If Locked OrElse _visualDragging Then Return
        If Not _hosts.Contains(host) Then Return

        BeginVisualDrag(host, screenPoint)

    End Sub

    Private Sub BeginVisualDrag(host As BlockHost, screenPoint As Point)

        _dragHost = host
        _dragOriginalBounds = host.Bounds

        ' Remember the original arrangement so Esc can restore it after live swaps.
        _dragSnapshot.Clear()
        For Each h As BlockHost In _hosts
            _dragSnapshot.Add(New SlotInfo With {.Host = h, .RowId = h.Meta.RowId, .Weight = h.Meta.WidthWeight})
        Next

        ' Snapshot first, while the block is still visible and at full size.
        _dragGhost = New DragGhost(host, GhostSize, _accent)
        Dim mp As Point = PointToClient(screenPoint)
        _dragGhost.Location = New Point(
            Math.Max(0, Math.Min(mp.X - _dragGhost.Width \ 2, Width - _dragGhost.Width)),
            Math.Max(0, Math.Min(mp.Y - _dragGhost.Height \ 2, Height - _dragGhost.Height)))
        Controls.Add(_dragGhost)
        _dragGhost.BringToFront()

        _dragHasTarget = False
        _dragTarget = Nothing
        _dragStay = True
        _dragSwapped = False
        _swapLock = Nothing

        host.Visible = False                       ' its slot is shown as a dashed placeholder
        _compact = True
        DoLayout()                                 ' every row shrinks to CompactHeight (placed directly, no slide)
        _visualDragging = True                     ' from now on, moved blocks slide

        Capture = True
        Cursor = Cursors.SizeAll
        Invalidate()

    End Sub

    Private Sub UpdateVisualDrag(screenPoint As Point)

        If Not _visualDragging OrElse _dragGhost Is Nothing OrElse _hosts.Count = 0 Then Return

        Dim p As Point = PointToClient(screenPoint)

        ' ---- ghost: fixed size, centred on the cursor, kept inside the list ----
        Dim gw As Integer = _dragGhost.Width
        Dim gh As Integer = _dragGhost.Height
        Dim gx As Integer = Math.Max(0, Math.Min(p.X - gw \ 2, Width - gw))
        Dim gy As Integer = Math.Max(0, Math.Min(p.Y - gh \ 2, Height - gh))
        _dragGhost.Location = New Point(gx, gy)

        ' ---- decisions use the cursor, clamped to the list ----
        Dim q As New Point(Math.Max(0, Math.Min(p.X, Width - 1)),
                           Math.Max(0, Math.Min(p.Y, Height - 1)))

        If _swapLock IsNot Nothing AndAlso Not Slot(_swapLock).Contains(q) Then _swapLock = Nothing

        _dragHasTarget = False
        _dragTarget = Nothing
        _dragStay = True
        _indicator.Visible = False

        Dim t As BlockHost = HitBlock(q)
        If t Is Nothing Then Return

        ' ---- cursor over the dragged block's own (hidden) slot ----
        If t Is _dragHost Then
            Dim rid As String = _dragHost.Meta.RowId
            Dim sibling As BlockHost = Nothing
            If rid.Length > 0 Then
                sibling = _hosts.FirstOrDefault(Function(x) x IsNot _dragHost AndAlso x.Meta.RowId = rid)
            End If

            Dim ownZone As DropSide? = Classify(q, t, False)
            If sibling IsNot Nothing AndAlso ownZone.HasValue Then
                ' Top/bottom band of its own slot: pull it out of the shared row.
                _dragHasTarget = True
                _dragTarget = sibling
                _dragTargetSide = ownZone.Value
                _dragStay = False
                ShowIndicator(sibling, ownZone.Value)
            End If
            Return
        End If

        ' ---- another block: dock on an edge band, swap in the middle ----
        Dim canColumns As Boolean = RowOthers(t, _dragHost) < MaxColumns
        Dim zone As DropSide? = Classify(q, t, canColumns)

        If zone.HasValue Then
            _dragHasTarget = True
            _dragTarget = t
            _dragTargetSide = zone.Value
            _dragStay = False
            ShowIndicator(t, zone.Value)
        ElseIf t IsNot _swapLock Then
            SwapHosts(_dragHost, t)
            _swapLock = t                          ' no swap back until the cursor leaves it
            _dragSwapped = True
        End If

    End Sub

    Private Sub EndVisualDrag(screenPoint As Point)

        If Not _visualDragging Then Return

        UpdateVisualDrag(screenPoint)              ' final position (may still swap)

        Dim target As BlockHost = _dragTarget
        Dim side As DropSide = _dragTargetSide
        Dim hasTarget As Boolean = _dragHasTarget
        Dim stay As Boolean = _dragStay
        Dim swapped As Boolean = _dragSwapped

        Capture = False
        _visualDragging = False
        _compact = False                           ' rows return to full height on the next layout
        _indicator.Visible = False
        StopSliding()

        If _dragGhost IsNot Nothing Then
            Controls.Remove(_dragGhost)
            _dragGhost.Dispose()
            _dragGhost = Nothing
        End If

        Dim moving As BlockHost = _dragHost
        _dragHost = Nothing
        _dragTarget = Nothing
        _dragHasTarget = False
        _dragStay = False
        _dragSwapped = False
        _swapLock = Nothing
        _dragSnapshot.Clear()
        Cursor = Cursors.Default

        If moving Is Nothing Then Return
        moving.Visible = True

        If hasTarget AndAlso target IsNot Nothing Then
            MoveBlock(moving, target, side)        ' edge dock (raises OrderChanged)
        ElseIf stay Then
            NormalizeRows()
            DoLayout()
            If swapped Then RaiseEvent OrderChanged(Me, EventArgs.Empty)
        Else
            MoveToEnd(moving)
        End If

        DoLayout()

    End Sub


    Private Sub CancelVisualDrag()

        If Not _visualDragging Then Return

        Capture = False
        _visualDragging = False
        _compact = False
        _indicator.Visible = False
        StopSliding()

        If _dragGhost IsNot Nothing Then
            Controls.Remove(_dragGhost)
            _dragGhost.Dispose()
            _dragGhost = Nothing
        End If

        ' Undo any live swaps.
        If _dragSnapshot.Count = _hosts.Count Then
            _hosts.Clear()
            For Each s As SlotInfo In _dragSnapshot
                s.Host.Meta.RowId = s.RowId
                s.Host.Meta.WidthWeight = s.Weight
                _hosts.Add(s.Host)
            Next
        End If

        If _dragHost IsNot Nothing Then _dragHost.Visible = True

        _dragHost = Nothing
        _dragTarget = Nothing
        _dragHasTarget = False
        _dragStay = False
        _dragSwapped = False
        _swapLock = Nothing
        _dragSnapshot.Clear()
        Cursor = Cursors.Default

        DoLayout()

    End Sub

    ' =========================================================
    ' Floating visual representation of a dragged BlockHost:
    ' a small fixed-size card showing the top of the block.
    ' =========================================================

    Private NotInheritable Class DragGhost
        Inherits Control

        Private ReadOnly _snapshot As Bitmap
        Private ReadOnly _accent As Color

        Public Sub New(source As Control, ghostSize As Size, accent As Color)
            SetStyle(ControlStyles.UserPaint Or
                     ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw, True)

            _accent = accent
            _snapshot = New Bitmap(Math.Max(1, source.Width), Math.Max(1, source.Height))
            source.DrawToBitmap(_snapshot, New Rectangle(Point.Empty, _snapshot.Size))

            Size = ghostSize
            BackColor = Color.White
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.Clear(Color.White)

            Dim pad As Integer = Dpi.S(3)
            Dim inner As New Rectangle(pad, pad, Width - 2 * pad, Height - 2 * pad)

            If inner.Width > 4 AndAlso inner.Height > 4 Then
                ' Fit the width, show the top of the block.
                Dim scale As Single = Math.Min(1.0F, inner.Width / CSng(_snapshot.Width))
                Dim srcW As Single = Math.Min(_snapshot.Width, inner.Width / scale)
                Dim srcH As Single = Math.Min(_snapshot.Height, inner.Height / scale)

                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                Dim st As GraphicsState = g.Save()
                g.SetClip(inner)
                g.DrawImage(_snapshot,
                            New RectangleF(inner.X, inner.Y, srcW * scale, srcH * scale),
                            New RectangleF(0, 0, srcW, srcH),
                            GraphicsUnit.Pixel)
                g.Restore(st)
            End If

            Using pen As New Pen(Color.FromArgb(220, _accent), 2.0F)
                g.DrawRectangle(pen, 1, 1, Math.Max(0, Width - 3), Math.Max(0, Height - 3))
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _snapshot.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

End Class
