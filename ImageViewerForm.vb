Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>Simple resizable viewer for an image from a note.</summary>
Friend Class ImageViewerForm
    Inherits FormEX

    Public Event SaveRequested As Action(Of String, Image, String)

    Private ReadOnly _pic As PictureBox
    Private ReadOnly _backingStream As IO.MemoryStream
    Private ReadOnly _filePath As String
    Private ReadOnly _label As String
    Private _menu As ContextMenuStrip
    Private _dragArmed As Boolean
    Private _dragStart As Point

    Public Sub New(theme As AppTheme, image As Image, backingStream As IO.MemoryStream,
                   caption As String, Optional filePath As String = Nothing, Optional label As String = Nothing)
        MyBase.New()
        _backingStream = backingStream
        _filePath = filePath
        _label = label
        Text = If(String.IsNullOrWhiteSpace(caption), "Image", caption)
        Font = New Font("Segoe UI", 9.0F)
        Icon = AppIcon.CreateIcon()
        CustomIcon = AppIcon.CreateBitmap(64)
        ShowInTaskbar = False
        ShowMinimizeButton = False
        TopMost = True            ' visible even if the note window sits behind other windows
        TitleBarColor1 = theme.TitleStart
        TitleBarColor2 = theme.TitleEnd
        BorderColor = theme.Border
        BackColor = theme.Surface
        KeyPreview = True

        Dim wa As Rectangle = Screen.PrimaryScreen.WorkingArea
        Dim scale As Single = Math.Min(1.0F, Math.Min(wa.Width * 0.8F / image.Width, wa.Height * 0.8F / image.Height))
        Dim w As Integer = Math.Max(Dpi.S(260), CInt(image.Width * scale)) + Dpi.S(8)
        Dim h As Integer = Math.Max(Dpi.S(160), CInt(image.Height * scale)) + TitleHeightPx + Dpi.S(4)
        ClientSize = New Size(w, h)
        MinimumSize = New Size(Dpi.S(200), TitleHeightPx + Dpi.S(80))
        StartPosition = FormStartPosition.Manual
        Location = New Point(wa.Left + (wa.Width - Width) \ 2, wa.Top + (wa.Height - Height) \ 2)

        _pic = New PictureBox() With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom,
                                      .BackColor = Color.FromArgb(32, 32, 36), .Image = image, .Cursor = Cursors.Hand}
        AddHandler _pic.DoubleClick,
            Sub(s, e)
                _dragArmed = False
                Close()
            End Sub

        AddHandler _pic.MouseDown, AddressOf Pic_MouseDown
        AddHandler _pic.MouseMove, AddressOf Pic_MouseMove
        AddHandler _pic.MouseUp, Sub(s, e) _dragArmed = False

        ' [NEW] Right-click context menu on the viewer
        BuildContextMenu()
        _pic.ContextMenuStrip = _menu

        Controls.Add(_pic)
    End Sub

    ' [NEW] Context menu with Copy image & Save image as...
    Private Sub BuildContextMenu()
        _menu = New ContextMenuStrip()
        _menu.Items.Add("Copy image", Nothing,
            Sub(s, e)
                If _pic.Image IsNot Nothing Then Clipboard.SetImage(_pic.Image)
            End Sub)
        _menu.Items.Add("Save image as...", Nothing,
            Sub(s, e)
                If _pic.Image IsNot Nothing Then RaiseEvent SaveRequested(_filePath, _pic.Image, _label)
            End Sub)
    End Sub

    Private Sub Pic_MouseDown(sender As Object, e As MouseEventArgs)
        If e.Button = MouseButtons.Left AndAlso _pic.Image IsNot Nothing Then
            _dragArmed = True
            _dragStart = e.Location
        End If
    End Sub

    Private Sub Pic_MouseMove(sender As Object, e As MouseEventArgs)
        If _dragArmed AndAlso e.Button = MouseButtons.Left AndAlso _pic.Image IsNot Nothing Then
            Dim d As Size = SystemInformation.DragSize
            If Math.Abs(e.X - _dragStart.X) >= d.Width OrElse Math.Abs(e.Y - _dragStart.Y) >= d.Height Then
                _dragArmed = False
                StartExternalDrag()
            End If
        End If
    End Sub

    Private Sub StartExternalDrag()
        If _pic.Image Is Nothing Then Return
        Dim data As New DataObject()
        ' A protected image is offered as a plain temp copy (emptied when DockedNotes closes).
        Dim dropPath As String = NoteCrypto.ExportCopy(_filePath)
        If dropPath IsNot Nothing Then
            data.SetData(DataFormats.FileDrop, New String() {dropPath})
        End If
        data.SetData(DataFormats.Bitmap, _pic.Image)
        data.SetData(DropImport.InternalFormat, "1")     ' dropping it back on a note adds nothing
        _pic.DoDragDrop(data, DragDropEffects.Copy)
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If keyData = Keys.Escape Then
            Close()
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        If _menu IsNot Nothing Then _menu.Dispose()
        Dim img As Image = _pic.Image
        _pic.Image = Nothing
        ' Animated GIFs are independent clones created for the viewer; static images belong to the note.
        If img IsNot Nothing AndAlso ImageAnimator.CanAnimate(img) Then
            img.Dispose()
        End If
        If _backingStream IsNot Nothing Then
            _backingStream.Dispose()
        End If
        MyBase.OnFormClosed(e)
    End Sub

End Class
