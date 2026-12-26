Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

' =============================================================
' Small controls and dialogs added for priority notes, groups and the colour picker.
' (New file: add it to the project next to the other classes.)
' =============================================================

' -------------------------------------------------------------
' Star toggle shown in a note's header (priority note).
' -------------------------------------------------------------
Friend Class StarButton
    Inherits Control

    Public Event Toggled As EventHandler

    Private _checked As Boolean
    Private _hot As Boolean
    Private _ink As Color = Color.Gray
    Private ReadOnly _tip As New ToolTip()

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                 ControlStyles.SupportsTransparentBackColor, True)
        SetStyle(ControlStyles.Selectable, False)
        ' A quick second press is a second click, not a "double click" that does nothing.
        SetStyle(ControlStyles.StandardDoubleClick, False)
        BackColor = Color.Transparent
        TabStop = False
        Cursor = Cursors.Hand
        Size = New Size(Dpi.S(26), Dpi.S(26))
        UpdateTip()
    End Sub

    Public Property Checked As Boolean
        Get
            Return _checked
        End Get
        Set(value As Boolean)
            If _checked = value Then Return
            _checked = value
            UpdateTip()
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

    Private Sub UpdateTip()
        _tip.SetToolTip(Me, If(_checked, "Priority note (click to remove the star)", "Mark as a priority note"))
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

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left Then RaiseEvent Toggled(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias

        If _hot Then
            Using br As New SolidBrush(Color.FromArgb(36, _ink))
                g.FillEllipse(br, 1, 1, Width - 3, Height - 3)
            End Using
        End If

        Dim cx As Single = Width / 2.0F
        Dim cy As Single = Height / 2.0F + 0.5F
        Dim outer As Single = Math.Min(Width, Height) * 0.37F
        Dim inner As Single = outer * 0.43F

        Dim pts(9) As PointF
        For i As Integer = 0 To 9
            Dim ang As Double = -Math.PI / 2 + i * Math.PI / 5
            Dim r As Single = If(i Mod 2 = 0, outer, inner)
            pts(i) = New PointF(cx + CSng(Math.Cos(ang) * r), cy + CSng(Math.Sin(ang) * r))
        Next

        If _checked Then
            Using br As New SolidBrush(Color.FromArgb(255, 196, 40))
                g.FillPolygon(br, pts)
            End Using
            Using pen As New Pen(Color.FromArgb(205, 140, 10), 1.2F)
                pen.LineJoin = LineJoin.Round
                g.DrawPolygon(pen, pts)
            End Using
        Else
            Using pen As New Pen(Color.FromArgb(If(_hot, 230, 150), _ink), 1.4F)
                pen.LineJoin = LineJoin.Round
                g.DrawPolygon(pen, pts)
            End Using
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class

' -------------------------------------------------------------
' Toolbar button that opens the "arrange / show" menu (funnel icon).
' -------------------------------------------------------------
Friend Class ViewButton
    Inherits Control

    Private _hot As Boolean
    Private _filterActive As Boolean
    Private ReadOnly _tip As New ToolTip()

    Public Property GlyphColor As Color = Color.Black
    Public Property HoverBackColor As Color = Color.FromArgb(30, 0, 0, 0)
    Public Property AccentColor As Color = Color.Goldenrod

    ' True while a filter hides some notes: shows a small dot on the icon.
    Public Property FilterActive As Boolean
        Get
            Return _filterActive
        End Get
        Set(value As Boolean)
            If _filterActive = value Then Return
            _filterActive = value
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        SetStyle(ControlStyles.StandardDoubleClick, False)
        TabStop = False
        Cursor = Cursors.Hand
        Size = New Size(Dpi.S(30), Dpi.S(30))
        _tip.SetToolTip(Me, "Arrange and filter notes (priority, groups)")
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

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(If(Parent IsNot Nothing, Parent.BackColor, BackColor))
        g.SmoothingMode = SmoothingMode.AntiAlias

        If _hot Then
            Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 2, Height - 2), Dpi.S(6))
                Using br As New SolidBrush(HoverBackColor)
                    g.FillPath(br, path)
                End Using
            End Using
        End If

        Dim w As Single = Width
        Dim h As Single = Height
        Dim pts As PointF() = {
            New PointF(w * 0.27F, h * 0.3F), New PointF(w * 0.73F, h * 0.3F),
            New PointF(w * 0.56F, h * 0.52F), New PointF(w * 0.56F, h * 0.72F),
            New PointF(w * 0.44F, h * 0.66F), New PointF(w * 0.44F, h * 0.52F)}
        Using pen As New Pen(GlyphColor, 1.7F)
            pen.LineJoin = LineJoin.Round
            g.DrawPolygon(pen, pts)
        End Using

        If _filterActive Then
            Dim d As Single = Dpi.S(8)
            Using br As New SolidBrush(AccentColor)
                g.FillEllipse(br, w * 0.7F, h * 0.12F, d, d)
            End Using
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class

