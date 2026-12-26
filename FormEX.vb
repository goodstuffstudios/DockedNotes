Imports System.ComponentModel
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>One button in the custom title bar.</summary>
Public Class CaptionButton
    Public Property Glyph As GlyphKind = GlyphKind.None
    Public Property Tip As String = ""
    Public Property Checked As Boolean
    Public Property Visible As Boolean = True
    Public Property IsClose As Boolean
    Public Property Bounds As Rectangle
    Public Property Handler As Action

    Friend Hover As Boolean
    Friend Pressed As Boolean
End Class

''' <summary>
''' Borderless form with gradient title bar, square caption buttons, rounded corners,
''' drop shadow and full edge/corner resizing. Evolved from SoundShareFormEX.
''' </summary>
Public Class FormEX
    Inherits Form

    ' Design values at 96 DPI; always read through Dpi.S().
    Private Const BaseTitleHeight As Integer = 40

    Private Const BaseFrame As Integer = 4
    Private Const BaseGrip As Integer = 12
    Private Const BaseIcon As Integer = 20
    Private Const WM_NCMOUSELEAVE As Integer = &H2A2

    Private _titleBarHeight As Integer = BaseTitleHeight
    Private _titleColor1 As Color = Color.DarkKhaki
    Private _titleColor2 As Color = Color.Black
    Private _gradientMode As LinearGradientMode = LinearGradientMode.Horizontal
    Private _borderColor As Color = Color.FromArgb(65, 70, 85)
    Private _titleTextColor As Color = Color.White
    Private _customIcon As Image
    Private _cornerRadius As Integer = 8
    Private _resizable As Boolean = True
    Private _showMinimize As Boolean = True
    Private _useDwmCorners As Boolean

    Private ReadOnly _buttons As New List(Of CaptionButton)()
    Private ReadOnly _closeButton As CaptionButton
    Private ReadOnly _minButton As CaptionButton

    Private _captionRightMargin As Integer

    Private _regionSize As Size = Size.Empty

    Private ReadOnly _tip As New ToolTip() With {
    .ShowAlways = True,
    .InitialDelay = 250,
    .ReshowDelay = 75,
    .AutoPopDelay = 5000
    }

    Private _tipTarget As CaptionButton

    Public Sub New()
        MyBase.New()

        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        UpdateStyles()

        AutoScaleMode = AutoScaleMode.None
        FormBorderStyle = FormBorderStyle.None
        MaximizeBox = False
        MinimizeBox = True

        _closeButton = New CaptionButton() With {
            .Glyph = GlyphKind.Close, .Tip = "Close", .IsClose = True,
            .Handler = Sub() OnCloseClicked()}
        _minButton = New CaptionButton() With {
            .Glyph = GlyphKind.Minimize, .Tip = "Minimize",
            .Handler = Sub() OnMinimizeClicked()}
        _buttons.Add(_closeButton)
        _buttons.Add(_minButton)

        UpdateContentPadding()
    End Sub

    ' =========================================================
    ' Properties
    ' =========================================================

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property CaptionRightMargin As Integer
        Get
            Return _captionRightMargin
        End Get
        Set(value As Integer)
            value = Math.Max(0, value)
            If _captionRightMargin = value Then Return
            _captionRightMargin = value
            UpdateCaptionLayout()
            InvalidateCaption()
        End Set
    End Property

    <Category("Custom Appearance"), Description("Height of the custom title bar (96-DPI pixels).")>
    <DefaultValue(BaseTitleHeight)>
    Public Property TitleBarHeight As Integer
        Get
            Return _titleBarHeight
        End Get
        Set(value As Integer)
            _titleBarHeight = Math.Max(30, value)
            UpdateContentPadding()
            UpdateCaptionLayout()
            Invalidate()
        End Set
    End Property

    <Category("Custom Appearance"), Description("Starting colour of the title bar gradient.")>
    Public Property TitleBarColor1 As Color
        Get
            Return _titleColor1
        End Get
        Set(value As Color)
            _titleColor1 = value
            Invalidate()
        End Set
    End Property

    Private Function ShouldSerializeTitleBarColor1() As Boolean
        Return _titleColor1 <> Color.DarkKhaki
    End Function

    Private Sub ResetTitleBarColor1()
        TitleBarColor1 = Color.DarkKhaki
    End Sub

    <Category("Custom Appearance"), Description("Ending colour of the title bar gradient.")>
    Public Property TitleBarColor2 As Color
        Get
            Return _titleColor2
        End Get
        Set(value As Color)
            _titleColor2 = value
            Invalidate()
        End Set
    End Property

    Private Function ShouldSerializeTitleBarColor2() As Boolean
        Return _titleColor2 <> Color.Black
    End Function

    Private Sub ResetTitleBarColor2()
        TitleBarColor2 = Color.Black
    End Sub

    <Category("Custom Appearance"), Description("Direction of the title bar gradient.")>
    <DefaultValue(LinearGradientMode.Horizontal)>
    Public Property TitleBarGradientMode As LinearGradientMode
        Get
            Return _gradientMode
        End Get
        Set(value As LinearGradientMode)
            _gradientMode = value
            Invalidate()
        End Set
    End Property

    <Category("Custom Appearance"), Description("Colour of the outer window border.")>
    Public Property BorderColor As Color
        Get
            Return _borderColor
        End Get
        Set(value As Color)
            _borderColor = value
            Invalidate()
        End Set
    End Property

    Private Function ShouldSerializeBorderColor() As Boolean
        Return _borderColor <> Color.FromArgb(65, 70, 85)
    End Function

    Private Sub ResetBorderColor()
        BorderColor = Color.FromArgb(65, 70, 85)
    End Sub

    <Category("Custom Appearance"), Description("Colour of the title text and caption glyphs.")>
    Public Property TitleTextColor As Color
        Get
            Return _titleTextColor
        End Get
        Set(value As Color)
            _titleTextColor = value
            Invalidate()
        End Set
    End Property

    Private Function ShouldSerializeTitleTextColor() As Boolean
        Return _titleTextColor <> Color.White
    End Function

    <Category("Custom Appearance"), Description("Image shown at the left of the title bar.")>
    <DefaultValue(GetType(Image), Nothing)>
    Public Property CustomIcon As Image
        Get
            Return _customIcon
        End Get
        Set(value As Image)
            _customIcon = value
            Invalidate()
        End Set
    End Property

    <Category("Custom Appearance"), Description("Corner radius in pixels. 0 = square corners.")>
    <DefaultValue(8)>
    Public Property CornerRadius As Integer
        Get
            Return _cornerRadius
        End Get
        Set(value As Integer)
            _cornerRadius = Math.Max(0, value)
            ApplyCornerStyle()
            Invalidate()
        End Set
    End Property

    <Category("Behavior"), Description("Show the minimise button in the title bar.")>
    <DefaultValue(True)>
    Public Property ShowMinimizeButton As Boolean
        Get
            Return _showMinimize
        End Get
        Set(value As Boolean)
            _showMinimize = value
            UpdateCaptionLayout()
            Invalidate()
        End Set
    End Property

    <Category("Behavior"), Description("Allow resizing from every edge and corner.")>
    <DefaultValue(True)>
    Public Property Resizable As Boolean
        Get
            Return _resizable
        End Get
        Set(value As Boolean)
            _resizable = value
        End Set
    End Property

    Protected ReadOnly Property TitleHeightPx As Integer
        Get
            Return Dpi.S(_titleBarHeight)
        End Get
    End Property

    Private ReadOnly Property FramePx As Integer
        Get
            Return Dpi.S(BaseFrame)
        End Get
    End Property

    ' =========================================================
    ' Caption buttons
    ' =========================================================

    ''' <summary>Adds a square button to the title bar (to the left of the existing ones).</summary>
    Public Function AddCaptionButton(glyph As GlyphKind, tip As String, handler As Action) As CaptionButton
        Dim b As New CaptionButton() With {.Glyph = glyph, .Tip = tip, .Handler = handler}
        _buttons.Add(b)
        UpdateCaptionLayout()
        Invalidate()
        Return b
    End Function

    Public Sub InvalidateCaption()
        Invalidate(New Rectangle(0, 0, ClientSize.Width, TitleHeightPx))
    End Sub

    Protected Overridable Sub OnCloseClicked()
        Close()
    End Sub

    Protected Overridable Sub OnMinimizeClicked()
        WindowState = FormWindowState.Minimized
    End Sub

    Private Sub UpdateCaptionLayout()
        If _buttons Is Nothing Then Return
        Dim inset As Integer = FramePx
        Dim side As Integer = Math.Max(10, TitleHeightPx - inset * 2)
        Dim gap As Integer = Dpi.S(2)
        Dim x As Integer = ClientSize.Width - inset - side - _captionRightMargin
        Dim leftLimit As Integer = Dpi.S(BaseIcon) + Dpi.S(24)

        For i As Integer = 0 To _buttons.Count - 1
            Dim b As CaptionButton = _buttons(i)
            ' Close and Minimize always stay; extras drop out when the window gets tiny.
            If b Is _minButton AndAlso Not _showMinimize Then
                b.Visible = False
                Continue For
            End If
            b.Visible = (i < 2) OrElse (x >= leftLimit)
            b.Bounds = New Rectangle(x, inset, side, side)
            If b.Visible Then x -= side + gap
        Next
    End Sub



    Private Function ButtonAt(p As Point) As CaptionButton
        For Each b As CaptionButton In _buttons
            If b.Visible AndAlso b.Bounds.Contains(p) Then Return b
        Next
        Return Nothing
    End Function

    Private Sub ClearCaptionHover()
        Dim changed As Boolean = False
        For Each b As CaptionButton In _buttons
            If b.Hover OrElse b.Pressed Then
                b.Hover = False
                b.Pressed = False
                changed = True
            End If
        Next
        If _tipTarget IsNot Nothing Then
            _tipTarget = Nothing
            If IsHandleCreated Then
                _tip.Hide(Me)
            End If
        End If
        If changed Then InvalidateCaption()
    End Sub

    ' =========================================================
    ' Layout / DPI
    ' =========================================================

    Private Sub UpdateContentPadding()
        MyBase.Padding = New Padding(FramePx, TitleHeightPx, FramePx, FramePx)
    End Sub

    Private Sub ShowCaptionTip(b As CaptionButton)
        _tip.Hide(Me)

        If b Is Nothing OrElse String.IsNullOrWhiteSpace(b.Tip) Then
            _tipTarget = Nothing
            Return
        End If

        _tipTarget = b

        Dim pt As Point = PointToClient(Cursor.Position)

        _tip.Show(b.Tip, Me, pt.X + Dpi.S(12), pt.Y + Dpi.S(20))
    End Sub

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        e.Graphics.Clear(BackColor)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)

        If WindowState = FormWindowState.Maximized Then
            WindowState = FormWindowState.Normal
        End If

        If WindowState <> FormWindowState.Minimized Then
            UpdateCaptionLayout()
            UpdateRegion()
        End If
        Invalidate()
    End Sub

    Protected Overrides Sub OnTextChanged(e As EventArgs)
        MyBase.OnTextChanged(e)
        Invalidate()
    End Sub

    ' =========================================================
    ' Rounded corners (DWM on Windows 11, Region fallback elsewhere)
    ' =========================================================
    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ApplyCornerStyle()
    End Sub

    Private Sub ApplyCornerStyle()
        _useDwmCorners = False
        If IsHandleCreated AndAlso NativeMethods.IsWindows11() Then
            Try
                ' DWMWA_WINDOW_CORNER_PREFERENCE = 33; 1 = do not round, 2 = round
                Dim pref As Integer = If(_cornerRadius > 0, 2, 1)
                _useDwmCorners = NativeMethods.DwmSetWindowAttribute(Handle, 33, pref, 4) = 0
            Catch ex As Exception
                _useDwmCorners = False
            End Try
        End If
        UpdateRegion()
    End Sub

    Private Sub UpdateRegion()
        If Not IsHandleCreated Then Return
        Dim old As Region = Region
        If _useDwmCorners OrElse _cornerRadius = 0 OrElse ClientSize.Width < 4 OrElse
           ClientSize.Height < 4 OrElse WindowState <> FormWindowState.Normal Then
            If old IsNot Nothing Then Region = Nothing
            _regionSize = Size.Empty
        ElseIf old Is Nothing OrElse _regionSize <> Size Then
            _regionSize = Size
            Using path As GraphicsPath = Gfx.RoundedRect(
                    New RectangleF(0, 0, Width, Height), _cornerRadius * Dpi.Factor)
                Region = New Region(path)
            End Using
        End If
    End Sub


    ' =========================================================
    ' Painting
    ' =========================================================
    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(BackColor)
        MyBase.OnPaint(e)
        Dim g As Graphics = e.Graphics
        Dim w As Integer = ClientSize.Width
        Dim h As Integer = ClientSize.Height
        If w <= 4 OrElse h <= 4 Then Return
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.InterpolationMode = InterpolationMode.HighQualityBicubic
        Dim radius As Single = If(WindowState = FormWindowState.Normal, _cornerRadius * Dpi.Factor, 0.0F)
        Dim titleH As Integer = TitleHeightPx
        ' 1. Title gradient, clipped to the rounded outline
        Using clip As GraphicsPath = Gfx.RoundedRect(New RectangleF(0, 0, w, h), radius)
            g.SetClip(clip)
            Dim titleRect As New Rectangle(0, 0, w, titleH)
            Using br As New LinearGradientBrush(titleRect, _titleColor1, _titleColor2, _gradientMode)
                g.FillRectangle(br, titleRect)
            End Using
            Using hl As New Pen(Color.FromArgb(40, 255, 255, 255))
                g.DrawLine(hl, 0, 1, w, 1)
            End Using
            g.ResetClip()
        End Using
        ' 2. Icon + title text
        Dim leftOffset As Integer = Dpi.S(12)
        If _customIcon IsNot Nothing Then
            Dim s As Integer = Dpi.S(BaseIcon)
            g.DrawImage(_customIcon, New Rectangle(leftOffset, (titleH - s) \ 2, s, s))
            leftOffset += s + Dpi.S(10)
        End If
        Dim rightLimit As Integer = w - Dpi.S(8)
        For Each b As CaptionButton In _buttons
            If b.Visible Then rightLimit = Math.Min(rightLimit, b.Bounds.Left - Dpi.S(8))
        Next
        If rightLimit - leftOffset > Dpi.S(20) Then
            Using titleFont As New Font(Font.FontFamily, 10.5F, FontStyle.Bold)
                TextRenderer.DrawText(g, Text, titleFont,
New Rectangle(leftOffset, 0, rightLimit - leftOffset, titleH),
_titleTextColor,
TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or
TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or
TextFormatFlags.SingleLine)
            End Using
        End If
        ' 3. Caption buttons
        For Each b As CaptionButton In _buttons
            If Not b.Visible Then Continue For
            DrawCaptionButton(g, b)
        Next
        ' 4. Outer border
        Using borderPen As New Pen(_borderColor, 1.0F)
            Using bp As GraphicsPath = Gfx.RoundedRect(New RectangleF(0.5F, 0.5F, w - 1, h - 1), radius)
                g.DrawPath(borderPen, bp)
            End Using
        End Using
    End Sub

    Private Sub DrawCaptionButton(g As Graphics, b As CaptionButton)
        Dim fill As Color = Color.Empty
        If b.IsClose AndAlso (b.Hover OrElse b.Pressed) Then
            fill = Color.FromArgb(If(b.Pressed, 190, 255), 232, 17, 35)
        ElseIf b.Pressed Then
            fill = Color.FromArgb(95, 255, 255, 255)
        ElseIf b.Hover Then
            fill = Color.FromArgb(62, 255, 255, 255)
        ElseIf b.Checked Then
            fill = Color.FromArgb(42, 255, 255, 255)
        End If
        If Not fill.IsEmpty Then
            Using path As GraphicsPath = Gfx.RoundedRect(New RectangleF(b.Bounds.X, b.Bounds.Y, b.Bounds.Width, b.Bounds.Height), b.Bounds.Width * 0.22F)
                Using br As New SolidBrush(fill)
                    g.FillPath(br, path)
                End Using
            End Using
        End If
        GlyphPainter.Draw(g, b.Glyph, b.Bounds, _titleTextColor, b.Checked)
    End Sub

    ' =========================================================
    ' Mouse
    ' =========================================================
    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim hit As CaptionButton = ButtonAt(e.Location)
        Dim changed As Boolean = False
        For Each b As CaptionButton In _buttons
            Dim over As Boolean = (b Is hit)
            If b.Hover <> over Then
                b.Hover = over
                changed = True
            End If
        Next
        If hit IsNot _tipTarget Then
            ShowCaptionTip(hit)
        End If
        If changed Then InvalidateCaption()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        ClearCaptionHover()
    End Sub

    Protected Overrides Sub OnDeactivate(e As EventArgs)
        MyBase.OnDeactivate(e)
        ClearCaptionHover()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        _tip.Hide(Me)
        Dim hit As CaptionButton = ButtonAt(e.Location)
        If hit IsNot Nothing Then
            hit.Pressed = True
            InvalidateCaption()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim hit As CaptionButton = ButtonAt(e.Location)
        Dim pressedBtn As CaptionButton = Nothing
        For Each b As CaptionButton In _buttons
            If b.Pressed Then pressedBtn = b
            b.Pressed = False
        Next
        InvalidateCaption()
        If pressedBtn IsNot Nothing AndAlso pressedBtn Is hit AndAlso pressedBtn.Handler IsNot Nothing Then
            _tip.Hide(Me)
            pressedBtn.Handler.Invoke()
        End If
    End Sub

    ' =========================================================
    ' Native hit testing: drag by title bar, resize by edges
    ' =========================================================
    Protected Overrides Sub WndProc(ByRef m As Message)
        Const WM_NCMOUSEMOVE As Integer = &HA0

        If m.Msg = NativeMethods.WM_NCLBUTTONDBLCLK Then Return   ' no double-click maximise
        If m.Msg = WM_NCMOUSELEAVE OrElse m.Msg = WM_NCMOUSEMOVE Then
            ClearCaptionHover()
        End If
        MyBase.WndProc(m)
        If m.Msg = NativeMethods.WM_NCHITTEST Then
            Dim res As Integer = m.Result.ToInt32()
            If res = NativeMethods.HTCLIENT Then
                Dim pt As Point = PointToClient(New Point(
                NativeMethods.SignedLoWord(m.LParam), NativeMethods.SignedHiWord(m.LParam)))
                Dim ht As Integer = HitTestFrame(pt)
                m.Result = New IntPtr(ht)
                If ht <> NativeMethods.HTCLIENT Then ClearCaptionHover()
            Else
                ClearCaptionHover()
            End If
        End If
    End Sub

    Private Function HitTestFrame(pt As Point) As Integer
        Dim w As Integer = ClientSize.Width
        Dim h As Integer = ClientSize.Height
        If _resizable AndAlso WindowState = FormWindowState.Normal Then
            Dim f As Integer = FramePx
            Dim c As Integer = Dpi.S(BaseGrip)
            Dim onL As Boolean = pt.X < f
            Dim onR As Boolean = pt.X >= w - f
            Dim onT As Boolean = pt.Y < f
            Dim onB As Boolean = pt.Y >= h - f
            If pt.X < c AndAlso pt.Y < c AndAlso (onL OrElse onT) Then Return NativeMethods.HTTOPLEFT
            If pt.X >= w - c AndAlso pt.Y < c AndAlso (onR OrElse onT) Then Return NativeMethods.HTTOPRIGHT
            If pt.X < c AndAlso pt.Y >= h - c AndAlso (onL OrElse onB) Then Return NativeMethods.HTBOTTOMLEFT
            If pt.X >= w - c AndAlso pt.Y >= h - c AndAlso (onR OrElse onB) Then Return NativeMethods.HTBOTTOMRIGHT
            If onL Then Return NativeMethods.HTLEFT
            If onR Then Return NativeMethods.HTRIGHT
            If onT Then Return NativeMethods.HTTOP
            If onB Then Return NativeMethods.HTBOTTOM
        End If
        If pt.Y >= 0 AndAlso pt.Y < TitleHeightPx AndAlso ButtonAt(pt) Is Nothing Then
            Return NativeMethods.HTCAPTION
        End If
        Return NativeMethods.HTCLIENT
    End Function

    ' =========================================================
    ' Window styles
    ' =========================================================
    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp As CreateParams = MyBase.CreateParams
            Const CS_DROPSHADOW As Integer = &H20000
            Const WS_MINIMIZEBOX As Integer = &H20000   ' lets the taskbar minimise/restore us
            Const WS_EX_TOOLWINDOW As Integer = &H80    ' keeps the window out of Alt+Tab
            cp.ClassStyle = cp.ClassStyle Or CS_DROPSHADOW
            cp.Style = cp.Style Or WS_MINIMIZEBOX
            cp.ExStyle = cp.ExStyle Or WS_EX_TOOLWINDOW
            Return cp
        End Get
    End Property

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _tip.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
