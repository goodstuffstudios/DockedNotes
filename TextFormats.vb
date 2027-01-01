Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

' =============================================================
' Text formats for text blocks: rich text (the original .rtf blocks), code and Markdown.
'
' A code or Markdown block is still BlockKind.Text in notes.json, with BlockMeta.Format set.
' Older versions of DockedNotes ignore the new field and show these blocks as plain text
' instead of failing to read the list of notes.
' =============================================================

Friend NotInheritable Class BlockFormats

    Private Sub New()
    End Sub

    Friend Const Rich As String = ""
    Friend Const Code As String = "code"
    Friend Const Markdown As String = "markdown"

    Friend Shared Function Normalize(format As String) As String
        If String.Equals(format, Code, StringComparison.OrdinalIgnoreCase) Then Return Code
        If String.Equals(format, Markdown, StringComparison.OrdinalIgnoreCase) Then Return Markdown
        Return Rich
    End Function

    Friend Shared Function IsPlain(format As String) As Boolean
        Dim f As String = Normalize(format)
        Return f = Code OrElse f = Markdown
    End Function

    Friend Shared Function Extension(format As String) As String
        Select Case Normalize(format)
            Case Code : Return ".txt"
            Case Markdown : Return ".md"
            Case Else : Return ".rtf"
        End Select
    End Function

    Friend Shared Function DisplayName(format As String) As String
        Select Case Normalize(format)
            Case Code : Return "code block"
            Case Markdown : Return "Markdown block"
            Case Else : Return "text block"
        End Select
    End Function

    ''' <summary>
    ''' The text of a code or Markdown block file. Handles a byte order mark, and a file that an
    ''' older version saved as rich text (it shows these blocks as plain text and saves RTF).
    ''' </summary>
    Friend Shared Function DecodeText(data As Byte()) As String
        If data Is Nothing OrElse data.Length = 0 Then Return ""
        Dim s As String
        Using reader As New IO.StreamReader(New IO.MemoryStream(data), New UTF8Encoding(False), True)
            s = reader.ReadToEnd()
        End Using
        If s.StartsWith("{\rtf", StringComparison.Ordinal) Then s = RtfToPlain(s)
        Return NormalizeNewlines(s.Replace(ChrW(0), ""))
    End Function

    <Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)>
    Private Shared Function RtfToPlain(rtf As String) As String
        Try
            Using r As New RichTextBox()
                r.Rtf = rtf
                Return r.Text
            End Using
        Catch ex As Exception
            Return rtf                  ' not valid RTF after all: keep the characters as they are
        End Try
    End Function

    ''' <summary>UTF-8 without a byte order mark, with Windows line endings, so Notepad shows it well.</summary>
    Friend Shared Function EncodeText(text As String) As Byte()
        Dim t As String = NormalizeNewlines(If(text, "")).Replace(vbLf, vbCrLf)
        Return New UTF8Encoding(False).GetBytes(t)
    End Function

    Friend Shared Function NormalizeNewlines(s As String) As String
        Return s.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf)
    End Function

End Class

' =============================================================
' Languages for code blocks.
' =============================================================

Friend Enum EscapeStyle
    Backslash
    Doubled
End Enum

Friend NotInheritable Class LanguageDef
    Public Id As String = ""
    Public Name As String = ""
    Public Extensions As String() = {}
    Public LineComments As String() = {}
    Public BlockComments As String()() = {}
    Public Quotes As String = ""
    Public Escape As EscapeStyle = EscapeStyle.Backslash
    Public MultiLineQuotes As String = ""          ' quote characters whose strings may span lines (` in JS)
    Public TripleQuotes As Boolean                  ' Python """ and '''
    Public VerbatimAt As Boolean                    ' C# @"..."
    Public IgnoreCase As Boolean
    Public HashPreprocessor As Boolean              ' C, C++, C#: #include, #region
    Public VariablePrefix As Char = ChrW(0)        ' $ in PowerShell and shell scripts
    Public Annotations As Boolean                   ' @Override, @decorator
    Public CapsAreTypes As Boolean                  ' PascalCase names coloured as types
    Public Special As String = ""                   ' "markup", "json", "css", "yaml", "md"
    Public Keywords As New HashSet(Of String)(StringComparer.Ordinal)
    Public Types As New HashSet(Of String)(StringComparer.Ordinal)
End Class

