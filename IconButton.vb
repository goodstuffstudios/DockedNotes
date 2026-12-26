Imports System.ComponentModel
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Public Enum GlyphKind
    None
    Close
    Minimize
    Add
    ChevronDown
    ChevronRight
    ChevronLeft
    ChevronUp
    Pin
    Gear
    Search
    Bold
    Italic
    Underline
    Dock
    Calendar
End Enum

''' <summary>
''' Draws every icon in the app with vector geometry, always centred on the button's
''' exact middle, so nothing depends on font metrics (the old "+" / "-" / "x" characters).
''' </summary>
Friend NotInheritable Class GlyphPainter

    Private Sub New()
    End Sub

    Friend Shared Sub Draw(g As Graphics, kind As GlyphKind, bounds As Rectangle,
                           color As Color, active As Boolean)
        If kind = GlyphKind.None Then Return

        Dim state As GraphicsState = g.Save()
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.PixelOffsetMode = PixelOffsetMode.HighQuality

        Dim cx As Single = bounds.Left + bounds.Width / 2.0F
        Dim cy As Single = bounds.Top + bounds.Height / 2.0F
        Dim r As Single = bounds.Width * 0.19F
        Dim thick As Single = Math.Max(1.5F, 1.8F * Dpi.Factor)

        Using pen As New Pen(color, thick)
            pen.StartCap = LineCap.Round
            pen.EndCap = LineCap.Round
            pen.LineJoin = LineJoin.Round

            Using brush As New SolidBrush(color)
                Select Case kind

                    Case GlyphKind.Close
                        g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r)
                        g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r)

                    Case GlyphKind.Minimize
                        g.DrawLine(pen, cx - r, cy, cx + r, cy)

                    Case GlyphKind.Add
                        g.DrawLine(pen, cx - r, cy, cx + r, cy)
                        g.DrawLine(pen, cx, cy - r, cx, cy + r)

                    Case GlyphKind.ChevronDown
                        g.DrawLines(pen, New PointF() {
                            New PointF(cx - r, cy - r * 0.5F),
                            New PointF(cx, cy + r * 0.5F),
                            New PointF(cx + r, cy - r * 0.5F)})

                    Case GlyphKind.ChevronRight
                        g.DrawLines(pen, New PointF() {
                            New PointF(cx - r * 0.5F, cy - r),
                            New PointF(cx + r * 0.5F, cy),
                            New PointF(cx - r * 0.5F, cy + r)})

                    Case GlyphKind.ChevronLeft
                        g.DrawLines(pen, New PointF() {
                            New PointF(cx + r * 0.5F, cy - r),
                            New PointF(cx - r * 0.5F, cy),
                            New PointF(cx + r * 0.5F, cy + r)})

                    Case GlyphKind.ChevronUp
                        g.DrawLines(pen, New PointF() {
                            New PointF(cx - r, cy + r * 0.5F),
                            New PointF(cx, cy - r * 0.5F),
                            New PointF(cx + r, cy + r * 0.5F)})

                    Case GlyphKind.Pin
                        g.TranslateTransform(cx, cy)
                        g.RotateTransform(40.0F)
                        Dim head As New RectangleF(-r * 0.5F, -r * 1.05F, r, r * 1.1F)
                        If active Then
                            g.FillRectangle(brush, head)
                        End If
                        g.DrawRectangle(pen, head.X, head.Y, head.Width, head.Height)
                        g.DrawLine(pen, -r * 0.85F, r * 0.05F, r * 0.85F, r * 0.05F)
                        g.DrawLine(pen, 0, r * 0.05F, 0, r * 1.1F)
                        g.ResetTransform()

                    Case GlyphKind.Gear
                        g.DrawEllipse(pen, cx - r * 0.55F, cy - r * 0.55F, r * 1.1F, r * 1.1F)
                        For i As Integer = 0 To 7
                            Dim a As Double = i * Math.PI / 4.0
                            Dim ca As Single = CSng(Math.Cos(a))
                            Dim sa As Single = CSng(Math.Sin(a))
                            g.DrawLine(pen, cx + ca * r * 0.88F, cy + sa * r * 0.88F,
                                            cx + ca * r * 1.2F, cy + sa * r * 1.2F)
                        Next

                    Case GlyphKind.Search
                        g.DrawEllipse(pen, cx - r * 0.95F, cy - r * 0.95F, r * 1.4F, r * 1.4F)
                        g.DrawLine(pen, cx + r * 0.1F, cy + r * 0.1F, cx + r * 0.95F, cy + r * 0.95F)

                    Case GlyphKind.Dock
                        g.DrawRectangle(pen, cx - r * 1.1F, cy - r * 0.85F, r * 2.2F, r * 1.7F)
                        g.FillRectangle(brush, cx + r * 0.1F, cy + r * 0.0F, r * 0.75F, r * 0.6F)

                    Case GlyphKind.Bold, GlyphKind.Italic, GlyphKind.Underline
                        DrawLetter(g, kind, brush, pen, cx, cy, r)

                    Case GlyphKind.Calendar
                        Dim box As New RectangleF(cx - r * 1.0F, cy - r * 0.85F, r * 2.0F, r * 1.85F)
                        g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height)
                        ' Top header bar & binding rings
                        g.DrawLine(pen, box.Left, box.Top + r * 0.55F, box.Right, box.Top + r * 0.55F)
                        g.DrawLine(pen, cx - r * 0.45F, box.Top - r * 0.25F, cx - r * 0.45F, box.Top + r * 0.2F)
                        g.DrawLine(pen, cx + r * 0.45F, box.Top - r * 0.25F, cx + r * 0.45F, box.Top + r * 0.2F)
                        ' Small date dot inside
                        Dim dot As Single = Math.Max(2.0F, r * 0.35F)
                        g.FillEllipse(brush, cx - dot / 2.0F, cy + r * 0.25F - dot / 2.0F, dot, dot)


                End Select
            End Using
        End Using

        g.Restore(state)
    End Sub

    Private Shared Sub DrawLetter(g As Graphics, kind As GlyphKind, brush As Brush, pen As Pen,
                                  cx As Single, cy As Single, r As Single)
        Dim text As String = If(kind = GlyphKind.Bold, "B", If(kind = GlyphKind.Italic, "I", "U"))
        Dim style As FontStyle = If(kind = GlyphKind.Bold, FontStyle.Bold,
                                    If(kind = GlyphKind.Italic, FontStyle.Italic, FontStyle.Regular))
        Dim yShift As Single = If(kind = GlyphKind.Underline, -r * 0.2F, 0.0F)

        Using family As New FontFamily("Segoe UI")
            Using path As New GraphicsPath()
                path.AddString(text, family, CInt(style), r * 3.0F, PointF.Empty, StringFormat.GenericTypographic)
                Dim b As RectangleF = path.GetBounds()
                Using m As New Matrix()
                    m.Translate(cx - (b.X + b.Width / 2.0F), cy + yShift - (b.Y + b.Height / 2.0F))
                    path.Transform(m)
                End Using
                g.FillPath(brush, path)
            End Using
        End Using

        If kind = GlyphKind.Underline Then
            g.DrawLine(pen, cx - r * 0.8F, cy + r * 0.95F, cx + r * 0.8F, cy + r * 0.95F)
        End If
    End Sub

