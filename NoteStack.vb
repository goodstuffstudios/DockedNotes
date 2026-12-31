Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' Vertical, scrollable list of note cards that always fits the available width.
'''
''' This is the ONE composited (WS_EX_COMPOSITED) layer of the note list: the whole subtree
''' (cards, headers, blocks, editors) is painted into a single back buffer and presented at once.
''' That is what stops the smeared / "spaghetti" headers when a card changes height and the cards
''' below it are moved. Cards and blocks must NOT set the style themselves: nested composited
''' windows leave stale pixels and make every repaint more expensive.
'''
''' The flip side is that a composited window paints its children through WM_PRINT, and a window
''' that is being resized while it does that (RichEdit boxes especially) can come out as black
''' rectangles. So the style is switched OFF while the window is being resized and back ON once the
''' resizing has settled:
'''   * SetComposited(False/True)  - held off for a whole user drag (WM_ENTERSIZEMOVE / WM_EXITSIZEMOVE)
'''   * PulseUncomposited()        - every other resize (docking, search bar, slide, work-area change):
'''                                  off right now, back on 160 ms after the last call.
''' </summary>
Friend Class NoteStack
    Inherits FlowLayoutPanel

    Private Const GWL_EXSTYLE As Integer = -20
    Private Const WS_EX_COMPOSITED As Integer = &H2000000

    Private _emptyText As String = "Click + to add your first note"
    Private _emptyColor As Color = Color.Gray
    Private _wasEmpty As Boolean = True

    Private _forceOff As Boolean        ' user is dragging / sizing the window
    Private _pulseOff As Boolean        ' a programmatic resize is settling
    Private ReadOnly _pulseTimer As New Timer() With {.Interval = 160}

    Public Property EmptyText As String
        Get
            Return _emptyText
        End Get
        Set(value As String)
            If _emptyText = value Then Return
            _emptyText = value
            If _wasEmpty Then Invalidate()
        End Set
    End Property

    Public Property EmptyColor As Color
        Get
            Return _emptyColor
        End Get
        Set(value As Color)
            _emptyColor = value
            If _wasEmpty Then Invalidate()
        End Set
    End Property

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="GetWindowLong")>
    Private Shared Function GetWindowLong32(hWnd As IntPtr, nIndex As Integer) As Integer
    End Function

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SetWindowLong")>
    Private Shared Function SetWindowLong32(hWnd As IntPtr, nIndex As Integer, dwNewLong As Integer) As Integer
    End Function

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="GetWindowLongPtr")>
    Private Shared Function GetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer) As IntPtr
    End Function

    <System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint:="SetWindowLongPtr")>
    Private Shared Function SetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
    End Function

    Public Sub New()
        FlowDirection = FlowDirection.TopDown
        WrapContents = False
        ' This list never scrolls sideways: switch the horizontal scroll bar off for good (the cards are
        ' always sized to fit), instead of only hiding it after every layout.
        AutoScroll = False
        HorizontalScroll.Maximum = 0
        HorizontalScroll.Visible = False
        AutoScroll = True
        DoubleBuffered = True
        Padding = New Padding(Dpi.S(8), Dpi.S(8), Dpi.S(8), Dpi.S(2))

        AddHandler _pulseTimer.Tick,
            Sub(s, e)
                _pulseTimer.Stop()
                _pulseOff = False
                ApplyComposited()
            End Sub
    End Sub

    ' =========================================================
    ' Composited drawing (see the class comment)
    ' =========================================================

    Private Function WantComposited() As Boolean
        Return Not (_forceOff OrElse _pulseOff)
    End Function

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp As CreateParams = MyBase.CreateParams
            If WantComposited() Then cp.ExStyle = cp.ExStyle Or WS_EX_COMPOSITED
            Return cp
        End Get
    End Property

    ''' <summary>Held off for as long as the user is dragging / sizing the window; True hands it back.</summary>
    Public Sub SetComposited(enabled As Boolean)
        _forceOff = Not enabled
        If enabled Then _pulseOff = False
        ApplyComposited()
    End Sub

    ''' <summary>
    ''' Call on every resize of the window that did not come from the user's own drag. Composited drawing
    ''' goes off immediately and comes back 160 ms after the last call.
    ''' </summary>
    Public Sub PulseUncomposited()
        If _forceOff OrElse Not IsHandleCreated Then Return
        _pulseOff = True
        ApplyComposited()
        _pulseTimer.Stop()
        _pulseTimer.Start()
    End Sub

    Private Sub ApplyComposited()
        If Not IsHandleCreated Then Return
        Dim enabled As Boolean = WantComposited()
        Dim exStyle As Long = If(IntPtr.Size = 8,
                                 GetWindowLongPtr64(Handle, GWL_EXSTYLE).ToInt64(),
                                 GetWindowLong32(Handle, GWL_EXSTYLE))
        Dim nextStyle As Long = If(enabled, exStyle Or WS_EX_COMPOSITED, exStyle And Not CLng(WS_EX_COMPOSITED))
        If nextStyle = exStyle Then Return

        If IntPtr.Size = 8 Then
            SetWindowLongPtr64(Handle, GWL_EXSTYLE, New IntPtr(nextStyle))
        Else
            SetWindowLong32(Handle, GWL_EXSTYLE, CInt(nextStyle))
        End If
        Invalidate(True)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _pulseTimer.Dispose()
        MyBase.Dispose(disposing)
    End Sub

    ' ---- keeping every card exactly as wide as the list ----
    ' When a card gets taller the vertical scroll bar can appear AFTER the cards were laid out, which makes
    ' the list narrower by the width of the bar. If the cards are not narrowed with it they stick out
    ' underneath the scroll bar (and the note's content goes missing). ClientSize is a cached value that
    ' only changes when Windows sends a size message, and a bar appearing in the middle of a layout does
    ' not always send one, so the width is read straight from Windows and re-checked after every layout.

    <System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)>
    Private Structure ClientRectI
        Public Left As Integer
        Public Top As Integer
        Public Right As Integer
        Public Bottom As Integer
    End Structure

    Private Declare Auto Function GetClientRect Lib "user32" (hWnd As IntPtr, ByRef lpRect As ClientRectI) As Boolean

    Private _reconcileQueued As Boolean

    Private Function RealClientWidth() As Integer
        If IsHandleCreated Then
            Dim r As ClientRectI
            If GetClientRect(Handle, r) Then Return r.Right - r.Left
        End If
        Return ClientSize.Width
    End Function

    Private Sub QueueReconcile()
        If _reconcileQueued OrElse Not IsHandleCreated Then Return
        _reconcileQueued = True
        BeginInvoke(New MethodInvoker(
            Sub()
                _reconcileQueued = False
                If IsDisposed Then Return
                ResizeCards()            ' does nothing when every card already fits
            End Sub))
    End Sub

    ''' <summary>
    ''' Scrolls just enough to bring a newly expanded card into view without
    ''' pushing its header above the top of the viewport.
    ''' </summary>
    Public Sub EnsureCardVisible(card As Control)
        If card Is Nothing OrElse Not IsHandleCreated OrElse Not Controls.Contains(card) Then Return

        ' Force layout so DisplayRectangle and card.Bounds reflect the new height
        PerformLayout()

        Dim viewH As Integer = ClientSize.Height
        If viewH <= 0 Then Return

        Dim currentScrollY As Integer = -AutoScrollPosition.Y
        Dim cardTop As Integer = card.Top + currentScrollY
        Dim cardBottom As Integer = card.Bottom + currentScrollY
        Dim pad As Integer = Dpi.S(8)

        ' Only scroll if the bottom of the card is cut off below the viewport
        If card.Bottom <= viewH - pad Then Return

        Dim targetScrollY As Integer
        If card.Height + pad * 2 <= viewH Then
            ' The entire card fits in the viewport: align its bottom with the bottom edge
            targetScrollY = cardBottom - viewH + pad
        Else
            ' The card is taller than the viewport: align its header near the top
            targetScrollY = cardTop - pad
        End If

        targetScrollY = Math.Max(0, targetScrollY)
        If targetScrollY <> currentScrollY Then
            AutoScrollPosition = New Point(-AutoScrollPosition.X, targetScrollY)
        End If
    End Sub

    ''' <summary>
    ''' Makes every card as wide as the list. Does nothing (and in particular forces no layout)
    ''' when every card already has the right width.
    ''' </summary>
    Public Sub ResizeCards()
        Dim w As Integer = RealClientWidth() - Padding.Horizontal
        If w <= 0 Then Return

        Dim needsWork As Boolean = False
        For Each c As Control In Controls
            If c.Width <> Math.Max(Dpi.S(40), w - c.Margin.Horizontal) Then
                needsWork = True
                Exit For
            End If
        Next
        If Not needsWork Then Return

        SuspendLayout()
        For Each c As Control In Controls
            Dim target As Integer = Math.Max(Dpi.S(40), w - c.Margin.Horizontal)
            If c.Width <> target Then c.Width = target
        Next
        ResumeLayout(True)
    End Sub

    ' ---- scrolling ----
    ' A scrolling panel normally jumps to whatever control just got the focus. That is what threw
    ' the list to the top after closing the full-size image viewer (focus returns to some other
    ' control). Automatic focus-scrolling is switched off (the list stays exactly where it is);
    ' explicit requests go through BringIntoView (or RevealScreenPoint), which are allowed.
    Private _explicitScroll As Boolean

    Protected Overrides Function ScrollToControl(activeControl As Control) As Point
        If _explicitScroll Then Return MyBase.ScrollToControl(activeControl)
        Return AutoScrollPosition
    End Function

    Public Sub BringIntoView(c As Control)
        _explicitScroll = True
        Try
            ScrollControlIntoView(c)
        Finally
            _explicitScroll = False
        End Try
    End Sub

    ' ---- revealing part of a card (Show more / Show less on a long text block) ----

    ''' <summary>Y of point (0, y) of control c, in this list's client coordinates.</summary>
    Public Function ClientYOf(c As Control, y As Integer) As Integer
        If c Is Nothing OrElse Not IsHandleCreated OrElse Not c.IsHandleCreated Then Return 0
        Return PointToClient(c.PointToScreen(New Point(0, y))).Y
    End Function

    ''' <summary>
    ''' Scrolls the least amount needed so rows spanTop..spanBottom of control c are fully in view.
    ''' When the span is taller than the list, its top is shown.
    ''' </summary>
    Public Sub RevealSpan(c As Control, spanTop As Integer, spanBottom As Integer)
        If c Is Nothing OrElse Not IsHandleCreated OrElse Not c.IsHandleCreated OrElse Not Contains(c) Then Return
        PerformLayout()
        Dim viewH As Integer = ClientSize.Height
        If viewH <= 0 Then Return
        Dim pad As Integer = Dpi.S(8)
        Dim topY As Integer = ClientYOf(c, spanTop)
        Dim bottomY As Integer = topY + Math.Max(0, spanBottom - spanTop)

        Dim delta As Integer = 0
        If bottomY - topY + pad * 2 > viewH Then
            delta = topY - pad                       ' too tall: show its top
        ElseIf bottomY > viewH - pad Then
            delta = bottomY - (viewH - pad)          ' cut off below: scroll down just enough
        ElseIf topY < pad Then
            delta = topY - pad                       ' cut off above: scroll up just enough
        End If
        ScrollByPixels(delta)
    End Sub

    ''' <summary>Scrolls so that point (0, y) of control c sits at clientY in the list again.</summary>
    Public Sub KeepAt(c As Control, y As Integer, clientY As Integer)
        If c Is Nothing OrElse Not IsHandleCreated OrElse Not c.IsHandleCreated OrElse Not Contains(c) Then Return
        PerformLayout()
        ScrollByPixels(ClientYOf(c, y) - clientY)
    End Sub

    Private Sub ScrollByPixels(delta As Integer)
        If delta = 0 Then Return
        Dim current As Integer = -AutoScrollPosition.Y
        Dim target As Integer = Math.Max(0, current + delta)
        If target <> current Then AutoScrollPosition = New Point(-AutoScrollPosition.X, target)
    End Sub

    ' Scrolls the list so a point (screen coordinates) is comfortably in view.
    Public Sub RevealScreenPoint(screenPoint As Point)
        If Not IsHandleCreated Then Return
        Dim p As Point = PointToClient(screenPoint)
        Dim margin As Integer = Dpi.S(60)
        If p.Y >= margin AndAlso p.Y <= ClientSize.Height - margin Then Return
        Dim current As Integer = -AutoScrollPosition.Y
        Dim target As Integer = Math.Max(0, current + p.Y - ClientSize.Height \ 3)
        AutoScrollPosition = New Point(-AutoScrollPosition.X, target)
    End Sub

    Protected Overrides Sub OnClientSizeChanged(e As EventArgs)
        MyBase.OnClientSizeChanged(e)
        ResizeCards()
    End Sub

    Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
        MyBase.OnLayout(levent)
        If IsHandleCreated Then NativeMethods.ShowScrollBar(Handle, NativeMethods.SB_HORZ, False)

        ' Only the "nothing to show" message needs a repaint after a layout, and only when
        ' the list switches between empty and not empty.
        Dim empty As Boolean = True
        For Each c As Control In Controls
            If c.Visible Then
                empty = False
                Exit For
            End If
        Next
        If empty <> _wasEmpty Then
            _wasEmpty = empty
            Invalidate()
        End If

        QueueReconcile()                 ' the scroll bar may have changed the width during this layout
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        If Not _wasEmpty Then Return
        TextRenderer.DrawText(e.Graphics, _emptyText, Font, ClientRectangle, _emptyColor,
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.WordBreak)
    End Sub

End Class