Friend NotInheritable Class CodeLanguages

    Private Sub New()
    End Sub

    ''' <summary>Language the next new code block starts with (the last one picked).</summary>
    Friend Shared Property LastUsed As String = ""

    Private Shared _all As List(Of LanguageDef)
    Private Shared _markdownSource As LanguageDef

    ''' <summary>Every language, plain text first, in the order the picker shows them.</summary>
    Friend Shared ReadOnly Property All As List(Of LanguageDef)
        Get
            If _all Is Nothing Then _all = Build()
            Return _all
        End Get
    End Property

    Friend Shared Function Find(id As String) As LanguageDef
        If String.IsNullOrEmpty(id) Then Return All(0)
        If id = "md" Then
            If _markdownSource Is Nothing Then _markdownSource = New LanguageDef() With {.Id = "md", .Name = "Markdown", .Special = "md"}
            Return _markdownSource
        End If
        For Each l As LanguageDef In All
            If String.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase) Then Return l
        Next
        ' Names people write after ``` in Markdown.
        Select Case id.ToLowerInvariant()
            Case "cs", "c#" : Return Find("csharp")
            Case "vbnet", "vb.net", "visualbasic" : Return Find("vb")
            Case "py", "python3" : Return Find("python")
            Case "js", "jsx", "node" : Return Find("javascript")
            Case "ts", "tsx" : Return Find("typescript")
            Case "sh", "shell", "zsh" : Return Find("bash")
            Case "ps", "ps1", "pwsh" : Return Find("powershell")
            Case "c++", "cc", "hpp", "h" : Return Find("cpp")
            Case "htm", "xhtml", "svg" : Return Find("html")
            Case "yml" : Return Find("yaml")
            Case "rs" : Return Find("rust")
            Case "golang" : Return Find("go")
            Case "jsonc", "json5" : Return Find("json")
            Case "mysql", "postgres", "postgresql", "tsql", "sqlite" : Return Find("sql")
            Case "md", "markdown" : Return Find("md")
        End Select
        Return All(0)
    End Function

    ''' <summary>Language for a file name (dropped files), or Nothing if it isn't code.</summary>
    Friend Shared Function ForExtension(ext As String) As LanguageDef
        If String.IsNullOrEmpty(ext) Then Return Nothing
        For Each l As LanguageDef In All
            For Each e As String In l.Extensions
                If String.Equals(e, ext, StringComparison.OrdinalIgnoreCase) Then Return l
            Next
        Next
        Return Nothing
    End Function

    Private Shared Function Words(s As String, Optional ignoreCase As Boolean = False) As HashSet(Of String)
        Dim h As New HashSet(Of String)(If(ignoreCase, StringComparer.OrdinalIgnoreCase, StringComparer.Ordinal))
        For Each w As String In s.Split({" "c, ControlChars.Lf, ControlChars.Cr}, StringSplitOptions.RemoveEmptyEntries)
            h.Add(w)
        Next
        Return h
    End Function

    Private Shared Function Build() As List(Of LanguageDef)
        Dim slash As String() = {"//"}
        Dim cBlock As String()() = {New String() {"/*", "*/"}}
        Dim list As New List(Of LanguageDef)()

        list.Add(New LanguageDef() With {.Id = "", .Name = "Plain text"})

        list.Add(New LanguageDef() With {
            .Id = "bash", .Name = "Bash", .Extensions = {".sh", ".bash"}, .LineComments = {"#"},
            .Quotes = """'", .VariablePrefix = "$"c,
            .Keywords = Words("if then else elif fi for while until do done case esac in function select return break continue local export readonly declare unset shift exit time"),
            .Types = Words("echo printf cd ls cat grep sed awk test read source eval exec set trap true false sudo mkdir rm cp mv chmod chown find xargs curl wget git")})

        list.Add(New LanguageDef() With {
            .Id = "c", .Name = "C", .Extensions = {".c"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'", .HashPreprocessor = True,
            .Keywords = Words("auto break case const continue default do else enum extern for goto if inline register restrict return sizeof static struct switch typedef union volatile while NULL true false"),
            .Types = Words("char double float int long short signed unsigned void bool size_t int8_t int16_t int32_t int64_t uint8_t uint16_t uint32_t uint64_t FILE")})

        list.Add(New LanguageDef() With {
            .Id = "cpp", .Name = "C++", .Extensions = {".cpp", ".cc", ".cxx", ".h", ".hpp", ".hh"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'", .HashPreprocessor = True, .CapsAreTypes = True,
            .Keywords = Words("alignas alignof and auto break case catch class const constexpr consteval const_cast continue co_await co_return co_yield decltype default delete do dynamic_cast else enum explicit export extern false final for friend goto if inline mutable namespace new noexcept not nullptr operator or override private protected public register reinterpret_cast return sizeof static static_assert static_cast struct switch template this thread_local throw true try typedef typeid typename union using virtual volatile while"),
            .Types = Words("bool char char8_t char16_t char32_t double float int long short signed unsigned void wchar_t size_t string vector map set unordered_map shared_ptr unique_ptr std")})

        list.Add(New LanguageDef() With {
            .Id = "csharp", .Name = "C#", .Extensions = {".cs", ".csx"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'", .VerbatimAt = True, .HashPreprocessor = True, .CapsAreTypes = True,
            .Keywords = Words("abstract as async await base break case catch checked class const continue default delegate do else enum event explicit extern false finally fixed for foreach get goto if implicit in init interface internal is lock nameof namespace new null operator out override params partial private protected public readonly record ref required return sealed set sizeof stackalloc static struct switch this throw true try typeof unchecked unsafe using value var virtual void volatile when where while with yield"),
            .Types = Words("bool byte char decimal double dynamic float int long nint nuint object sbyte short string uint ulong ushort")})

        list.Add(New LanguageDef() With {
            .Id = "css", .Name = "CSS", .Extensions = {".css", ".scss", ".less"}, .BlockComments = cBlock, .Quotes = """'", .Special = "css",
            .Keywords = Words("!important inherit initial unset auto none")})

        list.Add(New LanguageDef() With {
            .Id = "go", .Name = "Go", .Extensions = {".go"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'`", .MultiLineQuotes = "`", .CapsAreTypes = False,
            .Keywords = Words("break case chan const continue default defer else fallthrough for func go goto if import interface map package range return select struct switch type var nil true false iota"),
            .Types = Words("bool byte complex64 complex128 error float32 float64 int int8 int16 int32 int64 rune string uint uint8 uint16 uint32 uint64 uintptr any append cap close copy delete len make new panic print println recover")})

        list.Add(New LanguageDef() With {.Id = "html", .Name = "HTML", .Extensions = {".html", ".htm"}, .Special = "markup"})

        list.Add(New LanguageDef() With {
            .Id = "java", .Name = "Java", .Extensions = {".java"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'", .Annotations = True, .CapsAreTypes = True,
            .Keywords = Words("abstract assert break case catch class const continue default do else enum extends final finally for goto if implements import instanceof interface native new package private protected public record return static strictfp super switch synchronized this throw throws transient try var void volatile while yield null true false"),
            .Types = Words("boolean byte char double float int long short String Object Integer Long Double Boolean List Map Set")})

        list.Add(New LanguageDef() With {
            .Id = "javascript", .Name = "JavaScript", .Extensions = {".js", ".mjs", ".cjs", ".jsx"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'`", .MultiLineQuotes = "`", .CapsAreTypes = True,
            .Keywords = Words("async await break case catch class const continue debugger default delete do else export extends finally for from function get if import in instanceof let new of return set static super switch this throw try typeof var void while with yield null undefined true false NaN Infinity"),
            .Types = Words("console window document Math JSON Promise Array Object String Number Boolean Map Set Date Error RegExp Symbol")})

        list.Add(New LanguageDef() With {
            .Id = "json", .Name = "JSON", .Extensions = {".json", ".jsonc"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """", .Special = "json", .Keywords = Words("true false null")})

        list.Add(New LanguageDef() With {
            .Id = "powershell", .Name = "PowerShell", .Extensions = {".ps1", ".psm1", ".psd1"}, .LineComments = {"#"},
            .BlockComments = {New String() {"<#", "#>"}}, .Quotes = """'", .Escape = EscapeStyle.Doubled, .IgnoreCase = True,
            .VariablePrefix = "$"c,
            .Keywords = Words("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach from function if in param process return switch throw trap try until using while -eq -ne -gt -ge -lt -le -like -notlike -match -notmatch -contains -notcontains -in -notin -and -or -not -xor -is -isnot -replace -split -join", True),
            .Types = Words("Write-Host Write-Output Get-ChildItem Get-Content Set-Content Get-Item Set-Location Get-Process Where-Object ForEach-Object Select-Object Sort-Object New-Object Import-Module Invoke-WebRequest Invoke-RestMethod Test-Path Join-Path Remove-Item Copy-Item Move-Item", True)})

        list.Add(New LanguageDef() With {
            .Id = "python", .Name = "Python", .Extensions = {".py", ".pyw"}, .LineComments = {"#"},
            .Quotes = """'", .TripleQuotes = True, .Annotations = True,
            .Keywords = Words("and as assert async await break class continue def del elif else except finally for from global if import in is lambda nonlocal not or pass raise return try while with yield match case None True False self"),
            .Types = Words("int float str bool list dict set tuple bytes object type range len print open enumerate zip map filter sorted sum min max abs isinstance super Exception ValueError TypeError KeyError")})

        list.Add(New LanguageDef() With {
            .Id = "rust", .Name = "Rust", .Extensions = {".rs"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """", .CapsAreTypes = True,
            .Keywords = Words("as async await break const continue crate dyn else enum extern false fn for if impl in let loop match mod move mut pub ref return self Self static struct super trait true type unsafe use where while"),
            .Types = Words("bool char f32 f64 i8 i16 i32 i64 i128 isize str u8 u16 u32 u64 u128 usize String Vec Option Result Box Some None Ok Err")})

        list.Add(New LanguageDef() With {
            .Id = "sql", .Name = "SQL", .Extensions = {".sql"}, .LineComments = {"--"}, .BlockComments = cBlock,
            .Quotes = "'""", .Escape = EscapeStyle.Doubled, .IgnoreCase = True,
            .Keywords = Words("add all alter and any as asc begin between by case check column commit constraint create cross database default delete desc distinct drop else end exec exists foreign from full group having if in index inner insert into is join key left like limit not null offset on or order outer primary procedure references right rollback select set table then top transaction truncate union unique update values view when where with over partition returning", True),
            .Types = Words("int integer bigint smallint tinyint bit decimal numeric float real date datetime datetime2 time timestamp char varchar nvarchar nchar text boolean serial uuid count sum avg min max coalesce cast convert", True)})

        list.Add(New LanguageDef() With {
            .Id = "typescript", .Name = "TypeScript", .Extensions = {".ts", ".tsx", ".mts"}, .LineComments = slash, .BlockComments = cBlock,
            .Quotes = """'`", .MultiLineQuotes = "`", .Annotations = True, .CapsAreTypes = True,
            .Keywords = Words("abstract as async await break case catch class const continue debugger declare default delete do else enum export extends finally for from function get if implements import in infer instanceof interface is keyof let namespace new of private protected public readonly return satisfies set static super switch this throw try type typeof var void while with yield null undefined true false"),
            .Types = Words("any boolean never number object string symbol unknown bigint console Promise Array Record Partial Map Set Date Error")})

        list.Add(New LanguageDef() With {
            .Id = "vb", .Name = "VB.NET", .Extensions = {".vb", ".vbs", ".bas"}, .LineComments = {"'"},
            .Quotes = """", .Escape = EscapeStyle.Doubled, .IgnoreCase = True, .HashPreprocessor = True,
            .Keywords = Words("AddHandler AddressOf Alias And AndAlso As ByRef ByVal Call Case Catch Class Const Continue Declare Default Delegate Dim DirectCast Do Each Else ElseIf End Enum Erase Error Event Exit False Finally For Friend Function Get GetType Global Handles If Implements Imports In Inherits Interface Is IsNot Let Lib Like Loop Me Mod Module MustInherit MustOverride MyBase MyClass Namespace Narrowing New Next Not Nothing NotInheritable NotOverridable Of On Operator Option Optional Or OrElse Overloads Overridable Overrides ParamArray Partial Private Property Protected Public RaiseEvent ReadOnly ReDim RemoveHandler Resume Return Select Set Shadows Shared Static Step Stop Structure Sub SyncLock Then Throw To True Try TryCast TypeOf Using When While Widening With WithEvents WriteOnly Xor Async Await Iterator Yield", True),
            .Types = Words("Boolean Byte Char Date Decimal Double Integer Long Object SByte Short Single String UInteger ULong UShort CBool CByte CChar CDate CDbl CDec CInt CLng CObj CShort CSng CStr", True)})

        list.Add(New LanguageDef() With {.Id = "xml", .Name = "XML", .Extensions = {".xml", ".xaml", ".csproj", ".vbproj", ".config", ".svg", ".resx"}, .Special = "markup"})

        list.Add(New LanguageDef() With {
            .Id = "yaml", .Name = "YAML", .Extensions = {".yaml", ".yml"}, .LineComments = {"#"}, .Quotes = """'",
            .Special = "yaml", .Keywords = Words("true false null yes no on off ~", True)})

        Return list
    End Function

End Class

' =============================================================
' Syntax colouring: turns code into coloured spans. Pure text work, no controls.
' =============================================================

Friend Enum TokenKind
    Keyword
    TypeName
    Str
    Comment
    Number
    Preprocessor
    PropertyName
    Tag
    Variable
    Heading
    Muted
    Link
End Enum

Friend Structure Token
    Public Start As Integer
    Public Length As Integer
    Public Kind As TokenKind

    Public Sub New(start As Integer, length As Integer, kind As TokenKind)
        Me.Start = start
        Me.Length = length
        Me.Kind = kind
    End Sub

    Public ReadOnly Property [End] As Integer
        Get
            Return Start + Length
        End Get
    End Property
End Structure

''' <summary>Colours for code, readable on a light or a dark block.</summary>
Friend NotInheritable Class SyntaxPalette

    Private ReadOnly _colors As Color()

    Private Sub New(colors As Color())
        _colors = colors
    End Sub

    Friend Function ColorOf(kind As TokenKind) As Color
        Return _colors(CInt(kind))
    End Function

    Friend Shared ReadOnly Light As New SyntaxPalette({
        Color.FromArgb(35, 85, 190),     ' Keyword
        Color.FromArgb(25, 120, 140),    ' TypeName
        Color.FromArgb(165, 50, 30),     ' Str
        Color.FromArgb(80, 135, 75),     ' Comment
        Color.FromArgb(150, 80, 20),     ' Number
        Color.FromArgb(120, 95, 140),    ' Preprocessor
        Color.FromArgb(140, 40, 110),    ' PropertyName
        Color.FromArgb(35, 85, 190),     ' Tag
        Color.FromArgb(120, 60, 170),    ' Variable
        Color.FromArgb(35, 85, 190),     ' Heading
        Color.FromArgb(150, 145, 135),   ' Muted
        Color.FromArgb(30, 100, 200)})   ' Link

    Friend Shared ReadOnly Dark As New SyntaxPalette({
        Color.FromArgb(110, 165, 235),
        Color.FromArgb(90, 205, 185),
        Color.FromArgb(225, 160, 125),
        Color.FromArgb(120, 170, 100),
        Color.FromArgb(200, 215, 160),
        Color.FromArgb(175, 160, 200),
        Color.FromArgb(215, 140, 200),
        Color.FromArgb(110, 165, 235),
        Color.FromArgb(185, 150, 230),
        Color.FromArgb(110, 165, 235),
        Color.FromArgb(140, 140, 140),
        Color.FromArgb(110, 170, 240)})

    Friend Shared Function IsDark(back As Color) As Boolean
        Return (0.299 * back.R + 0.587 * back.G + 0.114 * back.B) < 128
    End Function

    Friend Shared Function ForBack(back As Color) As SyntaxPalette
        Return If(IsDark(back), Dark, Light)
    End Function

