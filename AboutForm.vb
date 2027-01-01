Imports System.Diagnostics
Imports System.Drawing
Imports System.Reflection
Imports System.Windows.Forms

''' <summary>About dialog with a built-in readme. Uses FormEX so it matches the main window.</summary>
Friend Class AboutForm
    Inherits FormEX

    Private ReadOnly _theme As AppTheme
    Private ReadOnly _readme As RichTextBox

    Public Sub New(theme As AppTheme)
        MyBase.New()
        _theme = theme

        Text = "About DockedNotes"
        Font = New Font("Segoe UI", 9.0F)
        Icon = AppIcon.CreateIcon()
        CustomIcon = AppIcon.CreateBitmap(64)
        StartPosition = FormStartPosition.CenterParent
        ShowInTaskbar = False
        Resizable = False
        ShowMinimizeButton = False
        TopMost = True            ' stays visible even if the owner sits behind other windows
        ClientSize = New Size(Dpi.S(460), Dpi.S(560))

        TitleBarColor1 = theme.TitleStart
        TitleBarColor2 = theme.TitleEnd
        BorderColor = theme.Border
        BackColor = theme.Surface

        ' ---- header block ----
        Dim header As New Panel() With {.Dock = DockStyle.Top, .Height = Dpi.S(78), .BackColor = theme.Surface}
        Dim logo As New PictureBox() With {
            .Image = AppIcon.CreateBitmap(128), .SizeMode = PictureBoxSizeMode.Zoom,
            .Size = New Size(Dpi.S(52), Dpi.S(52)), .Location = New Point(Dpi.S(10), Dpi.S(14)),
            .BackColor = Color.Transparent}
        Dim title As New Label() With {
            .Text = "DockedNotes", .Font = New Font("Segoe UI", 18.0F, FontStyle.Bold),
            .ForeColor = theme.Ink, .AutoSize = True, .Location = New Point(Dpi.S(70), Dpi.S(8))}
        Dim ver As Version = Assembly.GetExecutingAssembly().GetName().Version
        Dim subtitle As New Label() With {
            .Text = "Version " & If(ver Is Nothing, "3.0", ver.ToString(3)) & "  -  notes that dock to your screen edge",
            .Font = New Font("Segoe UI", 9.0F), .ForeColor = theme.Muted, .AutoSize = True,
            .Location = New Point(Dpi.S(72), Dpi.S(46))}
        header.Controls.Add(logo)
        header.Controls.Add(title)
        header.Controls.Add(subtitle)

        ' ---- footer buttons ----
        Dim footer As New Panel() With {.Dock = DockStyle.Bottom, .Height = Dpi.S(52), .BackColor = theme.Surface}
        Dim btnFolder As Button = MakeButton("Open data folder", False)
        Dim btnClose As Button = MakeButton("Close", True)
        btnFolder.Location = New Point(Dpi.S(8), Dpi.S(10))
        AddHandler footer.Resize,
            Sub(s, e) btnClose.Location = New Point(footer.ClientSize.Width - btnClose.Width - Dpi.S(8), Dpi.S(10))
        AddHandler btnClose.Click, Sub(s, e) Close()
        AddHandler btnFolder.Click, AddressOf OpenDataFolder
        footer.Controls.Add(btnFolder)
        footer.Controls.Add(btnClose)
        AcceptButton = btnClose
        CancelButton = btnClose

        ' ---- readme ----
        Dim frame As New PanelEX() With {
            .Dock = DockStyle.Fill, .BackColor = Color.White, .BorderColor = theme.CardBorder,
            .Padding = New Padding(Dpi.S(10), Dpi.S(8), Dpi.S(6), Dpi.S(8))}
        _readme = New RichTextBox() With {
            .Dock = DockStyle.Fill, .ReadOnly = True, .BorderStyle = BorderStyle.None,
            .BackColor = Color.White, .ForeColor = Color.FromArgb(55, 50, 40),
            .Font = New Font("Segoe UI", 9.5F), .DetectUrls = True, .TabStop = False}
        AddHandler _readme.LinkClicked, AddressOf Readme_LinkClicked
        frame.Controls.Add(_readme)
        BuildReadme()

        ' Add My Section

        _readme.AppendText(vbLf)
        Dim footerStart As Integer = _readme.TextLength
        Dim footerText As String = $"Built and maintained by goodstuffstudios, {Date.Now.Year}" & vbLf & "https://github.com/goodstuffstudios"

        _readme.AppendText(footerText)
        _readme.Select(footerStart, footerText.Length)
        _readme.SelectionAlignment = HorizontalAlignment.Center
        _readme.SelectionFont = New Font(_readme.SelectionFont, FontStyle.Bold)

        ' Reset selection and scroll back to the top
        _readme.Select(0, 0)
        _readme.ScrollToCaret()

        ' End My Section

        ' Fill first, then top/bottom, so docking lays the edges out before the fill.
        Controls.Add(frame)
        Controls.Add(footer)
        Controls.Add(header)
    End Sub

    Private Function MakeButton(text As String, primary As Boolean) As Button
        Dim b As New Button() With {
            .Text = text, .FlatStyle = FlatStyle.Flat, .Size = New Size(Dpi.S(140), Dpi.S(32)),
            .Cursor = Cursors.Hand, .UseVisualStyleBackColor = False}
        b.FlatAppearance.BorderColor = _theme.Border
        b.FlatAppearance.BorderSize = 1
        If primary Then
            b.BackColor = _theme.Accent
            b.ForeColor = Color.White
            b.FlatAppearance.BorderSize = 0
        Else
            b.BackColor = Color.White
            b.ForeColor = _theme.Ink
        End If
        Return b
    End Function

    Private Sub OpenDataFolder(sender As Object, e As EventArgs)
        Try
            Process.Start(New ProcessStartInfo(AppPaths.Root) With {.UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show(Me, "Could not open " & AppPaths.Root, "DockedNotes",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)
        End Try
    End Sub

    Private Sub Readme_LinkClicked(sender As Object, e As LinkClickedEventArgs)
        If String.IsNullOrWhiteSpace(e.LinkText) Then Return

        Try
            Process.Start(New ProcessStartInfo(e.LinkText) With {
            .UseShellExecute = True
        })
        Catch ex As Exception
            ' Fallback if no default browser is configured or blocked
            MessageBox.Show($"Could not open link: {e.LinkText}", "DockedNotes", MessageBoxButtons.OK, MessageBoxIcon.Information)
        End Try
    End Sub

    ' ---------------------------------------------------------
    ' Readme content
    ' ---------------------------------------------------------

    Private Sub Heading(text As String)
        _readme.SelectionStart = _readme.TextLength
        _readme.SelectionFont = New Font("Segoe UI", 11.0F, FontStyle.Bold)
        _readme.SelectionColor = _theme.Ink
        _readme.AppendText(text & vbLf)
    End Sub

    Private Sub Body(text As String)
        _readme.SelectionStart = _readme.TextLength
        _readme.SelectionFont = New Font("Segoe UI", 9.5F)
        _readme.SelectionColor = Color.FromArgb(55, 50, 40)
        _readme.AppendText(text & vbLf & vbLf)
    End Sub

    Private Sub Bullets(ParamArray items() As String)
        _readme.SelectionStart = _readme.TextLength
        _readme.SelectionFont = New Font("Segoe UI", 9.5F)
        _readme.SelectionColor = Color.FromArgb(55, 50, 40)
        For Each it As String In items
            _readme.AppendText("  -  " & it & vbLf)
        Next
        _readme.AppendText(vbLf)
    End Sub

    Private Sub BuildReadme()
        Heading("What is DockedNotes?")
        Body("A lightweight notepad application that stays hidden until you need it, " &
         "snaps to any edge or corner of your screen, and slides out of sight when you're done.")

        Heading("Getting started")
        Bullets("Click + (or press Ctrl+N) to create a note, then click inside and start typing.",
            "Notes expand automatically as you write. Double-click any note header to collapse or expand it—if a note opens near the bottom of your screen, the list scrolls gently so you can see it right away.",
            "Every note shows when it was created; turn that off per note in its options.",
            "You don't have to save manually, your work saves automatically the moment you pause typing.")

        Heading("Blocks, to-do lists, images and note options")
        Bullets("A note is a stack of blocks: text blocks, code blocks, Markdown blocks, to-do lists, and image blocks. Use the + in a note header (or right-click any block's grip) to add one.",
            "To-do lists give you clickable checkboxes that match your note's accent colour. Press Enter while typing to add a new task below, Backspace on an empty line to remove it, or use the Up and Down arrows to jump between items.",
"Add images (PNG, JPEG, GIF, BMP and WebP, including animated GIF and WebP) from a file, from the clipboard, by dragging image files onto the note, or by dragging a picture straight out of your web browser.",
            "Paste straight into a note: click its header and press Ctrl+V, or right-click the header or an empty part of a block and choose Paste. Copied pictures, image files, text files and text each become their own block, at the end of the note or right below the block you clicked.",
            "Drag text files (.txt, .md, .csv, .rtf and similar) or selected text from another app onto a note. Drop it on the words of a text block to insert it right there; drop it anywhere else (beside, above or below a block) to get a new text block. A dropped .md file becomes a Markdown block, and a code file (.cs, .py, .js, .sql and similar) becomes a code block in its language.",
            "Place up to three blocks side by side. Drag the thin divider between columns to resize them, or double-click it to even them out.",
            "Double-click an image or GIF to view it full size. Drag an image directly out of a note block or the full-size viewer into another application, or right-click it to copy or save a copy to disk.",
            "Right-click an image block and choose Add label... to give it a short caption (which is also used as the default filename when saving); click the caption later to edit it.",
            "The gear in a note header opens that note's options: rename, star, pin, group, transfer to another date, accent colour, background, text size, created date, lock (read-only), collapse, move up or down, and delete.")

        Heading("Re-arranging blocks")
        Bullets("Grab a block by the dotted grip on its left and drag it. While you drag, every block shrinks to a slim row so they are easy to target.",
            "Drop on the middle of another block to swap places with it; the other block slides into the gap as you go.",
            "Hover the top or bottom edge of a block to start a new row above or below it, or its right edge to create a new column beside it. A line shows where it will land.",
            "Use the top edge of the first block or the bottom edge of the last block to move a block to the very start or end. Press Esc while dragging to cancel and put everything back.",
            "Right-click the grip area for more: move row up or down, move to its own row, add a block below or to the right, paste what you copied right below, or turn a text block into a code or Markdown block (and back).")

        Heading("Long text")
        Bullets("A text block with a lot of text shows a fixed-height window of it, with a slim scrollbar on the right.",
            "Click Show more (above or below the text) to expand it and scroll the whole block into view, and Show less to fold it back up without losing your place.",
            "An expanded block stops growing at about two-thirds of the screen height and scrolls inside itself, so it can never push the rest of your notes out of reach.",
            "The mouse wheel scrolls the text inside a folded or very long block; over a block that fits completely, the wheel scrolls the whole list.")

        Heading("Formatting your text")
        Bullets("Right-click inside a text block for formatting: text colour, highlight, bold, italic, underline, undo and redo, cut, copy, paste and select all.",
            "Text Color and Highlight each offer a few ready-made colours plus Custom... to pick any colour you like. Select the text first, then choose the colour.",
            "Choose Default (text) or None (highlight) to remove a colour again, or Clear all colors and highlights to wipe every manual colour from that block's text in one go.",
            "Right-click inside a to-do item for quick editing tools (cut, copy, paste, undo) or to search for your selected text.")

        Heading("Markdown shortcuts")
        Bullets("While you type in a text block, a few Markdown marks format the text for you: # and a space make a heading (## and ### for smaller ones), - or * and a space start a bullet list, 1. and a space a numbered list, and > and a space a quote.",
            "Wrap words in ** for bold, * or _ for italic, ` for code and ~~ for strikethrough: the marks disappear as you type the closing one.",
            "Press Enter on an empty list item or quote to end it. Pressing Ctrl+Z straight after a shortcut puts back the marks exactly as you typed them.",
            "Don't want them? Untick Markdown shortcuts while typing in the settings menu.")

        Heading("Code blocks")
        Bullets("A code block uses a fixed-width font and colours code by language: C#, VB.NET, Python, JavaScript, TypeScript, JSON, SQL, HTML, XML, CSS, PowerShell, Bash, C, C++, Java, Go, Rust, YAML or plain text. Click the language name above the code to change it. A new code block starts with the language you picked last.",
            "Copy, on the right of that strip, copies the whole code (or just the selection).",
            "Tab indents, and with several lines selected it indents them all; Shift+Tab takes the indent away. Enter keeps the indent of the line above.",
            "Code is saved as a plain UTF-8 text file, so what you paste is exactly what you get back.")

        Heading("Markdown blocks")
        Bullets("A Markdown block keeps your Markdown text as it is and shows it formatted: headings, bold, italic, strikethrough, lists, task lists, quotes, links, tables, horizontal rules and code blocks with colours.",
            "Click the block to edit the Markdown text (the caret lands on the line you clicked), and click anywhere else to see it formatted again.",
            "While editing, Enter continues a list, Tab and Shift+Tab indent list items, and Ctrl+B and Ctrl+I put ** or * around the selected words.",
            "Ctrl+click a link in the formatted view to open it in your browser.",
            "The block is saved as a plain .md file, so you can open it in any Markdown app.")

        Heading("Searching your notes")
        Bullets("Press Ctrl+F (or click the magnifier) and start typing. Notes without a match hide, and every match across your titles, text blocks, and to-do lists is marked in yellow.",
            "By default, search looks across all dates so older notes are always easy to find. Click the calendar icon on the right edge of the search bar to limit your search to the selected date only.",
            "Press Enter to jump to the next match and Shift+Enter for the previous one (F3 and Shift+F3 work too). The current match turns orange, collapsed notes open on their own, and the list scrolls to it.",
            "The box shows how many matches there are and which one you are on.",
            "Search marks are only drawn over your text. They are never saved into a note, and they disappear when you edit that text or close the search with Esc.")

        Heading("Dates, pinned notes, priority and groups")
        Bullets("By default, DockedNotes shows today's notes alongside any pinned notes so your workspace stays fresh every day.",
            "Click the calendar button on the toolbar to jump to any date (days with notes are shown in bold with a small dot), switch back to Today, or view All dates.",
            "Click the pin icon next to the star in a note's header to keep that note visible across every date.",
            "Need to move a note to another day? Open its gear menu (or right-click its header) and choose Transfer to date...",
            "Click the star in a note's header to mark it as a priority note; click it again to remove the star.",
            "Open a note's gear menu and choose Group to file it under a name of your own, or use the funnel button on the toolbar to arrange and filter by priority, group, or show everything.")

        Heading("Keyboard shortcuts")
        Bullets("Ctrl+N  -  Create a new note",
            "Ctrl+F  -  Search across your notes (press Esc to close search)",
            "Enter / Shift+Enter or F3 / Shift+F3  -  Next / previous search match",
            "Ctrl+B / Ctrl+I / Ctrl+U  -  Bold, italic, and underline (in Markdown text, ** or * around the selection)",
            "Ctrl+Z / Ctrl+Y  -  Undo and redo",
            "Tab / Shift+Tab (inside a code or Markdown block)  -  Indent or unindent the line or the selected lines",
            "Ctrl+V  -  Paste into a text block while typing, or click a note header first to paste anything you copied as new blocks",
            "Enter / Backspace / Up / Down (inside a to-do list)  -  Add, remove, or move between tasks")

        Heading("Docking and snapping")
        Bullets("Use the dock button on the toolbar to snap to a screen edge or corner (click the centre cell to undock).",
            "Drag the window near any edge to snap it into place; DockedNotes remembers your preferred positioning.",
            "Side docks stretch to full screen height, while top and bottom docks span full width and slide up or down into their edge.",
            "When docked, you can resize the window using any of its open sides.")

        Heading("Sliding out of the way")
        Bullets("The arrow button in the title bar slides the note into the screen edge right away.",
            "When the note has slid away, a small round tab with an arrow sits beside it. It stays above every other window, so you can always find it.",
            "Auto-hide at screen edge: a docked window tucks away by itself and slides back out when you hover over its tab or its strip.",
            "Manual slide-in and slide-out: nothing happens on hover. Click the tab or the strip to bring the note back out, or click the grip along its inner edge to slide it away again. The tray icon works too.",
            "Choose Click to slide out and Hover to slide out in the settings menu to decide whether the whole strip brings the note back out or only the round tab. With Peek tab only, clicks and hovers on the strip are ignored.",
            "Choose Edge strip width in the settings menu to set how much of the note stays visible when it has slid away, from Hairline to Wide.",
            "In 'Behind other windows' mode, a note that slides out comes up in front of your other windows, then settles back behind them once it slides away again.",
            "Selecting text in another app never pulls a hidden note out, even if your mouse passes over it. Dragging a file or picture onto the tab or the strip does, so you can drop it in.",
            "When the taskbar button is shown, clicking it slides a docked note out, and clicking it again slides it back in.")

        Heading("Window behaviour, tray, and taskbar")
        Bullets("Use 'Always on top' (or the pin button) to keep your notes floating above other windows.",
            "Choose 'Behind other windows' to keep DockedNotes behind other applications and above your wallpaper like a desktop widget.",
            "Untick 'Show taskbar button' to declutter your taskbar while keeping your notes visible.",
            "Tick 'Remember position' to have DockedNotes open where you last left it.",
            "If the taskbar button is hidden, minimising sends the app to your system tray and you can click the tray icon to bring it back.",
            "Enable 'Close button hides to tray' if you want the X button to hide the app instead of closing it. Use Exit in the menu or tray to quit completely.")

        Heading("Launch at startup")
        Body("Tick 'Start with Windows' in the settings menu to have DockedNotes ready when you sign in. " &
         "It launches quietly in the background. Untick it anytime to turn this off.")

        Heading("Make it yours")
        Bullets("Customise your space with six colour themes, rounded corners, and per-note accent colours, backgrounds and text sizes.",
            "Click the gear icon in the title bar to tweak your settings.")

        Heading("Protecting your notes")
        Bullets("Settings > Protect notes encrypts your notes on disk: their text, to-do lists, images, and the list of notes with their titles. It is off unless you turn it on.",
            "With my Windows account: nothing changes day to day. Your notes open by themselves while you're signed in to Windows. Anyone who copies the data folder, or signs in as someone else, sees only scrambled data.",
            "With a password: DockedNotes asks for your password every time it starts, and your notes stay locked until you enter it. If you forget it, your notes can't be recovered, and nobody can reset it. Use Change password... in the same menu to pick a new one.",
            "Turning protection on or off, or switching between the two, converts the notes you already have in one go. Turning off the password lock asks for your password first.",
            "Search, copying and saving images, and dragging images out of a note all work as before. A saved or dragged-out image is a normal picture file. For a drag, DockedNotes makes a temporary plain copy and deletes it when it closes.",
            "If an administrator resets your Windows password (rather than you changing it yourself), notes protected with your Windows account may no longer open. If that could happen to you, choose the password option instead.")

        Heading("Your data stays yours")
        Body("Your notes are saved locally as standard .rtf files, .txt files for code blocks, .md files for Markdown blocks, .todo checklists, and images, alongside your application settings and index, right here:" & vbLf & AppPaths.Root & vbLf &
         "Nothing is uploaded to the cloud; everything stays on your PC. Back up your notes anytime simply by copying that folder. " &
         "Notes from the earlier EdgeNotes name are copied over automatically the first time DockedNotes starts.")
        Bullets("Code and Markdown blocks are protected like every other block.",
            "With Protect notes on, the note files and the note list are encrypted. settings.json (window position, theme and other settings, no note content) stays readable.",
            "A backup of a password-protected folder opens on any PC with your password, as long as you copy the whole folder, including protection.json.",
            "A backup protected with your Windows account only opens under the same Windows account on the same PC. Before you reinstall Windows or move to a new PC, turn protection off or switch to a password, then make your copy.")

        BoldText(AppPaths.Root)

        Heading("Starting fresh")
        Body("Go to Settings > Reset DockedNotes to wipe all notes and settings and return the app to its default state, with protection turned off. " &
         "This action can't be undone.")

        Heading("Quick fixes")
        Bullets("Lost your window? Look for the round tab at the edge of your screen, or click the DockedNotes icon in your system tray.",
                "Window off-screen after unplugging a monitor? A docked window moves back on its own, and a window that would open off-screen opens in the middle of your screen the next time DockedNotes starts. Reset is the last resort.",
                "App won't open a second window? DockedNotes is designed to avoid duplicate launches so launching it again simply brings your active window to the front.")

        _readme.Select(0, 0)
        _readme.ScrollToCaret()
    End Sub

    Private Sub BoldText(target As String)
        Dim startIndex As Integer = _readme.Find(target, RichTextBoxFinds.None)
        If startIndex >= 0 Then
            _readme.Select(startIndex, target.Length)
            _readme.SelectionFont = New Font(_readme.SelectionFont, FontStyle.Bold)
        End If
    End Sub

End Class
