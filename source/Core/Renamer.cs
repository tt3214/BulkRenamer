using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace BulkRenamer.Core
{
    public sealed class RenameOp
    {
        public readonly string OldName;
        public readonly string NewName;
        public RenameOp(string oldName, string newName) { OldName = oldName; NewName = newName; }
    }

    public sealed class BatchResult
    {
        public bool Success;
        /// <summary>On success: every rename that was done (old to new). On failure: empty when everything was rolled back.</summary>
        public List<RenameOp> Completed = new List<RenameOp>();
        /// <summary>Plain-English explanation when Success is false.</summary>
        public string Error;
        /// <summary>True when a rename failed after some files had already been renamed, and those were put back.</summary>
        public bool RolledBack;
        /// <summary>Files that could not be put back (rare). Each line says where the file is now.</summary>
        public List<string> RollbackProblems = new List<string>();
        public bool NothingChanged => !Success && Completed.Count == 0 && RollbackProblems.Count == 0;
    }

    /// <summary>One batch that was renamed, kept in memory so it can be undone.</summary>
    public sealed class UndoRecord
    {
        public readonly string Folder;
        public readonly List<RenameOp> Ops;
        public UndoRecord(string folder, IEnumerable<RenameOp> ops) { Folder = folder; Ops = ops.ToList(); }
        public List<RenameOp> UndoOps() => Ops.Select(o => new RenameOp(o.NewName, o.OldName)).ToList();
    }

    /// <summary>
    /// Renames files inside ONE folder. Never overwrites, never deletes, never moves a file out of its folder.
    /// Names that depend on each other (swaps, chains, case-only changes) go through temporary names.
    /// If anything fails, everything already done is put back.
    /// </summary>
    public static class Renamer
    {
        /// <summary>Checks the batch against the folder as it is right now. Returns a plain-English problem, or null.</summary>
        public static string PreCheck(string folder, IList<RenameOp> ops)
        {
            if (!Directory.Exists(folder)) return "The folder is no longer there.";
            var newNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var oldNames = new HashSet<string>(ops.Select(o => o.OldName), StringComparer.OrdinalIgnoreCase);
            foreach (var op in ops)
            {
                if (op.NewName.IndexOfAny(NameRules.InvalidChars) >= 0 || op.OldName.IndexOfAny(NameRules.InvalidChars) >= 0 ||
                    op.NewName.Length == 0 || op.NewName == "." || op.NewName == "..")
                    return "\"" + op.NewName + "\" is not a valid file name.";
                if (!File.Exists(Path.Combine(folder, op.OldName)))
                    return "\"" + op.OldName + "\" is no longer in the folder. It may have been renamed, moved or deleted. Refresh the list and try again.";
                if (!newNames.Add(op.NewName))
                    return "Two files would get the name \"" + op.NewName + "\".";
                var target = Path.Combine(folder, op.NewName);
                if (!oldNames.Contains(op.NewName) && (File.Exists(target) || Directory.Exists(target)))
                    return "\"" + op.NewName + "\" already exists in the folder. Refresh the list and try again.";
            }
            return null;
        }

        public static BatchResult Execute(string folder, IList<RenameOp> requested)
        {
            var ops = requested.Where(o => !string.Equals(o.OldName, o.NewName, StringComparison.Ordinal)).ToList();
            var result = new BatchResult();
            if (ops.Count == 0) { result.Success = true; return result; }

            var problem = PreCheck(folder, ops);
            if (problem != null) { result.Error = problem + " Nothing was renamed."; return result; }

            var oldNames = new HashSet<string>(ops.Select(o => o.OldName), StringComparer.OrdinalIgnoreCase);
            // Needs a temporary name when its target is a name another file in this batch (or itself, for a case-only change) is leaving.
            var viaTemp = ops.Where(o => oldNames.Contains(o.NewName)).ToList();
            var direct = ops.Except(viaTemp).ToList();

            var journal = new List<KeyValuePair<string, string>>(); // (from, to) full paths, in order done
            string current = null;
            try
            {
                foreach (var op in direct)
                {
                    current = op.OldName;
                    Move(journal, Path.Combine(folder, op.OldName), Path.Combine(folder, op.NewName));
                }
                var temps = new Dictionary<RenameOp, string>();
                foreach (var op in viaTemp)
                {
                    current = op.OldName;
                    var temp = TempPath(folder);
                    temps[op] = temp;
                    Move(journal, Path.Combine(folder, op.OldName), temp);
                }
                foreach (var op in viaTemp)
                {
                    current = op.OldName;
                    Move(journal, temps[op], Path.Combine(folder, op.NewName));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                result.RolledBack = journal.Count > 0;
                RollBack(journal, result);
                result.Error = Explain(current, ex, journal.Count > 0, result.RollbackProblems.Count == 0);
                return result;
            }
            result.Success = true;
            result.Completed = ops;
            return result;
        }

        private static void Move(List<KeyValuePair<string, string>> journal, string from, string to)
        {
            if (File.Exists(to) || Directory.Exists(to)) throw new IOException("target exists");
            File.Move(from, to);
            journal.Add(new KeyValuePair<string, string>(from, to));
        }

        private static string TempPath(string folder)
        {
            while (true)
            {
                var p = Path.Combine(folder, "~wuh" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".tmp");
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        private static void RollBack(List<KeyValuePair<string, string>> journal, BatchResult result)
        {
            for (var i = journal.Count - 1; i >= 0; i--)
            {
                var step = journal[i];
                try { File.Move(step.Value, step.Key); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    result.RollbackProblems.Add("\"" + Path.GetFileName(step.Value) + "\" could not be put back to \"" + Path.GetFileName(step.Key) + "\".");
                }
            }
        }

        private static string Explain(string file, Exception ex, bool someWereDone, bool rollbackWorked)
        {
            var why = ex is UnauthorizedAccessException
                ? "Windows did not allow it. The file may be read-only or protected."
                : "It may be open in another program.";
            var text = "\"" + file + "\" could not be renamed. " + why + " ";
            if (!someWereDone) return text + "Nothing was renamed.";
            return text + (rollbackWorked
                ? "The files already renamed were put back, so everything is as it was."
                : "Some files could not be put back. See the list for where they are now.");
        }

        public static string FormatList(IEnumerable<RenameOp> ops) =>
            string.Join(Environment.NewLine, ops.Select(o => o.OldName + " \u2192 " + o.NewName));
    }
}
