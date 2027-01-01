Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization

Public Enum DockPosition
    Free = 0
    TopLeft
    Top
    TopRight
    Left
    Right
    BottomLeft
    Bottom
    BottomRight
End Enum

Public Enum WindowLayer
    Normal = 0
    TopMost
    Desktop
End Enum

Public Enum BlockKind
    Text = 0
    Image = 1
    ToDo = 2
End Enum

Friend NotInheritable Class AppPaths

    Private Sub New()
    End Sub

    Friend Shared ReadOnly Root As String = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DockedNotes")
    ' Data folder of the previous name of this app.
    Friend Shared ReadOnly LegacyRoot As String = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EdgeNotes")
    Friend Shared ReadOnly NotesFolder As String = Path.Combine(Root, "Notes")
    Friend Shared ReadOnly SettingsFile As String = Path.Combine(Root, "settings.json")
    Friend Shared ReadOnly IndexFile As String = Path.Combine(Root, "notes.json")
    Friend Shared ReadOnly LegacyNote As String = Path.Combine(Root, "note.txt")

    Friend Shared Function NotePath(fileName As String) As String
        Return Path.Combine(NotesFolder, fileName)
    End Function

    ''' <summary>
    ''' First run after the EdgeNotes -> DockedNotes rename: copy the old data folder
    ''' (the old one is left untouched as a backup).
    ''' </summary>
    Friend Shared Sub MigrateLegacyData()
        Try
            If Directory.Exists(Root) OrElse Not Directory.Exists(LegacyRoot) Then Return
            CopyDirectory(LegacyRoot, Root)
        Catch ex As Exception
            ' Migration is best effort; the app simply starts fresh.
        End Try
    End Sub

    Private Shared Sub CopyDirectory(source As String, target As String)
        Directory.CreateDirectory(target)
        For Each f As String In Directory.GetFiles(source)
            File.Copy(f, Path.Combine(target, Path.GetFileName(f)), True)
        Next
        For Each d As String In Directory.GetDirectories(source)
            CopyDirectory(d, Path.Combine(target, Path.GetFileName(d)))
        Next
    End Sub

End Class

Friend NotInheritable Class JsonStore

    Private Sub New()
    End Sub

    Private Shared ReadOnly Options As JsonSerializerOptions = CreateOptions()

    Private Shared Function CreateOptions() As JsonSerializerOptions
        Dim o As New JsonSerializerOptions()
        o.WriteIndented = True
        o.Converters.Add(New JsonStringEnumConverter())
        Return o
    End Function

    Friend Shared Function Read(Of T As Class)(fileName As String) As T
        Try
            If File.Exists(fileName) Then
                Return JsonSerializer.Deserialize(Of T)(File.ReadAllText(fileName), Options)
            End If
        Catch ex As Exception
            ' Corrupt or unreadable file: fall back to defaults.
        End Try
        Return Nothing
    End Function

    Friend Shared Sub Write(Of T)(fileName As String, value As T)
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(fileName))
            Dim tmp As String = fileName & ".tmp"
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options))
            File.Copy(tmp, fileName, True)
            File.Delete(tmp)
        Catch ex As Exception
            ' Saving settings must never crash the app.
        End Try
    End Sub

    Friend Shared Function FromJson(Of T As Class)(json As String) As T
        Return JsonSerializer.Deserialize(Of T)(json, Options)
    End Function

    Friend Shared Function ToJson(Of T)(value As T) As String
        Return JsonSerializer.Serialize(value, Options)
    End Function

End Class

