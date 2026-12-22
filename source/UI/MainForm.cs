using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using BulkRenamer.Core;
using WUH.Shared;

namespace BulkRenamer.UI
{
    public sealed class MainForm : UtilityForm
    {
        private readonly StatusPanel _status;
        private readonly Label _folderName;
        private readonly Label _folderInfo;
        private readonly Button _chooseFolder;
        private readonly Button _wholeFolder;

        private readonly TextBox _find, _replace, _prefix, _suffix, _remove, _filter, _start, _separator, _newExt;
        private readonly CheckBox _matchCase, _tidy, _number;
        private readonly ComboBox _digits, _position, _case, _extension, _sort;

        private readonly ThemedListView _list;
        private readonly Button _rename, _undo, _copy;
        private readonly System.Windows.Forms.Timer _debounce = new System.Windows.Forms.Timer { Interval = 150 };
        private readonly ToolTip _tip = new ToolTip();
        private readonly Stack<UndoRecord> _undoStack = new Stack<UndoRecord>();

        private readonly bool _sample;
        private FolderListing _listing;
        private HashSet<string> _explicit; // set when the user dropped specific files
        private RenamePlan _plan;
        private List<RenameOp> _lastBatch = new List<RenameOp>();
        private bool _loading;                 // true while controls are being set by code
        private bool _bannerActive;            // keeps a "Renamed 42 files" message until the user changes something
        private bool _busy;

