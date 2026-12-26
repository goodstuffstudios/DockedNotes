Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms
Imports System.Drawing.Imaging
Imports System.Runtime.InteropServices

''' A half-round tab that sits just outside a slid-away note. Clicking it pulls the note back out.
Friend Class PeekTab
    Inherits Form

    Public Event TabClicked As EventHandler
    Public Property Accent As Color = Color.SteelBlue
    Public Property Ink As Color = Color.White

    Private _side As GripSide = GripSide.Right
    Private _hot As Boolean

    <StructLayout(LayoutKind.Sequential, Pack:=1)>
    Private Structure BLENDFUNCTION
        Public BlendOp As Byte, BlendFlags As Byte, SourceConstantAlpha As Byte, AlphaFormat As Byte
    End Structure

    <DllImport("user32.dll")>
    Private Shared Function SetWindowPos(hWnd As IntPtr, after As IntPtr, x As Integer, y As Integer,
                                     cx As Integer, cy As Integer, flags As Integer) As Boolean
    End Function

    Public Sub KeepOnTop()
        If IsHandleCreated AndAlso Visible Then
            SetWindowPos(Handle, New IntPtr(-1), 0, 0, 0, 0, &H1 Or &H2 Or &H10)   ' TOPMOST; NOSIZE | NOMOVE | NOACTIVATE
        End If
    End Sub

    <DllImport("user32.dll", SetLastError:=True)>
    Private Shared Function UpdateLayeredWindow(hwnd As IntPtr, hdcDst As IntPtr, ByRef pptDst As Point, ByRef psize As Size,
        hdcSrc As IntPtr, ByRef pptSrc As Point, crKey As Integer, ByRef pblend As BLENDFUNCTION, dwFlags As Integer) As Boolean
    End Function
    <DllImport("user32.dll")> Private Shared Function GetDC(hWnd As IntPtr) As IntPtr
    End Function
    <DllImport("user32.dll")> Private Shared Function ReleaseDC(hWnd As IntPtr, hDC As IntPtr) As Integer
    End Function
    <DllImport("gdi32.dll")> Private Shared Function CreateCompatibleDC(hdc As IntPtr) As IntPtr
    End Function
    <DllImport("gdi32.dll")> Private Shared Function DeleteDC(hdc As IntPtr) As Boolean
    End Function
    <DllImport("gdi32.dll")> Private Shared Function SelectObject(hdc As IntPtr, obj As IntPtr) As IntPtr
    End Function
    <DllImport("gdi32.dll")> Private Shared Function DeleteObject(obj As IntPtr) As Boolean
    End Function

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        DoubleBuffered = True
        Cursor = Cursors.Hand
    End Sub

    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp As CreateParams = MyBase.CreateParams
            cp.ExStyle = cp.ExStyle Or &H80 Or &H8000000 Or &H80000   ' TOOLWINDOW | NOACTIVATE | LAYERED
            Return cp
        End Get
    End Property

    ''' side = which side of the note the tab sticks out from (the side facing the screen).
    Public Sub PlaceAgainst(note As Rectangle, side As GripSide)
        _side = side
        Dim d As Integer = Dpi.S(36), r As Integer = d \ 2
        Select Case side
            Case GripSide.Right : Bounds = New Rectangle(note.Right, note.Top + (note.Height - d) \ 2, r, d)
            Case GripSide.Left : Bounds = New Rectangle(note.Left - r, note.Top + (note.Height - d) \ 2, r, d)
            Case GripSide.Bottom : Bounds = New Rectangle(note.Left + (note.Width - d) \ 2, note.Bottom, d, r)
            Case Else : Bounds = New Rectangle(note.Left + (note.Width - d) \ 2, note.Top - r, d, r)
        End Select
        Redraw()
    End Sub

    Private Function TabPath() As GraphicsPath
        Dim p As New GraphicsPath()
        Select Case _side
            Case GripSide.Right : p.AddArc(-Width, 0, Width * 2, Height, -90, 180)
            Case GripSide.Left : p.AddArc(0, 0, Width * 2, Height, 90, 180)
            Case GripSide.Bottom : p.AddArc(0, -Height, Width, Height * 2, 0, 180)
            Case Else : p.AddArc(0, 0, Width, Height * 2, 180, 180)
        End Select
        p.CloseFigure()
        Return p
    End Function

    Private Sub DrawTab(g As Graphics)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using br As New SolidBrush(If(_hot, ControlPaint.Light(Accent, 0.3F), Accent)), p As GraphicsPath = TabPath()
            g.FillPath(br, p)
        End Using

        ' Chevron pointing away from the screen edge, which is the way the note comes out.
        Dim s As Single = Dpi.S(4)
        Dim c As PointF
        Dim pts As PointF()
        Select Case _side
            Case GripSide.Right
                c = New PointF(Width * 0.42F, Height / 2.0F)
                pts = {New PointF(c.X - s / 2, c.Y - s), New PointF(c.X + s / 2, c.Y), New PointF(c.X - s / 2, c.Y + s)}
            Case GripSide.Left
                c = New PointF(Width * 0.58F, Height / 2.0F)
                pts = {New PointF(c.X + s / 2, c.Y - s), New PointF(c.X - s / 2, c.Y), New PointF(c.X + s / 2, c.Y + s)}
            Case GripSide.Bottom
                c = New PointF(Width / 2.0F, Height * 0.42F)
                pts = {New PointF(c.X - s, c.Y - s / 2), New PointF(c.X, c.Y + s / 2), New PointF(c.X + s, c.Y - s / 2)}
            Case Else
                c = New PointF(Width / 2.0F, Height * 0.58F)
                pts = {New PointF(c.X - s, c.Y + s / 2), New PointF(c.X, c.Y - s / 2), New PointF(c.X + s, c.Y + s / 2)}
        End Select
        Using pen As New Pen(Ink, Dpi.S(2)) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
            g.DrawLines(pen, pts)
        End Using
    End Sub

    Public Sub Redraw()
        If Not IsHandleCreated OrElse Width <= 0 OrElse Height <= 0 Then Return
        Using bmp As New Bitmap(Width, Height, PixelFormat.Format32bppArgb)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.SmoothingMode = SmoothingMode.AntiAlias
                g.Clear(Color.Transparent)
                DrawTab(g)
            End Using
            Dim screenDc As IntPtr = GetDC(IntPtr.Zero)
            Dim memDc As IntPtr = CreateCompatibleDC(screenDc)
            Dim hBmp As IntPtr = bmp.GetHbitmap(Color.FromArgb(0))
            Dim old As IntPtr = SelectObject(memDc, hBmp)
            Try
                Dim sz As New Size(Width, Height), src As Point = Point.Empty, dst As Point = Location
                Dim blend As New BLENDFUNCTION With {.SourceConstantAlpha = 255, .AlphaFormat = 1}   ' AC_SRC_ALPHA
                UpdateLayeredWindow(Handle, screenDc, dst, sz, memDc, src, 0, blend, 2)             ' ULW_ALPHA
            Finally
                SelectObject(memDc, old)
                DeleteObject(hBmp)
                DeleteDC(memDc)
                ReleaseDC(IntPtr.Zero, screenDc)
            End Try
        End Using
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Redraw()
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hot = True : Redraw() : MyBase.OnMouseEnter(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hot = False : Redraw() : MyBase.OnMouseLeave(e)
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left Then RaiseEvent TabClicked(Me, EventArgs.Empty)
    End Sub
End Class