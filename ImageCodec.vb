Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Runtime.InteropServices
Imports SkiaSharp

''' <summary>A decoded picture, ready for a note block.</summary>
Friend NotInheritable Class DecodedImage
    ''' <summary>The picture to show (for animated WebP: the first frame).</summary>
    Public Property Picture As Image
    ''' <summary>Animated GIF only: the stream GDI+ reads frames from. Keep it open while Picture is used.</summary>
    Public Property Stream As MemoryStream
    ''' <summary>Animated WebP only: every frame, already composed (Picture is Frames(0)).</summary>
    Public Property Frames As Bitmap()
    ''' <summary>Animated WebP only: how long each frame shows, in milliseconds.</summary>
    Public Property Delays As Integer()
End Class

''' <summary>
''' Image formats DockedNotes understands, and the one place images are decoded.
''' GDI+ (System.Drawing) handles PNG, JPEG, GIF and BMP on every Windows version. GDI+
''' cannot read WebP, so WebP goes through SkiaSharp, which carries Google's own WebP decoder
''' (libwebp) in its native library. That works on a stock Windows 10 or 11 machine, also
''' when the "WebP Image Extensions" codec is missing (N and LTSC editions, or uninstalled).
''' </summary>
Friend NotInheritable Class ImageCodec

    Private Sub New()
    End Sub

    ''' <summary>Files that are stored in the note folder exactly as they are ({note}_{block}.ext).</summary>
    Public Shared ReadOnly StoredAsIs As String() = {".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"}

    ''' <summary>Pattern for open-file dialogs.</summary>
    Public Const DialogPattern As String = "*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp"

    ' Animated WebP frames are kept in memory as bitmaps: cap how many, and how big in total.
    Private Const MaxFrames As Integer = 500
    Private Const MaxFrameBytes As Long = 256L * 1024 * 1024

    Public Shared Function IsImageFile(path As String) As Boolean
        If String.IsNullOrEmpty(path) Then Return False
        Return StoredAsIs.Contains(IO.Path.GetExtension(path).ToLowerInvariant())
    End Function

    ''' <summary>True if the bytes are a WebP file (RIFF container with a WEBP form type).</summary>
    Public Shared Function IsWebP(bytes As Byte()) As Boolean
        Return bytes IsNot Nothing AndAlso bytes.Length >= 12 AndAlso
               bytes(0) = &H52 AndAlso bytes(1) = &H49 AndAlso bytes(2) = &H46 AndAlso bytes(3) = &H46 AndAlso
               bytes(8) = &H57 AndAlso bytes(9) = &H45 AndAlso bytes(10) = &H42 AndAlso bytes(11) = &H50
    End Function

    ''' <summary>The file extension that matches the image bytes, or "" when the format is unknown.</summary>
    Public Shared Function SniffExtension(bytes As Byte()) As String
        If bytes Is Nothing OrElse bytes.Length < 12 Then Return ""
        If bytes(0) = &H89 AndAlso bytes(1) = &H50 AndAlso bytes(2) = &H4E AndAlso bytes(3) = &H47 Then Return ".png"
        If bytes(0) = &HFF AndAlso bytes(1) = &HD8 AndAlso bytes(2) = &HFF Then Return ".jpg"
        If bytes(0) = &H47 AndAlso bytes(1) = &H49 AndAlso bytes(2) = &H46 AndAlso bytes(3) = &H38 Then Return ".gif"
        If bytes(0) = &H42 AndAlso bytes(1) = &H4D Then Return ".bmp"
        If IsWebP(bytes) Then Return ".webp"
        Return ""
    End Function

    ''' <summary>
    ''' Decodes image bytes for display. Throws when the bytes are not a readable image.
    ''' The caller owns everything in the result and disposes it.
    ''' </summary>
    Public Shared Function Decode(bytes As Byte()) As DecodedImage
        If bytes Is Nothing OrElse bytes.Length = 0 Then Throw New ArgumentException("No image data.")
        If IsWebP(bytes) Then Return DecodeWebP(bytes, False)

        Dim ms As New MemoryStream(bytes)
        Try
            Dim loaded As Image = Image.FromStream(ms)
            If ImageAnimator.CanAnimate(loaded) Then
                Return New DecodedImage() With {.Picture = loaded, .Stream = ms}
            End If
            ' Static images don't need the stream kept open.
            Dim bmp As New Bitmap(loaded)
            loaded.Dispose()
            ms.Dispose()
            Return New DecodedImage() With {.Picture = bmp}
        Catch
            ms.Dispose()
            Throw
        End Try
    End Function

    ''' <summary>A still copy of the image (its first frame), with nothing else to keep open.</summary>
    Public Shared Function DecodeStill(bytes As Byte()) As Image
        If IsWebP(bytes) Then Return DecodeWebP(bytes, True).Picture
        Using ms As New MemoryStream(bytes)
            Using loaded As Image = Image.FromStream(ms)
                Return New Bitmap(loaded)
            End Using
        End Using
    End Function

    ''' <summary>True if the bytes decode as an image.</summary>
    Public Shared Function CanDecode(bytes As Byte()) As Boolean
        If bytes Is Nothing OrElse bytes.Length = 0 Then Return False
        Try
            Using img As Image = DecodeStill(bytes)
                Return img IsNot Nothing AndAlso img.Width > 0 AndAlso img.Height > 0
            End Using
        Catch ex As Exception
            Return False
        End Try
    End Function

    ''' <summary>WebP through SkiaSharp: one bitmap, or every frame of an animation.</summary>
    Private Shared Function DecodeWebP(bytes As Byte(), stillOnly As Boolean) As DecodedImage
        Using data As SKData = SKData.CreateCopy(bytes)
            Using codec As SKCodec = SKCodec.Create(data)
                If codec Is Nothing Then Throw New InvalidDataException("Not a readable WebP image.")

                Dim w As Integer = codec.Info.Width
                Dim h As Integer = codec.Info.Height
                If w <= 0 OrElse h <= 0 Then Throw New InvalidDataException("Empty WebP image.")
                Dim info As New SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul)

                Dim count As Integer = 1
                If Not stillOnly AndAlso codec.FrameCount > 1 Then
                    Dim fit As Long = MaxFrameBytes \ Math.Max(1L, CLng(w) * h * 4)
                    count = CInt(Math.Max(1L, Math.Min(Math.Min(CLng(codec.FrameCount), MaxFrames), fit)))
                End If
                Dim frameInfo As SKCodecFrameInfo() = codec.FrameInfo

                Dim frames As New List(Of Bitmap)()
                Dim delays As New List(Of Integer)()
                Try
                    Using canvas As New SKBitmap(info)
                        For i As Integer = 0 To count - 1
                            ' Frames are decoded in order into the same pixels, so each one is
                            ' composed on top of the frame before it, as the format requires.
                            Dim options As New SKCodecOptions(i, If(i = 0, -1, i - 1))
                            Dim result As SKCodecResult = codec.GetPixels(info, canvas.GetPixels(), options)
                            If result <> SKCodecResult.Success AndAlso result <> SKCodecResult.IncompleteInput Then
                                If i = 0 Then Throw New InvalidDataException("Could not decode the WebP image.")
                                Exit For
                            End If
                            frames.Add(ToGdiBitmap(canvas))
                            Dim ms As Integer = If(i < frameInfo.Length, frameInfo(i).Duration, 100)
                            delays.Add(If(ms <= 10, 100, ms))     ' like browsers: "no delay" plays at 10 fps
                        Next
                    End Using
                Catch
                    For Each f As Bitmap In frames
                        f.Dispose()
                    Next
                    Throw
                End Try

                If frames.Count = 1 Then Return New DecodedImage() With {.Picture = frames(0)}
                Return New DecodedImage() With {.Picture = frames(0), .Frames = frames.ToArray(), .Delays = delays.ToArray()}
            End Using
        End Using
    End Function

    ''' <summary>Copies Skia's BGRA (premultiplied) pixels into a GDI+ bitmap of the same layout.</summary>
    Private Shared Function ToGdiBitmap(src As SKBitmap) As Bitmap
        Dim w As Integer = src.Width
        Dim h As Integer = src.Height
        Dim bmp As New Bitmap(w, h, PixelFormat.Format32bppPArgb)
        Dim bd As BitmapData = bmp.LockBits(New Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb)
        Try
            Dim row(w * 4 - 1) As Byte
            Dim pixels As IntPtr = src.GetPixels()
            For y As Integer = 0 To h - 1
                Marshal.Copy(IntPtr.Add(pixels, y * src.RowBytes), row, 0, row.Length)
                Marshal.Copy(row, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), row.Length)
            Next
        Finally
            bmp.UnlockBits(bd)
        End Try
        Return bmp
    End Function

End Class
