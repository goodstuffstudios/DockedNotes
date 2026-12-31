Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Windows.Forms

''' <summary>How note files are protected on disk.</summary>
Public Enum NoteProtection
    Off = 0
    WindowsAccount = 1
    Password = 2
End Enum

''' <summary>
''' Contents of protection.json. It never holds the password or a usable key: in password mode it
''' holds the notes key encrypted ("wrapped") with a key made from the password, plus the salt.
''' </summary>
Public Class ProtectionInfo
    Public Property Mode As NoteProtection = NoteProtection.Off
    Public Property Salt As String = ""
    Public Property Iterations As Integer
    Public Property KeyNonce As String = ""
    Public Property KeyTag As String = ""
    Public Property WrappedKey As String = ""
End Class

''' <summary>A protected file that could not be decrypted (other Windows account, other password, damage).</summary>
Friend Class NoteUnreadableException
    Inherits IOException

    Public Sub New(path As String, inner As Exception)
        MyBase.New("This file couldn't be decrypted: " & IO.Path.GetFileName(path), inner)
    End Sub
End Class

''' <summary>
''' Optional encryption of everything in the notes folder plus notes.json.
''' Every protected file starts with a 10-byte header, so plain and protected files can sit side by side:
''' reads work whatever the current mode is, and an interrupted conversion simply carries on at the next start.
''' Windows account mode uses DPAPI (CurrentUser). Password mode uses AES-GCM with a random 256-bit notes key,
''' which is wrapped with a key derived from the password by PBKDF2-SHA256.
''' The password itself is never stored or logged.
''' </summary>
Friend NotInheritable Class NoteCrypto

    Private Sub New()
    End Sub

    Friend Shared ReadOnly ProtectionFile As String = Path.Combine(AppPaths.Root, "protection.json")
    Private Shared ReadOnly ProtectionBackup As String = ProtectionFile & ".bak"
    ''' <summary>Plain copies made for dragging a protected image out. Emptied at start and exit.</summary>
    Friend Shared ReadOnly ExportFolder As String = Path.Combine(Path.GetTempPath(), "DockedNotes-export")
    Private Const TempSuffix As String = ".dn-tmp"

    ' Header: 8 magic bytes, format version, kind (1 = Windows account, 2 = password).
    Private Shared ReadOnly Magic As Byte() = {&H89, &H44, &H4E, &H45, &H4E, &H43, &HD, &HA}
    Private Const HeaderLength As Integer = 10
    Private Const FormatVersion As Byte = 1
    Private Const KindWindows As Byte = 1
    Private Const KindPassword As Byte = 2
    Private Const NonceSize As Integer = 12
    Private Const TagSize As Integer = 16
    Private Const KeySize As Integer = 32
    Private Const SaltSize As Integer = 16
    Private Const KdfIterations As Integer = 600000
    Private Shared ReadOnly WindowsEntropy As Byte() = Encoding.UTF8.GetBytes("DockedNotes notes v1")
    Private Shared ReadOnly KeyWrapData As Byte() = Encoding.UTF8.GetBytes("DockedNotes key v1")
    Private Shared ReadOnly NoBom As New UTF8Encoding(False)
    Private Shared ReadOnly JsonOptions As JsonSerializerOptions = CreateJsonOptions()

    Private Shared _mode As NoteProtection = NoteProtection.Off
    Private Shared _key As Byte()           ' notes key while password mode is unlocked (memory only)
    ''' <summary>Files that failed to decrypt. They are never saved over.</summary>
    Private Shared ReadOnly _blocked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Friend Shared ReadOnly Property Mode As NoteProtection
        Get
            Return _mode
        End Get
    End Property

    Private Shared Function CreateJsonOptions() As JsonSerializerOptions
        Dim o As New JsonSerializerOptions() With {.WriteIndented = True}
        o.Converters.Add(New JsonStringEnumConverter())
        Return o
    End Function

    ' =========================================================
    ' Reading and writing note files
    ' =========================================================

    ''' <summary>Reads a note file and decrypts it if it is protected. Plain files come back as they are.</summary>
    Friend Shared Function ReadAllBytes(path As String) As Byte()
        Dim raw As Byte() = File.ReadAllBytes(path)
        Try
            Return Decode(raw, _key)
        Catch ex As CryptographicException
            SyncLock _blocked
                _blocked.Add(IO.Path.GetFullPath(path))
            End SyncLock
            Throw New NoteUnreadableException(path, ex)
        End Try
    End Function

    ''' <summary>Same as File.ReadAllText (UTF-8, BOM detected), through ReadAllBytes.</summary>
    Friend Shared Function ReadAllText(path As String) As String
        Using reader As New StreamReader(New MemoryStream(ReadAllBytes(path)), Encoding.UTF8, True)
            Return reader.ReadToEnd()
        End Using
    End Function

    ''' <summary>Same as File.ReadAllLines, through ReadAllBytes.</summary>
    Friend Shared Function ReadAllLines(path As String) As String()
        Dim lines As New List(Of String)()
        Using reader As New StringReader(ReadAllText(path))
            Dim line As String = reader.ReadLine()
            Do While line IsNot Nothing
                lines.Add(line)
                line = reader.ReadLine()
            Loop
        End Using
        Return lines.ToArray()
    End Function

    ''' <summary>
    ''' Writes a note file in the current mode, through a temp file that replaces the old one in a single
    ''' step, so a crash can't leave half a file. Failures come out as IOException, which the callers
    ''' already handle by keeping the change in memory and retrying.
    ''' </summary>
    Friend Shared Sub WriteAllBytes(path As String, data As Byte())
        SyncLock _blocked
            If _blocked.Contains(IO.Path.GetFullPath(path)) Then
                Throw New IOException("This file couldn't be decrypted, so it isn't saved over.")
            End If
        End SyncLock
        Dim stored As Byte()
        Try
            stored = Encode(data, _mode, _key)
        Catch ex As CryptographicException
            Throw New IOException("The note couldn't be encrypted.", ex)
        End Try
        WriteFileSafely(path, stored)
    End Sub

    ''' <summary>Same as File.WriteAllText (UTF-8 without BOM).</summary>
    Friend Shared Sub WriteAllText(path As String, text As String)
        WriteAllBytes(path, NoBom.GetBytes(text))
    End Sub

    ''' <summary>Same as File.WriteAllLines (UTF-8 without BOM, CRLF after every line).</summary>
    Friend Shared Sub WriteAllLines(path As String, lines As IEnumerable(Of String))
        Dim sb As New StringBuilder()
        For Each line As String In lines
            sb.Append(line).Append(Environment.NewLine)
        Next
        WriteAllText(path, sb.ToString())
    End Sub

    ''' <summary>
    ''' Path to offer when an image is dragged out of DockedNotes. Plain files are offered as they are;
    ''' a protected file gets a plain copy in the temp export folder, which is emptied when the app closes
    ''' and when it next starts. Returns Nothing when there is nothing to offer.
    ''' </summary>
    Friend Shared Function ExportCopy(path As String) As String
        Try
            If String.IsNullOrEmpty(path) OrElse Not File.Exists(path) Then Return Nothing
            If HeaderKindOf(path) = 0 Then Return path
            Directory.CreateDirectory(ExportFolder)
            Dim dest As String = IO.Path.Combine(ExportFolder, IO.Path.GetFileName(path))
            File.WriteAllBytes(dest, ReadAllBytes(path))
            Return dest
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Friend Shared Sub CleanExportCopies()
        Try
            If Directory.Exists(ExportFolder) Then Directory.Delete(ExportFolder, True)
        Catch ex As Exception
            ' A copy still open in another app stays until next time.
        End Try
    End Sub

    ' =========================================================
    ' Startup
    ' =========================================================

    ''' <summary>
    ''' Runs before any note is loaded. Asks for the password in password mode and checks that the notes
    ''' can be opened. Returns False when DockedNotes should quit without touching anything.
    ''' </summary>
    Friend Shared Function Startup(theme As AppTheme) As Boolean
        CleanExportCopies()
        CleanTempFiles()
        SyncLock _blocked
            _blocked.Clear()
        End SyncLock

        Dim damaged As Boolean
        Dim info As ProtectionInfo = ReadInfo(damaged)
        If damaged Then
            ShowStop("DockedNotes can't read its protection settings (protection.json in the data folder), " &
                     "so it won't open your notes. Restore that file from a backup of the data folder." & vbLf & vbLf &
                     "Nothing has been changed.")
            Return False
        End If

        If info IsNot Nothing AndAlso info.Mode = NoteProtection.Password Then
            Dim unlocked As Boolean = PasswordForm.Ask(Nothing, theme,
                "Your notes are locked." & vbLf & "Enter your password to open them.",
                {"Password"}, "Unlock", "Quit",
                Function(values)
                    Dim k As Byte() = UnwrapKey(info, values(0))
                    If k Is Nothing Then Return "That password isn't right."
                    _key = k
                    Return Nothing
                End Function)
            If Not unlocked Then Return False
        End If
        _mode = If(info Is Nothing, NoteProtection.Off, info.Mode)

        ' The index lists every note. If it can't be decrypted, stop before anything saves over it.
        If File.Exists(AppPaths.IndexFile) AndAlso Not CanRead(AppPaths.IndexFile) Then
            If HeaderKindOf(AppPaths.IndexFile) = KindWindows Then
                ShowStop("Your notes were protected with a Windows account, and they can't be opened while " &
                         "you're signed in to this one. Sign in to the account that protected them, or restore " &
                         "a backup that wasn't protected." & vbLf & vbLf & "Nothing has been changed.")
            Else
                ShowStop("DockedNotes can't open your notes index (notes.json). It may be damaged, or it was " &
                         "locked with a password and protection.json is missing." & vbLf & vbLf &
                         "Nothing has been changed.")
            End If
            Return False
        End If

        ' Finish a conversion that was interrupted (a crash or power cut while switching).
        ConvertFiles(_mode, _key, _key, Nothing)
        Return True
    End Function

    Private Shared Sub ShowStop(message As String)
        MessageBox.Show(message, "DockedNotes", MessageBoxButtons.OK, MessageBoxIcon.Warning)
    End Sub

    Private Shared Function CanRead(path As String) As Boolean
        Try
            ReadAllBytes(path)
            Return True
        Catch ex As NoteUnreadableException
            Return False
        Catch ex As Exception
            Return True         ' locked or missing: not a decryption problem
        End Try
    End Function

    ' =========================================================
    ' Switching modes
    ' =========================================================

    ''' <summary>Makes a new random notes key and the protection.json contents that lock it with the password.</summary>
    Friend Shared Function CreatePasswordInfo(password As String, ByRef key As Byte()) As ProtectionInfo
        key = RandomNumberGenerator.GetBytes(KeySize)
        Return WrapKey(key, password)
    End Function

    ''' <summary>True when the password opens the stored notes key.</summary>
    Friend Shared Function CheckPassword(password As String) As Boolean
        Dim damaged As Boolean
        Dim info As ProtectionInfo = ReadInfo(damaged)
        If info Is Nothing OrElse info.Mode <> NoteProtection.Password Then Return False
        Dim k As Byte() = UnwrapKey(info, password)
        If k Is Nothing Then Return False
        Array.Clear(k, 0, k.Length)
        Return True
    End Function

    ''' <summary>Re-locks the same notes key with a new password. No note file is rewritten.</summary>
    ''' <returns>Nothing on success, otherwise a message to show.</returns>
    Friend Shared Function ChangePassword(current As String, newPassword As String) As String
        Dim damaged As Boolean
        Dim info As ProtectionInfo = ReadInfo(damaged)
        If info Is Nothing OrElse info.Mode <> NoteProtection.Password Then Return "Notes aren't locked with a password."
        Dim k As Byte() = UnwrapKey(info, current)
        If k Is Nothing Then Return "The current password isn't right."
        Try
            WriteInfo(WrapKey(k, newPassword))
            Return Nothing
        Catch ex As Exception
            Return "The new password couldn't be saved, so the old one still works." & vbLf & ex.Message
        Finally
            Array.Clear(k, 0, k.Length)
        End Try
    End Function

    ''' <summary>Protected files that can't be decrypted right now (they can't be converted).</summary>
    Friend Shared Function FindUnreadable() As List(Of String)
        Dim bad As New List(Of String)()
        For Each f As String In ProtectedFiles()
            Try
                If HeaderKindOf(f) = 0 Then Continue For
                Decode(File.ReadAllBytes(f), _key)
            Catch ex As CryptographicException
                bad.Add(f)
            Catch ex As Exception
                ' Locked right now: the conversion reports it if it still is.
            End Try
        Next
        Return bad
    End Function

    ''' <summary>
    ''' Converts every note file to the target mode. The caller has saved all notes first.
    ''' Coming from password mode, protection.json is only changed after every file converted; if any
    ''' file fails, the files are put back and nothing changes. Otherwise protection.json is written first,
    ''' and files that fail stay in their old (still readable) form and are converted at the next start.
    ''' </summary>
    ''' <param name="skip">Files already known to be unreadable; they are left as they are.</param>
    ''' <param name="message">Set when there is something to tell the user.</param>
    ''' <returns>True when the mode changed.</returns>
    Friend Shared Function Switch(target As NoteProtection, info As ProtectionInfo, newKey As Byte(),
                                  skip As List(Of String), ByRef message As String) As Boolean
        message = Nothing
        Dim skipSet As New HashSet(Of String)(If(skip, New List(Of String)()), StringComparer.OrdinalIgnoreCase)
        Dim oldKey As Byte() = _key

        If _mode <> NoteProtection.Password Then
            Try
                WriteInfo(info)
            Catch ex As Exception
                message = "The protection setting couldn't be saved, so nothing was changed." & vbLf & ex.Message
                Return False
            End Try
            _mode = target
            _key = newKey
            Dim failed As Integer = ConvertFiles(target, newKey, oldKey, skipSet)
            If failed > 0 Then
                message = failed.ToString() & " file(s) couldn't be converted yet (in use, perhaps). They were left " &
                          "as they were and still open normally. DockedNotes tries again the next time it starts."
            End If
            Return True
        End If

        ' Leaving password mode: convert first, keep the old key until every file is done.
        Dim failedOut As Integer = ConvertFiles(target, newKey, oldKey, skipSet)
        Dim saveError As String = Nothing
        If failedOut = 0 Then
            Try
                WriteInfo(info)
            Catch ex As Exception
                saveError = ex.Message
            End Try
        End If
        If failedOut > 0 OrElse saveError IsNot Nothing Then
            ConvertFiles(NoteProtection.Password, oldKey, oldKey, skipSet)      ' put everything back
            message = If(saveError IsNot Nothing,
                         "The protection setting couldn't be saved, so nothing was changed." & vbLf & saveError,
                         failedOut.ToString() & " file(s) couldn't be converted (in use, perhaps), so nothing was " &
                         "changed. Your notes are still locked with your password.")
            Return False
        End If
        _mode = target
        _key = newKey
        If oldKey IsNot Nothing Then Array.Clear(oldKey, 0, oldKey.Length)
        Return True
    End Function

    ''' <summary>Reset DockedNotes: protection off, protection.json removed.</summary>
    Friend Shared Sub Reset()
        For Each f As String In New String() {ProtectionFile, ProtectionBackup}
            Try
                If File.Exists(f) Then File.Delete(f)
            Catch ex As Exception
            End Try
        Next
        If _key IsNot Nothing Then Array.Clear(_key, 0, _key.Length)
        _key = Nothing
        _mode = NoteProtection.Off
        SyncLock _blocked
            _blocked.Clear()
        End SyncLock
        CleanExportCopies()
    End Sub

    ''' <returns>How many files could not be converted.</returns>
    Private Shared Function ConvertFiles(target As NoteProtection, targetKey As Byte(), readKey As Byte(),
                                         skip As HashSet(Of String)) As Integer
        Dim failed As Integer = 0
        For Each f As String In ProtectedFiles()
            If skip IsNot Nothing AndAlso skip.Contains(f) Then Continue For
            Try
                If HeaderKindOf(f) = CInt(target) Then Continue For
                SyncLock _blocked
                    If _blocked.Contains(IO.Path.GetFullPath(f)) Then Throw New IOException("Unreadable file.")
                End SyncLock
                Dim plain As Byte() = Decode(File.ReadAllBytes(f), readKey)
                Dim stored As Byte() = Encode(plain, target, targetKey)
                ' Check the new form opens to exactly the same bytes before replacing the old file.
                If Not BytesEqual(Decode(stored, targetKey), plain) Then Throw New CryptographicException("Check failed.")
                WriteFileSafely(f, stored)
            Catch ex As Exception
                failed += 1
            End Try
        Next
        Return failed
    End Function

    ''' <summary>Everything that holds note content: the notes folder, notes.json and the very old note.txt.</summary>
    Private Shared Function ProtectedFiles() As List(Of String)
        Dim list As New List(Of String)()
        Try
            If Directory.Exists(AppPaths.NotesFolder) Then
                For Each f As String In Directory.GetFiles(AppPaths.NotesFolder)
                    If Not f.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase) Then list.Add(f)
                Next
            End If
        Catch ex As Exception
        End Try
        For Each f As String In New String() {AppPaths.IndexFile, AppPaths.LegacyNote}
            If File.Exists(f) Then list.Add(f)
        Next
        Return list
    End Function

    ''' <summary>Leftover temp files from a write that was cut short. The original is always intact.</summary>
    Private Shared Sub CleanTempFiles()
        For Each folder As String In New String() {AppPaths.NotesFolder, AppPaths.Root}
            Try
                If Not Directory.Exists(folder) Then Continue For
                For Each f As String In Directory.GetFiles(folder, "*" & TempSuffix)
                    Try
                        File.Delete(f)
                    Catch ex As Exception
                    End Try
                Next
            Catch ex As Exception
            End Try
        Next
    End Sub

    ' =========================================================
    ' File format
    ' =========================================================

    Private Shared Function Header(kind As Byte) As Byte()
        Dim h(HeaderLength - 1) As Byte
        Buffer.BlockCopy(Magic, 0, h, 0, Magic.Length)
        h(8) = FormatVersion
        h(9) = kind
        Return h
    End Function

    ''' <summary>0 = plain, 1 = Windows account, 2 = password, -1 = protected in an unknown format.</summary>
    Private Shared Function HeaderKind(data As Byte(), count As Integer) As Integer
        If data Is Nothing OrElse count < Magic.Length Then Return 0
        For i As Integer = 0 To Magic.Length - 1
            If data(i) <> Magic(i) Then Return 0
        Next
        If count < HeaderLength OrElse data(8) <> FormatVersion Then Return -1
        If data(9) = KindWindows OrElse data(9) = KindPassword Then Return data(9)
        Return -1
    End Function

    Private Shared Function HeaderKindOf(path As String) As Integer
        Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
            Dim buf(HeaderLength - 1) As Byte
            Dim n As Integer = 0
            Do While n < buf.Length
                Dim r As Integer = fs.Read(buf, n, buf.Length - n)
                If r = 0 Then Exit Do
                n += r
            Loop
            Return HeaderKind(buf, n)
        End Using
    End Function

    Private Shared Function Decode(data As Byte(), key As Byte()) As Byte()
        Select Case HeaderKind(data, If(data Is Nothing, 0, data.Length))
            Case 0
                Return data
            Case KindWindows
                Return ProtectedData.Unprotect(Slice(data, HeaderLength, data.Length - HeaderLength),
                                               WindowsEntropy, DataProtectionScope.CurrentUser)
            Case KindPassword
                If key Is Nothing Then Throw New CryptographicException("The notes are locked.")
                If data.Length < HeaderLength + NonceSize + TagSize Then Throw New CryptographicException("File too short.")
                Dim nonce As Byte() = Slice(data, HeaderLength, NonceSize)
                Dim tag As Byte() = Slice(data, HeaderLength + NonceSize, TagSize)
                Dim cipher As Byte() = Slice(data, HeaderLength + NonceSize + TagSize,
                                             data.Length - HeaderLength - NonceSize - TagSize)
                Dim plain(cipher.Length - 1) As Byte
                Using aes As New AesGcm(key, TagSize)
                    aes.Decrypt(nonce, cipher, tag, plain, Header(KindPassword))
                End Using
                Return plain
            Case Else
                Throw New CryptographicException("Unknown protected format.")
        End Select
    End Function

    Private Shared Function Encode(plain As Byte(), target As NoteProtection, key As Byte()) As Byte()
        Select Case target
            Case NoteProtection.WindowsAccount
                Return Join(Header(KindWindows),
                            ProtectedData.Protect(plain, WindowsEntropy, DataProtectionScope.CurrentUser))
            Case NoteProtection.Password
                If key Is Nothing Then Throw New CryptographicException("The notes are locked.")
                Dim h As Byte() = Header(KindPassword)
                Dim nonce As Byte() = RandomNumberGenerator.GetBytes(NonceSize)
                Dim tag(TagSize - 1) As Byte
                Dim cipher(plain.Length - 1) As Byte
                Using aes As New AesGcm(key, TagSize)
                    aes.Encrypt(nonce, plain, cipher, tag, h)
                End Using
                Return Join(h, nonce, tag, cipher)
            Case Else
                Return plain
        End Select
    End Function

    ' =========================================================
    ' Password key
    ' =========================================================

    Private Shared Function DeriveKek(password As String, salt As Byte(), iterations As Integer) As Byte()
        Dim pw As Byte() = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormC))
        Try
            Using kdf As New Rfc2898DeriveBytes(pw, salt, iterations, HashAlgorithmName.SHA256)
                Return kdf.GetBytes(KeySize)
            End Using
        Finally
            Array.Clear(pw, 0, pw.Length)
        End Try
    End Function

    Private Shared Function WrapKey(key As Byte(), password As String) As ProtectionInfo
        Dim salt As Byte() = RandomNumberGenerator.GetBytes(SaltSize)
        Dim kek As Byte() = DeriveKek(password, salt, KdfIterations)
        Try
            Dim nonce As Byte() = RandomNumberGenerator.GetBytes(NonceSize)
            Dim tag(TagSize - 1) As Byte
            Dim wrapped(key.Length - 1) As Byte
            Using aes As New AesGcm(kek, TagSize)
                aes.Encrypt(nonce, key, wrapped, tag, KeyWrapData)
            End Using
            Return New ProtectionInfo() With {
                .Mode = NoteProtection.Password, .Salt = Convert.ToBase64String(salt), .Iterations = KdfIterations,
                .KeyNonce = Convert.ToBase64String(nonce), .KeyTag = Convert.ToBase64String(tag),
                .WrappedKey = Convert.ToBase64String(wrapped)}
        Finally
            Array.Clear(kek, 0, kek.Length)
        End Try
    End Function

    ''' <returns>The notes key, or Nothing when the password is wrong.</returns>
    Private Shared Function UnwrapKey(info As ProtectionInfo, password As String) As Byte()
        Dim kek As Byte() = Nothing
        Try
            kek = DeriveKek(password, Convert.FromBase64String(info.Salt), info.Iterations)
            Dim wrapped As Byte() = Convert.FromBase64String(info.WrappedKey)
            Dim key(wrapped.Length - 1) As Byte
            Using aes As New AesGcm(kek, TagSize)
                aes.Decrypt(Convert.FromBase64String(info.KeyNonce), wrapped,
                            Convert.FromBase64String(info.KeyTag), key, KeyWrapData)
            End Using
            Return key
        Catch ex As CryptographicException
            Return Nothing          ' wrong password (the tag doesn't match)
        Finally
            If kek IsNot Nothing Then Array.Clear(kek, 0, kek.Length)
        End Try
    End Function

    ' =========================================================
    ' protection.json (plus an identical .bak, both written in one step each)
    ' =========================================================

    ''' <returns>Nothing when there is no file (protection off). damaged = a file exists but can't be read.</returns>
    Private Shared Function ReadInfo(ByRef damaged As Boolean) As ProtectionInfo
        damaged = False
        Dim found As Boolean = False
        For Each f As String In New String() {ProtectionFile, ProtectionBackup}
            If Not File.Exists(f) Then Continue For
            found = True
            Try
                Dim info As ProtectionInfo = JsonSerializer.Deserialize(Of ProtectionInfo)(File.ReadAllText(f), JsonOptions)
                If IsValid(info) Then Return info
            Catch ex As Exception
                ' Try the backup.
            End Try
        Next
        damaged = found
        Return Nothing
    End Function

    Private Shared Function IsValid(info As ProtectionInfo) As Boolean
        If info Is Nothing Then Return False
        Select Case info.Mode
            Case NoteProtection.Off, NoteProtection.WindowsAccount
                Return True
            Case NoteProtection.Password
                Try
                    Return info.Iterations > 0 AndAlso
                           Convert.FromBase64String(info.Salt).Length >= 8 AndAlso
                           Convert.FromBase64String(info.KeyNonce).Length = NonceSize AndAlso
                           Convert.FromBase64String(info.KeyTag).Length = TagSize AndAlso
                           Convert.FromBase64String(info.WrappedKey).Length = KeySize
                Catch ex As FormatException
                    Return False
                End Try
            Case Else
                Return False
        End Select
    End Function

    Private Shared Sub WriteInfo(info As ProtectionInfo)
        Dim bytes As Byte() = NoBom.GetBytes(JsonSerializer.Serialize(info, JsonOptions))
        WriteFileSafely(ProtectionFile, bytes)
        WriteFileSafely(ProtectionBackup, bytes)
    End Sub

    ' =========================================================
    ' Helpers
    ' =========================================================

    ''' <summary>Writes to a temp file, flushes it to disk, then swaps it in over the old file.</summary>
    Private Shared Sub WriteFileSafely(path As String, data As Byte())
        Directory.CreateDirectory(IO.Path.GetDirectoryName(path))
        Dim tmp As String = path & TempSuffix
        Using fs As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None)
            fs.Write(data, 0, data.Length)
            fs.Flush(True)
        End Using
        File.Move(tmp, path, True)
    End Sub

    Private Shared Function Slice(data As Byte(), start As Integer, count As Integer) As Byte()
        Dim r(count - 1) As Byte
        Buffer.BlockCopy(data, start, r, 0, count)
        Return r
    End Function

    Private Shared Function Join(ParamArray parts As Byte()()) As Byte()
        Dim total As Integer = 0
        For Each p As Byte() In parts
            total += p.Length
        Next
        Dim r(total - 1) As Byte
        Dim at As Integer = 0
        For Each p As Byte() In parts
            Buffer.BlockCopy(p, 0, r, at, p.Length)
            at += p.Length
        Next
        Return r
    End Function

    Private Shared Function BytesEqual(a As Byte(), b As Byte()) As Boolean
        If a.Length <> b.Length Then Return False
        For i As Integer = 0 To a.Length - 1
            If a(i) <> b(i) Then Return False
        Next
        Return True
    End Function

End Class
