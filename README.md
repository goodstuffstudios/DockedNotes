<img src="Docs/ico.png" width="112" alt="DockedNotes icon">

# DockedNotes

A lightweight notes app for Windows that stays hidden until you need it, snaps to any edge or corner of your screen, and slides out of sight when you're done.

## Features

- **Docks anywhere.** Snap to any screen edge or corner. Side docks stretch to full height, and top and bottom docks span the full width.
- **Slides out of the way.** Auto-hide on hover, or slide in and out by hand. A small peek tab stays above every window, so a hidden note is always one click away. Choose whether the whole strip or only the tab brings it back, and how much of the note stays visible, from a 1 px hairline up.
- **Blocks, not just text.** Every note is a stack of text blocks, to-do lists and images (PNG, JPEG, GIF, BMP and WebP, including animated). Place up to three side by side and drag to rearrange.
- **Code and Markdown.** Code blocks with syntax colours for 18 languages, Markdown blocks that show your Markdown formatted, and Markdown shortcuts (# heading, - list, **bold**) while you type.
- **Drag in and paste from anywhere.** Drop images straight from a browser, image files, text files or selected text. Or click a note's header and press Ctrl+V.
- **Find things fast.** Search across every date, with matches highlighted. Pin, star and group notes, or jump to any day on the calendar.
- **Fits your desktop.** Always on top, or behind other windows like a desktop widget. Six colour themes, per-note accent colours, and system tray support.
- **Your data stays yours.** Notes are .rtf, .txt, .md, .todo and image files in `%LocalAppData%\DockedNotes`. Nothing is uploaded, and a backup is just a folder copy. Optionally encrypt them with your Windows account or a password.

## Screenshots

<div align="center">
  <table>
    <tr>
      <td><img src="Docs/DockedNotes%20(1).png" width="420" alt="DockedNotes Desktop 1" /></td>
      <td><img src="Docs/DockedNotes%20(2).png" width="420" alt="DockedNotes Desktop 2" /></td>
    </tr>
    <tr>
      <td><img src="Docs/DockedNotes%20(3).png" width="420" alt="DockedNotes Desktop 3" /></td>
      <td><img src="Docs/DockedNotes%20(4).png" width="420" alt="DockedNotes Desktop 4" /></td>
    </tr>
    <tr>
      <td><img src="Docs/DockedNotes%20(5).png" width="420" alt="DockedNotes Desktop 5" /></td>
      <td><img src="Docs/DockedNotes%20(6).png" width="420" alt="DockedNotes Desktop 6" /></td>
    </tr>
    <tr>
      <td><img src="Docs/DockedNotes%20(7).png" width="420" alt="DockedNotes Desktop 7" /></td>
      <td><img src="Docs/DockedNotes%20(8).png" width="420" alt="DockedNotes Desktop 8" /></td>
    </tr>
  </table>
</div>

## Requirements

- Windows 10 or 11
- .NET 8 Desktop Runtime

## Building from source

1. Open `DockedNotes.slnx` in Visual Studio 2022 (17.13 or later, for .slnx support).
2. Build and run. NuGet restores SkiaSharp automatically; it's used for WebP support.

[Download](https://github.com/goodstuffstudios/DockedNotes/releases/latest) · [Report a problem](https://github.com/goodstuffstudios/DockedNotes/issues) · [Buy me a coffee](https://ko-fi.com/goodstuffstudios)

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| Ctrl+N | New note |
| Ctrl+F | Search notes (Esc to close) |
| Enter / Shift+Enter, F3 / Shift+F3 | Next / previous match |
| Ctrl+B / Ctrl+I / Ctrl+U | Bold, italic, underline |
| Tab / Shift+Tab | Indent / unindent lines in a code or Markdown block |
| Ctrl+V | Paste into a block, or on a selected note header to add new blocks |

## Changelog

See [CHANGES.md](CHANGES.md).

## License

MIT. See [LICENSE](LICENSE).