Public Class AppSettings

    Public Property EdgeStripWidth As Integer = 10

    Public Property ThemeName As String = "Sunny"
    Public Property Opacity As Double = 1.0R
    Public Property Layer As WindowLayer = WindowLayer.Normal
    Public Property ShowInTaskbar As Boolean = True
    Public Property SnapToEdges As Boolean = True
    Public Property AutoHide As Boolean = False
    ''' <summary>Slide out/in only with the title-bar button (no hover behaviour).</summary>
    Public Property ManualSlide As Boolean = False

    ''' <summary>When True, only a click on the peek tab (not on the strip) slides a hidden note out.</summary>
    Public Property StripClickTabOnly As Boolean = False
    ''' <summary>When True, only hovering the peek tab (not the strip) slides an auto-hidden note out.</summary>
    Public Property StripHoverTabOnly As Boolean = False
    Public Property RoundedCorners As Boolean = True
    Public Property CloseToTray As Boolean = False
    Public Property RememberPosition As Boolean = True
    ''' <summary>"# ", "- ", **bold** and similar Markdown shortcuts while typing in text blocks.</summary>
    Public Property MarkdownShortcuts As Boolean = True
    ''' <summary>Language the next new code block starts with.</summary>
    Public Property LastCodeLanguage As String = ""
    Public Property DockPosition As DockPosition = DockPosition.Free
    Public Property HasBounds As Boolean = False
    Public Property X As Integer
    Public Property Y As Integer
    Public Property Width As Integer = 360
    Public Property Height As Integer = 600
    Public Property RestoreWidth As Integer = 360
    Public Property RestoreHeight As Integer = 600

    Friend Shared Function Load() As AppSettings
        Dim s As AppSettings = JsonStore.Read(Of AppSettings)(AppPaths.SettingsFile)
        Return If(s, New AppSettings())
    End Function

    Friend Sub Save()
        JsonStore.Write(AppPaths.SettingsFile, Me)
    End Sub
End Class

''' <summary>One piece of content inside a note: a text block (rich text, code or Markdown), a to-do list or an image.</summary>
Public Class BlockMeta
    Public Property Id As String = Guid.NewGuid().ToString("N").Substring(0, 8)
    Public Property Kind As BlockKind = BlockKind.Text
    ''' <summary>File inside the notes folder that holds the block's content.</summary>
    Public Property FileName As String = ""
    ''' <summary>
    ''' Blocks that are next to each other in the list and share a non-empty RowId are shown
    ''' side by side (2-3 per row). "" = a plain full-width row. BlockList keeps this consistent.
    ''' </summary>
    Public Property RowId As String = ""
    ''' <summary>Relative column width inside a shared row (1.0 = equal share).</summary>
    Public Property WidthWeight As Single = 1.0F
    ''' <summary>Short caption of an image block (empty = none).</summary>
    Public Property Label As String = ""
    ''' <summary>
    ''' Text blocks only: "" = rich text (.rtf), "code" or "markdown" (UTF-8 text files).
    ''' Kept apart from Kind so older versions still read the list of notes.
    ''' </summary>
    Public Property Format As String = ""
    ''' <summary>Code blocks: language for syntax colours ("" = plain text).</summary>
    Public Property Language As String = ""
End Class

Public Class NoteMeta
    Public Property Id As String = Guid.NewGuid().ToString("N")
    Public Property Title As String = "Note"
    Public Property ColorIndex As Integer
    Public Property Collapsed As Boolean
    Public Property Created As DateTime = DateTime.Now
    Public Property Modified As DateTime = DateTime.Now
    ''' <summary>First line of the note's text. Lets a collapsed note show its preview without loading its editors.</summary>
    Public Property Preview As String = ""
    ''' <summary>Starred note: shown with a star in its header and can be arranged / filtered by it.</summary>
    Public Property Priority As Boolean = False
    ''' <summary>Name of the group the note belongs to (empty = no group).</summary>

    ''' <summary>Pinned across all dates: shown regardless of the active calendar date filter.</summary>
    Public Property Persistent As Boolean = False
    Public Property GroupName As String = ""

    ' ---- per-note customisation ----
    ''' <summary>Ordered content blocks. Empty = old single-text note (migrated on load).</summary>
    Public Property Blocks As List(Of BlockMeta) = New List(Of BlockMeta)()
    ''' <summary>0 = default white, otherwise an ARGB value.</summary>
    Public Property BackColorArgb As Integer = 0
    ''' <summary>Text size in points (10 = normal).</summary>
    Public Property TextSize As Single = 10.0F
    Public Property ShowDate As Boolean = True
    Public Property Locked As Boolean = False
End Class

Public Class NoteIndex
    Public Property Notes As List(Of NoteMeta) = New List(Of NoteMeta)()

    ' The index holds every note's title and first line, so it is protected like the notes.
    Friend Shared Function Load() As NoteIndex
        Dim i As NoteIndex = Nothing
        Try
            If File.Exists(AppPaths.IndexFile) Then
                i = JsonStore.FromJson(Of NoteIndex)(NoteCrypto.ReadAllText(AppPaths.IndexFile))
            End If
        Catch ex As Exception
            ' Corrupt or unreadable file: start from an empty list. A file that couldn't be
            ' decrypted is never saved over (NoteCrypto refuses).
        End Try
        If i Is Nothing OrElse i.Notes Is Nothing Then i = New NoteIndex()
        Return i
    End Function

    Friend Sub Save()
        Try
            NoteCrypto.WriteAllText(AppPaths.IndexFile, JsonStore.ToJson(Me))
        Catch ex As Exception
            ' Saving must never crash the app; the next change tries again.
        End Try
    End Sub

End Class
