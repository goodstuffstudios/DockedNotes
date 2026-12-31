Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' Password prompt in the same style as ConfirmForm. What is typed goes only to the check callback,
''' and the boxes are emptied when the window closes. Nothing is stored or logged.
''' </summary>
Friend Class PasswordForm
    Inherits Form

    Private ReadOnly _border As Color
    Private ReadOnly _boxes As New List(Of TextBox)()
    Private ReadOnly _error As Label
    Private ReadOnly _check As Func(Of String(), String)

    ''' <param name="labels">One password box per label.</param>
    ''' <param name="check">Gets what was typed, in box order. Returns a message to show (the window stays
    ''' open), or Nothing to close it with OK.</param>
    ''' <returns>True when check accepted the input.</returns>
    Public Shared Function Ask(owner As Form, theme As AppTheme, message As String, labels As String(),
                               okText As String, cancelText As String,
                               check As Func(Of String(), String)) As Boolean
        Using f As New PasswordForm(theme, message, labels, okText, cancelText, check)
            If owner Is Nothing Then
                ' At startup there is no note window yet: centre on screen and give it a taskbar button.
                f.StartPosition = FormStartPosition.CenterScreen
                f.ShowInTaskbar = True
                f.Text = "DockedNotes"
                f.Icon = AppIcon.CreateIcon()
                Return f.ShowDialog() = DialogResult.OK
            End If
            Return f.ShowDialog(owner) = DialogResult.OK
        End Using
    End Function

    Private Sub New(theme As AppTheme, message As String, labels As String(), okText As String,
                    cancelText As String, check As Func(Of String(), String))
        _check = check
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        TopMost = True
        StartPosition = FormStartPosition.CenterParent
        BackColor = theme.Surface
        Font = New Font("Segoe UI", 9.5F)
        _border = theme.Border

        Dim pad As Integer = Dpi.S(18)
        Dim boxW As Integer = Dpi.S(300)
        Dim lbl As New Label() With {.Text = message, .ForeColor = theme.Ink, .AutoSize = True,
                                     .MaximumSize = New Size(boxW, 0), .Location = New Point(pad, pad)}
        Controls.Add(lbl)

        Dim y As Integer = lbl.Bottom + Dpi.S(12)
        For Each caption As String In labels
            Dim cap As New Label() With {.Text = caption, .ForeColor = theme.Muted, .AutoSize = True,
                                         .Font = New Font("Segoe UI", 8.5F), .Location = New Point(pad, y)}
            Controls.Add(cap)
            y = cap.Bottom + Dpi.S(3)
            Dim box As New TextBox() With {.UseSystemPasswordChar = True, .Width = boxW, .Location = New Point(pad, y),
                                           .BorderStyle = BorderStyle.FixedSingle, .BackColor = Color.White,
                                           .ForeColor = theme.Ink, .ShortcutsEnabled = False}
            AddHandler box.TextChanged, Sub(s, e) _error.Text = ""
            Controls.Add(box)
            _boxes.Add(box)
            y = box.Bottom + Dpi.S(8)
        Next

        _error = New Label() With {.ForeColor = Color.FromArgb(196, 64, 52), .AutoSize = False,
                                   .Size = New Size(boxW, Dpi.S(36)), .Location = New Point(pad, y)}
        Controls.Add(_error)
        y = _error.Bottom + Dpi.S(4)

        Dim btnSize As New Size(Dpi.S(96), Dpi.S(30))
        Dim ok As New Button() With {.Text = okText, .Size = btnSize, .FlatStyle = FlatStyle.Flat,
                                     .ForeColor = Color.White, .BackColor = theme.Accent}
        ok.FlatAppearance.BorderSize = 0
        AddHandler ok.Click, AddressOf OkClicked
        Dim cancel As New Button() With {.Text = cancelText, .DialogResult = DialogResult.Cancel, .Size = btnSize,
                                         .FlatStyle = FlatStyle.Flat, .ForeColor = theme.Ink, .BackColor = theme.Surface}
        cancel.FlatAppearance.BorderColor = theme.Border

        Dim w As Integer = Math.Max(boxW + pad * 2, btnSize.Width * 2 + Dpi.S(8) + pad * 2)
        ok.Location = New Point(w - pad - btnSize.Width, y)
        cancel.Location = New Point(ok.Left - Dpi.S(8) - btnSize.Width, y)
        Controls.Add(cancel)
        Controls.Add(ok)
        ClientSize = New Size(w, y + btnSize.Height + pad)

        AcceptButton = ok          ' Enter runs the check
        CancelButton = cancel      ' Esc and closing count as Cancel
        ActiveControl = _boxes(0)
    End Sub

    Private Sub OkClicked(sender As Object, e As EventArgs)
        Dim values As String() = _boxes.Select(Function(b) b.Text).ToArray()
        Dim problem As String
        Cursor = Cursors.WaitCursor        ' working out the key from a password takes a moment
        Try
            problem = _check(values)
        Finally
            Cursor = Cursors.Default
            Array.Clear(values, 0, values.Length)
        End Try
        If problem Is Nothing Then
            DialogResult = DialogResult.OK
        Else
            _error.Text = problem
            _boxes(0).Focus()
            _boxes(0).SelectAll()
        End If
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        For Each b As TextBox In _boxes
            b.Clear()
        Next
        MyBase.OnFormClosed(e)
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
        _boxes(0).Focus()
    End Sub
End Class
