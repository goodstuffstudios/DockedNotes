# Changelog

All notable changes to DockedNotes. Newest first.

## 3.5 - 2027-01-01

_DockedNotes 3.5 adds code blocks with syntax colours, Markdown blocks that show your Markdown formatted, and Markdown shortcuts while you type in text blocks._

### Code blocks

- New block type: Code block, from the + in a note header or from Add below and Add to the right when you right-click a block's grip.
- Code is shown in a fixed-width font on a slightly shaded background, with colours for keywords, types, strings, comments, numbers and more. Colours suit light and dark note backgrounds.
- Choose the language from the strip above the code: C#, VB.NET, Python, JavaScript, TypeScript, JSON, SQL, HTML, XML, CSS, PowerShell, Bash, C, C++, Java, Go, Rust, YAML or plain text. A new code block starts with the language you picked last.
- Copy, on the right of the strip, copies the whole code, or just the selection.
- Tab indents, and indents every selected line; Shift+Tab takes the indent away. Enter keeps the indent of the line above, and adds one after an opening bracket (or a colon in Python and YAML).
- Pasting always pastes plain text. Undo and redo (Ctrl+Z, Ctrl+Y) work on the text, not on the colours.
- Code blocks are saved as plain UTF-8 .txt files.

### Markdown blocks

