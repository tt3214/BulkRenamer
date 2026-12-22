# Bulk File Renamer: testing record

Only results that were actually observed are recorded here.

## Environment
| | |
|---|---|
| OS | Windows 11 Home 26H2 (build 26300) |
| Date | 2026-12-20 |

## Automated tests
`cd tests; dotnet run -c Release`: 68 passed, 0 failed (also run by `tools/Build-Release.ps1` for the release build).
All file tests use temp folders the test creates and deletes.
- Names: find and replace (case and match case), prefix and suffix, numbering (digits, start, before and after, separator), case modes, remove characters, tidy spaces, extension keep, lowercase and change, dotfiles, rule order, rule validation, reserved names, file filter, natural sort.
- Planner: unchanged files, filter, numbering order by name and date, duplicates (also different letter case), names that already exist (file, hidden file, sub-folder name, filtered-out file), swap made by rules, case-only change, invalid characters (including `\` and `/`), reserved, empty, trailing dot or space, too long name and path, bad rules.
- Engine on real files: simple rename, swap, three-way cycle plus chain, case-only rename (a.txt to A.txt) and case-only swap, refusal to overwrite, sub-folder name clash, sub-folder contents untouched, missing source, path characters, duplicate targets, missing folder, a locked file failing midway (full rollback, contents intact), locked file during a swap (no temp files left), locked first file, read-only files, modified date kept.
- Undo restores exact names and contents (including after a swap); refuses safely if an old name is taken; a locked file during undo rolls back.
- Folder scan (hidden and system files skipped, sub-folders counted), folder guard (Windows, Program Files, drive root), sample data, two whole-flow runs (60 files, and a date reorder) with undo.

## Real app (2026-12-20)
Driven with Windows messages against a temp folder of dummy files (one.JPG, two.jpg, three.jpg, notes.txt, and a sub-folder with a file).
- [x] Opened with the folder on the command line. Filter `*.jpg` and prefix `Trip_`: button read "Rename 3 files". Confirmation dialog "Rename 3 files?" appeared, and nothing had changed on disk while it was open.
- [x] After Yes: Trip_one.JPG, Trip_three.jpg, Trip_two.jpg renamed, notes.txt and the sub-folder file untouched, content intact.
- [x] Undo last rename put the three original names back.
- [x] With an existing Trip_one.JPG outside the batch, the preview marked one.JPG with "Name already in use in this folder", and the Rename button was disabled.
- [x] With two.jpg open in another process (locked): Rename failed, the error said two.jpg could not be renamed and that files already renamed were put back; the folder was unchanged.
- [x] Light and dark mode, with sample data (screenshots reviewed).

## Not tested
- [ ] Dragging a folder or files onto the window (code exists, not exercised).
- [ ] The Choose folder dialog, F5 refresh, "Use whole folder", Copy list (clipboard).
- [ ] Very large folders (thousands of files), network drives, OneDrive folders, paths near 260 characters on disk.
- [ ] Rolling back when a rollback step itself fails (only the message path exists).
- [ ] Windows 10. High DPI (150 % and above). Screen readers. Small screens (the window is about 1000 by 700 pixels).
