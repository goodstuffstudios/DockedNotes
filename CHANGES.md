# Changelog

All notable changes to DockedNotes, newest first.

---

## 3.4 — 2026-12-31

DockedNotes 3.4 lets you encrypt your notes on disk, makes long text blocks easier to read, fixes sliding for top and bottom docks, and lets you choose what brings a slid-away note back out.

### Protect your notes

New **Protect notes** setting in the settings menu, with three choices:

- **Off (default)** — Nothing changes.
- **With my Windows account** — Protects your notes using Windows Data Protection API (DPAPI).
- **With a password** — Encrypts your notes with a password that you choose.

Protection covers:

- The text of every note.
- To-do lists.
- Images.
- The list of notes, including their titles and previews.

`settings.json` remains readable because it contains no note content.

#### With my Windows account

- Notes are encrypted using Windows' built-in protection for your account (DPAPI).
- Nothing changes in day-to-day use.
- Anyone who copies the data folder or signs in as another user sees only encrypted data.

#### With a password

- DockedNotes asks for your password every time it starts.
- Your notes remain locked until you enter the password.
- Notes are encrypted using AES-256-GCM.
- The encryption key is derived from your password using PBKDF2 with SHA-256 and 600,000 rounds.
- Your password is never saved.
- If you forget your password, your notes cannot be recovered.

#### Changing and switching protection

- **Change password...** immediately sets a new password without rewriting your notes.
- Switching protection methods converts your existing notes.
- Each file is written to a temporary copy, verified, and only then replaced. This protects against data loss caused by a crash or power failure.
- An interrupted conversion automatically resumes the next time DockedNotes starts.
- Turning off password protection requires your current password.
- If any file cannot be converted, the entire operation is rolled back and nothing changes.

#### Protection and recovery

- If notes protected with a Windows account are opened by someone signed in as another user, DockedNotes displays a warning and closes without changing anything.
- The same happens if the password settings file is missing, rather than starting with an empty note list.
- Search, copying, saving images, and dragging images out of notes continue to work as before.
- Images dragged out of a protected note are plain temporary copies, automatically deleted when DockedNotes closes.

#### Backups and moving to another PC

- A password-protected folder can be opened on any PC using the correct password. Copy the entire folder, including `protection.json`.
- A folder protected with a Windows account can only be opened under that account on that PC.
- Before reinstalling Windows or moving to another PC, turn off Windows account protection or switch to password protection.

**Reset DockedNotes** also turns protection off.

#### Safer saving

Notes are now always saved through a temporary file that replaces the original in a single step, regardless of whether protection is enabled. This prevents a crash during saving from leaving a partially written note.

### Show more and Show less

- Clicking **Show more** on a long text block now automatically scrolls the list to bring the entire expanded block into view.
- If the expanded block is taller than the window, its top is brought into view.
- Clicking **Show less** at the bottom of a block now keeps the bar beneath your pointer and the collapsed block in view, instead of leaving the list scrolled further down.

### Top and bottom docks

Notes docked to the top or bottom of the screen (full width) now slide vertically into the screen edge instead of sliding sideways like left-docked notes.

- The strip, slide grips, and peek tab now sit along the top or bottom edge.
- The peek tab's arrow points down for a top dock and up for a bottom dock.

### Choose what brings a note back out

Two new settings let you choose how a slid-away note responds:

- **Click to slide out**
- **Hover to slide out**

Both default to **Anywhere on the strip**, so existing behaviour remains unchanged unless you choose **Peek tab only**.

With **Peek tab only**:

- Clicking or hovering over the strip is ignored.
- The note stays slid away and does not come forward.
- The grip inside the visible note continues to slide it away as before.

**Hover to slide out** is disabled unless auto-hide is enabled.

### About window

The **About** window now explains:

- The new slide-out behaviour settings.
- How top and bottom docks slide.
- What **Show more** and **Show less** do.
- A new **Protecting your notes** section covering both protection methods.
- The requirements for backing up a protected folder in **Your data stays yours**.

---

## 3.3 — 2026-12-26

DockedNotes 3.3 adds a peek tab for slid-away notes, a setting for how much of the note stays visible, pasting straight into notes, and confirmation prompts that keep your place.

### Peek tab

When a note slides into the screen edge, a small round tab with an arrow now appears beside it.

- The tab stays above every other window, making hidden notes easy to find.
- Click the tab to bring the note back out using the usual slide animation.
- In auto-hide mode, hovering over the tab works too.

### Behind other windows mode

- When a note slides out, it now comes in front of your other windows. Once it slides away again, it settles back behind them.
- Previously, the note slid out while remaining behind other windows.

### Edge strip width

New **Edge strip width** setting in the settings menu.