- New block type: Markdown block. It keeps your Markdown as you wrote it and shows it formatted when you're not editing it.
- Shown formatted: headings (# and underlined with === or ---), bold, italic, strikethrough, inline code, bullet and numbered lists (nested too), task lists with [ ] and [x], quotes, links, horizontal rules, tables, and fenced code blocks with colours for the language named after the ```.
- Click the block to edit its Markdown. The caret lands on the line you clicked. Click anywhere else to see it formatted again.
- While editing: Enter continues a list (and Enter on an empty item ends it), Tab and Shift+Tab indent list items, and Ctrl+B and Ctrl+I put ** or * around the selected words.
- Ctrl+click a link in the formatted view to open it in your browser.
- Markdown blocks are saved as plain .md files.

### Markdown shortcuts in text blocks

- In ordinary text blocks, type # and a space for a heading (## and ### for smaller ones), - or * and a space for a bullet list, 1. and a space for a numbered list, and > and a space for a quote.
- Wrap words in ** for bold, * or _ for italic, ` for code and ~~ for strikethrough. The marks disappear when you type the closing one.
- Enter on an empty list item or quote ends it, and Enter at the end of a heading starts a normal line.
- Ctrl+Z straight after a shortcut puts the marks back exactly as you typed them.
- Untick Markdown shortcuts while typing in the settings menu to turn them off.

### Turn into, and dropped files

- Right-click a text block's grip and choose Turn into to make it a text block, code block or Markdown block. The text stays; a text block with colours or styles asks first, since those become plain text. A Markdown block turned into a text block keeps its formatting, and a code block keeps its colours.
- A dropped .md file becomes a Markdown block, and a dropped code file (.cs, .vb, .py, .js, .ts, .sql, .ps1, .sh, .json, .xml, .css, .html and more) becomes a code block in its language.
- The block menu now groups its add choices under Add below and Add to the right.

### Good to know

- Code and Markdown blocks are protected by Protect notes like every other block.
- They are stored as text blocks with a format added, so DockedNotes 3.4 and earlier still open your notes and show these blocks as plain text. If an older version edits one, 3.5 reads it back as plain text.

---

## 3.4 - 2026-12-31

_DockedNotes 3.4 lets you encrypt your notes on disk, makes long text blocks easier to read, fixes sliding for top and bottom docks, and lets you choose what brings a slid-away note back out._

### Protect your notes

- New Protect notes setting in the settings menu, with three choices: Off (the default, nothing changes), With my Windows account, and With a password.
- Protection covers the text of every note, to-do lists, images, and the list of notes with their titles and previews. settings.json stays readable, since it holds no note content.
- With my Windows account, notes are encrypted with Windows' own protection for your account (DPAPI). Nothing changes day to day, but anyone who copies the data folder or signs in as someone else sees only scrambled data.
- With a password, DockedNotes asks for it every time it starts and your notes stay locked until you enter it. Notes are encrypted with AES-256-GCM, using a key made from your password (PBKDF2 with SHA-256, 600,000 rounds). The password itself is never saved. If you forget it, your notes can't be recovered.
- Change password... sets a new password straight away, without rewriting your notes.
- Switching converts the notes you already have. Each file is written to a temporary copy, checked, and only then swapped in, so a crash or power cut can't lose a note. A switch that was cut short finishes the next time DockedNotes starts. Turning off the password lock asks for your password first, and if any file can't be converted, everything is put back and nothing changes.
- If notes protected with a Windows account are opened while signed in as someone else, or the password settings file is missing, DockedNotes says so and closes without changing anything, instead of starting with an empty list.
- Search, copying and saving images, and dragging images out of a note work as before. A dragged-out protected image is a plain temporary copy, deleted when DockedNotes closes.
- Backups: a password-protected folder opens on any PC with your password (copy the whole folder, including protection.json). A folder protected with your Windows account only opens under that account on that PC, so turn protection off or switch to a password before reinstalling Windows or moving to a new PC.
- Reset DockedNotes also turns protection off.
- Notes are now always saved through a temporary file that replaces the old one in one step, with protection on or off, so a crash in the middle of a save can't leave a half-written note.

### Show more and Show less

- Clicking Show more on a long text block now scrolls the list so the whole expanded block is in view. If it is taller than the window, its top is shown.
- Clicking Show less at the bottom of a block keeps the bar under your pointer and keeps the collapsed block in view, instead of leaving the list scrolled further down.

### Top and bottom docks

- A note docked to the top or bottom (full width) now slides up or down into that edge, instead of sliding sideways like a left dock. Its strip, slide grips and peek tab now sit along the top or bottom edge, and the tab's arrow points down from a top dock and up from a bottom dock.

### Choose what brings a note back out

- Two new choices in the settings menu, Click to slide out and Hover to slide out, set whether the whole strip of a slid-away note responds or only the round peek tab. Both start at Anywhere on the strip, so nothing changes unless you pick Peek tab only.
- With Peek tab only, a click or hover on the strip is ignored: the note stays put and doesn't come forward. The grip inside the shown note still slides it away as before. Hover to slide out is greyed out unless auto-hide is on.

### About window

- The About window describes the new slide-out choices, how top and bottom docks slide, and what Show more and Show less do.
- A new Protecting your notes section explains the two kinds of protection, and Your data stays yours now says what a backup of a protected folder needs.

---

## 3.3 - 2026-12-26

_DockedNotes 3.3 adds a peek tab for slid-away notes, a setting for how much of the note stays visible, pasting straight into notes, and confirmation prompts that keep your place._

### Peek tab

- When a note slides into the screen edge, a small round tab with an arrow now sits beside it. It stays above every other window, so a hidden note is always easy to find.
- Click the tab to bring the note back out with the usual slide. In auto-hide mode, hovering over the tab works too.
- In "Behind other windows" mode, a note that slides out now comes up in front of your other windows, then settles back behind them once it slides away again. Before, it slid out behind them.

### Edge strip width

- New Edge strip width setting in the settings menu: choose how much of the note stays visible when it has slid away, from Hairline (1 px) to Wide.
- The grip inside the note keeps its full width, so it stays easy to click when you want to slide the note away.

### Paste into notes

- Click a note's header and press Ctrl+V (or Shift+Insert) to paste what you copied as new blocks at the end of the note.
- Right-click a note's header, or an empty part of a block, and choose Paste to do the same. From a block, the new blocks go right below it.
- Pasting understands the same things as dragging in: copied pictures, image files copied in Explorer, text files, images copied from a browser, and plain text. Each becomes its own block, in order.
- A collapsed note opens when you paste into it. Locked notes ignore pastes.

### Confirmation prompts

- Prompts such as deleting a block or resetting DockedNotes now use a small window that matches your theme.
- Closing a prompt puts the cursor back where you were typing, and the note no longer slides away or drops behind other windows while a prompt is open.
- Reset defaults to Cancel, so pressing Enter can't wipe your notes by accident.

### Fixes

- Dragging a shortcut, zip, program or folder over a slid-away note no longer slides it out. Only things a note can use, pictures and text files, do.
- The About window describes the peek tab, the strip width setting and pasting.

---

## 3.2.1

_DockedNotes 3.2.1 makes the taskbar button work with docked notes and brings the calendar and About window in line with the app._

### Taskbar button

- Clicking the taskbar button now slides a docked note out of the screen edge, and clicking it again slides it back in. Before, the thin strip dropped into the taskbar and popped back up without sliding out.

### Calendar

- Days that have notes are now shown in bold in the calendar, as well as with a small dot.

### About window

- The feature summary is up to date: note options, the taskbar button, Remember position, the strip ignoring text selections, and what happens when a window ends up off-screen. The mention of an opacity slider was removed, since the slider is hidden.

---

## 3.2

_DockedNotes 3.2 makes dragging things into your notes work from more places, adds WebP pictures, and fixes a few annoyances._

### Drag in from anywhere

- Images dragged from a web browser now drop into a note, including pictures the browser only offers as a link or as data.
- Text files (.txt, .md, .log, .csv, .json, .rtf and similar) and selected text can now be dropped into a note. Dropping on a text block inserts the text where the caret line shows; dropping anywhere else creates a new text block.
- Dropping on the note's empty space or footer now works the same as dropping between blocks.
- Dragging an image out of a note and back onto one no longer adds a copy.

### The strip stays put while you select text

- A text selection in another app that spills onto the docked strip no longer slides the note out. Dragging a file or picture onto the strip still slides it out, so you can drop it.

### WebP pictures

- WebP images (still and animated) can now be added, dropped, viewed and saved, even on Windows editions without the WebP codec.

### Fixes

- Adding an image no longer opens a second file window after the first one closes.
- Clicking anywhere outside an image label while editing it now finishes the edit, including clicks on the picture, the grip or the note background.

---

## 3.1

_DockedNotes 3.1 brings stability improvements, smoother column resizing, and cleaner drag-and-drop interactions to your desktop sticky notes._

### Side-by-side layouts now save reliably

- Fixed an issue where blocks placed side by side would reset to a single column after reloading the app.
- Improved layout recovery to automatically clean up broken row alignments, oversized rows (over 3 columns), and uneven column widths.

### Smoother resizing and drag-and-drop

- Column dividers are now much more responsive, offering smoother dragging, proper hover highlights, and no visual stretching while resizing.
- Eliminated visual tearing and half-rendered frames when resizing notes or dragging dividers.
- The drop guide line now appears clearly above your note blocks instead of getting hidden behind them.
- Dragging a block into an existing row now targets the exact column under your cursor rather than defaulting to the far-left block.

### Row management and file fixes

- Moving a block up or down now moves the entire row together, and moving a block to its own row keeps the remaining columns intact.
- Restored the underscore formatting for saved image attachments ({note}_{block}.ext).

### Reduced screen flicker when hiding notes

- Fixed a visual flash on the desktop and open windows that occurred when clicking outside a note while using "behind other windows" mode.
- Notes using hover auto-hide now begin hiding immediately as soon as you click away from them.
