Imports System.ComponentModel
Imports System.Drawing
Imports System.Windows.Forms

<DefaultProperty("BorderColor")>
Public Class PanelEX
    Inherits Panel

    Private Shared ReadOnly DefaultBorderColor As Color = Color.DarkGray
    Private Const DefaultBorderThickness As Integer = 1

    Private _borderColor As Color = DefaultBorderColor
    Private _borderThickness As Integer = DefaultBorderThickness

    Private _showTopBorder As Boolean = True
    Private _showBottomBorder As Boolean = True
    Private _showLeftBorder As Boolean = True
    Private _showRightBorder As Boolean = True

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or
                 ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw, True)

        BackColor = SystemColors.Control
        BorderStyle = BorderStyle.None
        Size = New Size(200, 150)
    End Sub

    ' ==========================================
    ' PROTECT BORDER FROM DOCKED CHILD CONTROLS
    ' ==========================================

    Public Overrides ReadOnly Property DisplayRectangle As Rectangle
        Get
            Dim rect As Rectangle = MyBase.DisplayRectangle

            If _showLeftBorder Then
                rect.X += _borderThickness
                rect.Width -= _borderThickness
            End If

            If _showTopBorder Then
                rect.Y += _borderThickness
                rect.Height -= _borderThickness
            End If

            If _showRightBorder Then
                rect.Width -= _borderThickness
            End If

            If _showBottomBorder Then
                rect.Height -= _borderThickness
            End If

            rect.Width = Math.Max(0, rect.Width)
            rect.Height = Math.Max(0, rect.Height)

            Return rect
        End Get
    End Property

    Private Sub RefreshBorderLayout()
        PerformLayout()
        Invalidate()
    End Sub

    ' ==========================================
    ' BORDER COLOR
    ' ==========================================

    <Category("Custom Border"),
     Description("Colour of the panel borders.")>
    Public Property BorderColor As Color
        Get
            Return _borderColor
        End Get
        Set(value As Color)
            If _borderColor = value Then Return
            _borderColor = value
            Invalidate()
        End Set
    End Property

    Private Function ShouldSerializeBorderColor() As Boolean
        Return _borderColor <> DefaultBorderColor
    End Function

    Private Sub ResetBorderColor()
        BorderColor = DefaultBorderColor
    End Sub

    ' ==========================================
    ' BORDER THICKNESS
    ' ==========================================

    <Category("Custom Border"),
     Description("Thickness of the panel borders in pixels.")>
    Public Property BorderThickness As Integer
        Get
            Return _borderThickness
        End Get
        Set(value As Integer)
            Dim clamped As Integer = Math.Max(1, value)
            If _borderThickness = clamped Then Return
            _borderThickness = clamped
            RefreshBorderLayout()
        End Set
    End Property

    Private Function ShouldSerializeBorderThickness() As Boolean
        Return _borderThickness <> DefaultBorderThickness
    End Function

    Private Sub ResetBorderThickness()
        BorderThickness = DefaultBorderThickness
    End Sub

    ' ==========================================
    ' BORDER SIDE VISIBILITY
    ' ==========================================

    <Category("Custom Border"),
     Description("Show or hide the top border."),
     DefaultValue(True)>
    Public Property ShowTopBorder As Boolean
        Get
            Return _showTopBorder
        End Get
        Set(value As Boolean)
            If _showTopBorder = value Then Return
            _showTopBorder = value
            RefreshBorderLayout()
        End Set
    End Property

    <Category("Custom Border"),
     Description("Show or hide the bottom border."),
     DefaultValue(True)>
    Public Property ShowBottomBorder As Boolean
        Get
            Return _showBottomBorder
        End Get
        Set(value As Boolean)
            If _showBottomBorder = value Then Return
            _showBottomBorder = value
            RefreshBorderLayout()
        End Set
    End Property

    <Category("Custom Border"),
     Description("Show or hide the left border."),
     DefaultValue(True)>
    Public Property ShowLeftBorder As Boolean
        Get
            Return _showLeftBorder
        End Get
        Set(value As Boolean)
            If _showLeftBorder = value Then Return
            _showLeftBorder = value
            RefreshBorderLayout()
        End Set
    End Property

    <Category("Custom Border"),
     Description("Show or hide the right border."),
     DefaultValue(True)>
    Public Property ShowRightBorder As Boolean
        Get
            Return _showRightBorder
        End Get
        Set(value As Boolean)
            If _showRightBorder = value Then Return
            _showRightBorder = value
            RefreshBorderLayout()
        End Set
    End Property

    ' ==========================================
    ' BORDER PAINTING
    ' ==========================================

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(BackColor)
        MyBase.OnPaint(e)

        Dim w As Integer = ClientSize.Width
        Dim h As Integer = ClientSize.Height
        Dim t As Integer = _borderThickness

        If w <= 0 OrElse h <= 0 OrElse t <= 0 Then Return

        Using brush As New SolidBrush(_borderColor)
            If _showTopBorder Then
                e.Graphics.FillRectangle(brush, 0, 0, w, Math.Min(t, h))
            End If

            If _showBottomBorder Then
                e.Graphics.FillRectangle(brush, 0, Math.Max(0, h - t), w, Math.Min(t, h))
            End If

            If _showLeftBorder Then
                e.Graphics.FillRectangle(brush, 0, 0, Math.Min(t, w), h)
            End If

            If _showRightBorder Then
                e.Graphics.FillRectangle(brush, Math.Max(0, w - t), 0, Math.Min(t, w), h)
            End If
        End Using
    End Sub

End Class
