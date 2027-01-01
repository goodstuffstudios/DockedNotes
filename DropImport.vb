Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Net.Http
Imports System.Runtime.InteropServices
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports ComTypes = System.Runtime.InteropServices.ComTypes

''' <summary>What a drag from outside carries, worked out cheaply while the pointer moves.</summary>
<Flags>
Friend Enum DropContent
    None = 0
    Images = 1
    Text = 2
End Enum

Friend Enum DropItemKind
    ImageFile       ' an image file on disk (Explorer, desktop, file dialogs)
    ImageBytes      ' image data handed over by the source (browsers, image apps)
    ImageUrl        ' only a web address of an image: downloaded after the drop
    Text            ' plain text, from a dragged selection or a text file
End Enum

''' <summary>One thing to add to a note after a drop, in the order it was dragged.</summary>
Friend NotInheritable Class DropItem
    Public Property Kind As DropItemKind
    Public Property SourceFile As String = ""
    Public Property Bytes As Byte()
    Public Property Url As String = ""
    Public Property Text As String = ""
End Class

''' <summary>
''' Reads drags that come from other applications: image and text files, images dragged out
''' of web browsers (virtual files, bitmaps, HTML, links) and dragged text selections.
''' Peek and ShouldReveal are cheap and run on every DragOver; Extract reads the contents
''' and runs once, inside DragDrop, while the source still holds the data.
''' </summary>
Friend NotInheritable Class DropImport

    Private Sub New()
    End Sub

    ''' <summary>Marks drags that start inside DockedNotes (an image dragged out of a block).</summary>
    Public Const InternalFormat As String = "DockedNotes.InternalImageDrag"

    Public Shared ReadOnly TextExtensions As String() = {
        ".txt", ".text", ".md", ".markdown", ".log", ".csv", ".tsv", ".json", ".xml",
        ".ini", ".cfg", ".conf", ".yaml", ".yml", ".rtf",
        ".cs", ".vb", ".py", ".js", ".mjs", ".ts", ".tsx", ".jsx", ".sql", ".ps1", ".psm1", ".sh", ".bash",
        ".c", ".h", ".cpp", ".hpp", ".cc", ".java", ".go", ".rs", ".css", ".scss", ".html", ".htm", ".xaml"}

    ' Other names browsers give JPEG files; the bytes are checked, not the name.
    Private Shared ReadOnly JpegAliases As String() = {".jfif", ".jpe", ".pjpeg", ".pjp"}

    Private Const MaxTextFileBytes As Long = 2L * 1024 * 1024
    Private Const MaxImageBytes As Integer = 50 * 1024 * 1024
    Private Const MaxVirtualFiles As Integer = 32

    Private Const FileGroupDescriptorW As String = "FileGroupDescriptorW"
    Private Const FileContents As String = "FileContents"

    Private Shared ReadOnly ImgTag As New Regex(
        "<img\b[^>]*?\bsrc\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",
        RegexOptions.IgnoreCase Or RegexOptions.Singleline)
    Private Shared ReadOnly AnyTag As New Regex("<[^>]*>", RegexOptions.Singleline)
    Private Shared ReadOnly DataUri As New Regex(
        "^data:image/[a-z0-9.+-]+;base64,(.+)$", RegexOptions.IgnoreCase Or RegexOptions.Singleline)

    Private Shared ReadOnly Http As HttpClient = CreateHttp()

    ''' True when the clipboard holds something a note can turn into blocks.
    Public Shared Function CanPaste() As Boolean
        Try
            Return Peek(Clipboard.GetDataObject()) <> DropContent.None OrElse Clipboard.ContainsImage()
        Catch ex As Exception
            Return False
        End Try
    End Function
    Private Shared Function CreateHttp() As HttpClient
        Dim c As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(20)}
        Dim ver As Version = Reflection.Assembly.GetExecutingAssembly().GetName().Version
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DockedNotes/" & If(ver Is Nothing, "3.3", ver.ToString(3)))
        Return c
    End Function

    Public Shared Function IsTextFile(path As String) As Boolean
        If String.IsNullOrEmpty(path) Then Return False
        Return TextExtensions.Contains(IO.Path.GetExtension(path).ToLowerInvariant())
    End Function

    ' =========================================================
    ' Cheap checks (DragEnter / DragOver)
    ' =========================================================

    ''' <summary>What a drop of this data would add to a note.</summary>
    Public Shared Function Peek(data As IDataObject) As DropContent
        If data Is Nothing OrElse Has(data, InternalFormat) Then Return DropContent.None

        ' Files decide on their own: an Explorer drag of a zip offers nothing, even though
        ' it also carries the file name as text.
        If Has(data, DataFormats.FileDrop) Then
            Dim result As DropContent = DropContent.None
            For Each f As String In ExternalFiles(data)
                If ImageCodec.IsImageFile(f) Then
                    result = result Or DropContent.Images
                ElseIf IsTextFile(f) Then
                    result = result Or DropContent.Text
                End If
            Next
            Return result
        End If

        If VirtualImageNames(data).Count > 0 OrElse HasBitmap(data) Then Return DropContent.Images

        Dim html As String = HtmlFragment(data)
        If html.Length > 0 AndAlso IsImageOnlyHtml(html) Then Return DropContent.Images
        If html.Length = 0 AndAlso ImageUrlOf(data).Length > 0 Then Return DropContent.Images

        If PlainText(data).Length > 0 Then Return DropContent.Text
        Return DropContent.None
    End Function

    ''' <summary>
    ''' Should a note that has slid into the screen edge slide out for this drag? Only when the
    ''' drop would add something: pictures (files, browser images, bitmaps) or text files.
    ''' A plain text selection never does, so selecting text in another app and running the
    ''' pointer over the strip leaves the note where it is.
    ''' </summary>
    Public Shared Function ShouldReveal(data As IDataObject) As Boolean
        If data Is Nothing OrElse Has(data, InternalFormat) Then Return False
        Dim content As DropContent = Peek(data)
        ' Files count only when the note can use them: a shortcut, zip or program does not.
        If Has(data, DataFormats.FileDrop) Then Return content <> DropContent.None
        ' Anything else (browser drags, bitmaps, selections) slides it out only for pictures.
        Return (content And DropContent.Images) <> 0
    End Function

    ' =========================================================
    ' Full read (DragDrop)
    ' =========================================================

    ''' <summary>Everything the drop adds, in order. Empty when nothing usable was found.</summary>
    Public Shared Function Extract(data As IDataObject) As List(Of DropItem)
        Dim items As New List(Of DropItem)()
        If data Is Nothing OrElse Has(data, InternalFormat) Then Return items

        ' 1. Files from Explorer, the desktop or another app's file list.
        If Has(data, DataFormats.FileDrop) Then
            For Each f As String In ExternalFiles(data)
                If ImageCodec.IsImageFile(f) Then
                    items.Add(New DropItem() With {.Kind = DropItemKind.ImageFile, .SourceFile = f})
                ElseIf IsTextFile(f) Then
                    Dim t As String = ReadTextFile(f)
                    If Not String.IsNullOrEmpty(t) Then items.Add(New DropItem() With {.Kind = DropItemKind.Text, .Text = t, .SourceFile = f})
                End If
            Next
            Return items
        End If

        ' 2. Virtual files: what Chrome, Edge and Firefox hand over for a dragged image.
        Dim names As List(Of String) = VirtualImageNames(data)
        For i As Integer = 0 To Math.Min(names.Count, MaxVirtualFiles) - 1
            If names(i).Length = 0 Then Continue For
            Dim bytes As Byte() = ReadVirtualFile(data, i)
            If bytes IsNot Nothing AndAlso ImageCodec.CanDecode(bytes) Then
                items.Add(New DropItem() With {.Kind = DropItemKind.ImageBytes, .Bytes = bytes})
            End If
        Next
        If items.Count > 0 Then Return items

        ' 3. A bitmap on the drag (image editors, some browsers).
        Dim bmpBytes As Byte() = BitmapBytes(data)
        If bmpBytes IsNot Nothing Then
            items.Add(New DropItem() With {.Kind = DropItemKind.ImageBytes, .Bytes = bmpBytes})
            Return items
        End If

        ' 4. HTML that is only pictures: inline data or the picture's web address.
        Dim html As String = HtmlFragment(data)
        If html.Length > 0 AndAlso IsImageOnlyHtml(html) Then
            For Each src As String In ImageSources(html)
                Dim m As Match = DataUri.Match(src)
                If m.Success Then
                    Try
                        Dim bytes As Byte() = Convert.FromBase64String(m.Groups(1).Value.Trim())
                        If ImageCodec.CanDecode(bytes) Then items.Add(New DropItem() With {.Kind = DropItemKind.ImageBytes, .Bytes = bytes})
                    Catch ex As FormatException
                    End Try
                ElseIf IsWebAddress(src) Then
                    items.Add(New DropItem() With {.Kind = DropItemKind.ImageUrl, .Url = src})
                End If
            Next
            If items.Count > 0 Then Return items
        End If

        ' 5. Only a link to an image file.
        If html.Length = 0 Then
            Dim url As String = ImageUrlOf(data)
            If url.Length > 0 Then
                items.Add(New DropItem() With {.Kind = DropItemKind.ImageUrl, .Url = url})
                Return items
            End If
        End If

        ' 6. A dragged text selection.
        Dim text As String = PlainText(data)
        If text.Length > 0 Then items.Add(New DropItem() With {.Kind = DropItemKind.Text, .Text = text})
        Return items
    End Function

    ''' <summary>
    ''' Downloads an image that the drag only gave as a web address. Returns Nothing when the
    ''' download fails, is too large or is not a picture.
    ''' </summary>
    Public Shared Async Function DownloadImageAsync(url As String) As Task(Of Byte())
        If Not IsWebAddress(url) Then Return Nothing
        Try
            Using resp As HttpResponseMessage = Await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(False)
                If Not resp.IsSuccessStatusCode Then Return Nothing
                Dim len As Long? = resp.Content.Headers.ContentLength
                If len.HasValue AndAlso len.Value > MaxImageBytes Then Return Nothing
                Using src As Stream = Await resp.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using ms As New MemoryStream()
                        Dim buf(81919) As Byte
                        Do
                            Dim n As Integer = Await src.ReadAsync(buf, 0, buf.Length).ConfigureAwait(False)
                            If n <= 0 Then Exit Do
                            ms.Write(buf, 0, n)
                            If ms.Length > MaxImageBytes Then Return Nothing
                        Loop
                        Dim bytes As Byte() = ms.ToArray()
                        Return If(ImageCodec.SniffExtension(bytes).Length > 0, bytes, Nothing)
                    End Using
                End Using
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>Text of a dropped text file; rich text files come in as plain text, like Ctrl+V.</summary>
    Public Shared Function ReadTextFile(path As String) As String
        Try
            Dim info As New FileInfo(path)
            If Not info.Exists OrElse info.Length = 0 OrElse info.Length > MaxTextFileBytes Then Return ""
            Dim raw As String = File.ReadAllText(path)
            If IO.Path.GetExtension(path).Equals(".rtf", StringComparison.OrdinalIgnoreCase) AndAlso
               raw.StartsWith("{\rtf", StringComparison.Ordinal) Then
                Using r As New RichTextBox()
                    r.Rtf = raw
                    Return r.Text
                End Using
            End If
            Return raw.Replace(ChrW(0), "")
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ' =========================================================
    ' Helpers
    ' =========================================================

    Private Shared Function Has(data As IDataObject, format As String) As Boolean
        Try
            Return data.GetDataPresent(format, False)
        Catch ex As Exception
            Return False
        End Try
    End Function

    Private Shared Function GetSafe(data As IDataObject, format As String, Optional convert As Boolean = False) As Object
        Try
            Return data.GetData(format, convert)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>Dropped file paths, without the note's own image files (dragged out and back in).</summary>
    Private Shared Function ExternalFiles(data As IDataObject) As String()
        Dim files As String() = TryCast(GetSafe(data, DataFormats.FileDrop), String())
        If files Is Nothing Then Return New String() {}

        Dim notesDir As String = IO.Path.GetFullPath(AppPaths.NotesFolder).
            TrimEnd(IO.Path.DirectorySeparatorChar, IO.Path.AltDirectorySeparatorChar) &
            IO.Path.DirectorySeparatorChar

        ' Plain copies of protected images dragged out of a note live here: not new content either.
        Dim exportDir As String = IO.Path.GetFullPath(NoteCrypto.ExportFolder).
            TrimEnd(IO.Path.DirectorySeparatorChar, IO.Path.AltDirectorySeparatorChar) &
            IO.Path.DirectorySeparatorChar

        Return files.Where(
            Function(f)
                Try
                    If Not File.Exists(f) Then Return False
                    Dim full As String = IO.Path.GetFullPath(f)
                    Return Not full.StartsWith(notesDir, StringComparison.OrdinalIgnoreCase) AndAlso
                           Not full.StartsWith(exportDir, StringComparison.OrdinalIgnoreCase)
                Catch ex As Exception
                    Return False
                End Try
            End Function).ToArray()
    End Function

    Private Shared Function HasBitmap(data As IDataObject) As Boolean
        Return Has(data, "PNG") OrElse Has(data, "image/png") OrElse
               Has(data, DataFormats.Dib) OrElse Has(data, DataFormats.Bitmap)
    End Function

    ''' <summary>A bitmap on the drag, as PNG (or the source's own PNG) bytes.</summary>
    Private Shared Function BitmapBytes(data As IDataObject) As Byte()
        For Each fmt As String In New String() {"PNG", "image/png"}
            Dim ms As MemoryStream = TryCast(GetSafe(data, fmt), MemoryStream)
            If ms IsNot Nothing Then
                Dim bytes As Byte() = ms.ToArray()
                If ImageCodec.CanDecode(bytes) Then Return bytes
            End If
        Next

        Dim img As Image = TryCast(GetSafe(data, DataFormats.Bitmap, True), Image)
        If img Is Nothing Then Return Nothing
        Try
            Using ms As New MemoryStream()
                img.Save(ms, Imaging.ImageFormat.Png)
                Return ms.ToArray()
            End Using
        Catch ex As Exception
            Return Nothing
        Finally
            img.Dispose()
        End Try
    End Function

    ''' <summary>
    ''' Names of the virtual files on the drag (FILEGROUPDESCRIPTORW), with "" for entries that
    ''' are not images, so the list index still matches the FileContents index.
    ''' Returns an empty list when none of them is an image.
    ''' </summary>
    Private Shared Function VirtualImageNames(data As IDataObject) As List(Of String)
        Dim names As New List(Of String)()
        If Not Has(data, FileGroupDescriptorW) Then Return names
        Dim ms As MemoryStream = TryCast(GetSafe(data, FileGroupDescriptorW), MemoryStream)
        If ms Is Nothing Then Return names

        Dim buf As Byte() = ms.ToArray()
        If buf.Length < 4 Then Return names
        Const DescriptorSize As Integer = 592     ' sizeof(FILEDESCRIPTORW)
        Const NameOffset As Integer = 72          ' offset of cFileName (MAX_PATH WCHARs)
        Dim count As Integer = BitConverter.ToInt32(buf, 0)
        Dim anyImage As Boolean = False

        For i As Integer = 0 To Math.Min(count, MaxVirtualFiles) - 1
            Dim start As Integer = 4 + i * DescriptorSize
            If start + DescriptorSize > buf.Length Then Exit For
            Dim name As String = Encoding.Unicode.GetString(buf, start + NameOffset, 520)
            Dim z As Integer = name.IndexOf(ChrW(0))
            If z >= 0 Then name = name.Substring(0, z)
            If ImageCodec.IsImageFile(name) OrElse JpegAliases.Contains(IO.Path.GetExtension(name).ToLowerInvariant()) Then
                names.Add(name)
                anyImage = True
            Else
                names.Add("")
            End If
        Next
        If Not anyImage Then names.Clear()
        Return names
    End Function

    <DllImport("ole32.dll")>
    Private Shared Sub ReleaseStgMedium(ByRef pmedium As ComTypes.STGMEDIUM)
    End Sub

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalLock(hMem As IntPtr) As IntPtr
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalUnlock(hMem As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll")>
    Private Shared Function GlobalSize(hMem As IntPtr) As UIntPtr
    End Function

    ''' <summary>
    ''' Contents of virtual file number <paramref name="index"/>. Asked for directly through COM,
    ''' because the plain WinForms GetData("FileContents") cannot pass a file index.
    ''' </summary>
    Private Shared Function ReadVirtualFile(data As IDataObject, index As Integer) As Byte()
        Dim com As ComTypes.IDataObject = TryCast(data, ComTypes.IDataObject)
        If com Is Nothing Then Return Nothing

        Dim id As Integer = DataFormats.GetFormat(FileContents).Id
        Dim fmt As New ComTypes.FORMATETC() With {
            .cfFormat = CShort(If(id > Short.MaxValue, id - 65536, id)),
            .dwAspect = ComTypes.DVASPECT.DVASPECT_CONTENT,
            .lindex = index,
            .ptd = IntPtr.Zero,
            .tymed = ComTypes.TYMED.TYMED_ISTREAM Or ComTypes.TYMED.TYMED_HGLOBAL}

        Dim medium As New ComTypes.STGMEDIUM()
        Try
            com.GetData(fmt, medium)
        Catch ex As Exception
            Return Nothing
        End Try

        Try
            If medium.tymed = ComTypes.TYMED.TYMED_ISTREAM Then
                Return ReadComStream(medium.unionmember)
            ElseIf medium.tymed = ComTypes.TYMED.TYMED_HGLOBAL Then
                Dim size As Long = CLng(GlobalSize(medium.unionmember).ToUInt64())
                If size <= 0 OrElse size > MaxImageBytes Then Return Nothing
                Dim p As IntPtr = GlobalLock(medium.unionmember)
                If p = IntPtr.Zero Then Return Nothing
                Try
                    Dim bytes(CInt(size) - 1) As Byte
                    Marshal.Copy(p, bytes, 0, bytes.Length)
                    Return bytes
                Finally
                    GlobalUnlock(medium.unionmember)
                End Try
            End If
            Return Nothing
        Catch ex As Exception
            Return Nothing
        Finally
            ReleaseStgMedium(medium)
        End Try
    End Function

    Private Shared Function ReadComStream(unk As IntPtr) As Byte()
        If unk = IntPtr.Zero Then Return Nothing
        Dim obj As Object = Marshal.GetObjectForIUnknown(unk)
        Dim stream As ComTypes.IStream = TryCast(obj, ComTypes.IStream)
        If stream Is Nothing Then Return Nothing
        Dim readPtr As IntPtr = Marshal.AllocCoTaskMem(4)
        Try
            Using ms As New MemoryStream()
                Dim buf(65535) As Byte
                Do
                    stream.Read(buf, buf.Length, readPtr)
                    Dim n As Integer = Marshal.ReadInt32(readPtr)
                    If n <= 0 Then Exit Do
                    ms.Write(buf, 0, n)
                    If ms.Length > MaxImageBytes Then Return Nothing
                Loop
                Return ms.ToArray()
            End Using
        Finally
            Marshal.FreeCoTaskMem(readPtr)
            Marshal.ReleaseComObject(obj)
        End Try
    End Function

    ''' <summary>The HTML fragment of a CF_HTML drag, or "" when there is none.</summary>
    Private Shared Function HtmlFragment(data As IDataObject) As String
        Dim html As String = TryCast(GetSafe(data, DataFormats.Html), String)
        If String.IsNullOrEmpty(html) Then Return ""
        Dim a As Integer = html.IndexOf("<!--StartFragment-->", StringComparison.OrdinalIgnoreCase)
        Dim b As Integer = html.IndexOf("<!--EndFragment-->", StringComparison.OrdinalIgnoreCase)
        If a >= 0 AndAlso b > a Then Return html.Substring(a + 20, b - a - 20)
        Return html
    End Function

    ''' <summary>True when the HTML shows pictures and no words (a dragged image, not a text selection).</summary>
    Private Shared Function IsImageOnlyHtml(fragment As String) As Boolean
        If Not ImgTag.IsMatch(fragment) Then Return False
        Dim visible As String = Net.WebUtility.HtmlDecode(AnyTag.Replace(fragment, " "))
        Return visible.Trim().Replace(ChrW(&HA0), " ").Trim().Length = 0
    End Function

    Private Shared Function ImageSources(fragment As String) As List(Of String)
        Dim list As New List(Of String)()
        For Each m As Match In ImgTag.Matches(fragment)
            Dim v As String = m.Groups(1).Value
            If v.Length = 0 Then v = m.Groups(2).Value
            If v.Length = 0 Then v = m.Groups(3).Value
            v = Net.WebUtility.HtmlDecode(v).Trim()
            If v.Length > 0 AndAlso Not list.Contains(v) Then list.Add(v)
        Next
        Return list
    End Function

    ''' <summary>A dragged link that points straight at an image file, or "".</summary>
    Private Shared Function ImageUrlOf(data As IDataObject) As String
        Dim url As String = ""
        Dim ms As MemoryStream = TryCast(GetSafe(data, "UniformResourceLocatorW"), MemoryStream)
        If ms IsNot Nothing Then
            url = Encoding.Unicode.GetString(ms.ToArray())
        Else
            ms = TryCast(GetSafe(data, "UniformResourceLocator"), MemoryStream)
            If ms IsNot Nothing Then url = Encoding.Default.GetString(ms.ToArray())
        End If
        url = url.Replace(ChrW(0), "").Trim()
        If Not IsWebAddress(url) Then Return ""
        Try
            Dim path As String = New Uri(url).AbsolutePath
            Return If(ImageCodec.IsImageFile(path), url, "")
        Catch ex As UriFormatException
            Return ""
        End Try
    End Function

    Private Shared Function IsWebAddress(url As String) As Boolean
        Dim u As Uri = Nothing
        Return Not String.IsNullOrEmpty(url) AndAlso Uri.TryCreate(url, UriKind.Absolute, u) AndAlso
               (u.Scheme = Uri.UriSchemeHttp OrElse u.Scheme = Uri.UriSchemeHttps)
    End Function

    Private Shared Function PlainText(data As IDataObject) As String
        Dim t As String = TryCast(GetSafe(data, DataFormats.UnicodeText, True), String)
        If String.IsNullOrEmpty(t) Then t = TryCast(GetSafe(data, DataFormats.Text, True), String)
        If String.IsNullOrEmpty(t) Then Return ""
        t = t.Replace(ChrW(0), "")
        Return If(t.Trim().Length = 0, "", t)
    End Function

End Class
