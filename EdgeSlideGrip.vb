Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Which side of the note window the grip sits on.</summary>
Friend Enum GripSide
    Left
    Right
    Top
    Bottom
End Enum

''' <summary>
''' Small pill on the inner edge of the note for "manual slide" mode. Click it to slide the
''' note into the screen edge; the pill stays visible in the peeking strip, so clicking it
''' again slides the note back out.
''' </summary>
Friend Class EdgeSlideGrip
    Inherits Control

    'Private Shared ReadOnly SharedTip As New ToolTip() With {.InitialDelay = 450}

    Private Shared ReadOnly SharedTip As New ToolTip() With {
    .InitialDelay = 450,
    .AutoPopDelay = 3000,
    .ReshowDelay = 200
    }


    Public Event GripClicked As EventHandler

    Private _side As GripSide = GripSide.Right
    Private _accent As Color = Color.Goldenrod
    Private _ink As Color = Color.FromArgb(60, 60, 60)
    Private _hover As Boolean

    Public Property AllowResizeEdge As Boolean

    Private _inert As Boolean

    ''' <summary>
    ''' When True the grip is only a picture: no hover wash, no hand cursor, no tooltip and no click.
    ''' Used for the strip of a slid-away note when only the peek tab should bring it out.
    ''' </summary>
    Public Property Inert As Boolean
        Get
            Return _inert
        End Get
        Set(value As Boolean)
            If _inert = value Then Return
            _inert = value
            Cursor = If(value, Cursors.Default, Cursors.Hand)
            SharedTip.SetToolTip(Me, If(value, Nothing, "Slide out / slide back in"))
            If value Then
                _hover = False
                SharedTip.Hide(Me)
            End If
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        TabStop = False
        Cursor = Cursors.Hand
        SharedTip.SetToolTip(Me, "Slide out / slide back in")
    End Sub

    Public Property AccentColor As Color
        Get
            Return _accent
        End Get
        Set(value As Color)
            _accent = value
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

    Private ReadOnly Property IsVertical As Boolean
        Get
            Return _side = GripSide.Left OrElse _side = GripSide.Right
        End Get
    End Property

    ''' <summary>Spans the entire edge of its container so the user can click anywhere along that side.</summary>
    Public Sub PlaceOn(side As GripSide, container As Size, thickness As Integer)
        _side = side

        Select Case side
            Case GripSide.Left
                SetBounds(0, 0, thickness, container.Height)
            Case GripSide.Right
                SetBounds(container.Width - thickness, 0, thickness, container.Height)
            Case GripSide.Top
                SetBounds(0, 0, container.Width, thickness)
            Case Else
                SetBounds(0, container.Height - thickness, container.Width, thickness)
        End Select
        Invalidate()
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        Const WM_NCHITTEST As Integer = &H84
        Const HTTRANSPARENT As Integer = -1

        If m.Msg = WM_NCHITTEST AndAlso AllowResizeEdge Then
            Dim screenPt As New Point(NativeMethods.SignedLoWord(m.LParam), NativeMethods.SignedHiWord(m.LParam))
            Dim pt As Point = PointToClient(screenPt)
            Dim rim As Integer = Dpi.S(4)

            Dim onOuterRim As Boolean = False
            Select Case _side
                Case GripSide.Left : onOuterRim = (pt.X < rim)
                Case GripSide.Right : onOuterRim = (pt.X >= Width - rim)
                Case GripSide.Top : onOuterRim = (pt.Y < rim)
                Case GripSide.Bottom : onOuterRim = (pt.Y >= Height - rim)
            End Select

            If onOuterRim Then
                m.Result = New IntPtr(HTTRANSPARENT)
                Return
            End If
        End If

        MyBase.WndProc(m)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = SmoothingMode.AntiAlias
        If Width < 3 OrElse Height < 3 Then Return

        ' Subtle full-edge hover wash so the user sees the entire side is clickable
        If _hover Then
            Using wash As New SolidBrush(Color.FromArgb(32, _accent))
                g.FillRectangle(wash, ClientRectangle)
            End Using
        End If

        ' Centered pill indicator inside the full-height / full-width hit strip
        Dim span As Integer = If(IsVertical, Height, Width)
        Dim pillLen As Integer = Math.Min(Dpi.S(64), Math.Max(Dpi.S(28), span \ 3))
        Dim pillRect As RectangleF
        Dim shortSide As Single

        If IsVertical Then
            shortSide = Math.Max(3.0F, Width - Dpi.S(2))
            pillRect = New RectangleF((Width - shortSide) / 2.0F, (Height - pillLen) / 2.0F, shortSide, pillLen)
        Else
            shortSide = Math.Max(3.0F, Height - Dpi.S(2))
            pillRect = New RectangleF((Width - pillLen) / 2.0F, (Height - shortSide) / 2.0F, pillLen, shortSide)
        End If

        Using path As GraphicsPath = Gfx.RoundedRect(pillRect, shortSide / 2.0F)
            Using br As New SolidBrush(If(_hover, _accent, Color.FromArgb(140, _accent)))
                g.FillPath(br, path)
            End Using
        End Using

        ' Five dots along the long axis
        Dim d As Single = Math.Max(2.0F, Dpi.S(2))
        Dim step_ As Single = Dpi.S(5)
        Using br As New SolidBrush(If(_hover, Color.White, _ink))
            For i As Integer = -2 To 2
                If IsVertical Then
                    g.FillEllipse(br, (Width - d) / 2.0F, Height / 2.0F + i * step_ - d / 2.0F, d, d)
                Else
                    g.FillEllipse(br, Width / 2.0F + i * step_ - d / 2.0F, (Height - d) / 2.0F, d, d)
                End If
            Next
        End Using
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        If _inert Then Return
        _hover = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        SharedTip.Hide(Me)
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        SharedTip.Hide(Me)
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        SharedTip.Hide(Me)
        If e.Button = MouseButtons.Left AndAlso Not _inert Then RaiseEvent GripClicked(Me, EventArgs.Empty)
    End Sub


End Class