- Choose how much of a note remains visible when it slides away, from **Hairline (1 px)** to **Wide**.
- The grip inside the note keeps its full width, so it remains easy to click when you want to slide the note away.

### Paste into notes

You can now paste copied content directly into notes.

- Click a note's header and press `Ctrl+V` or `Shift+Insert` to paste new blocks at the end of the note.
- Right-click a note's header or an empty part of a block and choose **Paste**.
- When pasting from a block, new blocks are inserted directly below it.

Pasting supports the same content types as drag-and-drop:

- Copied pictures.
- Image files copied in File Explorer.
- Text files.
- Images copied from a web browser.
- Plain text.

Each item becomes its own block, preserving the order of the pasted content.

Additional behaviour:

- Collapsed notes automatically open when you paste into them.
- Locked notes ignore paste operations.

### Confirmation prompts

Prompts such as deleting a block or resetting DockedNotes now use a small window that matches your theme.

- Closing a prompt restores the cursor to where you were typing.
- Notes no longer slide away or drop behind other windows while a prompt is open.
- **Reset** now defaults to **Cancel**, preventing accidental deletion of your notes by pressing `Enter`.

### Fixes and improvements

- Dragging shortcuts, ZIP files, programs, or folders over a slid-away note no longer causes it to slide out.
- Only supported content, such as pictures and text files, triggers the slide-out behaviour.
- The **About** window now describes the peek tab, edge strip width setting, and pasting functionality.

---

## 3.2.1

DockedNotes 3.2.1 makes the taskbar button work with docked notes and brings the calendar and About window in line with the app.

### Taskbar button

Clicking the taskbar button now:

- Slides a docked note out of the screen edge.
- Slides it back in when clicked again.

Previously, the thin strip simply dropped into the taskbar and popped back up without sliding the note out.

### Calendar

- Days containing notes are now displayed in bold, in addition to the existing small dot indicator.

### About window

Updated the feature summary to reflect the current functionality:

- Note options.
- Taskbar button behaviour.
- Remember position.
- The strip ignoring text selections.
- Handling windows that end up off-screen.

Removed the mention of an opacity slider because the slider is hidden.

---

## 3.2

DockedNotes 3.2 makes dragging things into your notes work from more places, adds WebP pictures, and fixes a few annoyances.

### Drag in from anywhere

#### Images from web browsers

- Images dragged from a web browser can now be dropped into a note, including pictures that the browser only offers as a link or as data.

#### Text files and selected text

You can now drag text files and selected text into notes.

Supported file types include:

- `.txt`
- `.md`
- `.log`
- `.csv`
- `.json`
- `.rtf`
- Other similar text formats.

Dropping behaviour:

- **Onto a text block:** inserts the text at the current caret line.
- **Anywhere else:** creates a new text block.

Dropping onto the note's empty space or footer now works the same as dropping between blocks.

#### Dragging images out and back in

- Dragging an image out of a note and back onto the same note no longer creates a duplicate.

#### The strip stays put while you select text

- Selecting text in another application no longer causes a docked note to slide out when the selection extends onto its strip.
- Dragging a file or picture onto the strip still slides the note out, allowing you to drop the item.

### WebP pictures

WebP images, both still and animated, can now be:

- Added to notes.
- Dragged into notes.
- Viewed.
- Saved.

This also works on Windows editions without the WebP codec.

### Fixes

- Adding an image no longer opens a second file window after the first one closes.
- Clicking anywhere outside an image label while editing it now finishes the edit, including clicks on the picture, grip, or note background.

---

## 3.1

DockedNotes 3.1 brings stability improvements, smoother column resizing, and cleaner drag-and-drop interactions to your desktop sticky notes.

### Side-by-side layouts now save reliably

- Fixed an issue where blocks placed side by side would reset to a single column after reloading the app.
- Improved layout recovery to automatically clean up broken row alignments, oversized rows (more than three columns), and uneven column widths.

### Smoother resizing and drag-and-drop

- Column dividers are now more responsive, with smoother dragging and proper hover highlights.
- Eliminated visual stretching while resizing columns.
- Fixed visual tearing and half-rendered frames when resizing notes or dragging dividers.
- The drop guide line now appears clearly above note blocks instead of being hidden behind them.
- Dragging a block into an existing row now targets the exact column beneath your cursor instead of defaulting to the far-left block.

### Row management and file fixes

- Moving a block up or down now moves the entire row together.
- Moving a block to its own row keeps the remaining columns intact.
- Restored underscore formatting for saved image attachments (`{note}_{block}.ext`).

### Reduced screen flicker when hiding notes

- Fixed a visual flash on the desktop and open windows when clicking outside a note in **Behind other windows** mode.
- Notes using hover auto-hide now begin hiding immediately when you click away from them.