End Class

Friend NotInheritable Class SyntaxHighlighter

    Private Sub New()
    End Sub

    ''' <summary>Beyond this, code is left uncoloured so typing stays quick.</summary>
    Friend Const MaxLength As Integer = 300000

    Friend Shared Function Tokenize(text As String, languageId As String) As List(Of Token)
        Dim toks As New List(Of Token)()
        If String.IsNullOrEmpty(text) OrElse text.Length > MaxLength Then Return toks
        Dim lang As LanguageDef = CodeLanguages.Find(languageId)
        Select Case lang.Special
            Case "markup" : ScanMarkup(text, toks)
            Case "css" : ScanCss(text, lang, toks)
            Case "yaml" : ScanYaml(text, lang, toks)
            Case "md" : ScanMarkdown(text, toks)
            Case Else
                If lang.Id.Length > 0 Then ScanCode(text, 0, text.Length, lang, toks)
        End Select
        Return toks
    End Function

    Private Shared Function IsIdentStart(c As Char) As Boolean
        Return Char.IsLetter(c) OrElse c = "_"c
    End Function

    Private Shared Function IsIdentPart(c As Char) As Boolean
        Return Char.IsLetterOrDigit(c) OrElse c = "_"c
    End Function

    Private Shared Function At(text As String, i As Integer, s As String) As Boolean
        Return i + s.Length <= text.Length AndAlso String.CompareOrdinal(text, i, s, 0, s.Length) = 0
    End Function

    Private Shared Function LineEnd(text As String, i As Integer, limit As Integer) As Integer
        Dim e As Integer = text.IndexOf(ControlChars.Lf, i)
        If e < 0 OrElse e > limit Then e = limit
        Return e
    End Function

    Private Shared Function AtLineStart(text As String, i As Integer) As Boolean
        Dim j As Integer = i - 1
        Do While j >= 0 AndAlso (text(j) = " "c OrElse text(j) = ControlChars.Tab)
            j -= 1
        Loop
        Return j < 0 OrElse text(j) = ControlChars.Lf
    End Function

    ''' <summary>A quoted string starting at i. Returns the index just past it.</summary>
    Private Shared Function ScanString(text As String, i As Integer, limit As Integer, q As Char,
                                       escape As EscapeStyle, multiLine As Boolean) As Integer
        Dim j As Integer = i + 1
        Do While j < limit
            Dim c As Char = text(j)
            If c = ControlChars.Lf AndAlso Not multiLine Then Return j
            If escape = EscapeStyle.Backslash AndAlso c = "\"c Then
                j += 2
                Continue Do
            End If
            If c = q Then
                If escape = EscapeStyle.Doubled AndAlso j + 1 < limit AndAlso text(j + 1) = q Then
                    j += 2
                    Continue Do
                End If
                Return j + 1
            End If
            j += 1
        Loop
        Return limit
    End Function

    Private Shared Function ScanNumber(text As String, i As Integer, limit As Integer) As Integer
        Dim j As Integer = i
        Do While j < limit
            Dim c As Char = text(j)
            If Char.IsLetterOrDigit(c) OrElse c = "_"c OrElse c = "."c Then
                If c = "."c AndAlso (j + 1 >= limit OrElse Not Char.IsDigit(text(j + 1))) Then Exit Do
                j += 1
            ElseIf (c = "-"c OrElse c = "+"c) AndAlso j > i AndAlso (text(j - 1) = "e"c OrElse text(j - 1) = "E"c) AndAlso
                   Not (At(text, i, "0x") OrElse At(text, i, "0X")) Then
                j += 1
            Else
                Exit Do
            End If
        Loop
        Return j
    End Function

    ''' <summary>The general scanner for C-like, script and query languages.</summary>
    Friend Shared Sub ScanCode(text As String, start As Integer, limit As Integer, lang As LanguageDef, toks As List(Of Token))
        Dim i As Integer = start
        Dim isJson As Boolean = lang.Special = "json"
        Do While i < limit
            Dim c As Char = text(i)

            If Char.IsWhiteSpace(c) Then
                i += 1
                Continue Do
            End If

            ' preprocessor line
            If lang.HashPreprocessor AndAlso c = "#"c AndAlso AtLineStart(text, i) Then
                Dim e As Integer = LineEnd(text, i, limit)
                toks.Add(New Token(i, e - i, TokenKind.Preprocessor))
                i = e
                Continue Do
            End If

            ' block comments
            Dim matched As Boolean = False
            For Each bc As String() In lang.BlockComments
                If At(text, i, bc(0)) Then
                    Dim e As Integer = text.IndexOf(bc(1), i + bc(0).Length, StringComparison.Ordinal)
                    e = If(e < 0 OrElse e + bc(1).Length > limit, limit, e + bc(1).Length)
                    toks.Add(New Token(i, e - i, TokenKind.Comment))
                    i = e
                    matched = True
                    Exit For
                End If
            Next
            If matched Then Continue Do

            ' line comments
            For Each lc As String In lang.LineComments
                If At(text, i, lc) Then
                    Dim e As Integer = LineEnd(text, i, limit)
                    toks.Add(New Token(i, e - i, TokenKind.Comment))
                    i = e
                    matched = True
                    Exit For
                End If
            Next
            If matched Then Continue Do

            ' strings
            If lang.TripleQuotes AndAlso (At(text, i, """""""") OrElse At(text, i, "'''")) Then
                Dim q As String = text.Substring(i, 3)
                Dim e As Integer = text.IndexOf(q, i + 3, StringComparison.Ordinal)
                e = If(e < 0 OrElse e + 3 > limit, limit, e + 3)
                toks.Add(New Token(i, e - i, TokenKind.Str))
                i = e
                Continue Do
            End If
            If lang.VerbatimAt AndAlso c = "@"c AndAlso i + 1 < limit AndAlso text(i + 1) = """"c Then
                Dim e As Integer = ScanString(text, i + 1, limit, """"c, EscapeStyle.Doubled, True)
                toks.Add(New Token(i, e - i, TokenKind.Str))
                i = e
                Continue Do
            End If
            If lang.Quotes.IndexOf(c) >= 0 Then
                ' C# interpolated $"..." and Python f"..." / r"..." prefixes are coloured with the string.
                Dim s As Integer = i
                If s > start AndAlso (text(s - 1) = "$"c OrElse text(s - 1) = "f"c OrElse text(s - 1) = "r"c OrElse
                                      text(s - 1) = "b"c OrElse text(s - 1) = "L"c) AndAlso
                   (s - 1 = start OrElse Not IsIdentPart(text(s - 2))) Then s -= 1
                Dim e As Integer = ScanString(text, i, limit, c, lang.Escape, lang.MultiLineQuotes.IndexOf(c) >= 0)
                Dim kind As TokenKind = TokenKind.Str
                If isJson Then
                    ' a key is a string followed by a colon
                    Dim k As Integer = e
                    Do While k < limit AndAlso (text(k) = " "c OrElse text(k) = ControlChars.Tab)
                        k += 1
                    Loop
                    If k < limit AndAlso text(k) = ":"c Then kind = TokenKind.PropertyName
                End If
                If toks.Count > 0 AndAlso s < i AndAlso toks(toks.Count - 1).End > s Then s = i
                toks.Add(New Token(s, e - s, kind))
                i = e
                Continue Do
            End If

            ' numbers
            If Char.IsDigit(c) OrElse (c = "."c AndAlso i + 1 < limit AndAlso Char.IsDigit(text(i + 1)) AndAlso
                                       (i = 0 OrElse Not IsIdentPart(text(i - 1)))) Then
                If i = start OrElse Not IsIdentPart(text(i - 1)) Then
                    Dim e As Integer = ScanNumber(text, i, limit)
                    toks.Add(New Token(i, e - i, TokenKind.Number))
                    i = e
                    Continue Do
                End If
            End If

            ' $variables
            If lang.VariablePrefix <> ChrW(0) AndAlso c = lang.VariablePrefix AndAlso i + 1 < limit Then
                Dim e As Integer = i + 1
                If text(e) = "{"c Then
                    Dim close As Integer = text.IndexOf("}"c, e)
                    e = If(close < 0 OrElse close >= limit, e + 1, close + 1)
                Else
                    Do While e < limit AndAlso (IsIdentPart(text(e)) OrElse text(e) = ":"c)
                        e += 1
                    Loop
                End If
                If e > i + 1 Then
                    toks.Add(New Token(i, e - i, TokenKind.Variable))
                    i = e
                    Continue Do
                End If
            End If

            ' @annotations / decorators
            If lang.Annotations AndAlso c = "@"c AndAlso i + 1 < limit AndAlso IsIdentStart(text(i + 1)) Then
                Dim e As Integer = i + 1
                Do While e < limit AndAlso (IsIdentPart(text(e)) OrElse text(e) = "."c)
                    e += 1
                Loop
                toks.Add(New Token(i, e - i, TokenKind.Preprocessor))
                i = e
                Continue Do
            End If

            ' words (PowerShell keywords such as -eq and cmdlets such as Get-Item include dashes)
            Dim psDash As Boolean = lang.Id = "powershell" AndAlso c = "-"c AndAlso i + 1 < limit AndAlso Char.IsLetter(text(i + 1)) AndAlso
                                    (i = start OrElse Not IsIdentPart(text(i - 1)))
            If IsIdentStart(c) OrElse psDash Then
                Dim e As Integer = i + 1
                Do While e < limit AndAlso (IsIdentPart(text(e)) OrElse
                                            (lang.Id = "powershell" AndAlso text(e) = "-"c AndAlso e + 1 < limit AndAlso Char.IsLetter(text(e + 1))))
                    e += 1
                Loop
                Dim w As String = text.Substring(i, e - i)
                If lang.Keywords.Contains(w) Then
                    toks.Add(New Token(i, e - i, TokenKind.Keyword))
                ElseIf lang.Types.Contains(w) Then
                    toks.Add(New Token(i, e - i, TokenKind.TypeName))
                ElseIf lang.CapsAreTypes AndAlso Char.IsUpper(w(0)) AndAlso w.Length > 1 AndAlso w.Any(Function(ch) Char.IsLower(ch)) Then
                    toks.Add(New Token(i, e - i, TokenKind.TypeName))
                End If
                i = e
                Continue Do
            End If

            i += 1
        Loop
    End Sub

    ''' <summary>HTML and XML: tags, attributes, values, comments and entities.</summary>
    Private Shared Sub ScanMarkup(text As String, toks As List(Of Token))
        Dim n As Integer = text.Length
        Dim i As Integer = 0
        Do While i < n
            Dim c As Char = text(i)
            If c = "<"c Then
                If At(text, i, "<!--") Then
                    Dim e As Integer = text.IndexOf("-->", i + 4, StringComparison.Ordinal)
                    e = If(e < 0, n, e + 3)
                    toks.Add(New Token(i, e - i, TokenKind.Comment))
                    i = e
                    Continue Do
                End If
                If At(text, i, "<![CDATA[") Then
                    Dim e As Integer = text.IndexOf("]]>", i + 9, StringComparison.Ordinal)
                    e = If(e < 0, n, e + 3)
                    toks.Add(New Token(i, e - i, TokenKind.Str))
                    i = e
                    Continue Do
                End If
                ' tag name
                Dim j As Integer = i + 1
                If j < n AndAlso (text(j) = "/"c OrElse text(j) = "?"c OrElse text(j) = "!"c) Then j += 1
                Dim nameEnd As Integer = j
                Do While nameEnd < n AndAlso (IsIdentPart(text(nameEnd)) OrElse text(nameEnd) = "-"c OrElse text(nameEnd) = ":"c OrElse text(nameEnd) = "."c)
                    nameEnd += 1
                Loop
                If nameEnd = j Then
                    i += 1
                    Continue Do
                End If
                toks.Add(New Token(i, nameEnd - i, TokenKind.Tag))
                i = nameEnd
                ' attributes until >
                Do While i < n AndAlso text(i) <> ">"c
                    Dim a As Char = text(i)
                    If a = """"c OrElse a = "'"c Then
                        Dim e As Integer = ScanString(text, i, n, a, EscapeStyle.Doubled, True)
                        toks.Add(New Token(i, e - i, TokenKind.Str))
                        i = e
                    ElseIf IsIdentStart(a) Then
                        Dim e As Integer = i + 1
                        Do While e < n AndAlso (IsIdentPart(text(e)) OrElse text(e) = "-"c OrElse text(e) = ":"c OrElse text(e) = "."c)
                            e += 1
                        Loop
                        toks.Add(New Token(i, e - i, TokenKind.PropertyName))
                        i = e
                    ElseIf a = "/"c OrElse a = "?"c Then
                        toks.Add(New Token(i, 1, TokenKind.Tag))
                        i += 1
                    ElseIf a = "<"c Then
                        Exit Do                                  ' broken tag: start again from here
                    Else
                        i += 1
                    End If
                Loop
                If i < n AndAlso text(i) = ">"c Then
                    toks.Add(New Token(i, 1, TokenKind.Tag))
                    i += 1
                End If
                Continue Do
            End If
            If c = "&"c Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso e - i < 12 AndAlso (Char.IsLetterOrDigit(text(e)) OrElse text(e) = "#"c)
                    e += 1
                Loop
                If e < n AndAlso text(e) = ";"c AndAlso e > i + 1 Then
                    toks.Add(New Token(i, e + 1 - i, TokenKind.Number))
                    i = e + 1
                    Continue Do
                End If
            End If
            i += 1
        Loop
    End Sub

    ''' <summary>CSS: selectors, property names, values, @rules and comments.</summary>
    Private Shared Sub ScanCss(text As String, lang As LanguageDef, toks As List(Of Token))
        Dim n As Integer = text.Length
        Dim i As Integer = 0
        Dim depth As Integer = 0
        Do While i < n
            Dim c As Char = text(i)
            If At(text, i, "/*") Then
                Dim e As Integer = text.IndexOf("*/", i + 2, StringComparison.Ordinal)
                e = If(e < 0, n, e + 2)
                toks.Add(New Token(i, e - i, TokenKind.Comment))
                i = e
            ElseIf c = """"c OrElse c = "'"c Then
                Dim e As Integer = ScanString(text, i, n, c, EscapeStyle.Backslash, False)
                toks.Add(New Token(i, e - i, TokenKind.Str))
                i = e
            ElseIf c = "{"c Then
                depth += 1
                i += 1
            ElseIf c = "}"c Then
                depth = Math.Max(0, depth - 1)
                i += 1
            ElseIf c = "@"c Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso (IsIdentPart(text(e)) OrElse text(e) = "-"c)
                    e += 1
                Loop
                toks.Add(New Token(i, e - i, TokenKind.Keyword))
                i = e
            ElseIf depth = 0 AndAlso (c = "."c OrElse c = "#"c OrElse c = ":"c) AndAlso i + 1 < n AndAlso (IsIdentStart(text(i + 1)) OrElse text(i + 1) = ":"c OrElse text(i + 1) = "-"c) Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso (IsIdentPart(text(e)) OrElse text(e) = "-"c OrElse text(e) = ":"c)
                    e += 1
                Loop
                toks.Add(New Token(i, e - i, TokenKind.TypeName))
                i = e
            ElseIf depth = 0 AndAlso IsIdentStart(c) Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso (IsIdentPart(text(e)) OrElse text(e) = "-"c)
                    e += 1
                Loop
                toks.Add(New Token(i, e - i, TokenKind.Tag))
                i = e
            ElseIf depth > 0 AndAlso (IsIdentStart(c) OrElse c = "-"c) Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso (IsIdentPart(text(e)) OrElse text(e) = "-"c)
                    e += 1
                Loop
                Dim k As Integer = e
                Do While k < n AndAlso text(k) = " "c
                    k += 1
                Loop
                If k < n AndAlso text(k) = ":"c Then
                    toks.Add(New Token(i, e - i, TokenKind.PropertyName))
                ElseIf lang.Keywords.Contains(text.Substring(i, e - i)) Then
                    toks.Add(New Token(i, e - i, TokenKind.Keyword))
                End If
                i = e
            ElseIf depth > 0 AndAlso (Char.IsDigit(c) OrElse (c = "#"c AndAlso i + 1 < n AndAlso Uri.IsHexDigit(text(i + 1)))) Then
                Dim e As Integer = i + 1
                Do While e < n AndAlso (Char.IsLetterOrDigit(text(e)) OrElse text(e) = "."c OrElse text(e) = "%"c)
                    e += 1
                Loop
                toks.Add(New Token(i, e - i, TokenKind.Number))
                i = e
            ElseIf c = "!"c AndAlso At(text, i, "!important") Then
                toks.Add(New Token(i, 10, TokenKind.Keyword))
                i += 10
            Else
                i += 1
            End If
        Loop
    End Sub

    Private Shared ReadOnly YamlKey As New Regex("^(\s*(?:-\s+)?)([^\s#:'""\-][^#:]*?|""[^""]*""|'[^']*')\s*:(?=\s|$)", RegexOptions.Compiled)

    ''' <summary>YAML: keys, comments, strings, numbers and true/false/null.</summary>
    Private Shared Sub ScanYaml(text As String, lang As LanguageDef, toks As List(Of Token))
        Dim pos As Integer = 0
        For Each line As String In text.Split(ControlChars.Lf)
            Dim i As Integer = 0
            Dim m As Match = YamlKey.Match(line)
            If line.TrimStart().StartsWith("#") Then
                toks.Add(New Token(pos + line.IndexOf("#"c), line.Length - line.IndexOf("#"c), TokenKind.Comment))
                pos += line.Length + 1
                Continue For
            End If
            If line.StartsWith("---") OrElse line.StartsWith("...") Then
                toks.Add(New Token(pos, 3, TokenKind.Muted))
                pos += line.Length + 1
                Continue For
            End If
            If m.Success Then
                toks.Add(New Token(pos + m.Groups(2).Index, m.Groups(2).Length, TokenKind.PropertyName))
                i = m.Index + m.Length
            End If
            ' rest of the line: scalar value
            Do While i < line.Length
                Dim c As Char = line(i)
                If c = "#"c AndAlso (i = 0 OrElse line(i - 1) = " "c) Then
                    toks.Add(New Token(pos + i, line.Length - i, TokenKind.Comment))
                    Exit Do
                ElseIf c = """"c OrElse c = "'"c Then
                    Dim e As Integer = ScanString(line, i, line.Length, c,
                                                  If(c = "'"c, EscapeStyle.Doubled, EscapeStyle.Backslash), False)
                    toks.Add(New Token(pos + i, e - i, TokenKind.Str))
                    i = e
                ElseIf c = "&"c OrElse c = "*"c OrElse c = "!"c Then
                    Dim e As Integer = i + 1
                    Do While e < line.Length AndAlso Not Char.IsWhiteSpace(line(e))
                        e += 1
                    Loop
                    toks.Add(New Token(pos + i, e - i, TokenKind.Preprocessor))
                    i = e
                ElseIf Not Char.IsWhiteSpace(c) AndAlso c <> "-"c AndAlso c <> "["c AndAlso c <> "]"c AndAlso c <> "{"c AndAlso c <> "}"c AndAlso c <> ","c Then
                    Dim e As Integer = i
                    Do While e < line.Length AndAlso line(e) <> ","c AndAlso line(e) <> "]"c AndAlso line(e) <> "}"c AndAlso
                             Not (line(e) = "#"c AndAlso e > 0 AndAlso line(e - 1) = " "c)
                        e += 1
                    Loop
                    Dim word As String = line.Substring(i, e - i).TrimEnd()
                    Dim d As Double
                    If lang.Keywords.Contains(word) Then
                        toks.Add(New Token(pos + i, word.Length, TokenKind.Keyword))
                    ElseIf Double.TryParse(word, Globalization.NumberStyles.Float, Globalization.CultureInfo.InvariantCulture, d) Then
                        toks.Add(New Token(pos + i, word.Length, TokenKind.Number))
                    End If
                    i = Math.Max(e, i + 1)
                Else
                    i += 1
                End If
            Loop
            pos += line.Length + 1
        Next
    End Sub

    Private Shared ReadOnly MdFence As New Regex("^ {0,3}(`{3,}|~{3,})\s*([^\s`]*)", RegexOptions.Compiled)
    Private Shared ReadOnly MdHeading As New Regex("^ {0,3}#{1,6}(\s|$)", RegexOptions.Compiled)
    Private Shared ReadOnly MdList As New Regex("^(\s*)([-*+]|\d{1,9}[.)])(\s+\[[ xX]\])?(?=\s|$)", RegexOptions.Compiled)
    Private Shared ReadOnly MdQuote As New Regex("^ {0,3}(>\s?)+", RegexOptions.Compiled)
    Private Shared ReadOnly MdRule As New Regex("^ {0,3}([-*_])(\s*\1){2,}\s*$", RegexOptions.Compiled)
    Private Shared ReadOnly MdInline As New Regex(
        "(?<esc>\\[\\`*_{}\[\]()#+\-.!|~<>""])|" &
        "(?<code>`+)(?<ctext>.+?)\k<code>|" &
        "(?<link>!?\[(?<ltext>[^\]\n]*)\]\((?<lurl>[^)\s]*)(?:\s+""[^""]*"")?\))|" &
        "(?<strong>\*\*|__)(?=\S)(?<stext>.+?)(?<=\S)\k<strong>|" &
        "(?<strike>~~)(?=\S)(?<ktext>.+?)(?<=\S)~~|" &
        "(?<![\w*])(?<em>\*)(?=[^\s*])(?<etext>[^*\n]+?)(?<=\S)\*|" &
        "(?<![\w_])(?<em2>_)(?=[^\s_])(?<etext2>[^_\n]+?)(?<=\S)_(?!\w)|" &
        "(?<auto>https?://[^\s<>()]+[^\s<>().,;:!?""'])",
        RegexOptions.Compiled)

    ''' <summary>Markdown source while it is being edited: markers muted, headings and code coloured.</summary>
    Private Shared Sub ScanMarkdown(text As String, toks As List(Of Token))
        Dim pos As Integer = 0
        Dim lines As String() = text.Split(ControlChars.Lf)
        Dim fenceChar As Char = ChrW(0)
        Dim fenceLen As Integer = 0
        Dim fenceLang As LanguageDef = Nothing
        Dim fenceStart As Integer = -1
        For li As Integer = 0 To lines.Length - 1
            Dim line As String = lines(li)
            Dim fm As Match = MdFence.Match(line)
            If fenceChar <> ChrW(0) Then
                If fm.Success AndAlso fm.Groups(1).Value(0) = fenceChar AndAlso fm.Groups(1).Length >= fenceLen AndAlso fm.Groups(2).Length = 0 Then
                    If fenceLang IsNot Nothing AndAlso fenceLang.Id.Length > 0 AndAlso pos > fenceStart Then
                        SubTokenize(text, fenceStart, pos - 1, fenceLang, toks)
                    End If
                    toks.Add(New Token(pos, line.Length, TokenKind.Muted))
                    fenceChar = ChrW(0)
                End If
                pos += line.Length + 1
                Continue For
            End If
            If fm.Success Then
                toks.Add(New Token(pos, line.Length, TokenKind.Muted))
                fenceChar = fm.Groups(1).Value(0)
                fenceLen = fm.Groups(1).Length
                fenceLang = If(fm.Groups(2).Length > 0, CodeLanguages.Find(fm.Groups(2).Value), Nothing)
                fenceStart = pos + line.Length + 1
                pos += line.Length + 1
                Continue For
            End If

            If MdHeading.IsMatch(line) Then
                toks.Add(New Token(pos, line.Length, TokenKind.Heading))
                pos += line.Length + 1
                Continue For
            End If
            If MdRule.IsMatch(line) Then
                toks.Add(New Token(pos, line.Length, TokenKind.Muted))
                pos += line.Length + 1
                Continue For
            End If

            Dim contentStart As Integer = 0
            Dim qm As Match = MdQuote.Match(line)
            If qm.Success Then
                toks.Add(New Token(pos, qm.Length, TokenKind.Muted))
                contentStart = qm.Length
            End If
            Dim lm As Match = MdList.Match(line, contentStart)
            If lm.Success AndAlso lm.Index = contentStart Then
                toks.Add(New Token(pos + lm.Groups(2).Index, lm.Length - lm.Groups(2).Index, TokenKind.Keyword))
                contentStart = lm.Index + lm.Length
            End If

            Dim content As String = line.Substring(contentStart)
            For Each m As Match In MdInline.Matches(content)
                Dim o As Integer = pos + contentStart + m.Index
                If m.Groups("esc").Success Then
                    toks.Add(New Token(o, 1, TokenKind.Muted))
                ElseIf m.Groups("code").Success Then
                    toks.Add(New Token(o, m.Length, TokenKind.Str))
                ElseIf m.Groups("link").Success Then
                    Dim t As Group = m.Groups("ltext")
                    toks.Add(New Token(o, t.Index - m.Index, TokenKind.Muted))
                    toks.Add(New Token(pos + contentStart + t.Index, t.Length, TokenKind.Link))
                    Dim rest As Integer = t.Index + t.Length
                    toks.Add(New Token(pos + contentStart + rest, m.Index + m.Length - rest, TokenKind.Muted))
                ElseIf m.Groups("auto").Success Then
                    toks.Add(New Token(o, m.Length, TokenKind.Link))
                Else
                    Dim markLen As Integer = If(m.Groups("strong").Success OrElse m.Groups("strike").Success, 2, 1)
                    toks.Add(New Token(o, markLen, TokenKind.Muted))
                    toks.Add(New Token(o + m.Length - markLen, markLen, TokenKind.Muted))
                End If
            Next
            pos += line.Length + 1
        Next
        If fenceChar <> ChrW(0) AndAlso fenceLang IsNot Nothing AndAlso fenceLang.Id.Length > 0 AndAlso text.Length > fenceStart Then
            SubTokenize(text, fenceStart, text.Length, fenceLang, toks)
        End If
        toks.Sort(Function(a, b) a.Start.CompareTo(b.Start))
    End Sub

    Private Shared Sub SubTokenize(text As String, start As Integer, limit As Integer, lang As LanguageDef, toks As List(Of Token))
        If limit <= start Then Return
        If lang.Special.Length = 0 OrElse lang.Special = "json" Then
            ScanCode(text, start, limit, lang, toks)
        Else
            Dim part As String = text.Substring(start, limit - start)
            For Each t As Token In Tokenize(part, lang.Id)
                toks.Add(New Token(t.Start + start, t.Length, t.Kind))
            Next
        End If
    End Sub

    Private Shared Function SameToken(a As Token, b As Token, delta As Integer) As Boolean
        Return a.Kind = b.Kind AndAlso a.Length = b.Length AndAlso a.Start + delta = b.Start
    End Function

    ''' <summary>
    ''' The part of the text whose colours must be redone after an edit: the edited characters
    ''' plus every token that changed. editStart / editEnd are where the editor says text went in
    ''' (Integer.MaxValue / -1 if unknown): typed text takes the colour of the character before it,
    ''' and when the same characters repeat, comparing old and new text alone can't tell where it went.
    ''' False when nothing needs recolouring.
    ''' </summary>
    Friend Shared Function ChangedRegion(oldText As String, oldToks As List(Of Token), newText As String, newToks As List(Of Token),
                                         editStart As Integer, editEnd As Integer,
                                         ByRef regionStart As Integer, ByRef regionEnd As Integer) As Boolean
        Dim p As Integer = 0
        Dim maxP As Integer = Math.Min(oldText.Length, newText.Length)
        Do While p < maxP AndAlso oldText(p) = newText(p)
            p += 1
        Loop
        Dim s As Integer = 0
        Dim maxS As Integer = Math.Min(oldText.Length, newText.Length) - p
        Do While s < maxS AndAlso oldText(oldText.Length - 1 - s) = newText(newText.Length - 1 - s)
            s += 1
        Loop
        Dim delta As Integer = newText.Length - oldText.Length
        ' Text before prefixEnd is untouched; text from suffixStart (new positions) is the old tail, moved by delta.
        Dim prefixEnd As Integer = p
        Dim suffixStart As Integer = newText.Length - s
        ' Backspace removes text before the caret, so a removal can start up to its length earlier.
        If editStart <> Integer.MaxValue Then prefixEnd = Math.Max(0, Math.Min(prefixEnd, editStart - Math.Max(0, -delta)))
        If editEnd >= 0 Then suffixStart = Math.Max(suffixStart, Math.Min(newText.Length, editEnd))

        ' A token is unchanged only if it lies wholly in the untouched head or the moved tail.
        Dim a As Integer = 0
        Do While a < oldToks.Count AndAlso a < newToks.Count AndAlso oldToks(a).End <= prefixEnd AndAlso
                 SameToken(oldToks(a), newToks(a), 0)
            a += 1
        Loop
        Dim b As Integer = 0
        Do While b < oldToks.Count - a AndAlso b < newToks.Count - a AndAlso
                 newToks(newToks.Count - 1 - b).Start >= suffixStart AndAlso
                 SameToken(oldToks(oldToks.Count - 1 - b), newToks(newToks.Count - 1 - b), delta)
            b += 1
        Loop

        regionStart = Math.Min(p, prefixEnd)
        regionEnd = Math.Max(newText.Length - s, suffixStart)
        If a < newToks.Count - b Then
            regionStart = Math.Min(regionStart, newToks(a).Start)
            regionEnd = Math.Max(regionEnd, newToks(newToks.Count - 1 - b).End)
        End If
        If a < oldToks.Count - b Then
            Dim os As Integer = oldToks(a).Start
            Dim oe As Integer = oldToks(oldToks.Count - 1 - b).End
            regionStart = Math.Min(regionStart, If(os < prefixEnd, os, Math.Max(prefixEnd, os + delta)))
            regionEnd = Math.Max(regionEnd, If(oe <= prefixEnd, oe, oe + delta))
        End If
        regionStart = Math.Max(0, regionStart)
        regionEnd = Math.Min(newText.Length, regionEnd)
        Return regionEnd > regionStart
    End Function

    ' Used by the Markdown renderer for inline spans.
    Friend Shared ReadOnly Property InlinePattern As Regex
        Get
            Return MdInline
        End Get
    End Property

