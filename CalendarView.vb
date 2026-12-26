
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Linq
Imports System.Windows.Forms

Friend Class CalendarView
    Inherits Control

    ''' <summary>A day was clicked (SelectedDate is already updated).</summary>
    Public Event DateChosen As Action(Of Date)
    Public Event TodayChosen As EventHandler
    Public Event AllDatesChosen As EventHandler

    Private Enum ViewMode
        Days
        Months
        Years
    End Enum

    Private Const HitNone As Integer = -1
    Private Const HitPrev As Integer = 0
    Private Const HitNext As Integer = 1
    Private Const HitTitle As Integer = 2
    Private Const HitToday As Integer = 3
    Private Const HitAll As Integer = 4
    Private Const HitCell As Integer = 100

    Private Const MinYear As Integer = 1900
    Private Const MaxYear As Integer = 2200

    Private _mode As ViewMode = ViewMode.Days
    Private _viewMonth As Date = New Date(DateTime.Today.Year, DateTime.Today.Month, 1)
    Private _yearPage As Integer
    Private _selected As Date? = Nothing
    Private ReadOnly _marked As New HashSet(Of Date)()
    Private _accent As Color = Color.Goldenrod
    Private _showFooter As Boolean = True
    Private _hot As Integer = HitNone

    Private ReadOnly _ink As Color = Color.FromArgb(55, 50, 40)
    Private ReadOnly _muted As Color = Color.FromArgb(165, 165, 160)
    Private ReadOnly _fontDay As New Font("Segoe UI", 10.0F)
    Private ReadOnly _fontDayMarked As New Font("Segoe UI", 10.0F, FontStyle.Bold)   ' days that have notes
    Private ReadOnly _fontTitle As New Font("Segoe UI Semibold", 11.0F)
    Private ReadOnly _fontSmall As New Font("Segoe UI", 8.5F)

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        BackColor = Color.White
        ApplySize()
    End Sub

    ' =========================================================
    ' Public surface
    ' =========================================================

    Public Property SelectedDate As Date?
        Get
            Return _selected
        End Get
        Set(value As Date?)
            _selected = If(value.HasValue, value.Value.Date, CType(Nothing, Date?))
            If _selected.HasValue Then _viewMonth = New Date(_selected.Value.Year, _selected.Value.Month, 1)
            _mode = ViewMode.Days
            Invalidate()
        End Set
    End Property

    Public Property AccentColor As Color
        Get
            Return _accent
        End Get
        Set(value As Color)
            _accent = value
            Invalidate()
        End Set
    End Property

    Public Property ShowFooter As Boolean
        Get
            Return _showFooter
        End Get
        Set(value As Boolean)
            _showFooter = value
            ApplySize()
            Invalidate()
        End Set
    End Property

    Public Sub SetMarkedDates(dates As IEnumerable(Of Date))
        _marked.Clear()
        For Each d As Date In dates
            _marked.Add(d.Date)
        Next
        Invalidate()
    End Sub

    ' =========================================================
    ' Metrics
    ' =========================================================

    Private ReadOnly Property Pad As Integer
        Get
            Return Dpi.S(10)
        End Get
    End Property

    Private ReadOnly Property HeaderH As Integer
        Get
            Return Dpi.S(40)
        End Get
    End Property

    Private ReadOnly Property WeekH As Integer
        Get
            Return Dpi.S(26)
        End Get
    End Property

    Private ReadOnly Property CellW As Integer
        Get
            Return Dpi.S(40)
        End Get
    End Property

    Private ReadOnly Property CellH As Integer
        Get
            Return Dpi.S(36)
        End Get
    End Property

    Private ReadOnly Property FooterH As Integer
        Get
            Return If(_showFooter, Dpi.S(46), Pad)
        End Get
    End Property

    Private ReadOnly Property GridW As Integer
        Get
            Return 7 * CellW
        End Get
    End Property

    Private ReadOnly Property GridH As Integer
        Get
            Return WeekH + 6 * CellH
        End Get
    End Property

    Private Sub ApplySize()
        Size = New Size(2 * Pad + GridW, Pad + HeaderH + GridH + FooterH)
    End Sub

    Private Function PrevRect() As Rectangle
        Dim s As Integer = Dpi.S(30)
        Return New Rectangle(Pad, Pad + (HeaderH - s) \ 2, s, s)
    End Function

    Private Function NextRect() As Rectangle
        Dim s As Integer = Dpi.S(30)
        Return New Rectangle(Pad + GridW - s, Pad + (HeaderH - s) \ 2, s, s)
    End Function

    Private Function TitleRect() As Rectangle
        Dim l As Integer = PrevRect().Right + Dpi.S(4)
        Dim r As Integer = NextRect().Left - Dpi.S(4)
        Dim h As Integer = Dpi.S(30)
        Return New Rectangle(l, Pad + (HeaderH - h) \ 2, r - l, h)
    End Function

    Private Function FooterRect(index As Integer) As Rectangle
        Dim gap As Integer = Dpi.S(8)
        Dim w As Integer = (GridW - gap) \ 2
        Dim y As Integer = Height - FooterH + Dpi.S(6)
        Return New Rectangle(Pad + index * (w + gap), y, w, Dpi.S(32))
    End Function

    Private Function DayCellRect(i As Integer) As Rectangle
        Return New Rectangle(Pad + (i Mod 7) * CellW, Pad + HeaderH + WeekH + (i \ 7) * CellH, CellW, CellH)
    End Function

    ' Months and years: 3 columns x 4 rows over the same area as the day grid.
    Private Function BigCellRect(i As Integer) As Rectangle
        Dim cw As Integer = GridW \ 3
        Dim ch As Integer = GridH \ 4
        Return New Rectangle(Pad + (i Mod 3) * cw, Pad + HeaderH + (i \ 3) * ch, cw, ch)
    End Function

    Private Function CellRect(i As Integer) As Rectangle
        Return If(_mode = ViewMode.Days, DayCellRect(i), BigCellRect(i))
    End Function

    Private Function CellCount() As Integer
        Return If(_mode = ViewMode.Days, 42, 12)
    End Function

    Private Function FirstCellDate() As Date
        Dim first As DayOfWeek = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek
        Dim offset As Integer = (CInt(_viewMonth.DayOfWeek) - CInt(first) + 7) Mod 7
        Return _viewMonth.AddDays(-offset)
    End Function

    Private Function HitTest(p As Point) As Integer
        If PrevRect().Contains(p) Then Return HitPrev
        If NextRect().Contains(p) Then Return HitNext
        If TitleRect().Contains(p) Then Return HitTitle
        If _showFooter Then
            If FooterRect(0).Contains(p) Then Return HitToday
            If FooterRect(1).Contains(p) Then Return HitAll
        End If
        For i As Integer = 0 To CellCount() - 1
            If CellRect(i).Contains(p) Then Return HitCell + i
        Next
        Return HitNone
    End Function

    ' =========================================================
    ' Navigation
    ' =========================================================

    Private Sub Navigate(dir As Integer)
        Select Case _mode
            Case ViewMode.Days
                SetViewMonth(_viewMonth.Year, _viewMonth.Month + dir)
            Case ViewMode.Months
                SetViewMonth(_viewMonth.Year + dir, _viewMonth.Month)
            Case ViewMode.Years
                _yearPage = ClampPage(_yearPage + 12 * dir)
        End Select
        Invalidate()
    End Sub

    Private Sub SetViewMonth(year As Integer, month As Integer)
        While month < 1
            month += 12
            year -= 1
        End While
        While month > 12
            month -= 12
            year += 1
        End While
        year = Math.Max(MinYear, Math.Min(MaxYear, year))
        _viewMonth = New Date(year, month, 1)
    End Sub

    Private Shared Function ClampPage(startYear As Integer) As Integer
        Return Math.Max(MinYear, Math.Min(MaxYear - 11, startYear))
    End Function

    Private Sub ActivateHit(hit As Integer)
        Select Case hit
            Case HitPrev
                Navigate(-1)
            Case HitNext
                Navigate(1)
            Case HitTitle
                If _mode = ViewMode.Days Then
                    _mode = ViewMode.Months
                ElseIf _mode = ViewMode.Months Then
                    ' The page always contains the year that is being viewed.
                    _yearPage = ClampPage(_viewMonth.Year - 5)
                    _mode = ViewMode.Years
                Else
                    _mode = ViewMode.Days
                End If
                Invalidate()
            Case HitToday
                RaiseEvent TodayChosen(Me, EventArgs.Empty)
            Case HitAll
                RaiseEvent AllDatesChosen(Me, EventArgs.Empty)
            Case Is >= HitCell
                Dim i As Integer = hit - HitCell
                Select Case _mode
                    Case ViewMode.Days
                        Dim d As Date = FirstCellDate().AddDays(i)
                        _selected = d
                        _viewMonth = New Date(d.Year, d.Month, 1)
                        Invalidate()
                        RaiseEvent DateChosen(d)
                    Case ViewMode.Months
                        SetViewMonth(_viewMonth.Year, i + 1)
                        _mode = ViewMode.Days
                        Invalidate()
                    Case ViewMode.Years
                        SetViewMonth(_yearPage + i, _viewMonth.Month)
                        _mode = ViewMode.Months
                        Invalidate()
                End Select
        End Select
    End Sub

    ' =========================================================
    ' Mouse
    ' =========================================================

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h As Integer = HitTest(e.Location)
        If h <> _hot Then
            _hot = h
            Cursor = If(h = HitNone, Cursors.Default, Cursors.Hand)
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If _hot <> HitNone Then
            _hot = HitNone
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim h As Integer = HitTest(e.Location)
        If h <> HitNone Then ActivateHit(h)
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        Navigate(If(e.Delta > 0, -1, 1))
    End Sub

    ' =========================================================
    ' Painting
    ' =========================================================

    Private Const CenterFlags As TextFormatFlags =
        TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
        TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine

    Private Sub FillRound(g As Graphics, r As Rectangle, color As Color, radius As Single)
        Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), radius)
            Using br As New SolidBrush(color)
                g.FillPath(br, path)
            End Using
        End Using
    End Sub

    Private Sub RingRound(g As Graphics, r As Rectangle, color As Color, radius As Single)
        Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), radius)
            Using pen As New Pen(color, 1.5F)
                g.DrawPath(pen, path)
            End Using
        End Using
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim hoverCol As Color = Color.FromArgb(22, _ink)
        Dim radius As Single = Dpi.S(6)

        ' ---- header ----
        If _hot = HitPrev Then FillRound(g, PrevRect(), hoverCol, radius)
        If _hot = HitNext Then FillRound(g, NextRect(), hoverCol, radius)
        If _hot = HitTitle Then FillRound(g, TitleRect(), hoverCol, radius)
        GlyphPainter.Draw(g, GlyphKind.ChevronLeft, PrevRect(), _ink, False)
        GlyphPainter.Draw(g, GlyphKind.ChevronRight, NextRect(), _ink, False)
        TextRenderer.DrawText(g, TitleText(), _fontTitle, TitleRect(), _ink, CenterFlags)

        Select Case _mode
            Case ViewMode.Days
                PaintDays(g, hoverCol, radius)
            Case ViewMode.Months
                PaintMonths(g, hoverCol, radius)
            Case ViewMode.Years
                PaintYears(g, hoverCol, radius)
        End Select

        If _showFooter Then PaintFooter(g, hoverCol, radius)
    End Sub

    Private Function TitleText() As String
        Select Case _mode
            Case ViewMode.Days
                Return _viewMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture)
            Case ViewMode.Months
                Return _viewMonth.Year.ToString()
            Case Else
                Return _yearPage & " - " & (_yearPage + 11)
        End Select
    End Function

    Private Sub PaintDays(g As Graphics, hoverCol As Color, radius As Single)
        Dim dtf As DateTimeFormatInfo = CultureInfo.CurrentCulture.DateTimeFormat

        ' weekday names
        For k As Integer = 0 To 6
            Dim dow As DayOfWeek = CType((CInt(dtf.FirstDayOfWeek) + k) Mod 7, DayOfWeek)
            Dim r As New Rectangle(Pad + k * CellW, Pad + HeaderH, CellW, WeekH)
            TextRenderer.DrawText(g, dtf.GetShortestDayName(dow), _fontSmall, r, _muted, CenterFlags)
        Next

        Dim start As Date = FirstCellDate()
        Dim today As Date = DateTime.Today
        For i As Integer = 0 To 41
            Dim d As Date = start.AddDays(i)
            Dim cell As Rectangle = DayCellRect(i)
            Dim box As Rectangle = Rectangle.Inflate(cell, -Dpi.S(2), -Dpi.S(2))
            Dim isSel As Boolean = _selected.HasValue AndAlso _selected.Value = d
            Dim inMonth As Boolean = (d.Month = _viewMonth.Month)

            If isSel Then
                FillRound(g, box, _accent, radius)
            ElseIf _hot = HitCell + i Then
                FillRound(g, box, hoverCol, radius)
            End If
            If d = today AndAlso Not isSel Then RingRound(g, box, _accent, radius)

            Dim col As Color = If(isSel, Color.White, If(inMonth, _ink, _muted))
            Dim hasNotes As Boolean = _marked.Contains(d)
            TextRenderer.DrawText(g, d.Day.ToString(), If(hasNotes, _fontDayMarked, _fontDay),
                                  New Rectangle(box.X, box.Y - Dpi.S(2), box.Width, box.Height), col, CenterFlags)

            If hasNotes Then DrawDot(g, box, If(isSel, Color.White, _accent))
        Next
    End Sub

    Private Sub DrawDot(g As Graphics, box As Rectangle, col As Color)
        Dim s As Single = Math.Max(3.0F, Dpi.S(4))
        Using br As New SolidBrush(col)
            g.FillEllipse(br, box.X + (box.Width - s) / 2.0F, box.Bottom - s - Dpi.S(3), s, s)
        End Using
    End Sub

    Private Sub PaintMonths(g As Graphics, hoverCol As Color, radius As Single)
        Dim names As String() = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedMonthNames
        Dim today As Date = DateTime.Today
        For i As Integer = 0 To 11
            Dim box As Rectangle = Rectangle.Inflate(BigCellRect(i), -Dpi.S(4), -Dpi.S(4))
            Dim isView As Boolean = (i + 1 = _viewMonth.Month)
            If isView Then
                FillRound(g, box, _accent, radius)
            ElseIf _hot = HitCell + i Then
                FillRound(g, box, hoverCol, radius)
            End If
            If today.Year = _viewMonth.Year AndAlso today.Month = i + 1 AndAlso Not isView Then RingRound(g, box, _accent, radius)

            TextRenderer.DrawText(g, names(i), _fontDay, box, If(isView, Color.White, _ink), CenterFlags)
            Dim m As Integer = i + 1
            If _marked.Any(Function(d) d.Year = _viewMonth.Year AndAlso d.Month = m) Then
                DrawDot(g, box, If(isView, Color.White, _accent))
            End If
        Next
    End Sub

    Private Sub PaintYears(g As Graphics, hoverCol As Color, radius As Single)
        Dim today As Date = DateTime.Today
        For i As Integer = 0 To 11
            Dim y As Integer = _yearPage + i
            Dim box As Rectangle = Rectangle.Inflate(BigCellRect(i), -Dpi.S(4), -Dpi.S(4))
            Dim isView As Boolean = (y = _viewMonth.Year)
            If isView Then
                FillRound(g, box, _accent, radius)
            ElseIf _hot = HitCell + i Then
                FillRound(g, box, hoverCol, radius)
            End If
            If y = today.Year AndAlso Not isView Then RingRound(g, box, _accent, radius)

            TextRenderer.DrawText(g, y.ToString(), _fontDay, box, If(isView, Color.White, _ink), CenterFlags)
            If _marked.Any(Function(d) d.Year = y) Then DrawDot(g, box, If(isView, Color.White, _accent))
        Next
    End Sub

    Private Sub PaintFooter(g As Graphics, hoverCol As Color, radius As Single)
        Dim labels As String() = {"Today", "All dates"}
        For k As Integer = 0 To 1
            Dim r As Rectangle = FooterRect(k)
            Dim active As Boolean = (k = 1 AndAlso Not _selected.HasValue)
            If active Then
                FillRound(g, r, Color.FromArgb(60, _accent), radius)
            ElseIf _hot = HitToday + k Then
                FillRound(g, r, hoverCol, radius)
            End If
            RingRound(g, r, Color.FromArgb(110, _accent), radius)
            TextRenderer.DrawText(g, labels(k), _fontDay, r, _ink, CenterFlags)
        Next
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _fontDay.Dispose()
            _fontDayMarked.Dispose()
            _fontTitle.Dispose()
            _fontSmall.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