' -------------------------------------------------------------
' Tiny "type a name" dialog (used for group names).
' -------------------------------------------------------------
Friend Class TextPromptForm
    Inherits Form

    Private ReadOnly _box As New TextBox()

    Public ReadOnly Property Value As String
        Get
            Return _box.Text.Trim()
        End Get
    End Property

    Public Sub New(title As String, prompt As String, initial As String)
        Text = title
        Font = New Font("Segoe UI", 9.0F)
        FormBorderStyle = FormBorderStyle.FixedDialog
        StartPosition = FormStartPosition.CenterParent
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        TopMost = True                         ' stays visible even if the owner sits behind other windows
        BackColor = Color.White
        ClientSize = New Size(Dpi.S(340), Dpi.S(124))

        Dim lbl As New Label() With {
            .Text = prompt, .AutoSize = False, .Location = New Point(Dpi.S(14), Dpi.S(12)),
            .Size = New Size(Dpi.S(312), Dpi.S(20))}
        _box.Location = New Point(Dpi.S(14), Dpi.S(36))
        _box.Width = Dpi.S(312)
        _box.MaxLength = 40
        _box.Text = If(initial, "")

        Dim ok As New Button() With {
            .Text = "OK", .DialogResult = DialogResult.OK, .Size = New Size(Dpi.S(88), Dpi.S(30)),
            .Location = New Point(Dpi.S(142), Dpi.S(78))}
        Dim cancel As New Button() With {
            .Text = "Cancel", .DialogResult = DialogResult.Cancel, .Size = New Size(Dpi.S(88), Dpi.S(30)),
            .Location = New Point(Dpi.S(238), Dpi.S(78))}

        Controls.Add(lbl)
        Controls.Add(_box)
        Controls.Add(ok)
        Controls.Add(cancel)
        AcceptButton = ok
        CancelButton = cancel

        AddHandler Shown, Sub(s, e)
                              _box.Focus()
                              _box.SelectAll()
                          End Sub
    End Sub

End Class