End Class

' =============================================================
' Markdown to RTF for the preview of a Markdown block.
' Each source line becomes one paragraph, so the preview and the source line up
' (a click on the preview opens the source at the same line).
' =============================================================

Friend NotInheritable Class MarkdownLink
    Public Start As Integer
    Public Length As Integer
    Public Url As String = ""
End Class

Friend NotInheritable Class MarkdownRender
    Public Rtf As String = ""
    ''' <summary>For each paragraph of the preview, the source line it came from.</summary>
    Public LineMap As New List(Of Integer)()
    Public Links As New List(Of MarkdownLink)()
End Class

Friend NotInheritable Class MarkdownRenderer

    Private Sub New()
    End Sub

    Private Shared ReadOnly Fence As New Regex("^( {0,3})(`{3,}|~{3,})\s*([^\s`]*)", RegexOptions.Compiled)
    Private Shared ReadOnly Heading As New Regex("^ {0,3}(#{1,6})(?:\s+(.*?))?(?:\s+#+)?\s*$", RegexOptions.Compiled)
    Private Shared ReadOnly Rule As New Regex("^ {0,3}([-*_])(\s*\1){2,}\s*$", RegexOptions.Compiled)
    Private Shared ReadOnly Quote As New Regex("^ {0,3}((?:>\s?)+)(.*)$", RegexOptions.Compiled)
    Private Shared ReadOnly ListItem As New Regex("^(\s*)([-*+]|\d{1,9}[.)])(?:\s+(.*))?$", RegexOptions.Compiled)
    Private Shared ReadOnly Task As New Regex("^\[([ xX])\]\s+(.*)$", RegexOptions.Compiled)
    Private Shared ReadOnly SetextLine As New Regex("^ {0,3}(=+|-+)\s*$", RegexOptions.Compiled)
    Private Shared ReadOnly TableRule As New Regex("^\s*\|?\s*:?-{1,}:?\s*(\|\s*:?-{1,}:?\s*)*\|?\s*$", RegexOptions.Compiled)

    ' colour table indexes
    Private Const CInk As Integer = 1
    Private Const CMuted As Integer = 2
    Private Const CLink As Integer = 3
    Private Const CCodeBack As Integer = 4
    Private Const CTokens As Integer = 5          ' 5.. one per TokenKind

    Private Shared ReadOnly HeadingSizes As Integer() = {0, 34, 28, 24, 22, 20, 20}   ' half-points

    ''' <summary>RTF writer that counts the characters the preview will hold, for link positions.</summary>
    Private NotInheritable Class Writer
        Public ReadOnly Sb As New StringBuilder()
        Public Count As Integer

        Public Sub Raw(s As String)
            Sb.Append(s)
        End Sub

        Public Sub Text(s As String)
            For Each c As Char In s
                Select Case c
                    Case "\"c : Sb.Append("\\")
                    Case "{"c : Sb.Append("\{")
                    Case "}"c : Sb.Append("\}")
                    Case ControlChars.Tab : Sb.Append("\tab ")
                    Case ControlChars.Cr, ControlChars.Lf : Sb.Append(" ")
                    Case Else
                        If AscW(c) < 128 AndAlso AscW(c) >= 32 Then
                            Sb.Append(c)
                        ElseIf AscW(c) < 32 Then
                            Sb.Append(" ")
                        Else
                            Dim v As Integer = AscW(c)
                            If v > 32767 Then v -= 65536
                            Sb.Append("\u").Append(v.ToString(Globalization.CultureInfo.InvariantCulture)).Append("?")
                        End If
                End Select
                Count += 1
            Next
        End Sub

        Public Sub Tab()
            Sb.Append("\tab ")
            Count += 1
        End Sub
    End Class

    Private NotInheritable Class State
        Public W As New Writer()
        Public Result As New MarkdownRender()
        Public FirstPar As Boolean = True
        Public SpaceBefore As Boolean
        Public BaseSize As Integer = 20
        Public CodeSize As Integer = 18
        Public Palette As SyntaxPalette
    End Class

    Private Shared Function ColorEntry(c As Color) As String
        Return "\red" & c.R.ToString() & "\green" & c.G.ToString() & "\blue" & c.B.ToString() & ";"
    End Function

    ''' <summary>Renders Markdown for a block with the given text and background colours.</summary>
    Friend Shared Function Render(source As String, ink As Color, back As Color) As MarkdownRender
        Dim st As New State()
        st.Palette = SyntaxPalette.ForBack(back)
        Dim dark As Boolean = SyntaxPalette.IsDark(back)
        Dim muted As Color = Gfx.Blend(ink, back, 0.45F)
        Dim codeBack As Color = Gfx.Blend(back, If(dark, Color.White, Color.Black), If(dark, 0.12F, 0.065F))

        Dim w As Writer = st.W
        w.Raw("{\rtf1\ansi\ansicpg1252\deff0\uc1")
        w.Raw("{\fonttbl{\f0\fnil\fcharset0 Segoe UI;}{\f1\fmodern\fcharset0 Consolas;}{\f2\fnil\fcharset0 Segoe UI Symbol;}}")
        w.Raw("{\colortbl ;" & ColorEntry(ink) & ColorEntry(muted) & ColorEntry(st.Palette.ColorOf(TokenKind.Link)) & ColorEntry(codeBack))
        For Each k As TokenKind In [Enum].GetValues(GetType(TokenKind))
            w.Raw(ColorEntry(st.Palette.ColorOf(k)))
        Next
        w.Raw("}\viewkind4\uc1\pard\f0\fs20\cf1 ")

        Dim lines As String() = BlockFormats.NormalizeNewlines(If(source, "")).Split(ControlChars.Lf)
        Dim i As Integer = 0
        Dim listIndent As Integer = -1             ' left indent of the list item above, for continuation lines
        Do While i < lines.Length
            Dim line As String = lines(i)

            ' fenced code
            Dim fm As Match = Fence.Match(line)
            If fm.Success Then
                Dim ch As Char = fm.Groups(2).Value(0)
                Dim len As Integer = fm.Groups(2).Length
                Dim lang As LanguageDef = CodeLanguages.Find(fm.Groups(3).Value)
                Dim firstLine As Integer = i + 1
                Dim j As Integer = firstLine
                Do While j < lines.Length
                    Dim cm As Match = Fence.Match(lines(j))
                    If cm.Success AndAlso cm.Groups(2).Value(0) = ch AndAlso cm.Groups(2).Length >= len AndAlso cm.Groups(3).Length = 0 Then Exit Do
                    j += 1
                Loop
                ' the opening fence line itself shows the language name, small and muted
                BeginPar(st, i, 0, 0, st.SpaceBefore OrElse Not st.FirstPar, False)
                w.Raw("{\f1\fs16\cf2 ")
                w.Text(If(lang.Id.Length > 0, lang.Name, If(fm.Groups(3).Length > 0, fm.Groups(3).Value, " ")))
                w.Raw("}")
                EndPar(st)
                Dim code As New List(Of String)()
                For k As Integer = firstLine To Math.Min(j, lines.Length) - 1
                    code.Add(lines(k))
                Next
                WriteCode(st, code, lang, firstLine)
                If j < lines.Length Then
                    ' closing fence: an empty, small paragraph keeps the line count in step
                    BeginPar(st, j, 0, 0, False, False)
                    w.Raw("{\fs8 }")
                    EndPar(st)
                End If
                i = j + 1
                listIndent = -1
                st.SpaceBefore = True
                Continue Do
            End If

            If line.Trim().Length = 0 Then
                ' a blank line: an empty paragraph, a little shorter than a line of text
                BeginPar(st, i, 0, 0, False, False)
                w.Raw("{\fs10 }")
                EndPar(st)
                st.SpaceBefore = False
                listIndent = -1
                i += 1
                Continue Do
            End If

            ' setext heading: a line of text with === or --- under it
            If i + 1 < lines.Length AndAlso SetextLine.IsMatch(lines(i + 1)) AndAlso Not ListItem.IsMatch(line) AndAlso
               Not Quote.IsMatch(line) AndAlso Not Heading.IsMatch(line) AndAlso Not line.StartsWith("    ") Then
                Dim level As Integer = If(lines(i + 1).Trim()(0) = "="c, 1, 2)
                WriteHeading(st, i, level, line.Trim())
                BeginPar(st, i + 1, 0, 0, False, False)
                w.Raw("{\fs4 }")
                EndPar(st)
                i += 2
                listIndent = -1
                Continue Do
            End If

            Dim hm As Match = Heading.Match(line)
            If hm.Success Then
                WriteHeading(st, i, hm.Groups(1).Length, hm.Groups(2).Value)
                i += 1
                listIndent = -1
                Continue Do
            End If

            If Rule.IsMatch(line) Then
                BeginPar(st, i, 0, 0, st.SpaceBefore, False)
                w.Raw("{\cf2 ")
                w.Text(New String(ChrW(&H2500), 28))
                w.Raw("}")
                EndPar(st)
                i += 1
                listIndent = -1
                Continue Do
            End If

            ' table: a header row, a --- | --- row, then rows
            If line.Contains("|"c) AndAlso i + 1 < lines.Length AndAlso lines(i + 1).Contains("-"c) AndAlso TableRule.IsMatch(lines(i + 1)) Then
                Dim j As Integer = i + 2
                Do While j < lines.Length AndAlso lines(j).Contains("|"c) AndAlso lines(j).Trim().Length > 0
                    j += 1
                Loop
                WriteTable(st, lines, i, j)
                i = j
                listIndent = -1
                Continue Do
            End If

            Dim qm As Match = Quote.Match(line)
            If qm.Success Then
                Dim levels As Integer = qm.Groups(1).Value.Count(Function(c) c = ">"c)
                Dim li As Integer = 300 * levels
                BeginPar(st, i, li, -200, st.SpaceBefore, False)
                w.Raw("{\cf2 ")
                w.Text(ChrW(&H258E))
                w.Raw("}")
                w.Tab()
                w.Raw("{\cf2 ")
                WriteInline(st, qm.Groups(2).Value)
                w.Raw("}")
                EndPar(st)
                i += 1
                listIndent = -1
                Continue Do
            End If

            Dim lm As Match = ListItem.Match(line)
            If lm.Success Then
                Dim indentText As String = lm.Groups(1).Value.Replace(ControlChars.Tab, "    ")
                Dim level As Integer = Math.Min(6, indentText.Length \ 2)
                Dim marker As String = lm.Groups(2).Value
                Dim content As String = lm.Groups(3).Value
                Dim li As Integer = 360 * (level + 1)
                BeginPar(st, i, li, -260, st.SpaceBefore, True)
                Dim tm As Match = Task.Match(content)
                If tm.Success Then
                    Dim done As Boolean = tm.Groups(1).Value <> " "
                    w.Raw("{\f2 ")
                    w.Text(If(done, ChrW(&H2611), ChrW(&H2610)))
                    w.Raw("}")
                    w.Tab()
                    If done Then w.Raw("{\strike\cf2 ")
                    WriteInline(st, tm.Groups(2).Value)
                    If done Then w.Raw("}")
                Else
                    If Char.IsDigit(marker(0)) Then
                        w.Text(marker)
                    Else
                        Dim bullets As Char() = {ChrW(&H2022), ChrW(&H25E6), ChrW(&H25AA)}
                        w.Text(bullets(level Mod 3))
                    End If
                    w.Tab()
                    WriteInline(st, content)
                End If
                EndPar(st)
                listIndent = li
                i += 1
                Continue Do
            End If

            ' continuation of a list item (indented text under it)
            If listIndent >= 0 AndAlso (line.StartsWith("  ") OrElse line.StartsWith(ControlChars.Tab)) Then
                BeginPar(st, i, listIndent, 0, False, False)
                WriteInline(st, line.Trim())
                EndPar(st)
                i += 1
                Continue Do
            End If

            ' plain paragraph line
            BeginPar(st, i, 0, 0, st.SpaceBefore, False)
            WriteInline(st, line.Trim())
            EndPar(st)
            listIndent = -1
            i += 1
        Loop

        ' RichEdit adds its own final paragraph mark: drop the last \par so no empty line is left at the end.
        Dim rtf As String = w.Sb.ToString()
        If rtf.EndsWith("\par" & vbLf, StringComparison.Ordinal) Then rtf = rtf.Substring(0, rtf.Length - 5)
        st.Result.Rtf = rtf & "}"
        Return st.Result
    End Function

    Private Shared Sub BeginPar(st As State, sourceLine As Integer, li As Integer, fi As Integer, spaceBefore As Boolean, tabStop As Boolean)
        Dim w As Writer = st.W
        w.Raw("\pard")
        If li <> 0 Then w.Raw("\li" & li.ToString())
        If fi <> 0 Then w.Raw("\fi" & fi.ToString())
        If li <> 0 AndAlso (fi <> 0 OrElse tabStop) Then w.Raw("\tx" & li.ToString())
        If spaceBefore AndAlso Not st.FirstPar Then w.Raw("\sb80")
        w.Raw("\f0\fs" & st.BaseSize.ToString() & "\cf1 ")
        st.Result.LineMap.Add(sourceLine)
        st.FirstPar = False
        st.SpaceBefore = False
    End Sub

    Private Shared Sub EndPar(st As State)
        st.W.Raw("\par" & vbLf)
        st.W.Count += 1
    End Sub

    Private Shared Sub WriteHeading(st As State, sourceLine As Integer, level As Integer, text As String)
        Dim w As Writer = st.W
        w.Raw("\pard")
        If Not st.FirstPar Then w.Raw("\sb" & If(level <= 2, "160", "100"))
        w.Raw("\sa40\f0\fs" & HeadingSizes(Math.Max(1, Math.Min(6, level))).ToString() & "\b" & If(level = 6, "\cf2 ", "\cf1 "))
        st.Result.LineMap.Add(sourceLine)
        st.FirstPar = False
        st.SpaceBefore = False
        WriteInline(st, text)
        w.Raw("\b0")
        EndPar(st)
    End Sub

    Private Shared Sub WriteCode(st As State, code As List(Of String), lang As LanguageDef, firstLine As Integer)
        Dim w As Writer = st.W
        Dim all As String = String.Join(vbLf, code)
        Dim toks As List(Of Token) = SyntaxHighlighter.Tokenize(all, lang.Id)
        Dim ti As Integer = 0
        Dim pos As Integer = 0
        For k As Integer = 0 To code.Count - 1
            Dim line As String = code(k)
            BeginPar(st, firstLine + k, 200, 0, False, False)
            w.Raw("{\f1\fs" & st.CodeSize.ToString() & "\highlight" & CCodeBack.ToString() & " ")
            ' a non-breaking space keeps the shaded strip visible on an empty line
            If line.Length = 0 Then w.Text(ChrW(160))
            Dim x As Integer = 0
            Do While x < line.Length
                Dim abs As Integer = pos + x
                Do While ti < toks.Count AndAlso toks(ti).End <= abs
                    ti += 1
                Loop
                If ti < toks.Count AndAlso toks(ti).Start <= abs Then
                    Dim e As Integer = Math.Min(toks(ti).End - pos, line.Length)
                    w.Raw("{\cf" & (CTokens + CInt(toks(ti).Kind)).ToString() & " ")
                    w.Text(line.Substring(x, e - x))
                    w.Raw("}")
                    x = e
                Else
                    Dim nextStart As Integer = If(ti < toks.Count, Math.Min(toks(ti).Start - pos, line.Length), line.Length)
                    If nextStart <= x Then nextStart = x + 1
                    w.Text(line.Substring(x, nextStart - x))
                    x = nextStart
                End If
            Loop
            w.Raw("}")
            EndPar(st)
            pos += line.Length + 1
        Next
    End Sub

    Private Shared Function SplitRow(line As String) As List(Of String)
        Dim t As String = line.Trim()
        If t.StartsWith("|") Then t = t.Substring(1)
        If t.EndsWith("|") AndAlso Not t.EndsWith("\|") Then t = t.Substring(0, t.Length - 1)
        Dim cells As New List(Of String)()
        Dim sb As New StringBuilder()
        For k As Integer = 0 To t.Length - 1
            If t(k) = "\"c AndAlso k + 1 < t.Length AndAlso t(k + 1) = "|"c Then
                sb.Append("|"c)
                k += 1
            ElseIf t(k) = "|"c Then
                cells.Add(sb.ToString().Trim())
                sb.Clear()
            Else
                sb.Append(t(k))
            End If
        Next
        cells.Add(sb.ToString().Trim())
        Return cells
    End Function

    ''' <summary>A table, set in a fixed-width font so the columns line up.</summary>
    Private Shared Sub WriteTable(st As State, lines As String(), first As Integer, last As Integer)
        Dim w As Writer = st.W
        Dim rows As New List(Of List(Of String))()
        For k As Integer = first To last - 1
            If k = first + 1 Then
                rows.Add(Nothing)
            Else
                rows.Add(SplitRow(lines(k)).Select(Function(c) StripInline(c)).ToList())
            End If
        Next
        Dim cols As Integer = rows.Where(Function(r) r IsNot Nothing).Max(Function(r) r.Count)
        Dim widths(cols - 1) As Integer
        For Each r As List(Of String) In rows
            If r Is Nothing Then Continue For
            For c As Integer = 0 To r.Count - 1
                widths(c) = Math.Max(widths(c), r(c).Length)
            Next
        Next
        For k As Integer = 0 To rows.Count - 1
            Dim r As List(Of String) = rows(k)
            BeginPar(st, first + k, 0, 0, k = 0 AndAlso st.SpaceBefore, False)
            w.Raw("{\f1\fs" & st.CodeSize.ToString() & If(k = 0, "\b ", " "))
            If r Is Nothing Then
                w.Raw("\cf2 ")
                w.Text(String.Join(ChrW(&H253C), widths.Select(Function(x) New String(ChrW(&H2500), x + 2))))
            Else
                Dim parts As New List(Of String)()
                For c As Integer = 0 To cols - 1
                    Dim v As String = If(c < r.Count, r(c), "")
                    parts.Add(" " & v.PadRight(widths(c)) & " ")
                Next
                For c As Integer = 0 To parts.Count - 1
                    If c > 0 Then
                        w.Raw("{\b0\cf2 ")
                        w.Text(ChrW(&H2502))
                        w.Raw("}")
                    End If
                    w.Text(parts(c))
                Next
            End If
            w.Raw("}")
            EndPar(st)
        Next
    End Sub

    ''' <summary>Cell text without Markdown markers (tables are drawn as plain, aligned text).</summary>
    Private Shared Function StripInline(s As String) As String
        Return SyntaxHighlighter.InlinePattern.Replace(s,
            Function(m As Match) As String
                If m.Groups("esc").Success Then Return m.Value.Substring(1)
                If m.Groups("code").Success Then Return m.Groups("ctext").Value
                If m.Groups("link").Success Then Return m.Groups("ltext").Value
                If m.Groups("strong").Success Then Return m.Groups("stext").Value
                If m.Groups("strike").Success Then Return m.Groups("ktext").Value
                If m.Groups("em").Success Then Return m.Groups("etext").Value
                If m.Groups("em2").Success Then Return m.Groups("etext2").Value
                Return m.Value
            End Function)
    End Function

    ''' <summary>Bold, italic, strikethrough, code spans, links and backslash escapes.</summary>
    Private Shared Sub WriteInline(st As State, text As String)
        Dim w As Writer = st.W
        Dim pos As Integer = 0
        For Each m As Match In SyntaxHighlighter.InlinePattern.Matches(text)
            If m.Index < pos Then Continue For
            WriteEscaped(st, text.Substring(pos, m.Index - pos))
            If m.Groups("esc").Success Then
                w.Text(m.Value.Substring(1))
            ElseIf m.Groups("code").Success Then
                w.Raw("{\f1\fs" & st.CodeSize.ToString() & "\highlight" & CCodeBack.ToString() & " ")
                w.Text(m.Groups("ctext").Value)
                w.Raw("}")
            ElseIf m.Groups("link").Success Then
                Dim label As String = m.Groups("ltext").Value
                Dim url As String = m.Groups("lurl").Value
                If m.Value.StartsWith("!") Then
                    w.Raw("{\i\cf2 ")
                    w.Text("[" & If(label.Length > 0, label, "image") & "]")
                    w.Raw("}")
                Else
                    Dim link As New MarkdownLink() With {.Start = w.Count, .Url = url}
                    w.Raw("{\ul\cf" & CLink.ToString() & " ")
                    WriteInlineInner(st, If(label.Length > 0, label, url))
                    w.Raw("}")
                    link.Length = w.Count - link.Start
                    st.Result.Links.Add(link)
                End If
            ElseIf m.Groups("auto").Success Then
                Dim link As New MarkdownLink() With {.Start = w.Count, .Url = m.Value}
                w.Raw("{\ul\cf" & CLink.ToString() & " ")
                w.Text(m.Value)
                w.Raw("}")
                link.Length = w.Count - link.Start
                st.Result.Links.Add(link)
            ElseIf m.Groups("strong").Success Then
                w.Raw("{\b ")
                WriteInlineInner(st, m.Groups("stext").Value)
                w.Raw("}")
            ElseIf m.Groups("strike").Success Then
                w.Raw("{\strike ")
                WriteInlineInner(st, m.Groups("ktext").Value)
                w.Raw("}")
            ElseIf m.Groups("em").Success Then
                w.Raw("{\i ")
                WriteInlineInner(st, m.Groups("etext").Value)
                w.Raw("}")
            ElseIf m.Groups("em2").Success Then
                w.Raw("{\i ")
                WriteInlineInner(st, m.Groups("etext2").Value)
                w.Raw("}")
            End If
            pos = m.Index + m.Length
        Next
        WriteEscaped(st, text.Substring(pos))
    End Sub

    ' Nested spans (bold inside a link, italic inside bold, ***both***).
    Private Shared Sub WriteInlineInner(st As State, text As String)
        If text.Length >= 2 AndAlso text.StartsWith("*") AndAlso text.EndsWith("*") AndAlso Not text.StartsWith("**") Then
            st.W.Raw("{\i ")
            WriteInline(st, text.Substring(1, text.Length - 2))
            st.W.Raw("}")
            Return
        End If
        WriteInline(st, text)
    End Sub

    ' Text between spans. Backslash escapes were already taken out by the inline pattern.
    Private Shared Sub WriteEscaped(st As State, s As String)
        If s.Length > 0 Then st.W.Text(s)
    End Sub

