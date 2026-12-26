Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Text

<StructLayout(LayoutKind.Sequential)>
Friend Structure NativeRect
    Public Left As Integer
    Public Top As Integer
    Public Right As Integer
    Public Bottom As Integer
End Structure

<StructLayout(LayoutKind.Sequential)>
Friend Structure WINDOWPOS
    Public hwnd As IntPtr
    Public hwndInsertAfter As IntPtr
    Public x As Integer
    Public y As Integer
    Public cx As Integer
    Public cy As Integer
    Public flags As UInteger
End Structure

''' <summary>All Win32 calls live here so the rest of the code stays clean.</summary>
Friend NotInheritable Class NativeMethods

    Private Sub New()
    End Sub

    Friend Const WM_SETTINGCHANGE As Integer = &H1A
    Friend Const SPI_SETWORKAREA As Integer = &H2F

    Friend Const WM_WINDOWPOSCHANGING As Integer = &H46
    Friend Const WM_WINDOWPOSCHANGED As Integer = &H47
    Friend Const WM_SHOWWINDOW As Integer = &H18
    Friend Const WM_SIZE As Integer = &H5
    Friend Const WM_SYSCOMMAND As Integer = &H112

    Friend Const SC_MINIMIZE As Integer = &HF020
    Friend Const SIZE_MINIMIZED As Integer = 1

    Friend Const SW_SHOWNORMAL As Integer = 1
    Friend Const SW_HIDE As Integer = 0

    Friend Const SWP_NOOWNERZORDER As UInteger = &H200UI

    Friend Const WM_SETREDRAW As Integer = &HB
    Friend Const WM_ACTIVATE As Integer = &H6
    Friend Const WM_MOUSEACTIVATE As Integer = &H21
    Friend Const WA_INACTIVE As Integer = 0
    Friend Const WA_ACTIVE As Integer = 1
    Friend Const WA_CLICKACTIVE As Integer = 2

    Friend Const GWL_EXSTYLE As Integer = -20
    Friend Const WS_EX_TOOLWINDOW As Integer = &H80
    Friend Const WS_EX_NOACTIVATE As Integer = &H8000000
    Friend Const GW_OWNER As UInteger = 4
    Friend Const DWMWA_CLOAKED As Integer = 14

    Friend Const WM_NCHITTEST As Integer = &H84
    Friend Const WM_NCLBUTTONDBLCLK As Integer = &HA3
    Friend Const WM_MOVING As Integer = &H216
    Friend Const WM_ENTERSIZEMOVE As Integer = &H231
    Friend Const WM_EXITSIZEMOVE As Integer = &H232
    Friend Const WM_MOUSEWHEEL As Integer = &H20A

    Friend Const HTCLIENT As Integer = 1
    Friend Const HTCAPTION As Integer = 2
    Friend Const HTLEFT As Integer = 10
    Friend Const HTRIGHT As Integer = 11
    Friend Const HTTOP As Integer = 12
    Friend Const HTTOPLEFT As Integer = 13
    Friend Const HTTOPRIGHT As Integer = 14
    Friend Const HTBOTTOM As Integer = 15
    Friend Const HTBOTTOMLEFT As Integer = 16
    Friend Const HTBOTTOMRIGHT As Integer = 17

    Friend Const SWP_NOSIZE As UInteger = &H1UI
    Friend Const SWP_NOMOVE As UInteger = &H2UI
    Friend Const SWP_NOACTIVATE As UInteger = &H10UI
    Friend Shared ReadOnly HWND_BOTTOM As New IntPtr(1)

    Friend Const EM_SETCUEBANNER As Integer = &H1501
    Friend Const SB_HORZ As Integer = 0

    Friend Const SWP_NOZORDER As Integer = &H4

    Friend Const GW_HWNDNEXT As UInteger = 2
    Friend Const GW_HWNDPREV As UInteger = 3

    Friend Const GWLP_HWNDPARENT As Integer = -8

    <DllImport("user32.dll", EntryPoint:="SetWindowLongPtrW", SetLastError:=True)>
    Private Shared Function SetWindowLongPtr64(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SetWindowLongW", SetLastError:=True)>
    Private Shared Function SetWindowLong32(hWnd As IntPtr, nIndex As Integer, dwNewLong As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="GetCursorPos")>
    Private Shared Function GetCursorPosNative(ByRef lpPoint As Point) As Boolean
    End Function

    ''' <summary>
    ''' Reads the real cursor position. Returns False when Windows refuses (secure desktop /
    ''' UAC prompt, lock screen, sign-in), where Control.MousePosition would silently give (0,0)
    ''' and wrongly look like "mouse is in the top-left hot zone".
    ''' </summary>
    Friend Shared Function TryGetCursorPos(ByRef p As Point) As Boolean
        Dim pt As Point
        Try
            If GetCursorPosNative(pt) Then
                p = pt
                Return True
            End If
        Catch ex As Exception
            ' Fall through.
        End Try
        Return False
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function SetForegroundWindow(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function IsWindowVisible(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function IsIconic(hWnd As IntPtr) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowLongW")>
    Friend Shared Function GetWindowLong(hWnd As IntPtr, nIndex As Integer) As Integer
    End Function

    <DllImport("user32.dll", EntryPoint:="GetWindowTextLengthW")>
    Friend Shared Function GetWindowTextLength(hWnd As IntPtr) As Integer
    End Function

    <DllImport("user32.dll", EntryPoint:="GetClassNameW", CharSet:=CharSet.Unicode)>
    Friend Shared Function GetClassName(hWnd As IntPtr, lpClassName As StringBuilder, nMaxCount As Integer) As Integer
    End Function

    <DllImport("dwmapi.dll", EntryPoint:="DwmGetWindowAttribute")>
    Private Shared Function DwmGetWindowAttributeInt(hWnd As IntPtr, attr As Integer,
                                                     ByRef value As Integer, size As Integer) As Integer
    End Function

    <DllImport("user32.dll", CharSet:=CharSet.Unicode)>
    Friend Shared Function FindWindow(lpClassName As String, lpWindowName As String) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetWindow(hWnd As IntPtr, uCmd As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function GetCapture() As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetAsyncKeyState(vKey As Integer) As Short
    End Function

    ''' <summary>
    ''' True while a physical mouse button is held down anywhere on the desktop. Unlike
    ''' Control.MouseButtons this does not depend on this thread having seen the press, so it
    ''' also notices a press that started in another application.
    ''' </summary>
    Friend Shared Function IsMouseButtonDown() As Boolean
        Const VK_LBUTTON As Integer = &H1
        Const VK_RBUTTON As Integer = &H2
        Return GetAsyncKeyState(VK_LBUTTON) < 0 OrElse GetAsyncKeyState(VK_RBUTTON) < 0
    End Function

    <StructLayout(LayoutKind.Sequential)>
    Private Structure NativePoint
        Public X As Integer
        Public Y As Integer
    End Structure

    <DllImport("user32.dll")>
    Private Shared Function WindowFromPoint(pt As NativePoint) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetAncestor(hWnd As IntPtr, gaFlags As UInteger) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Private Shared Function GetWindowRect(hWnd As IntPtr, ByRef lpRect As NativeRect) As Boolean
    End Function

    ''' <summary>
    ''' True if the point is on a taskbar button area (main or secondary-monitor taskbar), also
    ''' when the taskbar auto-hides. The "Show desktop" button and the thin strip at the far end
    ''' of the taskbar, where Windows 11 puts it, do not count.
    ''' </summary>
    Friend Shared Function IsTaskbarButtonAreaAt(screenPt As Point) As Boolean
        Const GA_ROOT As UInteger = 2
        Dim hit As IntPtr = WindowFromPoint(New NativePoint() With {.X = screenPt.X, .Y = screenPt.Y})
        If hit = IntPtr.Zero Then Return False
        Dim root As IntPtr = GetAncestor(hit, GA_ROOT)
        If root = IntPtr.Zero Then root = hit

        Dim sb As New StringBuilder(64)
        GetClassName(root, sb, sb.Capacity)
        Dim rootClass As String = sb.ToString()
        If rootClass <> "Shell_TrayWnd" AndAlso rootClass <> "Shell_SecondaryTrayWnd" Then Return False

        sb.Clear()
        GetClassName(hit, sb, sb.Capacity)
        If sb.ToString() = "TrayShowDesktopButtonWClass" Then Return False     ' Windows 10

        Dim r As NativeRect
        If GetWindowRect(root, r) Then
            Dim corner As Integer = Dpi.S(16)
            If (r.Right - r.Left) >= (r.Bottom - r.Top) Then
                If screenPt.X >= r.Right - corner Then Return False         ' horizontal taskbar
            Else
                If screenPt.Y >= r.Bottom - corner Then Return False        ' vertical taskbar
            End If
        End If
        Return True
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Shared Function SetWindowPos(hWnd As IntPtr, hWndInsertAfter As IntPtr,
                                        x As Integer, y As Integer, cx As Integer, cy As Integer,
                                        uFlags As UInteger) As Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Friend Shared Function SendMessage(hWnd As IntPtr, msg As Integer,
                                       wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW", CharSet:=CharSet.Unicode)>
    Friend Shared Function SendMessageText(hWnd As IntPtr, msg As Integer,
                                           wParam As IntPtr, lParam As String) As IntPtr
    End Function

    <DllImport("user32.dll")>
    Friend Shared Function ShowScrollBar(hWnd As IntPtr, wBar As Integer, bShow As Boolean) As Boolean
    End Function

    <DllImport("dwmapi.dll")>
    Friend Shared Function DwmSetWindowAttribute(hWnd As IntPtr, attr As Integer,
                                                 ByRef value As Integer, size As Integer) As Integer
    End Function

    <DllImport("user32.dll", EntryPoint:="FindWindowExW", CharSet:=CharSet.Unicode)>
    Friend Shared Function FindWindowEx(hwndParent As IntPtr, hwndChildAfter As IntPtr,
                                      lpszClass As String, lpszWindow As String) As IntPtr
    End Function

    Friend Shared Function SetOwner(hWnd As IntPtr, ownerHwnd As IntPtr) As IntPtr
        If IntPtr.Size = 8 Then
            Return SetWindowLongPtr64(hWnd, GWLP_HWNDPARENT, ownerHwnd)
        Else
            Return SetWindowLong32(hWnd, GWLP_HWNDPARENT, ownerHwnd)
        End If
    End Function

    ''' <summary>
    ''' Finds the active desktop shell window (WorkerW or Progman) that hosts desktop icons.
    ''' </summary>
    Friend Shared Function FindDesktopShell() As IntPtr
        Dim progman As IntPtr = FindWindow("Progman", Nothing)
        If progman <> IntPtr.Zero AndAlso FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", Nothing) <> IntPtr.Zero Then
            Return progman
        End If

        Dim worker As IntPtr = IntPtr.Zero
        Do
            worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", Nothing)
            If worker <> IntPtr.Zero AndAlso FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", Nothing) <> IntPtr.Zero Then
                Return worker
            End If
        Loop While worker <> IntPtr.Zero

        Return progman
    End Function

    ''' <summary>
    ''' Returns True if the desktop shell (Progman/WorkerW) is currently above hWnd in Z-order
    ''' (for example, right after the user presses Win+D).
    ''' </summary>
    Friend Shared Function IsDesktopAboveWindow(hWnd As IntPtr) As Boolean
        Dim desktopHost As IntPtr = FindDesktopShell()
        If desktopHost = IntPtr.Zero Then Return False

        Dim cur As IntPtr = GetWindow(desktopHost, GW_HWNDNEXT)
        While cur <> IntPtr.Zero
            If cur = hWnd Then Return True
            cur = GetWindow(cur, GW_HWNDNEXT)
        End While
        Return False
    End Function

    ''' <summary>
    ''' Places hWnd strictly behind all normal application windows (HWND_BOTTOM),
    ''' while keeping the desktop icon shell tucked immediately underneath hWnd.
    ''' </summary>
    'Friend Shared Sub PlaceAboveDesktopIcons(hWnd As IntPtr)
    '    Dim desktopHost As IntPtr = FindDesktopShell()
    '    SetWindowPos(hWnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE Or SWP_NOSIZE Or SWP_NOACTIVATE)

    '    If desktopHost <> IntPtr.Zero AndAlso IsDesktopAboveWindow(hWnd) Then
    '        SetWindowPos(desktopHost, hWnd, 0, 0, 0, 0, SWP_NOMOVE Or SWP_NOSIZE Or SWP_NOACTIVATE)
    '    End If
    'End Sub
    Friend Shared Sub PlaceAboveDesktopIcons(hWnd As IntPtr)
        Dim desktopHost As IntPtr = FindDesktopShell()

        ' Already in place? Then do nothing. Re-ordering windows (and especially moving the
        ' desktop shell) on every deactivation makes the desktop and neighbouring windows flash.
        If IsAtDesktopBottom(hWnd) AndAlso (desktopHost = IntPtr.Zero OrElse Not IsDesktopAboveWindow(hWnd)) Then
            Return
        End If

        SetWindowPos(hWnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE Or SWP_NOSIZE Or SWP_NOACTIVATE)

        If desktopHost <> IntPtr.Zero AndAlso IsDesktopAboveWindow(hWnd) Then
            SetWindowPos(desktopHost, hWnd, 0, 0, 0, 0, SWP_NOMOVE Or SWP_NOSIZE Or SWP_NOACTIVATE)
        End If
    End Sub

    ''' <summary>True when no visible application window is below hWnd (only the desktop shell may be).</summary>
    Friend Shared Function IsAtDesktopBottom(hWnd As IntPtr) As Boolean
        Dim cur As IntPtr = GetWindow(hWnd, GW_HWNDNEXT)
        Dim sb As New StringBuilder(32)
        While cur <> IntPtr.Zero
            If IsWindowVisible(cur) Then
                sb.Clear()
                GetClassName(cur, sb, sb.Capacity)
                Dim cls As String = sb.ToString()
                If cls <> "Progman" AndAlso cls <> "WorkerW" Then Return False
            End If
            cur = GetWindow(cur, GW_HWNDNEXT)
        End While
        Return True
    End Function

    ''' <summary>
    ''' True for a normal, visible, un-minimised, user-facing app window
    ''' (not a tool window, shell window, owned popup or cloaked UWP ghost).
    ''' </summary>
    Private Shared Function IsActivationCandidate(h As IntPtr) As Boolean
        If Not IsWindowVisible(h) OrElse IsIconic(h) Then Return False
        If (GetWindowLong(h, GWL_EXSTYLE) And (WS_EX_TOOLWINDOW Or WS_EX_NOACTIVATE)) <> 0 Then Return False
        If GetWindow(h, GW_OWNER) <> IntPtr.Zero Then Return False
        If GetWindowTextLength(h) = 0 Then Return False

        Dim cloaked As Integer = 0
        Try
            If DwmGetWindowAttributeInt(h, DWMWA_CLOAKED, cloaked, 4) = 0 AndAlso cloaked <> 0 Then Return False
        Catch ex As Exception
            ' DWM unavailable: treat as not cloaked.
        End Try

        Dim sb As New StringBuilder(64)
        GetClassName(h, sb, sb.Capacity)
        Select Case sb.ToString()
            Case "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"
                Return False
        End Select
        Return True
    End Function

    ''' <summary>
    ''' Hands activation to the next real application window below hWnd, which is what
    ''' Windows would have activated if hWnd had not been in the way.
    ''' </summary>
    Friend Shared Function ActivateNextWindow(hWnd As IntPtr) As Boolean
        Dim cur As IntPtr = GetWindow(hWnd, GW_HWNDNEXT)
        While cur <> IntPtr.Zero
            If IsActivationCandidate(cur) Then Return SetForegroundWindow(cur)
            cur = GetWindow(cur, GW_HWNDNEXT)
        End While
        Return False
    End Function

    Friend Shared Function SignedLoWord(lp As IntPtr) As Integer
        Dim v As Integer = CInt(lp.ToInt64() And &HFFFFL)
        Return If(v > 32767, v - 65536, v)
    End Function

    Friend Shared Function SignedHiWord(lp As IntPtr) As Integer
        Dim v As Integer = CInt((lp.ToInt64() >> 16) And &HFFFFL)
        Return If(v > 32767, v - 65536, v)
    End Function

    Friend Shared Function IsWindows11() As Boolean
        Return Environment.OSVersion.Version.Build >= 22000
    End Function

End Class

''' <summary>Pixel scaling. The app is system-DPI aware, so the factor is constant per run.</summary>
Friend NotInheritable Class Dpi

    Private Sub New()
    End Sub

    Friend Shared ReadOnly Factor As Single = Measure()

    Friend Shared Function S(px As Integer) As Integer
        Return CInt(Math.Round(px * Factor))
    End Function

    Private Shared Function Measure() As Single
        Using g As Graphics = Graphics.FromHwnd(IntPtr.Zero)
            Return g.DpiX / 96.0F
        End Using
    End Function

End Class

Friend NotInheritable Class Gfx

    Private Sub New()
    End Sub

    Friend Shared Function RoundedRect(r As RectangleF, radius As Single) As GraphicsPath
        Dim p As New GraphicsPath()
        Dim d As Single = Math.Min(Math.Max(0.0F, radius) * 2.0F, Math.Min(r.Width, r.Height))
        If d < 1.0F Then
            p.AddRectangle(r)
            Return p
        End If
        p.AddArc(r.X, r.Y, d, d, 180, 90)
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
        p.CloseFigure()
        Return p
    End Function

    Friend Shared Function Blend(c1 As Color, c2 As Color, t As Single) As Color
        Return Color.FromArgb(
            CInt(c1.R + (CInt(c2.R) - c1.R) * t),
            CInt(c1.G + (CInt(c2.G) - c1.G) * t),
            CInt(c1.B + (CInt(c2.B) - c1.B) * t))
    End Function

End Class

Friend NotInheritable Class AppIcon

    Private Sub New()
    End Sub

    Public Shared Sub SaveMultiResIco(outputPath As String)
        Dim sizes As Integer() = {16, 24, 32, 48, 64, 256}
        Dim pngFrames As New List(Of Byte())(sizes.Length)

        For Each sz As Integer In sizes
            Using bmp As Bitmap = CreateBitmap(sz)
                Using ms As New IO.MemoryStream()
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png)
                    pngFrames.Add(ms.ToArray())
                End Using
            End Using
        Next

        Dim dir As String = IO.Path.GetDirectoryName(outputPath)
        If Not String.IsNullOrEmpty(dir) Then IO.Directory.CreateDirectory(dir)

        Using fs As New IO.FileStream(outputPath, IO.FileMode.Create, IO.FileAccess.Write)
            Using bw As New IO.BinaryWriter(fs)
                ' ICONDIR header (6 bytes)
                bw.Write(CShort(0))                     ' Reserved (must be 0)
                bw.Write(CShort(1))                     ' Type: 1 = Icon
                bw.Write(CShort(sizes.Length))          ' Image count

                ' Calculate starting offset of first image data block
                Dim dataOffset As Integer = 6 + (16 * sizes.Length)

                ' ICONDIRENTRY table (16 bytes per image)
                For i As Integer = 0 To sizes.Length - 1
                    Dim sz As Integer = sizes(i)
                    Dim dimByte As Byte = If(sz >= 256, CByte(0), CByte(sz)) ' 0 represents 256px in ICO spec
                    Dim frameLen As Integer = pngFrames(i).Length

                    bw.Write(dimByte)                   ' Width
                    bw.Write(dimByte)                   ' Height
                    bw.Write(CByte(0))                  ' Color palette count (0 = no palette)
                    bw.Write(CByte(0))                  ' Reserved
                    bw.Write(CShort(1))                 ' Color planes
                    bw.Write(CShort(32))                ' Bits per pixel (32-bit ARGB)
                    bw.Write(frameLen)                  ' Image data size in bytes
                    bw.Write(dataOffset)                ' Offset from beginning of file

                    dataOffset += frameLen
                Next

                ' Write PNG payloads sequentially
                For Each frame As Byte() In pngFrames
                    bw.Write(frame)
                Next
            End Using
        End Using
    End Sub
    Friend Shared Function CreateBitmap(size As Integer) As Bitmap
        Dim bmp As New Bitmap(size, size)
        Using g As Graphics = Graphics.FromImage(bmp)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim s As Single = size
            Dim body As New RectangleF(s * 0.08F, s * 0.08F, s * 0.84F, s * 0.84F)
            Using path As GraphicsPath = Gfx.RoundedRect(body, s * 0.16F)
                Using br As New LinearGradientBrush(body, Color.FromArgb(255, 228, 110),
                                                    Color.FromArgb(238, 172, 44),
                                                    LinearGradientMode.ForwardDiagonal)

                    g.FillPath(br, path)
                End Using
            End Using
            Using pen As New Pen(Color.FromArgb(160, 100, 62, 10), Math.Max(1.5F, s * 0.06F))
                pen.StartCap = LineCap.Round
                pen.EndCap = LineCap.Round
                g.DrawLine(pen, s * 0.26F, s * 0.36F, s * 0.74F, s * 0.36F)
                g.DrawLine(pen, s * 0.26F, s * 0.52F, s * 0.74F, s * 0.52F)
                g.DrawLine(pen, s * 0.26F, s * 0.68F, s * 0.54F, s * 0.68F)
            End Using
        End Using
        Return bmp
    End Function

    Friend Shared Function CreateIcon() As Icon
        Using bmp As Bitmap = CreateBitmap(64)
            Return Icon.FromHandle(bmp.GetHicon())
        End Using
    End Function

End Class
