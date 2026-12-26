Imports System.Drawing
Imports System.Windows.Forms

Friend Class ConfirmForm
    Inherits Form

    Private ReadOnly _border As Color

    Public Shared Function Ask(owner As Form, theme As AppTheme, message As String,
                               Optional yesText As String = "Yes", Optional noText As String = "No",
                               Optional danger As Boolean = False) As Boolean
        Using f As New ConfirmForm(theme, message, yesText, noText, danger)
            Return f.ShowDialog(owner) = DialogResult.Yes
        End Using
    End Function

    Private Sub New(theme As AppTheme, message As String, yesText As String, noText As String, danger As Boolean)
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        TopMost = True
        StartPosition = FormStartPosition.CenterParent
        BackColor = theme.Surface
        Font = New Font("Segoe UI", 9.5F)
        _border = theme.Border

        Dim pad As Integer = Dpi.S(18)
        Dim lbl As New Label() With {.Text = message, .ForeColor = theme.Ink, .AutoSize = True,
                                     .MaximumSize = New Size(Dpi.S(320), 0), .Location = New Point(pad, pad)}
        Controls.Add(lbl)

        Dim btnSize As New Size(Dpi.S(84), Dpi.S(30))
        Dim yes As New Button() With {.Text = yesText, .DialogResult = DialogResult.Yes, .Size = btnSize,
                                      .FlatStyle = FlatStyle.Flat, .ForeColor = Color.White,
                                      .BackColor = If(danger, Color.FromArgb(196, 64, 52), theme.Accent)}
        yes.FlatAppearance.BorderSize = 0
        Dim no As New Button() With {.Text = noText, .DialogResult = DialogResult.No, .Size = btnSize,
                                     .FlatStyle = FlatStyle.Flat, .ForeColor = theme.Ink, .BackColor = theme.Surface}
        no.FlatAppearance.BorderColor = theme.Border

        Dim w As Integer = Math.Max(lbl.PreferredWidth + pad * 2, btnSize.Width * 2 + Dpi.S(8) + pad * 2)
        Dim btnTop As Integer = lbl.Bottom + pad
        yes.Location = New Point(w - pad - btnSize.Width, btnTop)
        no.Location = New Point(yes.Left - Dpi.S(8) - btnSize.Width, btnTop)
        Controls.Add(no)
        Controls.Add(yes)
        ClientSize = New Size(w, btnTop + btnSize.Height + pad)

        AcceptButton = yes
        CancelButton = no                                       ' Esc and closing count as No
        ActiveControl = If(danger, CType(no, Control), yes)     ' risky prompts default to No
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Using p As New Pen(_border)
            e.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
        End Using
    End Sub
    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Activate()
        BringToFront()
    End Sub
End Class