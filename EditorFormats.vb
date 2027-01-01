Imports System.Drawing
Imports System.Runtime.InteropServices
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

' =============================================================
' Code and Markdown support in the text editor and in text blocks.
'  - Plain mode (code blocks, and Markdown while it is being edited): plain text only,
'    syntax colours, its own undo history, Tab indents lines, Enter keeps the indent and
'    continues Markdown lists.
'  - Markdown shortcuts in ordinary text blocks: "# " heading, "- " bullet, "1. " numbered
'    list, "> " quote, and **bold**, *italic*, `code`, ~~strikethrough~~ as you type.
'    Ctrl+Z straight after a shortcut puts back what was typed.
' =============================================================
Partial Friend Class NoteEditor

    ''' <summary>Set from the settings menu: Markdown shortcuts while typing in text blocks.</summary>
    Friend Shared Property MarkdownShortcuts As Boolean = True

    Private Const WM_SETREDRAW As Integer = &HB
    Private Const EM_EXGETSEL As Integer = &H434
    Private Const EM_EXSETSEL As Integer = &H437
    Private Const EM_GETPARAFORMAT As Integer = &H43D
    Private Const EM_SETPARAFORMAT As Integer = &H447
    Private Const EM_GETTEXTRANGE As Integer = &H44B
    Private Const EM_SETUNDOLIMIT As Integer = &H452
    Private Const EM_SETZOOM As Integer = &H4E1

    Private Const PFM_STARTINDENT As UInteger = &H1UI
    Private Const PFM_OFFSET As UInteger = &H4UI
    Private Const PFM_NUMBERING As UInteger = &H20UI
    Private Const PFM_SPACEBEFORE As UInteger = &H40UI
    Private Const PFM_SPACEAFTER As UInteger = &H80UI
    Private Const PFM_NUMBERINGSTYLE As UInteger = &H2000UI
    Private Const PFM_NUMBERINGTAB As UInteger = &H4000UI
    Private Const PFM_NUMBERINGSTART As UInteger = &H8000UI
    Private Const PFN_BULLET As Short = 1
    Private Const PFN_ARABIC As Short = 2
    Private Const PFNS_PAREN As Short = &H0
    Private Const PFNS_PERIOD As Short = &H200

    Private Const QuoteIndent As Integer = 360        ' twips; marks a paragraph made by "> "

    <StructLayout(LayoutKind.Sequential)>
    Private Structure CHARRANGE
        Public cpMin As Integer
        Public cpMax As Integer
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure TEXTRANGE
        Public chrg As CHARRANGE
        Public lpstrText As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure PARAFORMAT2
        Public cbSize As Integer
        Public dwMask As UInteger
        Public wNumbering As Short
        Public wEffects As Short
        Public dxStartIndent As Integer
        Public dxRightIndent As Integer
        Public dxOffset As Integer
        Public wAlignment As Short
        Public cTabCount As Short
        <MarshalAs(UnmanagedType.ByValArray, SizeConst:=32)>
        Public rgxTabs As Integer()
        Public dySpaceBefore As Integer
        Public dySpaceAfter As Integer
        Public dyLineSpacing As Integer
        Public sStyle As Short
        Public bLineSpacingRule As Byte
        Public bOutlineLevel As Byte
        Public wShadingWeight As Short
        Public wShadingStyle As Short
        Public wNumberingStart As Short
        Public wNumberingStyle As Short
        Public wNumberingTab As Short
        Public wBorderSpace As Short
        Public wBorderWidth As Short
        Public wBorders As Short
    End Structure

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendRange(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As TEXTRANGE) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendCharRange(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As CHARRANGE) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendParaFormat(hWnd As IntPtr, msg As Integer, wParam As IntPtr, ByRef lParam As PARAFORMAT2) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Private Shared Function SendInts(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    ' ---- plain mode state ----
    Private _plainMode As Boolean
    Private _language As String = ""
    Private _colouring As Boolean
    Private _restoring As Boolean
    Private _colorTimer As Timer
    Private _appliedText As String
    Private _appliedToks As List(Of Token)
    Private _appliedPalette As SyntaxPalette
    Private _editStart As Integer = Integer.MaxValue
    Private _editEnd As Integer = -1
    Private ReadOnly _history As New List(Of (Text As String, Caret As Integer))()
    Private _histIndex As Integer = -1
    Private _histTimer As Timer

    ' ---- Markdown shortcut state ----
    Private NotInheritable Class ShortcutUndo
        Public IsBlock As Boolean
        Public Start As Integer
        Public Length As Integer
        Public Raw As String = ""
        Public FontBefore As Font
        Public ColorBefore As Color
        Public TextLength As Integer
        Public Caret As Integer
    End Class
    Private _shortcut As ShortcutUndo
    Private _richOnlyItems As New List(Of ToolStripItem)()
    Private _boldItem As ToolStripItem
    Private _italicItem As ToolStripItem

    Private Shared ReadOnly Breaks As Char() = {ControlChars.Cr, ControlChars.Lf, ChrW(11)}

    ''' <summary>Plain text with syntax colours and its own undo (code blocks, Markdown source).</summary>
    Friend Property PlainMode As Boolean
        Get
            Return _plainMode
        End Get
        Set(value As Boolean)
            _plainMode = value
            _appliedText = Nothing
            If value Then ApplyUndoLimit()
            ResetHistory()
        End Set
    End Property

    ''' <summary>Language id for syntax colours ("" = none, "md" = Markdown source).</summary>
    Friend Property Language As String
        Get
            Return _language
        End Get
        Set(value As String)
            Dim v As String = If(value, "")
            If v = _language Then Return
            _language = v
            _appliedText = Nothing
            If _plainMode Then ColorizeNow()
        End Set
    End Property

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ApplyUndoLimit()
    End Sub

    ' RichEdit's own undo would also undo every colour change; plain mode keeps its own history instead.
    Private Sub ApplyUndoLimit()
        If _plainMode AndAlso IsHandleCreated Then SendInts(Handle, EM_SETUNDOLIMIT, IntPtr.Zero, IntPtr.Zero)
    End Sub

    Protected Overrides Sub OnSelectionChanged(e As EventArgs)
        If _colouring Then Return
        MyBase.OnSelectionChanged(e)
    End Sub

    ''' <summary>Called from OnTextChanged.</summary>
    Private Sub AfterTextChanged()
        If Not _plainMode Then Return
        If IsHandleCreated Then
            Dim r As New CHARRANGE()
            SendCharRange(Handle, EM_EXGETSEL, IntPtr.Zero, r)
            _editEnd = Math.Max(_editEnd, Math.Max(r.cpMin, r.cpMax))     ' the caret sits after what went in
        End If
        If Not _restoring Then
            ScheduleColorize()
            ScheduleHistory()
        End If
    End Sub

    ''' <summary>Setting Text or Rtf can reset RichEdit's zoom; this puts the block's text size back.</summary>
    Friend Sub ReapplyZoom()
        If Not IsHandleCreated Then Return
        Dim z As Single = ZoomFactor
        If Math.Abs(z - 1.0F) < 0.01F Then
            SendInts(Handle, EM_SETZOOM, IntPtr.Zero, IntPtr.Zero)
        Else
            SendInts(Handle, EM_SETZOOM, New IntPtr(CInt(Math.Round(z * 1000))), New IntPtr(1000))
        End If
    End Sub

    ' =========================================================
    ' Syntax colours
    ' =========================================================

    Private Sub ScheduleColorize()
        If _colorTimer Is Nothing Then
            _colorTimer = New Timer() With {.Interval = 120}
            AddHandler _colorTimer.Tick, Sub(s, e) ColorizeNow()
        End If
        _colorTimer.Stop()
        _colorTimer.Start()
    End Sub

    ''' <summary>Colours everything again (after a background change).</summary>
    Friend Sub RecolorAll()
        _appliedText = Nothing
        ColorizeNow()
    End Sub

    ''' <summary>
    ''' Applies syntax colours. Only the part that changed since the last pass is recoloured,
    ''' so typing in a long block stays quick.
    ''' </summary>
    Friend Sub ColorizeNow()
        If _colorTimer IsNot Nothing Then _colorTimer.Stop()
        If Not _plainMode OrElse Not IsHandleCreated OrElse IsDisposed Then Return

        Dim txt As String = Text
        Dim toks As List(Of Token) = SyntaxHighlighter.Tokenize(txt, _language)
        Dim pal As SyntaxPalette = SyntaxPalette.ForBack(BackColor)
        Dim full As Boolean = _appliedText Is Nothing OrElse _appliedPalette IsNot pal
        Dim regionStart As Integer = 0
        Dim regionEnd As Integer = txt.Length

        If Not full Then
            If Not SyntaxHighlighter.ChangedRegion(_appliedText, _appliedToks, txt, toks, _editStart, _editEnd, regionStart, regionEnd) Then
                _editStart = Integer.MaxValue
                _editEnd = -1
                _appliedText = txt
                _appliedToks = toks
                Return
            End If
        End If

        _colouring = True
        Dim sel As New CHARRANGE()
        SendCharRange(Handle, EM_EXGETSEL, IntPtr.Zero, sel)
        Dim scroll As Integer = ScrollY
        SendInts(Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero)
        Try
            If full Then
                SetSel(0, txt.Length)
                SelectionFont = Font
                SetSelectionBack(Color.Empty)
            End If
            SetRangeColor(regionStart, regionEnd, ForeColor)
            For Each t As Token In toks
                If t.End <= regionStart Then Continue For
                If t.Start >= regionEnd Then Exit For
                SetRangeColor(t.Start, t.End, pal.ColorOf(t.Kind))
            Next
        Finally
            SendCharRange(Handle, EM_EXSETSEL, IntPtr.Zero, sel)
            ScrollY = scroll
            SendInts(Handle, WM_SETREDRAW, New IntPtr(1), IntPtr.Zero)
            Invalidate()
            _colouring = False
        End Try
        _appliedText = txt
        _appliedToks = toks
        _appliedPalette = pal
        _editStart = Integer.MaxValue
        _editEnd = -1
    End Sub

    ''' <summary>
    ''' Called from WndProc for every message that can put text in. Remembers where the edit starts,
    ''' so the next colour pass covers the new characters (they start with the colour before them).
    ''' </summary>
    Private Sub NoteEditMessage(msg As Integer)
        Select Case msg
            Case &H100, &H102, &H286, &H302, &H440, &H449, &HC2      ' KEYDOWN, CHAR, IME_CHAR, PASTE, PASTESPECIAL, STREAMIN, REPLACESEL
                If Not IsHandleCreated OrElse _colouring Then Return
                Dim r As New CHARRANGE()
                SendCharRange(Handle, EM_EXGETSEL, IntPtr.Zero, r)
                _editStart = Math.Min(_editStart, Math.Min(r.cpMin, r.cpMax))
            Case &HC                                                ' SETTEXT: everything is new
                _appliedText = Nothing
        End Select
    End Sub

    Private Sub SetSel(start As Integer, [end] As Integer)
        Dim r As New CHARRANGE() With {.cpMin = start, .cpMax = [end]}
        SendCharRange(Handle, EM_EXSETSEL, IntPtr.Zero, r)
    End Sub

    Private Sub SetRangeColor(start As Integer, [end] As Integer, col As Color)
        If [end] <= start Then Return
        SetSel(start, [end])
        Dim cf As New CHARFORMAT2W()
        cf.cbSize = Marshal.SizeOf(cf)
        cf.dwMask = CFM_COLOR
        cf.crTextColor = ColorTranslator.ToWin32(col)
        SendMessageCharFormat(Handle, EM_SETCHARFORMAT, SCF_SELECTION, cf)
    End Sub

    ' Color.Empty = no highlight (also sets the format for what is typed next).
    Private Sub SetSelectionBack(col As Color)
        If Not IsHandleCreated Then Return
        Dim cf As New CHARFORMAT2W()
        cf.cbSize = Marshal.SizeOf(cf)
        cf.dwMask = CFM_BACKCOLOR
        If col.IsEmpty Then
            cf.dwEffects = CFE_AUTOBACKCOLOR
        Else
            cf.crBackColor = ColorTranslator.ToWin32(col)
        End If
        SendMessageCharFormat(Handle, EM_SETCHARFORMAT, SCF_SELECTION, cf)
    End Sub

    ''' <summary>Plain text from a rich preview: one font, no colours, no lists or indents.</summary>
    Friend Sub ResetToPlain()
        If Not IsHandleCreated Then Return
        Dim was As Boolean = _colouring
        _colouring = True
        Try
            SetSel(0, TextLength)
            SelectionFont = Font
            SelectionColor = ForeColor
            SetSelectionBack(Color.Empty)
            Dim pf As PARAFORMAT2 = NewParaFormat()
            pf.dwMask = PFM_NUMBERING Or PFM_STARTINDENT Or PFM_OFFSET Or PFM_SPACEBEFORE Or PFM_SPACEAFTER
            SendParaFormat(Handle, EM_SETPARAFORMAT, IntPtr.Zero, pf)
            SetSel(0, 0)
        Finally
            _colouring = was
        End Try
        _appliedText = Nothing
    End Sub

    ' =========================================================
    ' Undo history for plain mode
    ' =========================================================

    Friend Sub ResetHistory()
        _history.Clear()
        _histIndex = -1
        If _histTimer IsNot Nothing Then _histTimer.Stop()
        If Not _plainMode Then Return
        _history.Add((Text, SelectionStart))
        _histIndex = 0
    End Sub

    Private Sub ScheduleHistory()
        If _histTimer Is Nothing Then
            _histTimer = New Timer() With {.Interval = 700}
            AddHandler _histTimer.Tick, Sub(s, e) CommitHistory()
        End If
        _histTimer.Stop()
        _histTimer.Start()
    End Sub

    ''' <summary>Records the current text as an undo step (if it changed).</summary>
    Friend Sub CommitHistory()
        If _histTimer IsNot Nothing Then _histTimer.Stop()
        If Not _plainMode OrElse IsDisposed Then Return
        Dim t As String = Text
        If _histIndex >= 0 AndAlso _histIndex < _history.Count AndAlso _history(_histIndex).Text = t Then Return
        If _histIndex < _history.Count - 1 Then _history.RemoveRange(_histIndex + 1, _history.Count - _histIndex - 1)
        _history.Add((t, SelectionStart))
        ' keep the history to a sensible size
        Dim total As Long = 0
        For Each h In _history
            total += h.Text.Length
        Next
        Do While _history.Count > 2 AndAlso (_history.Count > 200 OrElse total > 4000000L)
            total -= _history(0).Text.Length
            _history.RemoveAt(0)
        Loop
        _histIndex = _history.Count - 1
    End Sub

    Private Sub RestoreHistory(state As (Text As String, Caret As Integer))
        _restoring = True
        Try
            Text = state.Text                       ' raises TextChanged, so the block saves as usual
            [Select](Math.Min(state.Caret, TextLength), 0)
            ScrollToCaret()
        Finally
            _restoring = False
        End Try
        RecolorAll()
    End Sub

    ''' <summary>Undo for the menu and Ctrl+Z.</summary>
    Friend Sub DoUndo()
        If [ReadOnly] Then Return
        If _plainMode Then
            CommitHistory()
            If _histIndex > 0 Then
                _histIndex -= 1
                RestoreHistory(_history(_histIndex))
            End If
            Return
        End If
        If TryRevertShortcut() Then Return
        If CanUndo Then Undo()
    End Sub

    Friend Sub DoRedo()
        If [ReadOnly] Then Return
        If _plainMode Then
            CommitHistory()
            If _histIndex < _history.Count - 1 Then
                _histIndex += 1
                RestoreHistory(_history(_histIndex))
            End If
            Return
        End If
        Redo()
    End Sub

    Private Sub PasteFromMenu()
        If [ReadOnly] Then Return
        If _plainMode Then
            If Not Clipboard.ContainsText() Then Return
            CommitHistory()
            Paste(DataFormats.GetFormat(DataFormats.UnicodeText))
            CommitHistory()
        Else
            Paste()
        End If
    End Sub

    ' =========================================================
    ' Editor menu: styles and colours are for rich text only
    ' =========================================================

    Private Sub SyncFormatMenu()
        For Each it As ToolStripItem In _richOnlyItems
            it.Visible = Not _plainMode
        Next
        Dim md As Boolean = _plainMode AndAlso _language = "md"
        If _boldItem IsNot Nothing Then _boldItem.Visible = Not _plainMode OrElse md
        If _italicItem IsNot Nothing Then _italicItem.Visible = Not _plainMode OrElse md
    End Sub

    ''' <summary>Ctrl+B / Ctrl+I in Markdown source put ** or * around the selection.</summary>
    Private Sub WrapForStyle(style As FontStyle)
        If _language <> "md" Then Return
        Dim mark As String = If(style = FontStyle.Bold, "**", If(style = FontStyle.Italic, "*", If(style = FontStyle.Strikeout, "~~", "")))
        If mark.Length = 0 Then Return
        CommitHistory()
        Dim s As Integer = SelectionStart
        Dim sel As String = SelectedText
        SelectedText = mark & sel & mark
        If sel.Length = 0 Then
            [Select](s + mark.Length, 0)
        Else
            [Select](s + mark.Length, sel.Length)
        End If
        CommitHistory()
    End Sub

    ' =========================================================
    ' Keys
    ' =========================================================

    ''' <summary>Keys for plain mode and the Markdown shortcuts. True = handled.</summary>
    Private Function HandleFormatKeys(keyData As Keys) As Boolean
        If [ReadOnly] Then Return False

        If keyData = (Keys.Control Or Keys.Z) Then
            DoUndo()
            Return True
        End If
        If keyData = (Keys.Control Or Keys.Y) OrElse keyData = (Keys.Control Or Keys.Shift Or Keys.Z) Then
            DoRedo()
            Return True
        End If

        If Not _plainMode Then
            If keyData = Keys.Enter AndAlso MarkdownShortcuts Then Return HandleRichEnter()
            Return False
        End If

        Select Case keyData
            Case Keys.Tab
                If SelectedText.Contains(ControlChars.Lf) OrElse SelectedText.Contains(ControlChars.Cr) Then
                    IndentLines(True)
                Else
                    CommitHistory()
                    SelectedText = IndentUnit()
                End If
                Return True
            Case Keys.Shift Or Keys.Tab
                IndentLines(False)
                Return True
            Case Keys.Enter
                Return HandlePlainEnter()
            Case Keys.Control Or Keys.V, Keys.Shift Or Keys.Insert
                If Clipboard.ContainsText() Then
                    PasteFromMenu()
                    Return True
                End If
                Return False                               ' a picture: the block list adds an image block
            Case Keys.Control Or Keys.L, Keys.Control Or Keys.E, Keys.Control Or Keys.R, Keys.Control Or Keys.J,
                 Keys.Control Or Keys.D1, Keys.Control Or Keys.D2, Keys.Control Or Keys.D5,
                 Keys.Control Or Keys.Shift Or Keys.L, Keys.Control Or Keys.Shift Or Keys.A,
                 Keys.Control Or Keys.Oemplus, Keys.Control Or Keys.Shift Or Keys.Oemplus,
                 Keys.Control Or Keys.Shift Or Keys.OemPeriod, Keys.Control Or Keys.Shift Or Keys.Oemcomma,
                 Keys.Control Or Keys.Oem6, Keys.Control Or Keys.Oem4, Keys.Control Or Keys.Shift Or Keys.Oem7
                Return True                                ' RichEdit's own alignment, list and size keys: not in plain text
        End Select
        Return False
    End Function

    Private Function IndentUnit() As String
        Return If(_language = "md", "  ", "    ")
    End Function

    Private Sub IndentLines(indent As Boolean)
        Dim txt As String = Text
        Dim selStart As Integer = SelectionStart
        Dim selEnd As Integer = selStart + SelectionLength
        If selEnd > selStart AndAlso selEnd <= txt.Length AndAlso txt(selEnd - 1) = ControlChars.Lf Then selEnd -= 1
        Dim lineStart As Integer = If(selStart = 0, 0, txt.LastIndexOf(ControlChars.Lf, selStart - 1) + 1)
        Dim lineEnd As Integer = txt.IndexOf(ControlChars.Lf, Math.Max(selEnd, lineStart))
        If lineEnd < 0 Then lineEnd = txt.Length
        Dim block As String = txt.Substring(lineStart, lineEnd - lineStart)
        Dim unit As String = IndentUnit()
        Dim lines As String() = block.Split(ControlChars.Lf)
        For k As Integer = 0 To lines.Length - 1
            If indent Then
                If lines(k).Length > 0 OrElse lines.Length = 1 Then lines(k) = unit & lines(k)
            Else
                If lines(k).StartsWith(ControlChars.Tab) Then
                    lines(k) = lines(k).Substring(1)
                Else
                    Dim n As Integer = 0
                    Do While n < unit.Length AndAlso n < lines(k).Length AndAlso lines(k)(n) = " "c
                        n += 1
                    Loop
                    lines(k) = lines(k).Substring(n)
                End If
            End If
        Next
        Dim result As String = String.Join(vbLf, lines)
        If result = block Then Return
        CommitHistory()
        [Select](lineStart, block.Length)
        SelectedText = result
        If lines.Length = 1 AndAlso SelectionLength = 0 Then
            ' one line, no selection: keep the caret where it was in the text
            [Select](Math.Max(lineStart, Math.Min(lineStart + result.Length, selStart + (result.Length - block.Length))), 0)
        Else
            [Select](lineStart, result.Length)
        End If
        CommitHistory()
    End Sub

    Private Shared ReadOnly MdListLine As New Regex("^(\s*)([-*+]|(\d{1,9})([.)]))(\s+)(\[[ xX]\]\s+)?(.*)$", RegexOptions.Compiled)

    ''' <summary>Enter in plain mode keeps the indent; in Markdown it also continues a list.</summary>
    Private Function HandlePlainEnter() As Boolean
        Dim txt As String = Text
        Dim caret As Integer = SelectionStart
        Dim lineStart As Integer = If(caret = 0, 0, txt.LastIndexOf(ControlChars.Lf, caret - 1) + 1)
        Dim lineEnd As Integer = txt.IndexOf(ControlChars.Lf, caret)
        If lineEnd < 0 Then lineEnd = txt.Length
        Dim before As String = txt.Substring(lineStart, Math.Max(0, caret - lineStart))
        Dim indent As String = before.Substring(0, before.Length - before.TrimStart(" "c, ControlChars.Tab).Length)
        Dim insert As String = vbLf & indent

        If _language = "md" Then
            Dim m As Match = MdListLine.Match(before)
            If m.Success AndAlso SelectionLength = 0 Then
                If m.Groups(7).Value.Trim().Length = 0 AndAlso caret = lineEnd Then
                    ' Enter on an empty list item ends the list
                    CommitHistory()
                    [Select](lineStart, before.Length)
                    SelectedText = ""
                    CommitHistory()
                    Return True
                End If
                Dim marker As String = m.Groups(2).Value
                If m.Groups(3).Success AndAlso m.Groups(3).Length > 0 Then
                    Dim n As Long
                    If Long.TryParse(m.Groups(3).Value, n) Then marker = (n + 1).ToString() & m.Groups(4).Value
                End If
                insert = vbLf & m.Groups(1).Value & marker & " " & If(m.Groups(6).Success AndAlso m.Groups(6).Length > 0, "[ ] ", "")
            End If
        Else
            Dim trimmed As String = before.TrimEnd()
            If trimmed.EndsWith("{") OrElse trimmed.EndsWith("(") OrElse trimmed.EndsWith("[") OrElse
               (trimmed.EndsWith(":") AndAlso (_language = "python" OrElse _language = "yaml")) Then
                insert &= IndentUnit()
            End If
        End If
        CommitHistory()
        SelectedText = insert
        ScrollToCaret()
        CommitHistory()
        Return True
    End Function

    ' =========================================================
    ' Markdown shortcuts in rich text blocks
    ' =========================================================

    Protected Overrides Sub OnKeyPress(e As KeyPressEventArgs)
        MyBase.OnKeyPress(e)
        If e.Handled OrElse [ReadOnly] OrElse _plainMode OrElse Not MarkdownShortcuts Then Return
        If SelectionLength <> 0 OrElse Not IsHandleCreated Then Return
        Select Case e.KeyChar
            Case " "c
                If TryBlockShortcut() Then e.Handled = True
            Case "*"c, "_"c, "`"c, "~"c
                If TryInlineShortcut(e.KeyChar) Then e.Handled = True
        End Select
    End Sub

    Private Function GetRange(start As Integer, [end] As Integer) As String
        If Not IsHandleCreated OrElse [end] <= start Then Return ""
        Dim len As Integer = [end] - start
        Dim buf As IntPtr = Marshal.AllocHGlobal((len + 1) * 2)
        Try
            Dim tr As New TEXTRANGE()
            tr.chrg.cpMin = start
            tr.chrg.cpMax = [end]
            tr.lpstrText = buf
            Dim n As Integer = CInt(SendRange(Handle, EM_GETTEXTRANGE, IntPtr.Zero, tr))
            Return Marshal.PtrToStringUni(buf, Math.Max(0, Math.Min(n, len)))
        Finally
            Marshal.FreeHGlobal(buf)
        End Try
    End Function

    Private Function ParagraphStart(pos As Integer) As Integer
        Dim from As Integer = Math.Max(0, pos - 4000)
        Dim t As String = GetRange(from, pos)
        Dim i As Integer = t.LastIndexOfAny(Breaks)
        Return If(i < 0, from, from + i + 1)
    End Function

    Private Function ParagraphEnd(pos As Integer) As Integer
        Dim upto As Integer = Math.Min(TextLength, pos + 4000)
        Dim t As String = GetRange(pos, upto)
        Dim i As Integer = t.IndexOfAny(Breaks)
        Return If(i < 0, upto, pos + i)
    End Function

    Private Shared Function NewParaFormat() As PARAFORMAT2
        Dim pf As New PARAFORMAT2()
        pf.rgxTabs = New Integer(31) {}
        pf.cbSize = Marshal.SizeOf(GetType(PARAFORMAT2))
        Return pf
    End Function

    Private Function GetParaFormat() As PARAFORMAT2
        Dim pf As PARAFORMAT2 = NewParaFormat()
        pf.dwMask = PFM_NUMBERING Or PFM_STARTINDENT Or PFM_OFFSET
        SendParaFormat(Handle, EM_GETPARAFORMAT, IntPtr.Zero, pf)
        Return pf
    End Function

    ''' <summary>numbering 0 = no list, PFN_BULLET or PFN_ARABIC.</summary>
    Private Sub SetParaList(numbering As Short, start As Integer, style As Short)
        Dim pf As PARAFORMAT2 = NewParaFormat()
        pf.dwMask = PFM_NUMBERING Or PFM_OFFSET Or PFM_STARTINDENT Or PFM_NUMBERINGSTART Or PFM_NUMBERINGSTYLE Or PFM_NUMBERINGTAB
        pf.wNumbering = numbering
        If numbering <> 0 Then
            pf.dxStartIndent = 120
            pf.dxOffset = 300
            pf.wNumberingTab = 300
            pf.wNumberingStart = CShort(Math.Max(1, Math.Min(32767, start)))
            pf.wNumberingStyle = style
        End If
        SendParaFormat(Handle, EM_SETPARAFORMAT, IntPtr.Zero, pf)
    End Sub

    Private Sub SetParaIndent(twips As Integer)
        Dim pf As PARAFORMAT2 = NewParaFormat()
        pf.dwMask = PFM_STARTINDENT Or PFM_OFFSET
        pf.dxStartIndent = twips
        SendParaFormat(Handle, EM_SETPARAFORMAT, IntPtr.Zero, pf)
    End Sub

    Private Function QuoteColor() As Color
        Return Gfx.Blend(ForeColor, BackColor, 0.4F)
    End Function

    Private Shared ReadOnly NumberMarker As New Regex("^(\d{1,4})([.)])$", RegexOptions.Compiled)

    ''' <summary>"# ", "- ", "1. " or "> " typed at the start of a paragraph.</summary>
    Private Function TryBlockShortcut() As Boolean
        Dim caret As Integer = SelectionStart
        If caret = 0 Then Return False
        Dim from As Integer = Math.Max(0, caret - 8)
        Dim before As String = GetRange(from, caret)
        Dim br As Integer = before.LastIndexOfAny(Breaks)
        If br < 0 AndAlso from > 0 Then Return False
        Dim marker As String = before.Substring(br + 1)
        If marker.Length = 0 Then Return False

        Dim level As Integer = 0
        Dim list As Short = 0
        Dim number As Integer = 1
        Dim numStyle As Short = PFNS_PERIOD
        Dim quote As Boolean = False
        If marker.Trim("#"c).Length = 0 AndAlso marker.Length <= 6 Then
            level = marker.Length
        ElseIf marker = "-" OrElse marker = "*" OrElse marker = "+" Then
            list = PFN_BULLET
        ElseIf marker = ">" Then
            quote = True
        Else
            Dim m As Match = NumberMarker.Match(marker)
            If Not m.Success Then Return False
            list = PFN_ARABIC
            number = Integer.Parse(m.Groups(1).Value)
            numStyle = If(m.Groups(2).Value = ")", PFNS_PAREN, PFNS_PERIOD)
        End If

        Dim pStart As Integer = caret - marker.Length
        ' already a list or a quote: leave it alone
        Dim current As PARAFORMAT2 = GetParaFormat()
        If current.wNumbering <> 0 AndAlso (list <> 0 OrElse quote) Then Return False

        Dim fontBefore As Font = If(SelectionFont, Font)
        Dim colorBefore As Color = SelectionColor
        [Select](pStart, marker.Length)
        SelectedText = ""

        If level > 0 Then
            Dim factor As Single = If(level = 1, 1.6F, If(level = 2, 1.35F, If(level = 3, 1.15F, 1.0F)))
            Dim hf As New Font(Font.FontFamily, Font.Size * factor, FontStyle.Bold)
            Dim pEnd As Integer = ParagraphEnd(pStart)
            [Select](pStart, pEnd - pStart)
            SelectionFont = hf
            [Select](pStart, 0)
            SelectionFont = hf
        ElseIf list <> 0 Then
            SetParaList(list, number, numStyle)
        Else
            SetParaIndent(QuoteIndent)
            Dim pEnd As Integer = ParagraphEnd(pStart)
            Dim qf As New Font(fontBefore, fontBefore.Style Or FontStyle.Italic)
            [Select](pStart, pEnd - pStart)
            SelectionColor = QuoteColor()
            SelectionFont = qf
            [Select](pStart, 0)
            SelectionColor = QuoteColor()
            SelectionFont = qf
        End If

        _shortcut = New ShortcutUndo() With {
            .IsBlock = True, .Start = pStart, .Raw = marker & " ", .FontBefore = fontBefore,
            .ColorBefore = colorBefore, .TextLength = TextLength, .Caret = SelectionStart}
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
        Return True
    End Function

    Private Shared ReadOnly BoldStars As New Regex("(?<![*\w])\*\*(?=\S)((?:(?!\*\*).)+?)(?<=\S)\*\*$", RegexOptions.Compiled)
    Private Shared ReadOnly BoldUnders As New Regex("(?<![_\w])__(?=\S)((?:(?!__).)+?)(?<=\S)__$", RegexOptions.Compiled)
    Private Shared ReadOnly ItalicStar As New Regex("(?<![*\w])\*(?=[^\s*])([^*]+?)(?<=\S)\*$", RegexOptions.Compiled)
    Private Shared ReadOnly ItalicUnder As New Regex("(?<![_\w])_(?=[^\s_])([^_]+?)(?<=\S)_$", RegexOptions.Compiled)
    Private Shared ReadOnly CodeSpan As New Regex("(?<!`)`(?=[^`\s])([^`]+?)`$", RegexOptions.Compiled)
    Private Shared ReadOnly StrikeSpan As New Regex("(?<!~)~~(?=\S)((?:(?!~~).)+?)(?<=\S)~~$", RegexOptions.Compiled)

    Private Function CodeSpanBack() As Color
        Return Gfx.Blend(BackColor, If(SyntaxPalette.IsDark(BackColor), Color.White, Color.Black), 0.08F)
    End Function

    ''' <summary>**bold**, *italic*, `code` or ~~strike~~: the closing mark was just typed.</summary>
    Private Function TryInlineShortcut(ch As Char) As Boolean
        Dim caret As Integer = SelectionStart
        Dim from As Integer = Math.Max(0, caret - 400)
        Dim before As String = GetRange(from, caret)
        Dim br As Integer = before.LastIndexOfAny(Breaks)
        Dim lineStart As Integer = from + br + 1
        Dim s As String = before.Substring(br + 1) & ch

        Dim m As Match = Nothing
        Dim style As FontStyle = FontStyle.Regular
        Dim isCode As Boolean = False
        Select Case ch
            Case "*"c
                m = BoldStars.Match(s)
                style = FontStyle.Bold
                If Not m.Success Then
                    m = ItalicStar.Match(s)
                    style = FontStyle.Italic
                End If
            Case "_"c
                m = BoldUnders.Match(s)
                style = FontStyle.Bold
                If Not m.Success Then
                    m = ItalicUnder.Match(s)
                    style = FontStyle.Italic
                End If
            Case "`"c
                m = CodeSpan.Match(s)
                isCode = True
            Case "~"c
                m = StrikeSpan.Match(s)
                style = FontStyle.Strikeout
        End Select
        If m Is Nothing OrElse Not m.Success Then Return False

        Dim rawStart As Integer = lineStart + m.Index
        Dim rawLen As Integer = m.Length - 1               ' the closing character isn't in the text yet
        Dim inner As String = m.Groups(1).Value

        Dim typing As Font = If(SelectionFont, Font)
        [Select](rawStart, 1)
        Dim f0 As Font = If(SelectionFont, typing)
        If f0.Name.Equals("Consolas", StringComparison.OrdinalIgnoreCase) Then
            [Select](caret, 0)
            Return False                                   ' inside a code span: leave the marks as typed
        End If

        [Select](rawStart, rawLen)
        SelectedText = inner
        [Select](rawStart, inner.Length)
        If isCode Then
            SelectionFont = New Font("Consolas", Math.Max(6.0F, f0.Size * 0.95F), f0.Style And Not FontStyle.Bold)
            SetSelectionBack(CodeSpanBack())
        Else
            SelectionFont = New Font(f0, f0.Style Or style)
        End If
        [Select](rawStart + inner.Length, 0)
        SelectionFont = typing
        SetSelectionBack(Color.Empty)

        _shortcut = New ShortcutUndo() With {
            .IsBlock = False, .Start = rawStart, .Length = inner.Length, .Raw = s, .FontBefore = typing,
            .ColorBefore = SelectionColor, .TextLength = TextLength, .Caret = SelectionStart}
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
        Return True
    End Function

    ''' <summary>Ctrl+Z straight after a shortcut: the marks come back as they were typed.</summary>
    Private Function TryRevertShortcut() As Boolean
        Dim u As ShortcutUndo = _shortcut
        _shortcut = Nothing
        If u Is Nothing OrElse TextLength <> u.TextLength OrElse SelectionStart <> u.Caret OrElse SelectionLength <> 0 Then Return False
        If u.IsBlock Then
            SetParaList(0, 0, 0)
            SetParaIndent(0)
            Dim pEnd As Integer = ParagraphEnd(u.Start)
            [Select](u.Start, pEnd - u.Start)
            SelectionFont = u.FontBefore
            SelectionColor = If(u.ColorBefore.IsEmpty, ForeColor, u.ColorBefore)
            [Select](u.Start, 0)
            SelectionFont = u.FontBefore
            SelectedText = u.Raw
        Else
            [Select](u.Start, u.Length)
            SelectedText = u.Raw
            [Select](u.Start, u.Raw.Length)
            SelectionFont = u.FontBefore
            SetSelectionBack(Color.Empty)
            [Select](u.Start + u.Raw.Length, 0)
        End If
        RaiseEvent FormatEdited(Me, EventArgs.Empty)
        Return True
    End Function

    ''' <summary>
    ''' Enter on an empty list item or quote ends it; Enter at the end of a heading starts a
    ''' normal paragraph. Anything else is left to the editor (it continues lists by itself).
    ''' </summary>
    Private Function HandleRichEnter() As Boolean
        If SelectionLength <> 0 OrElse Not IsHandleCreated Then Return False
        Dim caret As Integer = SelectionStart
        Dim pStart As Integer = ParagraphStart(caret)
        Dim pEnd As Integer = ParagraphEnd(caret)
        Dim pf As PARAFORMAT2 = GetParaFormat()
        Dim empty As Boolean = pEnd = pStart

        If pf.wNumbering <> 0 Then
            If Not empty Then Return False
            SetParaList(0, 0, 0)
            SetParaIndent(0)
            RaiseEvent FormatEdited(Me, EventArgs.Empty)
            Return True
        End If

        If pf.dxStartIndent = QuoteIndent AndAlso empty Then
            SetParaIndent(0)
            SelectionFont = Font
            SelectionColor = ForeColor
            RaiseEvent FormatEdited(Me, EventArgs.Empty)
            Return True
        End If

        Dim f As Font = SelectionFont
        If f IsNot Nothing AndAlso f.Bold AndAlso f.Size > Font.Size * 1.1F AndAlso caret = pEnd AndAlso Not empty Then
            SelectedText = vbLf
            SelectionFont = Font
            Return True
        End If
        Return False
    End Function

