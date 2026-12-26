Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>3x3 grid popup: pick a screen corner / edge to dock the note to.</summary>
Friend Class DockGridPicker
    Inherits Control

    Private Shared ReadOnly Cells As DockPosition() = {
        DockPosition.TopLeft, DockPosition.Top, DockPosition.TopRight,
        DockPosition.Left, DockPosition.Free, DockPosition.Right,
        DockPosition.BottomLeft, DockPosition.Bottom, DockPosition.BottomRight}

    Private Shared ReadOnly Labels As String() = {
        "Top left", "Top (full width)", "Top right",
        "Left (full height)", "Free / undock", "Right (full height)",
        "Bottom left", "Bottom (full width)", "Bottom right"}

    Private ReadOnly _tip As New ToolTip()
    Private _hot As Integer = -1

    Public Event Picked As Action(Of DockPosition)

    Public Property Current As DockPosition = DockPosition.Free
    Public Property Accent As Color = Color.Goldenrod
    Public Property Ink As Color = Color.DimGray

    Private ReadOnly _cell As Integer = Dpi.S(38)
    Private ReadOnly _gap As Integer = Dpi.S(4)

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer, True)
        BackColor = Color.White
        Cursor = Cursors.Hand
        Dim side As Integer = _cell * 3 + _gap * 2
        Size = New Size(side, side)
    End Sub

    Private Function CellRect(i As Integer) As Rectangle
        Dim col As Integer = i Mod 3
        Dim row As Integer = i \ 3
        Return New Rectangle(col * (_cell + _gap), row * (_cell + _gap), _cell, _cell)
    End Function

    Private Function HitCell(p As Point) As Integer
        For i As Integer = 0 To 8
            If CellRect(i).Contains(p) Then Return i
        Next
        Return -1
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g As Graphics = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias

        For i As Integer = 0 To 8
            Dim rc As Rectangle = CellRect(i)
            Dim isCurrent As Boolean = (Cells(i) = Current)

            Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(rc.X, rc.Y, rc.Width, rc.Height), Dpi.S(6))
                Dim bg As Color = If(i = _hot, Color.FromArgb(70, Accent), Color.FromArgb(18, Ink))
                Using br As New SolidBrush(bg)
                    g.FillPath(br, path)
                End Using
            End Using

            Dim inner As Rectangle = Rectangle.Inflate(rc, -Dpi.S(6), -Dpi.S(6))
            Dim ix As Single = inner.X
            Dim iy As Single = inner.Y
            Dim iw As Single = inner.Width
            Dim ih As Single = inner.Height
            Dim mini As RectangleF

            Select Case Cells(i)
                Case DockPosition.Left : mini = New RectangleF(ix, iy, iw * 0.38F, ih)
                Case DockPosition.Right : mini = New RectangleF(ix + iw * 0.62F, iy, iw * 0.38F, ih)
                Case DockPosition.Top : mini = New RectangleF(ix, iy, iw, ih * 0.38F)
                Case DockPosition.Bottom : mini = New RectangleF(ix, iy + ih * 0.62F, iw, ih * 0.38F)
                Case DockPosition.TopLeft : mini = New RectangleF(ix, iy, iw * 0.46F, ih * 0.46F)
                Case DockPosition.TopRight : mini = New RectangleF(ix + iw * 0.54F, iy, iw * 0.46F, ih * 0.46F)
                Case DockPosition.BottomLeft : mini = New RectangleF(ix, iy + ih * 0.54F, iw * 0.46F, ih * 0.46F)
                Case DockPosition.BottomRight : mini = New RectangleF(ix + iw * 0.54F, iy + ih * 0.54F, iw * 0.46F, ih * 0.46F)
                Case Else : mini = New RectangleF(ix + iw * 0.25F, iy + ih * 0.25F, iw * 0.5F, ih * 0.5F)
            End Select

            Dim col As Color = If(isCurrent, Accent, Color.FromArgb(150, Ink))
            If Cells(i) = DockPosition.Free Then
                Using pen As New Pen(col, 1.6F)
                    pen.DashStyle = DashStyle.Dash
                    g.DrawRectangle(pen, mini.X, mini.Y, mini.Width, mini.Height)
                End Using
            Else
                Using path As GraphicsPath = Gfx.RoundedRect(mini, 2.0F)
                    Using br As New SolidBrush(col)
                        g.FillPath(br, path)
                    End Using
                End Using
            End If
        Next
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h As Integer = HitCell(e.Location)
        If h <> _hot Then
            _hot = h
            _tip.SetToolTip(Me, If(h < 0, "", Labels(h)))
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        Dim h As Integer = HitCell(e.Location)
        If e.Button = MouseButtons.Left AndAlso h >= 0 Then RaiseEvent Picked(Cells(h))
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