End Class

''' <summary>
''' Flat, always-square, custom-painted icon button. Replaces the stock Button whose
''' sizes were uneven (34x32) and whose text glyphs were never truly centred.
''' </summary>
Public Class IconButton
    Inherits Control

    Private Shared ReadOnly SharedTip As New ToolTip() With {.InitialDelay = 450}

    Private _glyph As GlyphKind = GlyphKind.None
    Private _glyphColor As Color = Color.FromArgb(75, 65, 45)
    Private _hoverBack As Color = Color.FromArgb(50, 0, 0, 0)
    Private _activeBack As Color = Color.FromArgb(70, 0, 0, 0)
    Private _fill As Color = Color.Empty
    Private _fillGlyph As Color = Color.White
    Private _active As Boolean
    Private _hover As Boolean
    Private _down As Boolean
    Private _tip As String = ""

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw Or
                 ControlStyles.SupportsTransparentBackColor, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        BackColor = Color.Transparent
        Cursor = Cursors.Hand
        Size = New Size(Dpi.S(28), Dpi.S(28))
    End Sub

    ''' <summary>Keeps the button a perfect square no matter what size is requested.</summary>
    Protected Overrides Sub SetBoundsCore(x As Integer, y As Integer, width As Integer,
                                          height As Integer, specified As BoundsSpecified)
        Dim side As Integer = Math.Min(width, height)
        MyBase.SetBoundsCore(x, y, side, side, specified)
    End Sub

    <Category("Appearance")>
    Public Property Glyph As GlyphKind
        Get
            Return _glyph
        End Get
        Set(value As GlyphKind)
            _glyph = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property GlyphColor As Color
        Get
            Return _glyphColor
        End Get
        Set(value As Color)
            _glyphColor = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property HoverBackColor As Color
        Get
            Return _hoverBack
        End Get
        Set(value As Color)
            _hoverBack = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property ActiveBackColor As Color
        Get
            Return _activeBack
        End Get
        Set(value As Color)
            _activeBack = value
            Invalidate()
        End Set
    End Property

    ''' <summary>Solid fill (e.g. the accent-coloured Add button). Color.Empty = transparent.</summary>
    <Category("Appearance")>
    Public Property FillColor As Color
        Get
            Return _fill
        End Get
        Set(value As Color)
            _fill = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property FillGlyphColor As Color
        Get
            Return _fillGlyph
        End Get
        Set(value As Color)
            _fillGlyph = value
            Invalidate()
        End Set
    End Property

    <Category("Behavior")>
    Public Property Active As Boolean
        Get
            Return _active
        End Get
        Set(value As Boolean)
            _active = value
            Invalidate()
        End Set
    End Property

    <Category("Behavior")>
    Public Property Tip As String
        Get
            Return _tip
        End Get
        Set(value As String)
            _tip = If(value, "")
            SharedTip.SetToolTip(Me, _tip)
        End Set
    End Property

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim hasFill As Boolean = Not _fill.IsEmpty
        Dim bg As Color = Color.Empty

        If hasFill Then
            bg = _fill
            If _down Then
                bg = Gfx.Blend(_fill, Color.Black, 0.2F)
            ElseIf _hover Then
                bg = Gfx.Blend(_fill, Color.Black, 0.1F)
            End If
        ElseIf _down Then
            bg = Color.FromArgb(Math.Min(255, _hoverBack.A + 45), _hoverBack)
        ElseIf _hover Then
            bg = _hoverBack
        ElseIf _active Then
            bg = _activeBack
        End If

        If Not bg.IsEmpty Then
            Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(0, 0, Width, Height), Width * 0.24F)
                Using br As New SolidBrush(bg)
                    g.FillPath(br, path)
                End Using
            End Using
        End If

        GlyphPainter.Draw(g, _glyph, ClientRectangle, If(hasFill, _fillGlyph, _glyphColor), _active)
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hover = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        _down = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button = MouseButtons.Left Then
            _down = True
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _down = False
        Invalidate()
    End Sub

End Class
