using System;
using System.Collections.Generic;
using System.Linq;

namespace BulkRenamer.Core
{
    public sealed class FileEntry
    {
        public string Name;
        public long Length;
        public DateTime Modified;
        public FileEntry(string name, long length, DateTime modified) { Name = name; Length = length; Modified = modified; }
    }

    public enum Problem
    {
        None,
        Empty,
        InvalidCharacters,
        EndsWithDotOrSpace,
        Reserved,
        TooLong,
        DuplicateNewName,
        AlreadyExists,
    }

    public sealed class PlanItem
    {
        public string OldName;
        public string NewName;
        public Problem Problem;
        public string ProblemDetail = "";
        public bool Changed => !string.Equals(OldName, NewName, StringComparison.Ordinal);
        public bool HasProblem => Problem != Problem.None;
        public FileEntry Source;

        /// <summary>Short plain-English note for the preview list.</summary>
        public string Note
        {
            get
            {
                switch (Problem)
                {
                    case Problem.Empty: return "The new name would be empty";
                    case Problem.InvalidCharacters: return "Not allowed in a file name: " + ProblemDetail;
                    case Problem.EndsWithDotOrSpace: return "Cannot end with a dot or a space";
                    case Problem.Reserved: return "Reserved by Windows";
                    case Problem.TooLong: return "The name or path would be too long";
                    case Problem.DuplicateNewName: return "Two files would get this same name";
                    case Problem.AlreadyExists: return "Name already in use in this folder";
                    default: return Changed ? "" : "No change";
                }
            }
        }
    }

    public sealed class RenamePlan
    {
        public List<PlanItem> Items = new List<PlanItem>();
        public string RulesError;
        public int ChangedCount => Items.Count(i => i.Changed && !i.HasProblem);
        public int ProblemCount => Items.Count(i => i.HasProblem);
        public bool CanRename => RulesError == null && ProblemCount == 0 && ChangedCount > 0;

        public List<RenameOp> Ops() =>
            Items.Where(i => i.Changed && !i.HasProblem).Select(i => new RenameOp(i.OldName, i.NewName)).ToList();
    }

    /// <summary>Turns rules plus the folder's files into a preview, marking every problem. Pure: it never touches the disk.</summary>
    public static class RenamePlanner
    {
        /// <param name="files">The files that may be renamed (files only, not folders).</param>
        /// <param name="allEntryNames">Every name in the folder, files and sub-folders, hidden or not.</param>
        public static RenamePlan Build(RenameRules rules, IEnumerable<FileEntry> files, IEnumerable<string> allEntryNames, string folder)
        {
            var plan = new RenamePlan { RulesError = rules.Validate() };
            var patterns = NameRules.ParseFilter(rules.Filter);
            var batch = files.Where(f => NameRules.Matches(patterns, f.Name)).ToList();
            batch.Sort((a, b) => Compare(rules.Sort, a, b));

            for (var i = 0; i < batch.Count; i++)
            {
                var newName = plan.RulesError == null ? NameBuilder.Build(rules, batch[i].Name, rules.StartNumber + i) : batch[i].Name;
                plan.Items.Add(new PlanItem { OldName = batch[i].Name, NewName = newName, Source = batch[i] });
            }

            // Names taken by things that are NOT in the batch (other files, folders, filtered-out files).
            var batchOld = new HashSet<string>(plan.Items.Select(i => i.OldName), StringComparer.OrdinalIgnoreCase);
            var others = new HashSet<string>((allEntryNames ?? Enumerable.Empty<string>()).Where(n => !batchOld.Contains(n)), StringComparer.OrdinalIgnoreCase);
            var finalCounts = plan.Items.GroupBy(i => i.NewName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            foreach (var item in plan.Items)
            {
                if (!item.Changed) continue;
                var n = item.NewName;
                if (n.Trim().Length == 0 || EmptiedStem(item.OldName, n)) item.Problem = Problem.Empty;
                else if (n.IndexOfAny(NameRules.InvalidChars) >= 0) { item.Problem = Problem.InvalidCharacters; item.ProblemDetail = NameRules.InvalidCharactersIn(n); }
                else if (n.EndsWith(".") || n.EndsWith(" ")) item.Problem = Problem.EndsWithDotOrSpace;
                else if (NameRules.IsReserved(n)) item.Problem = Problem.Reserved;
                else if (n.Length > NameRules.MaxNameLength || (folder ?? "").TrimEnd('\\').Length + 1 + n.Length > NameRules.MaxPathLength) item.Problem = Problem.TooLong;
                else if (finalCounts[n] > 1) item.Problem = Problem.DuplicateNewName;
                else if (others.Contains(n)) item.Problem = Problem.AlreadyExists;
            }
            return plan;
        }

        // "photo.jpg" whose name part was emptied becomes ".jpg": Windows would treat that as a hidden-style name, so call it empty.
        private static bool EmptiedStem(string oldName, string newName)
        {
            NameBuilder.Split(oldName, out _, out var oldExt);
            return oldExt.Length > 0 && newName.LastIndexOf('.') == 0 && !oldName.StartsWith(".");
        }

        private static int Compare(NumberOrder order, FileEntry a, FileEntry b)
        {
            int c;
            switch (order)
            {
                case NumberOrder.DateOldestFirst: c = a.Modified.CompareTo(b.Modified); break;
                case NumberOrder.DateNewestFirst: c = b.Modified.CompareTo(a.Modified); break;
                default: c = 0; break;
            }
            return c != 0 ? c : NameRules.NaturalCompare(a.Name, b.Name);
        }
    }
}