        public MainForm(string[] args) : base("Bulk File Renamer", "Rename many files at once. You see every new name before anything changes.", 940)
        {
            Subtitle.MaximumSize = new Size(ContentWidth - S(52), 0);

            // ── folder row ──
            var folderRow = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = new Padding(0, 0, 0, S(6)), MinimumSize = new Size(ContentWidth, 0) };
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(150)));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(170)));
            _chooseFolder = SecondaryButton("Choose folder…", 140);
            _chooseFolder.Margin = Padding.Empty;
            _chooseFolder.Click += (s, e) => ChooseFolder();
            var texts = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 0) };
            _folderName = new Label { Text = "No folder chosen", AutoSize = true, AutoEllipsis = true, MaximumSize = new Size(ContentWidth - S(340), 0), Font = new Font("Segoe UI Semibold", 9.75f), Margin = Padding.Empty, UseMnemonic = false };
            _folderInfo = new Label { Text = "Drag a folder or some files onto this window, or choose a folder.", AutoSize = true, MaximumSize = new Size(ContentWidth - S(340), 0), ForeColor = Theme.MutedText, Margin = Padding.Empty, UseMnemonic = false };
            texts.Controls.Add(_folderName);
            texts.Controls.Add(_folderInfo);
            _wholeFolder = SecondaryButton("Use whole folder", 160);
            _wholeFolder.Margin = Padding.Empty;
            _wholeFolder.Visible = false;
            _wholeFolder.Click += (s, e) => { _explicit = null; UpdateFolderLabels(); Replan(); };
            folderRow.Controls.Add(_chooseFolder, 0, 0);
            folderRow.Controls.Add(texts, 1, 0);
            folderRow.Controls.Add(_wholeFolder, 2, 0);
            Root.Controls.Add(folderRow);

            // ── rules ──
            var rules = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 0, 0, S(6)), MinimumSize = new Size(ContentWidth, 0) };
            rules.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ContentWidth / 2));
            rules.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ContentWidth - ContentWidth / 2));

            _find = Input(150, "Find");
            _replace = Input(150, "Replace with");
            _matchCase = Option("Match upper and lower case");
            _prefix = Input(110, "Add at the start");
            _suffix = Input(110, "Add at the end");
            _remove = Input(110, "Remove these characters");
            _tidy = Option("Tidy spaces");
            _filter = Input(100, "Only these files");
            _sort = Drop(240, new[] { "Name (1, 2, 10)", "Date modified, oldest first", "Date modified, newest first" }, "Number the files in this order");
            _case = Drop(130, new[] { "Keep as it is", "all lowercase", "ALL UPPERCASE", "Title Case" }, "Change case");

            var left = Column();

            left.Controls.Add(FieldLabel("Change the names"));
            left.Controls.Add(Row(Lab("Find"), _find, Lab("Replace with"), _replace));
            left.Controls.Add(Row(_matchCase));
            left.Controls.Add(Row(Lab("Add at the start"), _prefix, Lab("Add at the end"), _suffix));
            left.Controls.Add(Row(Lab("Remove these characters"), _remove, _tidy));
            left.Controls.Add(Row(Lab("Only these files"), _filter, Lab("Change case"), _case));

            _number = Option("Number the files");
            _start = Input(50, "Start number"); _start.Text = "1";
            _digits = Drop(50, new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" }, "Digits"); _digits.SelectedIndex = 2;
            _separator = Input(46, "Separator between name and number"); _separator.Text = "_";
            _position = Drop(140, new[] { "After the name", "Before the name" }, "Number position");
            _extension = Drop(170, new[] { "Keep the extension", "Make it lowercase", "Change it to" }, "Extension");
            _newExt = Input(60, "New extension"); _newExt.Enabled = false;

            var right = Column();
            right.Controls.Add(FieldLabel("Numbers and extension"));
            right.Controls.Add(Row(_number, Lab("start at"), _start, Lab("digits"), _digits));
            right.Controls.Add(Row(Lab("Put the number"), _position, Lab("separator"), _separator));
            right.Controls.Add(Row(Lab("Number in order of"), _sort));
            right.Controls.Add(Row(Lab("Extension"), _extension, _newExt));
            right.Controls.Add(Row(Hint("Extensions (like .jpg) are never changed unless you choose it here.")));
            rules.Controls.Add(left, 0, 0);
            rules.Controls.Add(right, 1, 0);
            Root.Controls.Add(rules);

            foreach (var t in new[] { _find, _replace, _prefix, _suffix, _remove, _filter, _start, _separator, _newExt }) t.TextChanged += (s, e) => UserChanged();
            foreach (var c in new[] { _matchCase, _tidy, _number }) c.CheckedChanged += (s, e) => UserChanged();
            foreach (var c in new[] { _digits, _position, _case, _sort }) c.SelectedIndexChanged += (s, e) => UserChanged();
            _extension.SelectedIndexChanged += (s, e) => { _newExt.Enabled = _extension.SelectedIndex == 2; UserChanged(); };
            _debounce.Tick += (s, e) => { _debounce.Stop(); Replan(); };

            // ── preview list ──
            _list = new ThemedListView(Theme)
            {
                Width = ContentWidth,
                Height = S(200),
                Margin = new Padding(0, S(2), 0, 0),
                AccessibleName = "Preview of the new names",
            };
            _list.Columns.Add("Current name", S(300));
            _list.Columns.Add("New name", S(300));
            _list.Columns.Add("Note", S(200));
            Root.Controls.Add(_list);

            _status = NewStatusPanel();
            _status.Margin = new Padding(0, S(10), 0, S(12));
            Root.Controls.Add(_status);

            _rename = PrimaryButton("Rename", 170);
            _undo = SecondaryButton("Undo last rename", 150);
            _copy = SecondaryButton("Copy list", 96);
            _rename.Enabled = false;
            _undo.Enabled = false;
            _copy.Enabled = false;
            _rename.Click += async (s, e) => await RenameAsync();
            _undo.Click += async (s, e) => await UndoAsync();
            _copy.Click += (s, e) => CopyList();
            _tip.SetToolTip(_copy, "Copies each old name and new name (old → new) so you can keep a record.");
            Root.Controls.Add(ButtonRow(_rename, _undo, _copy));
            Root.Controls.Add(FooterLabel("Version " + Version + "  ·  Only files in the chosen folder are renamed. Nothing is deleted or moved, and nothing is uploaded."));
            AcceptButton = null;

            AllowDrop = true;
            DragEnter += (s, e) => e.Effect = !_busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            DragDrop += (s, e) => HandleDrop(e.Data.GetData(DataFormats.FileDrop) as string[]);
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F5 && _listing != null && !_sample) { ReloadFolder(); e.Handled = true; } };

            // ── start-up ──
            var sampleKind = Environment.GetEnvironmentVariable("WUH_SAMPLE");
            _sample = !string.IsNullOrEmpty(sampleKind);
            if (_sample)
            {
                _loading = true;
                SetRules(Samples.Rules(sampleKind));
                _loading = false;
                _listing = Samples.Listing();
                UpdateFolderLabels();
                Replan();
            }
            else
            {
                _status.Show(StatusKind.Info, "Choose a folder to start.", "Drag a folder or some files onto this window, or select Choose folder.");
                var startFolder = args?.FirstOrDefault(a => !a.StartsWith("--") && Directory.Exists(a));
                if (startFolder != null) Shown += (s, e) => LoadFolder(startFolder, null);
            }
        }

        // ───────────────────────── building blocks ─────────────────────────

        private FlowLayoutPanel Column() => new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };

        private FlowLayoutPanel Row(params Control[] controls)
        {
            var row = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, S(2)) };
            foreach (var c in controls) row.Controls.Add(c);
            return row;
        }

        private Label Lab(string text) => new Label { Text = text, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, S(7), S(6), 0), UseMnemonic = false };
        private Label Hint(string text) => new Label { Text = text, AutoSize = true, ForeColor = Theme.MutedText, Font = new Font("Segoe UI", 8.75f), Margin = new Padding(0, S(8), 0, 0), UseMnemonic = false };

        private TextBox Input(int width, string accessibleName) => new TextBox
        {
            Width = S(width),
            BackColor = Theme.InputBackground,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, S(3), S(14), S(3)),
            AccessibleName = accessibleName,
        };

        private ComboBox Drop(int width, string[] items, string accessibleName)
        {
            var c = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = S(width),
                // Light: the native style has a visible border. Dark: flat, so it can take the dark colours.
                FlatStyle = Theme.IsDark ? FlatStyle.Flat : FlatStyle.System,
                BackColor = Theme.InputBackground,
                ForeColor = Theme.Text,
                Margin = new Padding(0, S(3), S(14), S(3)),
                AccessibleName = accessibleName,
            };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        // ───────────────────────── rules <-> controls ─────────────────────────

        private RenameRules ReadRules()
        {
            var r = new RenameRules
            {
                Find = _find.Text,
                ReplaceWith = _replace.Text,
                MatchCase = _matchCase.Checked,
                Prefix = _prefix.Text,
                Suffix = _suffix.Text,
                RemoveCharacters = _remove.Text,
                TidySpaces = _tidy.Checked,
                Filter = _filter.Text,
                Number = _number.Checked,
                Digits = _digits.SelectedIndex + 1,
                Separator = _separator.Text,
                NumberPosition = _position.SelectedIndex == 1 ? NumberPosition.Before : NumberPosition.After,
                Case = (CaseMode)_case.SelectedIndex,
                Extension = (ExtensionMode)_extension.SelectedIndex,
                NewExtension = _newExt.Text,
                Sort = (NumberOrder)_sort.SelectedIndex,
            };
            r.StartNumber = long.TryParse(_start.Text.Trim(), out var n) ? n : -1;
            return r;
        }

        private void SetRules(RenameRules r)
        {
            _find.Text = r.Find; _replace.Text = r.ReplaceWith; _matchCase.Checked = r.MatchCase;
            _prefix.Text = r.Prefix; _suffix.Text = r.Suffix;
            _remove.Text = r.RemoveCharacters; _tidy.Checked = r.TidySpaces; _filter.Text = r.Filter;
            _number.Checked = r.Number; _start.Text = r.StartNumber.ToString(); _digits.SelectedIndex = Math.Max(1, Math.Min(9, r.Digits)) - 1;
            _separator.Text = r.Separator; _position.SelectedIndex = r.NumberPosition == NumberPosition.Before ? 1 : 0;
            _case.SelectedIndex = (int)r.Case; _extension.SelectedIndex = (int)r.Extension; _newExt.Text = r.NewExtension;
            _newExt.Enabled = r.Extension == ExtensionMode.Change;
            _sort.SelectedIndex = (int)r.Sort;
        }

        private void UserChanged()
        {
            if (_loading) return;
            _bannerActive = false;
            _debounce.Stop();
            _debounce.Start();
        }

        // ───────────────────────── folder ─────────────────────────

        private void ChooseFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Choose the folder that contains the files to rename.", ShowNewFolderButton = false })
            {
                if (_listing != null && !_sample && Directory.Exists(_listing.Folder)) dialog.SelectedPath = _listing.Folder;
                if (dialog.ShowDialog(this) == DialogResult.OK) LoadFolder(dialog.SelectedPath, null);
            }
        }

        private void HandleDrop(string[] paths)
        {
            if (_busy || paths == null || paths.Length == 0) return;
            if (_sample) return;
            if (paths.Length == 1 && Directory.Exists(paths[0])) { LoadFolder(paths[0], null); return; }
            if (paths.Any(Directory.Exists))
            {
                _status.Show(StatusKind.Warning, "Drop either one folder, or files (not a mix).", "Folders are not renamed in this version.");
                return;
            }
            var folders = paths.Select(p => Path.GetDirectoryName(p) ?? "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (folders.Count != 1 || folders[0].Length == 0)
            {
                _status.Show(StatusKind.Warning, "Those files are in different folders.", "Drop files from one folder at a time.");
                return;
            }
            LoadFolder(folders[0], new HashSet<string>(paths.Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase));
        }

        private void ReloadFolder()
        {
            if (_listing == null || _sample) return;
            LoadFolder(_listing.Folder, _explicit, keepBanner: _bannerActive);
        }

        private void LoadFolder(string path, HashSet<string> only, bool keepBanner = false)
        {
            var why = FolderGuard.WhyProtected(path);
            if (why != null)
            {
                _status.Show(StatusKind.Warning, why);
                return;
            }
            try
            {
                _listing = FolderScanner.Read(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException)
            {
                _status.Show(StatusKind.Error, "That folder could not be opened.", "It may have been removed, or you may not have permission to open it.");
                return;
            }
            _explicit = only;
            if (!keepBanner) _bannerActive = false;
            UpdateFolderLabels();
            Replan();
        }

        private void UpdateFolderLabels()
        {
            if (_listing == null) return;
            _folderName.Text = _sample ? Samples.FolderName : new DirectoryInfo(_listing.Folder).Name;
            _tip.SetToolTip(_folderName, _sample ? "" : _listing.Folder);
            var count = _explicit == null ? _listing.Files.Count : _listing.Files.Count(f => _explicit.Contains(f.Name));
            var info = _explicit == null
                ? Plural(count, "file") + " in this folder"
                : "Only the " + Plural(count, "file") + " you dropped";
            if (_listing.HiddenSkipped > 0) info += "  ·  " + Plural(_listing.HiddenSkipped, "hidden or system file") + " left alone";
            if (_listing.FolderCount > 0) info += "  ·  " + Plural(_listing.FolderCount, "sub-folder") + " not touched";
            _folderInfo.Text = info;
            _wholeFolder.Visible = _explicit != null;
        }

        // ───────────────────────── preview ─────────────────────────

        private void Replan()
        {
            if (_listing == null) return;
            var rules = ReadRules();
            var files = _explicit == null ? _listing.Files : _listing.Files.Where(f => _explicit.Contains(f.Name)).ToList();
            _plan = RenamePlanner.Build(rules, files, _listing.AllNames, _listing.Folder);

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var item in _plan.Items)
            {
                var note = item.HasProblem ? "\u2715  " + item.Note : item.Note;
                _list.Items.Add(new ListViewItem(new[] { item.OldName, item.NewName, note }));
            }
            _list.EndUpdate();
            _list.FillLastColumn();

            var n = _plan.ChangedCount;
            _rename.Text = _plan.CanRename ? "Rename " + Plural(n, "file") : "Rename";
            _rename.Enabled = _plan.CanRename && !_busy;
            _copy.Enabled = _plan.ChangedCount > 0 || _lastBatch.Count > 0;
            UpdateUndoButton();
            if (!_bannerActive) ShowPlanStatus(files.Count);
        }

        private void ShowPlanStatus(int fileCount)
        {
            if (_plan.RulesError != null)
                _status.Show(StatusKind.Warning, _plan.RulesError);
            else if (_plan.ProblemCount > 0)
            {
                var first = _plan.Items.First(i => i.HasProblem);
                _status.Show(StatusKind.Error,
                    (_plan.ProblemCount == 1 ? "1 name has a problem." : _plan.ProblemCount + " names have problems.") + " Rename is switched off until they are fixed.",
                    "For example \"" + first.OldName + "\": " + first.Note + ".");
            }
            else if (_plan.Items.Count == 0)
                _status.Show(StatusKind.Info, fileCount == 0 ? "There are no files to rename in this folder." : "No files match the \"Only these files\" box.",
                    fileCount == 0 ? "Hidden and system files, and sub-folders, are left alone." : "Change or clear that box to include more files.");
            else if (_plan.ChangedCount == 0)
                _status.Show(StatusKind.Info, "Nothing would change yet.", "Fill in a rule above. The list shows the new names before anything is renamed.");
            else
                _status.Show(StatusKind.Success, "Ready: " + Plural(_plan.ChangedCount, "file") + " will be renamed.",
                    "Nothing changes until you select Rename. You can undo it straight afterwards.");
        }

        private void UpdateUndoButton()
        {
            _undo.Enabled = _undoStack.Count > 0 && !_busy;
            _tip.SetToolTip(_undo, _undoStack.Count == 0 ? "Nothing to undo yet."
                : "Puts back the old names of the last " + Plural(_undoStack.Peek().Ops.Count, "file") + " you renamed" +
                  (_undoStack.Count > 1 ? " (" + (_undoStack.Count - 1) + " earlier rename" + (_undoStack.Count == 2 ? "" : "s") + " can be undone after that)." : "."));
        }

        // ───────────────────────── rename, undo, copy ─────────────────────────

        private async Task RenameAsync()
        {
            if (_plan == null || !_plan.CanRename || _busy) return;
            var ops = _plan.Ops();
            if (_sample)
            {
                MessageBox.Show(this, "This is sample data, so nothing was renamed.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var answer = MessageBox.Show(this,
                "Rename " + Plural(ops.Count, "file") + "?\n\nYou can undo this straight afterwards with Undo last rename.",
                "Bulk File Renamer", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;

            var folder = _listing.Folder;
            SetBusy(true);
            BatchResult result;
            try { result = await Task.Run(() => Renamer.Execute(folder, ops)); }
            finally { SetBusy(false); }
            if (IsDisposed) return;

            if (result.Success)
            {
                _undoStack.Push(new UndoRecord(folder, result.Completed));
                _lastBatch = result.Completed;
                _loading = true;
                SetRules(new RenameRules()); // so the same rules cannot be applied twice by accident
                _loading = false;
                _bannerActive = true;
                var only = _explicit == null ? null : new HashSet<string>(_explicit.Select(n => result.Completed.FirstOrDefault(o => o.OldName.Equals(n, StringComparison.OrdinalIgnoreCase))?.NewName ?? n), StringComparer.OrdinalIgnoreCase);
                LoadFolder(folder, only, keepBanner: true);
                _status.Show(StatusKind.Success, "Renamed " + Plural(result.Completed.Count, "file") + ".", "Not what you wanted? Select Undo last rename to put the old names back.");
            }
            else
            {
                ReportFailure(result);
                LoadFolder(folder, _explicit, keepBanner: true);
            }
        }

        private async Task UndoAsync()
        {
            if (_undoStack.Count == 0 || _busy) return;
            var record = _undoStack.Peek();
            SetBusy(true);
            BatchResult result;
            try { result = await Task.Run(() => Renamer.Execute(record.Folder, record.UndoOps())); }
            finally { SetBusy(false); }
            if (IsDisposed) return;

            if (result.Success)
            {
                _undoStack.Pop();
                _lastBatch = record.UndoOps();
                _bannerActive = true;
                if (!_sample && _listing != null && string.Equals(_listing.Folder, record.Folder, StringComparison.OrdinalIgnoreCase)) LoadFolder(record.Folder, null, keepBanner: true);
                else if (!_sample) LoadFolder(record.Folder, null, keepBanner: true);
                _status.Show(StatusKind.Success, "Undone: " + Plural(result.Completed.Count, "file") + (result.Completed.Count == 1 ? " has" : " have") + " the old name back.");
            }
            else
            {
                ReportFailure(result);
                if (_listing != null) LoadFolder(_listing.Folder, _explicit, keepBanner: true);
            }
            UpdateUndoButton();
        }

        private void ReportFailure(BatchResult result)
        {
            _bannerActive = true;
            var detail = result.RollbackProblems.Count > 0 ? string.Join("\n", result.RollbackProblems) : null;
            _status.Show(StatusKind.Error, result.Error, detail);
            MessageBox.Show(this, result.Error + (detail == null ? "" : "\n\n" + detail), "Bulk File Renamer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            UseWaitCursor = busy;
            Root.Enabled = !busy;
            if (!busy) UpdateUndoButton();
        }

        private void CopyList()
        {
            var ops = _plan != null && _plan.ChangedCount > 0 && _plan.ProblemCount == 0 ? _plan.Ops() : _lastBatch;
            if (ops.Count == 0) return;
            try
            {
                Clipboard.SetText(Renamer.FormatList(ops));
                _copy.Text = "Copied";
                var t = new System.Windows.Forms.Timer { Interval = 2000 };
                t.Tick += (s, e) => { _copy.Text = "Copy list"; t.Dispose(); };
                t.Start();
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                _status.Show(StatusKind.Warning, "The list could not be copied.", "Another program may be using the clipboard. Try again.");
            }
        }

        private static string Plural(int n, string word) => n + " " + word + (n == 1 ? "" : "s");

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy) { e.Cancel = true; return; } // never close in the middle of renaming
            base.OnFormClosing(e);
        }
    }
}