End Class

' =============================================================
' The strip above a code block: the language (click to change) and a Copy button.
' =============================================================
Friend Class CodeStrip
    Inherits Control

    Public Event LanguageClicked As EventHandler
    Public Event CopyClicked As EventHandler

    Private _language As String = "Plain text"
    Private _inkColor As Color = Color.Gray
    Private _hover As Integer = 0          ' 0 none, 1 language, 2 copy
    Private _copiedUntil As DateTime = DateTime.MinValue
    Private ReadOnly _font As New Font("Segoe UI", 8.0F)
    Private ReadOnly _timer As New Timer() With {.Interval = 1300}

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        AddHandler _timer.Tick,
            Sub(s, e)
                _timer.Stop()
                Invalidate()
            End Sub
    End Sub

    Public Property LanguageName As String
        Get
            Return _language
        End Get
        Set(value As String)
            _language = value
            Invalidate()
        End Set
    End Property

    Public Property InkColor As Color
        Get
            Return _inkColor
        End Get
        Set(value As Color)
            _inkColor = value
            Invalidate()
        End Set
    End Property

    Public Property ReadOnlyMode As Boolean

    Public Sub ShowCopied()
        _copiedUntil = DateTime.UtcNow.AddMilliseconds(1200)
        _timer.Stop()
        _timer.Start()
        Invalidate()
    End Sub

    Private Function LanguageRect() As Rectangle
        Dim sz As Size = TextRenderer.MeasureText(_language & "  " & ChrW(&H25BE), _font)
        Return New Rectangle(Dpi.S(2), 0, sz.Width + Dpi.S(6), Height)
    End Function

    Private Function CopyRect() As Rectangle
        Dim sz As Size = TextRenderer.MeasureText("Copied", _font)
        Return New Rectangle(Width - sz.Width - Dpi.S(10), 0, sz.Width + Dpi.S(8), Height)
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g As Graphics = e.Graphics
        g.Clear(BackColor)
        Dim flags As TextFormatFlags = TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
                                       TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis
        Dim lr As Rectangle = LanguageRect()
        Dim cr As Rectangle = CopyRect()
        Using hoverBrush As New SolidBrush(Color.FromArgb(28, _inkColor))
            If _hover = 1 AndAlso Not ReadOnlyMode Then g.FillRectangle(hoverBrush, lr)
            If _hover = 2 Then g.FillRectangle(hoverBrush, cr)
        End Using
        Dim langText As String = If(ReadOnlyMode, _language, _language & "  " & ChrW(&H25BE))
        TextRenderer.DrawText(g, langText, _font, New Rectangle(lr.X + Dpi.S(3), 0, lr.Width, Height), _inkColor, flags)
        Dim copyText As String = If(DateTime.UtcNow < _copiedUntil, "Copied", "Copy")
        TextRenderer.DrawText(g, copyText, _font, cr, _inkColor, flags Or TextFormatFlags.HorizontalCenter)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h As Integer = If(LanguageRect().Contains(e.Location), 1, If(CopyRect().Contains(e.Location), 2, 0))
        If h <> _hover Then
            _hover = h
            Cursor = If(h = 2 OrElse (h = 1 AndAlso Not ReadOnlyMode), Cursors.Hand, Cursors.Default)
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = 0
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button <> MouseButtons.Left Then Return
        If LanguageRect().Contains(e.Location) AndAlso Not ReadOnlyMode Then
            RaiseEvent LanguageClicked(Me, EventArgs.Empty)
        ElseIf CopyRect().Contains(e.Location) Then
            RaiseEvent CopyClicked(Me, EventArgs.Empty)
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Dispose()
            _font.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