' -------------------------------------------------------------
' Our own colour picker. The standard Windows colour dialog did not react to clicks in its
' colour mixer inside this app, so this one is drawn and handled entirely by us.
' -------------------------------------------------------------
Friend Class ColorPickerForm
    Inherits Form

    Private _hue As Single          ' 0..360
    Private _sat As Single          ' 0..1
    Private _val As Single          ' 0..1
    Private _suppress As Boolean

    Private ReadOnly _plane As New PlanePanel()
    Private ReadOnly _hueBar As New HuePanel()
    Private ReadOnly _old As New Panel()
    Private ReadOnly _new As New Panel()
    Private ReadOnly _hex As New TextBox()
    Private ReadOnly _rgb As New Label()

    Public ReadOnly Property SelectedColor As Color
        Get
            Return FromHsv(_hue, _sat, _val)
        End Get
    End Property

    Public Sub New(initial As Color)
        Text = "Choose a colour"
        Font = New Font("Segoe UI", 9.0F)
        FormBorderStyle = FormBorderStyle.FixedDialog
        StartPosition = FormStartPosition.CenterParent
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        TopMost = True
        BackColor = Color.White
        ClientSize = New Size(Dpi.S(372), Dpi.S(258))

        If initial.IsEmpty Then initial = Color.Black
        ToHsv(initial, _hue, _sat, _val)

        _plane.SetBounds(Dpi.S(12), Dpi.S(12), Dpi.S(240), Dpi.S(160))
        _hueBar.SetBounds(Dpi.S(12), Dpi.S(182), Dpi.S(240), Dpi.S(22))

        Dim lblOld As New Label() With {.Text = "Current", .AutoSize = True, .Location = New Point(Dpi.S(268), Dpi.S(10))}
        _old.SetBounds(Dpi.S(268), Dpi.S(28), Dpi.S(92), Dpi.S(34))
        _old.BackColor = initial
        _old.BorderStyle = BorderStyle.FixedSingle
        Dim lblNew As New Label() With {.Text = "New", .AutoSize = True, .Location = New Point(Dpi.S(268), Dpi.S(68))}
        _new.SetBounds(Dpi.S(268), Dpi.S(86), Dpi.S(92), Dpi.S(34))
        _new.BorderStyle = BorderStyle.FixedSingle

        Dim lblHex As New Label() With {.Text = "Hex", .AutoSize = True, .Location = New Point(Dpi.S(268), Dpi.S(132))}
        _hex.SetBounds(Dpi.S(268), Dpi.S(150), Dpi.S(92), Dpi.S(24))
        _hex.MaxLength = 7
        _rgb.SetBounds(Dpi.S(268), Dpi.S(178), Dpi.S(96), Dpi.S(20))
        _rgb.ForeColor = Color.Gray

        Dim ok As New Button() With {
            .Text = "OK", .DialogResult = DialogResult.OK, .Size = New Size(Dpi.S(88), Dpi.S(30)),
            .Location = New Point(Dpi.S(184), Dpi.S(216))}
        Dim cancel As New Button() With {
            .Text = "Cancel", .DialogResult = DialogResult.Cancel, .Size = New Size(Dpi.S(88), Dpi.S(30)),
            .Location = New Point(Dpi.S(280), Dpi.S(216))}

        Controls.AddRange(New Control() {_plane, _hueBar, lblOld, _old, lblNew, _new, lblHex, _hex, _rgb, ok, cancel})
        AcceptButton = ok
        CancelButton = cancel

        AddHandler _plane.Picked,
            Sub(s, v)
                _sat = s
                _val = v
                RefreshAll()
            End Sub
        AddHandler _hueBar.Picked,
            Sub(h)
                _hue = h
                RefreshAll()
            End Sub
        AddHandler _hex.TextChanged,
            Sub(s, e)
                If _suppress Then Return
                Dim c As Color
                If TryParseHex(_hex.Text, c) Then
                    ToHsv(c, _hue, _sat, _val)
                    RefreshAll(False)
                End If
            End Sub

        RefreshAll()
    End Sub

    ' Updates every part of the dialog from the current hue / saturation / value.
    Private Sub RefreshAll(Optional updateHex As Boolean = True)
        _suppress = True
        Try
            Dim c As Color = SelectedColor
            _new.BackColor = c
            If updateHex Then _hex.Text = "#" & c.R.ToString("X2") & c.G.ToString("X2") & c.B.ToString("X2")
            _rgb.Text = "R " & c.R & "  G " & c.G & "  B " & c.B
            _plane.SetState(_hue, _sat, _val)
            _hueBar.SetState(_hue)
        Finally
            _suppress = False
        End Try
    End Sub

    Private Shared Function TryParseHex(text As String, ByRef c As Color) As Boolean
        Dim t As String = text.Trim().TrimStart("#"c)
        If t.Length <> 6 Then Return False
        Dim v As Integer
        If Not Integer.TryParse(t, Globalization.NumberStyles.HexNumber, Globalization.CultureInfo.InvariantCulture, v) Then Return False
        c = Color.FromArgb(255, (v >> 16) And &HFF, (v >> 8) And &HFF, v And &HFF)
        Return True
    End Function

    Friend Shared Function FromHsv(h As Single, s As Single, v As Single) As Color
        h = ((h Mod 360.0F) + 360.0F) Mod 360.0F
        Dim c As Single = v * s
        Dim x As Single = c * (1.0F - Math.Abs((h / 60.0F) Mod 2.0F - 1.0F))
        Dim m As Single = v - c
        Dim r As Single, g As Single, b As Single
        Select Case CInt(Math.Floor(h / 60.0F))
            Case 0
                r = c : g = x : b = 0
            Case 1
                r = x : g = c : b = 0
            Case 2
                r = 0 : g = c : b = x
            Case 3
                r = 0 : g = x : b = c
            Case 4
                r = x : g = 0 : b = c
            Case Else
                r = c : g = 0 : b = x
        End Select
        Return Color.FromArgb(255,
                              Math.Max(0, Math.Min(255, CInt(Math.Round((r + m) * 255)))),
                              Math.Max(0, Math.Min(255, CInt(Math.Round((g + m) * 255)))),
                              Math.Max(0, Math.Min(255, CInt(Math.Round((b + m) * 255)))))
    End Function

    Private Shared Sub ToHsv(c As Color, ByRef h As Single, ByRef s As Single, ByRef v As Single)
        Dim mx As Integer = Math.Max(c.R, Math.Max(c.G, c.B))
        Dim mn As Integer = Math.Min(c.R, Math.Min(c.G, c.B))
        v = mx / 255.0F
        s = If(mx = 0, 0.0F, (mx - mn) / CSng(mx))
        h = If(mx = mn, 0.0F, c.GetHue())
    End Sub

    ' ---- saturation / brightness square for the current hue ----
    Private NotInheritable Class PlanePanel
        Inherits Control

        Public Event Picked As Action(Of Single, Single)    ' saturation, value

        Private _hue As Single
        Private _sat As Single
        Private _val As Single
        Private _bmp As Bitmap
        Private _bmpHue As Single = -1.0F

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            Cursor = Cursors.Cross
        End Sub

        Public Sub SetState(hue As Single, sat As Single, val As Single)
            _hue = hue
            _sat = sat
            _val = val
            Invalidate()
        End Sub

        Private Sub Pick(p As Point)
            Dim s As Single = Math.Max(0.0F, Math.Min(1.0F, p.X / CSng(Math.Max(1, Width - 1))))
            Dim v As Single = Math.Max(0.0F, Math.Min(1.0F, 1.0F - p.Y / CSng(Math.Max(1, Height - 1))))
            RaiseEvent Picked(s, v)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then Pick(e.Location)
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If e.Button = MouseButtons.Left Then Pick(e.Location)
        End Sub

        Private Sub RebuildBitmap()
            ' Built at half size and stretched: plenty smooth, and cheap enough to redo while dragging the hue.
            Dim bw As Integer = Math.Max(2, Width \ 2)
            Dim bh As Integer = Math.Max(2, Height \ 2)
            If _bmp Is Nothing OrElse _bmp.Width <> bw OrElse _bmp.Height <> bh Then
                If _bmp IsNot Nothing Then _bmp.Dispose()
                _bmp = New Bitmap(bw, bh)
            End If
            For x As Integer = 0 To bw - 1
                For y As Integer = 0 To bh - 1
                    _bmp.SetPixel(x, y, FromHsv(_hue, x / CSng(bw - 1), 1.0F - y / CSng(bh - 1)))
                Next
            Next
            _bmpHue = _hue
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            If Width < 4 OrElse Height < 4 Then Return
            If _bmp Is Nothing OrElse _bmpHue <> _hue OrElse _bmp.Width <> Math.Max(2, Width \ 2) Then RebuildBitmap()

            g.InterpolationMode = InterpolationMode.HighQualityBilinear
            g.PixelOffsetMode = PixelOffsetMode.Half
            g.DrawImage(_bmp, 0, 0, Width, Height)

            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim cx As Single = _sat * (Width - 1)
            Dim cy As Single = (1.0F - _val) * (Height - 1)
            Dim r As Single = Dpi.S(6)
            Using dark As New Pen(Color.Black, 2.0F), light As New Pen(Color.White, 1.2F)
                g.DrawEllipse(dark, cx - r, cy - r, r * 2, r * 2)
                g.DrawEllipse(light, cx - r, cy - r, r * 2, r * 2)
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso _bmp IsNot Nothing Then _bmp.Dispose()
            MyBase.Dispose(disposing)
        End Sub

    End Class

    ' ---- hue slider ----
    Private NotInheritable Class HuePanel
        Inherits Control

        Public Event Picked As Action(Of Single)

        Private _hue As Single

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            Cursor = Cursors.Hand
        End Sub

        Public Sub SetState(hue As Single)
            _hue = hue
            Invalidate()
        End Sub

        Private Sub Pick(p As Point)
            Dim f As Single = Math.Max(0.0F, Math.Min(1.0F, p.X / CSng(Math.Max(1, Width - 1))))
            RaiseEvent Picked(f * 359.9F)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button = MouseButtons.Left Then Pick(e.Location)
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If e.Button = MouseButtons.Left Then Pick(e.Location)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            If Width < 4 OrElse Height < 4 Then Return

            For x As Integer = 0 To Width - 1
                Using br As New SolidBrush(FromHsv(x / CSng(Math.Max(1, Width - 1)) * 359.9F, 1.0F, 1.0F))
                    g.FillRectangle(br, x, 0, 1, Height)
                End Using
            Next

            Dim mx As Single = _hue / 359.9F * (Width - 1)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using dark As New Pen(Color.Black, 3.0F), light As New Pen(Color.White, 1.4F)
                g.DrawLine(dark, mx, 1, mx, Height - 2)
                g.DrawLine(light, mx, 1, mx, Height - 2)
            End Using
        End Sub

    End Class

End Class
