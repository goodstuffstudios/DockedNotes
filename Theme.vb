Imports System.Drawing

''' <summary>Colour scheme for the whole window (title bar, surfaces, accents).</summary>
Public NotInheritable Class AppTheme

    Public ReadOnly Name As String
    Public ReadOnly TitleStart As Color
    Public ReadOnly TitleEnd As Color
    Public ReadOnly Surface As Color
    Public ReadOnly Toolbar As Color
    Public ReadOnly Accent As Color
    Public ReadOnly Ink As Color
    Public ReadOnly Muted As Color
    Public ReadOnly Border As Color
    Public ReadOnly Divider As Color
    Public ReadOnly CardBorder As Color
    Public ReadOnly HoverTint As Color

    Private Sub New(name As String, titleStart As Color, titleEnd As Color, surface As Color,
                    toolbar As Color, accent As Color, ink As Color, muted As Color, border As Color)
        Me.Name = name
        Me.TitleStart = titleStart
        Me.TitleEnd = titleEnd
        Me.Surface = surface
        Me.Toolbar = toolbar
        Me.Accent = accent
        Me.Ink = ink
        Me.Muted = muted
        Me.Border = border
        Divider = Gfx.Blend(toolbar, border, 0.3F)
        CardBorder = Gfx.Blend(Color.White, accent, 0.55F)
        HoverTint = Color.FromArgb(54, accent)
    End Sub

    Public Shared ReadOnly All As AppTheme() = {
        New AppTheme("Sunny", Color.FromArgb(205, 176, 70), Color.FromArgb(54, 47, 28),
                     Color.FromArgb(255, 249, 196), Color.FromArgb(255, 243, 176), Color.FromArgb(235, 192, 72),
                     Color.FromArgb(75, 65, 45), Color.FromArgb(145, 125, 75), Color.FromArgb(120, 105, 55)),
        New AppTheme("Sky", Color.FromArgb(84, 154, 232), Color.FromArgb(22, 40, 84),
                     Color.FromArgb(232, 243, 255), Color.FromArgb(214, 232, 252), Color.FromArgb(74, 144, 226),
                     Color.FromArgb(35, 55, 85), Color.FromArgb(100, 125, 160), Color.FromArgb(60, 90, 140)),
        New AppTheme("Mint", Color.FromArgb(76, 188, 146), Color.FromArgb(18, 58, 50),
                     Color.FromArgb(230, 248, 240), Color.FromArgb(210, 242, 228), Color.FromArgb(72, 181, 140),
                     Color.FromArgb(30, 70, 58), Color.FromArgb(90, 140, 120), Color.FromArgb(50, 110, 90)),
        New AppTheme("Rose", Color.FromArgb(236, 124, 160), Color.FromArgb(84, 26, 50),
                     Color.FromArgb(255, 236, 242), Color.FromArgb(252, 220, 232), Color.FromArgb(232, 119, 154),
                     Color.FromArgb(95, 40, 60), Color.FromArgb(160, 100, 125), Color.FromArgb(140, 60, 90)),
        New AppTheme("Lavender", Color.FromArgb(156, 126, 226), Color.FromArgb(38, 28, 78),
                     Color.FromArgb(241, 236, 252), Color.FromArgb(229, 222, 248), Color.FromArgb(150, 120, 220),
                     Color.FromArgb(55, 45, 90), Color.FromArgb(120, 105, 160), Color.FromArgb(90, 70, 150)),
        New AppTheme("Graphite", Color.FromArgb(116, 126, 142), Color.FromArgb(24, 27, 33),
                     Color.FromArgb(236, 238, 241), Color.FromArgb(224, 227, 231), Color.FromArgb(90, 110, 140),
                     Color.FromArgb(40, 44, 52), Color.FromArgb(110, 118, 130), Color.FromArgb(70, 76, 88))
    }

    Public Shared Function Find(themeName As String) As AppTheme
        For Each t As AppTheme In All
            If String.Equals(t.Name, themeName, StringComparison.OrdinalIgnoreCase) Then Return t
        Next
        Return All(0)
    End Function

End Class

''' <summary>Accent colours a note can be tagged with.</summary>
Public NotInheritable Class NotePalette

    Private Sub New()
    End Sub

    Public Shared ReadOnly Colors As Color() = {
        Color.FromArgb(235, 192, 72), Color.FromArgb(236, 112, 99), Color.FromArgb(72, 181, 140),
        Color.FromArgb(74, 144, 226), Color.FromArgb(150, 120, 220), Color.FromArgb(120, 130, 145)
    }

    Public Shared ReadOnly Names As String() = {"Amber", "Coral", "Mint", "Sky", "Lavender", "Slate"}

    Private Shared ReadOnly _swatches As New Dictionary(Of Integer, Bitmap)()

    Public Shared Function Swatch(index As Integer) As Bitmap
        Dim bmp As Bitmap = Nothing
        If Not _swatches.TryGetValue(index, bmp) Then
            bmp = New Bitmap(16, 16)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
                Using br As New SolidBrush(Colors(index))
                    g.FillEllipse(br, 1, 1, 13, 13)
                End Using
            End Using
            _swatches(index) = bmp
        End If
        Return bmp
    End Function

    Public Shared Function ColorFor(index As Integer) As Color
        Return Colors(((index Mod Colors.Length) + Colors.Length) Mod Colors.Length)
    End Function

End Class
