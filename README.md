# Bulk File Renamer

Renames many files in one folder at once, with a live preview of every new name before anything changes.
Part of Windows Utility Hub. One small `.exe`, no administrator rights.

## What it does
Choose a folder (or drag a folder or some files onto the window). The list shows Current name, New name and a note.
Rules are applied to the name part only, in this order:
find and replace, remove characters, tidy spaces, change case, add prefix and suffix, add a number.
The extension is never changed unless you choose to make it lowercase or to change it.

Files are numbered in the order you pick: name (natural, so 2 comes before 10), or date modified.
"Only these files" filters the batch (`*.jpg; *.png`, or plain text such as `holiday`).

## Safety
- **Rename is switched off while any problem exists:** two files getting the same name, a name already used in the folder (by a file, hidden file or sub-folder), characters Windows does not allow (this includes `\` and `/`, so a file can never be moved to another folder), reserved names (CON, NUL, COM1...), empty names, names ending in a dot or space, and names or paths that are too long.
- Swaps and chains (a to b, b to a) work: files that depend on each other go through temporary names. Case-only changes (a.txt to A.txt) work the same way.
- A confirmation ("Rename 42 files?") is always shown.
- If a rename fails part way (for example a file is open in another program), everything already renamed is put back.
- **Undo last rename** restores the old names. The undo list is kept in memory only (nothing is written to disk) and is lost when the app closes. **Copy list** copies "old → new" lines.
- Only files directly in the chosen folder are renamed. Sub-folders and their contents, hidden and system files are left alone. Nothing is deleted and nothing is moved. Windows, Program Files and drive roots are refused.
- Existing files are never overwritten (`File.Move` fails instead, and the app checks first).

## Layout
`source/Core` holds all logic (rules, planner, rename/undo engine, folder guard) with no UI. `source/UI/MainForm.cs` is the window.
`WUH_SAMPLE=1` (or `problems`) shows made-up files, for website screenshots.

## Build and test
```powershell
cd source; dotnet build -c Release       # bin\Release\net48\BulkRenamer.exe
cd ..\tests; dotnet run -c Release       # unit tests; they create and delete their own temp folders
```

## Download and verify
- Download `BulkRenamer.exe` and `SHA256.txt` from the [latest release](https://github.com/tt3214/BulkRenamer/releases/latest).
- Check the file before running it: `(Get-FileHash .\BulkRenamer.exe -Algorithm SHA256).Hash` must equal the value in `SHA256.txt`.
- Or build it yourself from this source with the .NET SDK: `dotnet build source -c Release`, and run the tests with `dotnet run -c Release --project tests`.
- The exe is not code-signed yet, so Windows SmartScreen may warn on first run.

## Repository layout
- `source/`: the app. `tests/`: dependency-free test runner. `docs/`: testing notes. `assets/`: icon and screenshots.
- `shared/`: the window, theme and button code that every NeatExe tool compiles into its exe (an identical copy is in each tool's repository).

## More free Windows tools
Part of **[NeatExe](https://neatexe.com)**, a collection of free, portable Windows tools. See the [full list of tools](https://github.com/tt3214/windows-utility-hub), each open source with checksummed releases.

Tool page with download and checksum: https://neatexe.com/tools/bulk-renamer

## Licence
[MIT](LICENSE).