End Class

' =============================================================
' Text blocks in code or Markdown format.
' =============================================================
Partial Friend Class BlockHost

    Public Event ConvertRequested As Action(Of BlockHost, String)
    Public Event AddFormatRequested As Action(Of BlockHost, String, Boolean)

    Private _strip As CodeStrip
    Private _suppressDirty As Boolean
    Private _mdSource As String = ""
    Private _mdEditing As Boolean
    Private _mdRender As MarkdownRender
    Private _langMenu As ContextMenuStrip
    Private _turnIntoMenu As ToolStripMenuItem

    Friend ReadOnly Property Format As String
        Get
            Return If(_picture IsNot Nothing OrElse _todo IsNot Nothing, BlockFormats.Rich, BlockFormats.Normalize(_meta.Format))
        End Get
    End Property

    Friend ReadOnly Property IsCode As Boolean
        Get
            Return _editor IsNot Nothing AndAlso Format = BlockFormats.Code
        End Get
    End Property

    Friend ReadOnly Property IsMarkdown As Boolean
        Get
            Return _editor IsNot Nothing AndAlso Format = BlockFormats.Markdown
        End Get
    End Property

    Private ReadOnly Property IsPlainFormat As Boolean
        Get
            Return _picture Is Nothing AndAlso _todo Is Nothing AndAlso BlockFormats.IsPlain(_meta.Format)
        End Get
    End Property

    Private ReadOnly Property StripH As Integer
        Get
            Return If(_strip IsNot Nothing, Dpi.S(18), 0)
        End Get
    End Property

    Private Shared Function CodeBack(back As Color) As Color
        Dim dark As Boolean = SyntaxPalette.IsDark(back)
        Return Gfx.Blend(back, If(dark, Color.White, Color.Black), If(dark, 0.08F, 0.04F))
    End Function

    ''' <summary>Called from CreateEditor, in place of LoadText, for code and Markdown blocks.</summary>
    Private Sub SetUpPlainEditor(back As Color)
        Dim h As IntPtr = _editor.Handle                ' colours and RTF need the window
        Dim text As String = ReadPlainFile()
        If Format = BlockFormats.Code Then
            _editor.Font = New Font("Consolas", 9.5F)
            _editor.BackColor = CodeBack(back)
            _editor.PlainMode = True
            _editor.Language = _meta.Language
            _editor.Text = text
            _editor.ColorizeNow()
            _editor.ResetHistory()
            _editor.Select(0, 0)
            _strip = New CodeStrip() With {
                .BackColor = CodeBack(back), .InkColor = _gripColor, .ReadOnlyMode = _locked,
                .LanguageName = CodeLanguages.Find(_meta.Language).Name}
            AddHandler _strip.LanguageClicked, Sub(s, e) ShowLanguageMenu()
            AddHandler _strip.CopyClicked, Sub(s, e) CopyCode()
            AddHandler _strip.MouseDown, Sub(s, e) RaiseEvent Activated(Me, EventArgs.Empty)
            Controls.Add(_strip)
        Else
            _mdSource = text
            ShowMarkdownPreview()
            AddHandler _editor.Enter, AddressOf MdEditor_Enter
            AddHandler _editor.Leave, Sub(s, e) EndMarkdownEdit()
            AddHandler _editor.MouseDown, AddressOf MdEditor_MouseDown
        End If
    End Sub

    Private Function ReadPlainFile() As String
        Dim path As String = AppPaths.NotePath(_meta.FileName)
        If Not IO.File.Exists(path) Then Return ""
        Try
            Return BlockFormats.DecodeText(NoteCrypto.ReadAllBytes(path))
        Catch ex As NoteUnreadableException
            Return "(This block couldn't be decrypted. Its file was left untouched.)"
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>The text to save for a code or Markdown block.</summary>
    Private Function PlainContent() As String
        If IsMarkdown AndAlso Not _mdEditing Then Return _mdSource
        Return BlockFormats.NormalizeNewlines(_editor.Text)
    End Function

    ' ---- code ----

    Private Sub ShowLanguageMenu()
        If _strip Is Nothing OrElse _locked Then Return
        If _langMenu Is Nothing Then
            _langMenu = New ContextMenuStrip()
            For Each lang As LanguageDef In CodeLanguages.All
                Dim id As String = lang.Id
                Dim it As New ToolStripMenuItem(lang.Name) With {.Tag = id}
                AddHandler it.Click, Sub(s, e) SetLanguage(id)
                _langMenu.Items.Add(it)
                If id.Length = 0 Then _langMenu.Items.Add(New ToolStripSeparator())
            Next
            AddHandler _langMenu.Opening,
                Sub(s, e)
                    For Each it As ToolStripItem In _langMenu.Items
                        Dim mi As ToolStripMenuItem = TryCast(it, ToolStripMenuItem)
                        If mi IsNot Nothing Then mi.Checked = String.Equals(CStr(mi.Tag), _meta.Language, StringComparison.OrdinalIgnoreCase)
                    Next
                End Sub
        End If
        _langMenu.Show(_strip, New Point(0, _strip.Height))
    End Sub

    Private Sub SetLanguage(id As String)
        If _locked OrElse _editor Is Nothing Then Return
        _meta.Language = id
        CodeLanguages.LastUsed = id
        If _strip IsNot Nothing Then _strip.LanguageName = CodeLanguages.Find(id).Name
        _editor.Language = id
        RaiseEvent MetaEdited(Me, EventArgs.Empty)
    End Sub

    Private Sub CopyCode()
        If _editor Is Nothing OrElse _editor.TextLength = 0 Then Return
        Try
            Dim t As String = If(_editor.SelectionLength > 0, _editor.SelectedText, _editor.Text)
            Clipboard.SetText(t.Replace(vbLf, vbCrLf))
            If _strip IsNot Nothing Then _strip.ShowCopied()
        Catch ex As Exception
            ' another app is holding the clipboard
        End Try
    End Sub

    ' ---- Markdown ----

    Private Sub ShowMarkdownPreview()
        _mdEditing = False
        _suppressDirty = True
        Try
            _editor.PlainMode = False
            _editor.Language = ""
            _editor.[ReadOnly] = True
            _mdRender = MarkdownRenderer.Render(_mdSource, _editor.ForeColor, _editor.BackColor)
            _editor.Rtf = _mdRender.Rtf
            _editor.ReapplyZoom()
            _editor.Select(0, 0)
        Finally
            _suppressDirty = False
        End Try
    End Sub

    Private Sub BeginMarkdownEdit(previewIndex As Integer)
        If Not IsMarkdown OrElse _mdEditing OrElse _locked OrElse _editor Is Nothing OrElse _editor.IsDisposed Then Return
        Dim caret As Integer = SourceIndexFor(previewIndex)
        _mdEditing = True
        _suppressDirty = True
        Try
            _editor.[ReadOnly] = False
            _editor.Text = _mdSource
            _editor.ResetToPlain()
            _editor.PlainMode = True
            _editor.Language = "md"
            _editor.ReapplyZoom()
            _editor.ColorizeNow()
            _editor.Select(Math.Min(caret, _editor.TextLength), 0)
        Finally
            _suppressDirty = False
        End Try
        _editor.ScrollToCaret()
        RaiseEvent Activated(Me, EventArgs.Empty)
    End Sub

    Private Sub EndMarkdownEdit()
        If Not _mdEditing OrElse _editor Is Nothing OrElse _editor.IsDisposed Then Return
        _mdSource = BlockFormats.NormalizeNewlines(_editor.Text)
        ShowMarkdownPreview()
    End Sub

    Private Shared ReadOnly MdPrefix As New Regex("^\s*(?:#{1,6}\s+|(?:>\s?)+|[-*+]\s+(?:\[[ xX]\]\s+)?|\d{1,9}[.)]\s+(?:\[[ xX]\]\s+)?)?", RegexOptions.Compiled)

    ''' <summary>Where the caret goes in the source for a click on the preview (same line, near the same column).</summary>
    Private Function SourceIndexFor(previewIndex As Integer) As Integer
        If previewIndex < 0 OrElse _mdRender Is Nothing Then Return _mdSource.Length
        Dim shown As String = _editor.Text
        previewIndex = Math.Min(previewIndex, shown.Length)
        Dim para As Integer = 0
        Dim paraStart As Integer = 0
        For k As Integer = 0 To previewIndex - 1
            If shown(k) = ControlChars.Lf Then
                para += 1
                paraStart = k + 1
            End If
        Next
        Dim lines As String() = _mdSource.Split(ControlChars.Lf)
        Dim srcLine As Integer = If(para < _mdRender.LineMap.Count, _mdRender.LineMap(para), lines.Length - 1)
        srcLine = Math.Max(0, Math.Min(srcLine, lines.Length - 1))
        Dim lineStart As Integer = 0
        For k As Integer = 0 To srcLine - 1
            lineStart += lines(k).Length + 1
        Next
        Dim line As String = lines(srcLine)
        Dim prefix As Integer = MdPrefix.Match(line).Length
        ' lists and quotes show a mark and a tab in front of the text
        Dim shownLine As String = shown.Substring(paraStart, Math.Max(0, Math.Min(shown.Length, If(shown.IndexOf(ControlChars.Lf, paraStart) < 0, shown.Length, shown.IndexOf(ControlChars.Lf, paraStart))) - paraStart))
        Dim shownPrefix As Integer = If(shownLine.IndexOf(ControlChars.Tab) >= 0 AndAlso shownLine.IndexOf(ControlChars.Tab) <= 3, shownLine.IndexOf(ControlChars.Tab) + 1, 0)
        Dim col As Integer = Math.Max(0, previewIndex - paraStart - shownPrefix)
        Return lineStart + Math.Min(line.Length, prefix + col)
    End Function

    Private Function LinkAt(p As Point) As MarkdownLink
        If _mdRender Is Nothing OrElse _mdRender.Links.Count = 0 OrElse _editor.TextLength = 0 Then Return Nothing
        Dim idx As Integer = _editor.GetCharIndexFromPosition(p)
        Dim at As Point = _editor.GetPositionFromCharIndex(idx)
        If Math.Abs(at.Y - p.Y) > _editor.Font.Height * 3 Then Return Nothing
        For Each l As MarkdownLink In _mdRender.Links
            If idx >= l.Start AndAlso idx < l.Start + l.Length Then Return l
        Next
        Return Nothing
    End Function

    Private Shared Sub OpenLink(url As String)
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(url, UriKind.Absolute, u) Then Return
        If u.Scheme <> Uri.UriSchemeHttp AndAlso u.Scheme <> Uri.UriSchemeHttps AndAlso u.Scheme <> Uri.UriSchemeMailto Then Return
        Try
            Process.Start(New ProcessStartInfo(u.AbsoluteUri) With {.UseShellExecute = True})
        Catch ex As Exception
            ' no browser or mail app set up
        End Try
    End Sub

    Private Sub MdEditor_Enter(sender As Object, e As EventArgs)
        If _mdEditing OrElse _locked Then Return
        Dim idx As Integer = -1
        If Control.MouseButtons = MouseButtons.Left Then
            Dim p As Point = _editor.PointToClient(Control.MousePosition)
            If _editor.ClientRectangle.Contains(p) Then
                If (Control.ModifierKeys And Keys.Control) = Keys.Control AndAlso LinkAt(p) IsNot Nothing Then Return
                idx = _editor.GetCharIndexFromPosition(p)
            End If
        End If
        BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then BeginMarkdownEdit(idx)))
    End Sub

    Private Sub MdEditor_MouseDown(sender As Object, e As MouseEventArgs)
        If _mdEditing OrElse e.Button <> MouseButtons.Left Then Return
        If (Control.ModifierKeys And Keys.Control) = Keys.Control Then
            Dim l As MarkdownLink = LinkAt(e.Location)
            If l IsNot Nothing Then
                OpenLink(l.Url)
                Return
            End If
        End If
        If _locked OrElse Not _editor.Focused Then Return
        Dim idx As Integer = _editor.GetCharIndexFromPosition(e.Location)
        BeginInvoke(New MethodInvoker(Sub() If Not IsDisposed Then BeginMarkdownEdit(idx)))
    End Sub

    ' ---- shared ----

    Private Sub ApplyFormatBack(back As Color)
        If _editor Is Nothing Then Return
        If IsCode Then
            _editor.BackColor = CodeBack(back)
            If _strip IsNot Nothing Then _strip.BackColor = CodeBack(back)
            _editor.RecolorAll()
        ElseIf IsMarkdown Then
            If _mdEditing Then
                _editor.RecolorAll()
            Else
                ShowMarkdownPreview()
            End If
        End If
    End Sub

    Private Sub ApplyFormatLock(locked As Boolean)
        If _strip IsNot Nothing Then _strip.ReadOnlyMode = locked
        If IsMarkdown Then
            If locked Then EndMarkdownEdit()
            _editor.[ReadOnly] = True
        End If
    End Sub

    ''' <summary>What the block's file should hold after turning it into another format.</summary>
    Friend Function ContentFor(target As String) As Byte()
        If _editor Is Nothing Then Return Nothing
        Dim t As String = BlockFormats.Normalize(target)
        If t = BlockFormats.Rich Then
            If IsMarkdown Then
                Dim src As String = PlainContent()
                Return System.Text.Encoding.ASCII.GetBytes(MarkdownRenderer.Render(src, _editor.ForeColor, BackColor).Rtf)
            End If
            ' code keeps its colours and font as rich text
            Using ms As New IO.MemoryStream()
                _editor.SaveFile(ms, RichTextBoxStreamType.RichText)
                Return ms.ToArray()
            End Using
        End If
        If IsPlainFormat Then Return BlockFormats.EncodeText(PlainContent())
        Return BlockFormats.EncodeText(_editor.Text)
    End Function

    ''' <summary>True if a rich text block has colours, styles or lists that plain text would lose.</summary>
    Friend Function HasStyledText() As Boolean
        If _editor Is Nothing OrElse IsPlainFormat OrElse _editor.TextLength = 0 Then Return False
        Return Regex.IsMatch(_editor.Rtf, "\\(b|i|ul|strike)(?![a-z0-9\-])|\\highlight[1-9]|\\cf([2-9]|\d\d)|\\pn|\\fs(?!20\b)\d+")
    End Function

    ''' <summary>The file was rewritten from outside (turned into another format): nothing to save here.</summary>
    Friend Sub DiscardChanges()
        _dirty = False
    End Sub

    Private Sub SetInitialPlainText(text As String)
        Dim t As String = BlockFormats.NormalizeNewlines(text)
        If IsMarkdown Then
            _mdSource = t
            If _mdEditing Then
                _editor.Text = t
            Else
                ShowMarkdownPreview()
            End If
        Else
            _editor.Text = t
            _editor.ColorizeNow()
            _editor.ResetHistory()
        End If
        _editor.Select(0, 0)
        _dirty = True
        RaiseEvent TextEdited(Me, EventArgs.Empty)
    End Sub

    Private Sub BuildFormatMenuItems()
        _turnIntoMenu = New ToolStripMenuItem("Turn into")
        For Each f As String In New String() {BlockFormats.Rich, BlockFormats.Code, BlockFormats.Markdown}
            Dim target As String = f
            Dim name As String = BlockFormats.DisplayName(f)
            Dim it As New ToolStripMenuItem(Char.ToUpperInvariant(name(0)) & name.Substring(1)) With {.Tag = target}
            AddHandler it.Click, Sub(s, e) RaiseEvent ConvertRequested(Me, target)
            _turnIntoMenu.DropDownItems.Add(it)
        Next
        AddHandler _turnIntoMenu.DropDownOpening,
            Sub(s, e)
                For Each it As ToolStripItem In _turnIntoMenu.DropDownItems
                    Dim mi As ToolStripMenuItem = DirectCast(it, ToolStripMenuItem)
                    Dim isCurrent As Boolean = CStr(mi.Tag) = Format
                    mi.Checked = isCurrent
                    mi.Enabled = Not isCurrent
                Next
            End Sub
        _menu.Items.Add(_turnIntoMenu)
    End Sub

    ''' <summary>A submenu of the block kinds to add ("Add below", "Add to the right").</summary>
    Private Function AddKindsMenu(text As String, beside As Boolean) As ToolStripMenuItem
        Dim sub1 As New ToolStripMenuItem(text)
        sub1.DropDownItems.Add("Text block", Nothing, Sub(s, e) RaiseEvent AddRequested(Me, BlockKind.Text, beside))
        sub1.DropDownItems.Add("To-do list", Nothing, Sub(s, e) RaiseEvent AddRequested(Me, BlockKind.ToDo, beside))
        sub1.DropDownItems.Add("Code block", Nothing, Sub(s, e) RaiseEvent AddFormatRequested(Me, BlockFormats.Code, beside))
        sub1.DropDownItems.Add("Markdown block", Nothing, Sub(s, e) RaiseEvent AddFormatRequested(Me, BlockFormats.Markdown, beside))
        sub1.DropDownItems.Add("Image...", Nothing, Sub(s, e) RaiseEvent AddRequested(Me, BlockKind.Image, beside))
        _menu.Items.Add(sub1)
        Return sub1
    End Function

End Class
