using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BulkRenamer.Core;

namespace BulkRenamer.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static readonly List<string> Failures = new List<string>();
        private static string _root;

        private static int Main()
        {
            // Every file operation below happens inside this folder, which is created here and deleted at the end.
            _root = Path.Combine(Path.GetTempPath(), "WUH-BulkRenamer-Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            try
            {
                NameTests();
                PlannerTests();
                EngineTests();
                EndToEndTests();
            }
            finally
            {
                Directory.Delete(_root, true);
            }
            Console.WriteLine();
            Console.WriteLine($"{_passed} passed, {Failures.Count} failed");
            foreach (var f in Failures) Console.WriteLine("  FAIL " + f);
            return Failures.Count == 0 ? 0 : 1;
        }

        // ───────────────────────── helpers ─────────────────────────

        private static string NewFolder()
        {
            var p = Path.Combine(_root, Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(p);
            return p;
        }

        /// <summary>Makes files whose content is their own original name, so we can prove each file ended up with the right name.</summary>
        private static string MakeFiles(params string[] names)
        {
            var dir = NewFolder();
            foreach (var n in names) File.WriteAllText(Path.Combine(dir, n), "content of " + n);
            return dir;
        }

        private static string[] Names(string dir) => Directory.GetFileSystemEntries(dir).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        private static string Text(string dir, string name) => File.ReadAllText(Path.Combine(dir, name));
        private static RenameOp Op(string a, string b) => new RenameOp(a, b);
        private static string B(RenameRules r, string name, long n = 1) => NameBuilder.Build(r, name, n);
        private static FileEntry F(string name, int day = 1) => new FileEntry(name, 10, new DateTime(2026, 1, day));

        private static RenamePlan Plan(RenameRules r, string[] files, string[] extraEntries = null, string folder = @"C:\x")
            => RenamePlanner.Build(r, files.Select(n => F(n)), files.Concat(extraEntries ?? new string[0]), folder);

        private static string Dump(RenamePlan p) => string.Join(", ", p.Items.Select(i => i.OldName + ">" + i.NewName + (i.HasProblem ? "!" + i.Problem : "")));

        // ───────────────────────── names ─────────────────────────

        private static void NameTests()
        {
            Run("Find and replace ignores case by default", () => Assert(B(new RenameRules { Find = "img", ReplaceWith = "Photo" }, "IMG_1.jpg") == "Photo_1.jpg"));
            Run("Find and replace with match case only changes exact matches", () =>
            {
                var r = new RenameRules { Find = "img", ReplaceWith = "x", MatchCase = true };
                Assert(B(r, "IMG_1.jpg") == "IMG_1.jpg");
                Assert(B(r, "img_1.jpg") == "x_1.jpg");
            });
            Run("Replace changes every occurrence and can delete text", () =>
            {
                Assert(B(new RenameRules { Find = "a", ReplaceWith = "" }, "banana.txt") == "bnn.txt");
                Assert(B(new RenameRules { Find = "aa", ReplaceWith = "b" }, "aaaa.txt") == "bb.txt");
            });
            Run("Find and replace never touches the extension", () => Assert(B(new RenameRules { Find = "jpg", ReplaceWith = "png" }, "jpg.jpg") == "png.jpg"));
            Run("Prefix and suffix go around the name, before the extension", () =>
                Assert(B(new RenameRules { Prefix = "2026-", Suffix = "-final" }, "report.docx") == "2026-report-final.docx"));
            Run("Numbering after the name, 3 digits, start 1", () =>
                Assert(B(new RenameRules { Number = true, Digits = 3, Separator = "_" }, "photo.jpg", 7) == "photo_007.jpg"));
            Run("Numbering before the name with a custom separator", () =>
                Assert(B(new RenameRules { Number = true, Digits = 2, NumberPosition = NumberPosition.Before, Separator = " - " }, "photo.jpg", 3) == "03 - photo.jpg"));
            Run("A number wider than the digits setting is not cut", () =>
                Assert(B(new RenameRules { Number = true, Digits = 2, Separator = "" }, "a.txt", 1234) == "a1234.txt"));
            Run("Numbering an emptied name gives just the number (no stray separator)", () =>
                Assert(B(new RenameRules { Number = true, Digits = 3, Separator = "_", RemoveCharacters = "abc" }, "abc.txt", 5) == "005.txt"));
            Run("Case: lower, UPPER", () =>
            {
                Assert(B(new RenameRules { Case = CaseMode.Lower }, "My FILE.TXT") == "my file.TXT");
                Assert(B(new RenameRules { Case = CaseMode.Upper }, "My file.txt") == "MY FILE.txt");
            });
            Run("Case: Title Case handles spaces, dashes, underscores and apostrophes", () =>
            {
                Assert(B(new RenameRules { Case = CaseMode.Title }, "my HOLIDAY-photo_01 don't.jpg") == "My Holiday-Photo_01 Don't.jpg");
                Assert(NameBuilder.TitleCase("2nd place") == "2nd Place");
            });
            Run("Remove characters removes each listed character from the name only", () =>
                Assert(B(new RenameRules { RemoveCharacters = "()[]." }, "a(1)[b].c.txt") == "a1bc.txt"));
            Run("Tidy spaces trims and collapses", () => Assert(B(new RenameRules { TidySpaces = true }, "  a   b  .txt") == "a b.txt"));
            Run("Extension kept by default, even with odd casing", () => Assert(B(new RenameRules { Case = CaseMode.Lower }, "A.JPEG") == "a.JPEG"));
            Run("Extension can be lower-cased", () => Assert(B(new RenameRules { Extension = ExtensionMode.Lowercase }, "A.JPEG") == "A.jpeg"));
            Run("Extension can be changed (with or without a dot)", () =>
            {
                Assert(B(new RenameRules { Extension = ExtensionMode.Change, NewExtension = "png" }, "a.jpg") == "a.png");
                Assert(B(new RenameRules { Extension = ExtensionMode.Change, NewExtension = " .png " }, "a.jpg") == "a.png");
                Assert(B(new RenameRules { Extension = ExtensionMode.Change, NewExtension = "txt" }, "noext") == "noext.txt");
            });
            Run("Only the last dot starts the extension; dotfiles have none", () =>
            {
                NameBuilder.Split("a.b.tar.gz", out var b, out var e); Assert(b == "a.b.tar" && e == ".gz");
                NameBuilder.Split(".gitignore", out b, out e); Assert(b == ".gitignore" && e == "");
                NameBuilder.Split("name.", out b, out e); Assert(b == "name." && e == "");
                NameBuilder.Split("noext", out b, out e); Assert(b == "noext" && e == "");
            });
            Run("Rules apply in order: replace, remove, tidy, case, prefix/suffix, number", () =>
            {
                var r = new RenameRules { Find = "IMG", ReplaceWith = " Trip ", RemoveCharacters = "_", TidySpaces = true, Case = CaseMode.Lower, Prefix = "P-", Suffix = "-S", Number = true, Digits = 2, Separator = "." };
                Assert(B(r, "IMG__7.jpg", 4) == "P-trip 7-S.04.jpg", B(r, "IMG__7.jpg", 4));
            });
            Run("Empty find text does nothing", () => Assert(B(new RenameRules { Find = "", ReplaceWith = "zzz" }, "a.txt") == "a.txt"));
            Run("No rules leave every name unchanged", () => Assert(B(new RenameRules(), "Some Name.v2.TXT") == "Some Name.v2.TXT"));
            Run("Rule validation", () =>
            {
                Assert(new RenameRules().Validate() == null);
                Assert(new RenameRules { Number = true, Digits = 0 }.Validate() != null);
                Assert(new RenameRules { Number = true, Digits = 10 }.Validate() != null);
                Assert(new RenameRules { Number = true, StartNumber = -1 }.Validate() != null);
                Assert(new RenameRules { Extension = ExtensionMode.Change, NewExtension = "" }.Validate() != null);
                Assert(new RenameRules { Extension = ExtensionMode.Change, NewExtension = "a/b" }.Validate() != null);
                Assert(new RenameRules { Extension = ExtensionMode.Change, NewExtension = "jpg" }.Validate() == null);
                Assert(new RenameRules { Number = false, Digits = 0 }.Validate() == null, "digits ignored when numbering is off");
            });
            Run("Reserved device names, with or without an extension", () =>
            {
                foreach (var n in new[] { "CON", "con", "NUL.txt", "Aux.tar.gz", "COM1", "lpt9.doc", "PRN " })
                    Assert(NameRules.IsReserved(n), n);
                foreach (var n in new[] { "CONSOLE", "COM10", "COM0", "nullable.txt", "my.con", "LPT" })
                    Assert(!NameRules.IsReserved(n), n);
            });
            Run("File filter: patterns, several patterns, plain text means contains, empty means all", () =>
            {
                bool M(string f, string n) => NameRules.Matches(NameRules.ParseFilter(f), n);
                Assert(M("*.jpg", "A.JPG") && !M("*.jpg", "a.jpeg") && !M("*.jpg", "a.jpg.txt"));
                Assert(M("*.jpg; *.png", "x.png") && M("*.jpg,*.png", "x.jpg") && !M("*.jpg *.png", "x.gif"));
                Assert(M("holiday", "My Holiday 1.txt") && !M("holiday", "work.txt"));
                Assert(M("", "anything") && M("   ", "anything"));
                Assert(M("IMG_??.jpg", "IMG_01.jpg") && !M("IMG_??.jpg", "IMG_001.jpg"));
                Assert(M("a+b(1).txt", "a+b(1).txt"), "regex characters are literal");
            });
            Run("Natural sort puts 2 before 10, ignoring case", () =>
            {
                var list = new[] { "img10.jpg", "img2.jpg", "IMG1.jpg", "img1a.jpg" }.OrderBy(x => x, Comparer<string>.Create(NameRules.NaturalCompare)).ToArray();
                Assert(string.Join(",", list) == "IMG1.jpg,img1a.jpg,img2.jpg,img10.jpg", string.Join(",", list));
            });
        }

        // ───────────────────────── planner ─────────────────────────

        private static void PlannerTests()
        {
            Run("Plan: unchanged files are not renamed and are not a problem", () =>
            {
                var p = Plan(new RenameRules(), new[] { "a.txt", "b.txt" });
                Assert(p.ChangedCount == 0 && p.ProblemCount == 0 && !p.CanRename);
            });
            Run("Plan: a normal batch can be renamed", () =>
            {
                var p = Plan(new RenameRules { Prefix = "x_" }, new[] { "a.txt", "b.txt" });
                Assert(p.CanRename && p.ChangedCount == 2, Dump(p));
            });
            Run("Plan: filter limits the batch; numbering counts only included files", () =>
            {
                var r = new RenameRules { Filter = "*.jpg", Number = true, Digits = 2, Separator = "-", NumberPosition = NumberPosition.Before };
                var p = Plan(r, new[] { "a.jpg", "b.txt", "c.jpg" });
                Assert(p.Items.Count == 2 && p.Items[0].NewName == "01-a.jpg" && p.Items[1].NewName == "02-c.jpg", Dump(p));
            });
            Run("Plan: numbering sorts by name naturally, or by date", () =>
            {
                var files = new[] { new FileEntry("p10.jpg", 1, new DateTime(2026, 1, 1)), new FileEntry("p2.jpg", 1, new DateTime(2026, 1, 3)), new FileEntry("p3.jpg", 1, new DateTime(2026, 1, 2)) };
                RenamePlan P(NumberOrder s) => RenamePlanner.Build(new RenameRules { Number = true, Digits = 1, Separator = "", Sort = s, Find = "p", ReplaceWith = "n" }, files, files.Select(f => f.Name), @"C:\x");
                Assert(string.Join(",", P(NumberOrder.Name).Items.Select(i => i.OldName + ">" + i.NewName)) == "p2.jpg>n21.jpg,p3.jpg>n32.jpg,p10.jpg>n103.jpg", string.Join(",", P(NumberOrder.Name).Items.Select(i => i.OldName + ">" + i.NewName)));
                Assert(string.Join(",", P(NumberOrder.DateOldestFirst).Items.Select(i => i.OldName + ">" + i.NewName)) == "p10.jpg>n101.jpg,p3.jpg>n32.jpg,p2.jpg>n23.jpg");
                Assert(string.Join(",", P(NumberOrder.DateNewestFirst).Items.Select(i => i.OldName + ">" + i.NewName)) == "p2.jpg>n21.jpg,p3.jpg>n32.jpg,p10.jpg>n103.jpg");
            });
            Run("Plan: two files getting the same name are both flagged", () =>
            {
                var p = Plan(new RenameRules { Find = "x", ReplaceWith = "" }, new[] { "ax.txt", "a.txt", "bx.txt" });
                Assert(p.Items.Single(i => i.OldName == "ax.txt").Problem == Problem.DuplicateNewName, Dump(p));
                Assert(p.Items.Single(i => i.OldName == "a.txt").Problem == Problem.None); // unchanged, not itself a problem
                Assert(!p.CanRename);
            });
            Run("Plan: duplicates are found regardless of letter case", () =>
            {
                var p = Plan(new RenameRules { Find = "-", ReplaceWith = "" }, new[] { "A-b.txt", "a-B.txt" });
                Assert(p.Items.All(i => i.Problem == Problem.DuplicateNewName), Dump(p));
            });
            Run("Plan: a name that already exists in the folder (not in the batch) is flagged", () =>
            {
                var rules = new RenameRules { Filter = "*.jpg", Find = "a", ReplaceWith = "b" };
                var p = RenamePlanner.Build(rules, new[] { F("a.jpg"), F("b.jpg2") }, new[] { "a.jpg", "b.jpg2", "b.jpg" }, @"C:\x");
                Assert(p.Items.Count == 1 && p.Items[0].Problem == Problem.AlreadyExists, Dump(p));
            });
            Run("Plan: clashing with a sub-folder name or a filtered-out file is flagged, ignoring case", () =>
            {
                var rules = new RenameRules { Filter = "*.jpg", Number = true, Digits = 1, Separator = "", Find = "a", ReplaceWith = "folder" };
                var p = RenamePlanner.Build(rules, new[] { F("a.jpg") }, new[] { "a.jpg", "FOLDER1.JPG" }, @"C:\x");
                Assert(p.Items[0].Problem == Problem.AlreadyExists, Dump(p));
            });
            Run("Plan: hidden files count as existing names", () =>
            {
                var p = RenamePlanner.Build(new RenameRules { Prefix = "." }, new[] { F("a") }, new[] { "a", ".a" }, @"C:\x");
                Assert(p.Items[0].Problem == Problem.AlreadyExists, Dump(p));
            });
            Run("Plan: a swap produced by the rules is allowed (not a clash)", () =>
            {
                var files = new[] { new FileEntry("1.txt", 1, new DateTime(2026, 1, 1)), new FileEntry("2.txt", 1, new DateTime(2026, 1, 2)) };
                var r = new RenameRules { RemoveCharacters = "12", Number = true, Digits = 1, Separator = "", Sort = NumberOrder.DateNewestFirst };
                var p = RenamePlanner.Build(r, files, files.Select(f => f.Name), @"C:\x");
                Assert(p.CanRename && p.Items.Single(i => i.OldName == "1.txt").NewName == "2.txt" && p.Items.Single(i => i.OldName == "2.txt").NewName == "1.txt", Dump(p));
            });
            Run("Plan: case-only change is a normal rename, not a clash with itself", () =>
            {
                var p = Plan(new RenameRules { Case = CaseMode.Upper, Extension = ExtensionMode.Lowercase }, new[] { "a.TXT" });
                Assert(p.CanRename && p.Items[0].NewName == "A.txt", Dump(p));
            });
            Run("Plan: invalid characters are flagged and named", () =>
            {
                var p = Plan(new RenameRules { Suffix = "?:" }, new[] { "a.txt" });
                Assert(p.Items[0].Problem == Problem.InvalidCharacters && p.Items[0].Note.Contains("?") && !p.CanRename, Dump(p));
                p = Plan(new RenameRules { Prefix = "dir/" }, new[] { "a.txt" });
                Assert(p.Items[0].Problem == Problem.InvalidCharacters, "slash would move the file into another folder");
                p = Plan(new RenameRules { Prefix = "..\\" }, new[] { "a.txt" });
                Assert(p.Items[0].Problem == Problem.InvalidCharacters, "backslash");
            });
            Run("Plan: reserved names, empty names, trailing dot or space", () =>
            {
                Assert(Plan(new RenameRules { Find = "a", ReplaceWith = "CON" }, new[] { "a.txt" }).Items[0].Problem == Problem.Reserved);
                Assert(Plan(new RenameRules { RemoveCharacters = "a" }, new[] { "a.txt" }).Items[0].Problem == Problem.Empty, "name part emptied");
                Assert(Plan(new RenameRules { RemoveCharacters = "a" }, new[] { "a" }).Items[0].Problem == Problem.Empty, "no extension");
                Assert(Plan(new RenameRules { Suffix = " " }, new[] { "a" }).Items[0].Problem == Problem.EndsWithDotOrSpace);
                Assert(Plan(new RenameRules { Suffix = "." }, new[] { "a" }).Items[0].Problem == Problem.EndsWithDotOrSpace);
                Assert(Plan(new RenameRules { Find = "a", ReplaceWith = "   " }, new[] { "a" }).Items[0].Problem == Problem.Empty);
            });
            Run("Plan: names and paths that are too long are flagged", () =>
            {
                Assert(Plan(new RenameRules { Suffix = new string('x', 300) }, new[] { "a.txt" }).Items[0].Problem == Problem.TooLong);
                var folder = @"C:\" + new string('f', 230);
                Assert(Plan(new RenameRules { Suffix = new string('x', 40) }, new[] { "a.txt" }, null, folder).Items[0].Problem == Problem.TooLong, "path over 259");
                Assert(Plan(new RenameRules { Suffix = "x" }, new[] { "a.txt" }, null, folder).Items[0].Problem == Problem.None);
            });
            Run("Plan: bad rules block renaming and change nothing", () =>
            {
                var p = Plan(new RenameRules { Number = true, Digits = 0, Prefix = "x" }, new[] { "a.txt" });
                Assert(p.RulesError != null && !p.CanRename && p.Items[0].NewName == "a.txt");
            });
            Run("Plan: one problem anywhere blocks the whole batch", () =>
            {
                var p = Plan(new RenameRules { Find = "a", ReplaceWith = "?" }, new[] { "a1.txt", "b1.txt" });
                Assert(!p.CanRename && p.ProblemCount == 1 && p.ChangedCount == 0, Dump(p));
            });
        }

        // ───────────────────────── engine (real files, temp folders) ─────────────────────────

        private static void EngineTests()
        {
            Run("Engine: simple rename keeps each file's content", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "x.txt"), Op("b.txt", "y.txt") });
                Assert(r.Success && r.Completed.Count == 2);
                Assert(string.Join(",", Names(d)) == "x.txt,y.txt");
                Assert(Text(d, "x.txt") == "content of a.txt" && Text(d, "y.txt") == "content of b.txt");
            });
            Run("Engine: swap a<->b through a temporary name", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "b.txt"), Op("b.txt", "a.txt") });
                Assert(r.Success, r.Error);
                Assert(Text(d, "a.txt") == "content of b.txt" && Text(d, "b.txt") == "content of a.txt");
                Assert(Names(d).Length == 2, "no temporary file left");
            });
            Run("Engine: three-way cycle and a chain at the same time", () =>
            {
                var d = MakeFiles("1", "2", "3", "x", "y");
                var r = Renamer.Execute(d, new[] { Op("1", "2"), Op("2", "3"), Op("3", "1"), Op("x", "y"), Op("y", "z") });
                Assert(r.Success, r.Error);
                Assert(string.Join(",", Names(d)) == "1,2,3,y,z");
                Assert(Text(d, "2") == "content of 1" && Text(d, "3") == "content of 2" && Text(d, "1") == "content of 3");
                Assert(Text(d, "y") == "content of x" && Text(d, "z") == "content of y");
            });
            Run("Engine: case-only rename a.txt to A.txt", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "A.txt") });
                Assert(r.Success, r.Error);
                Assert(string.Join(",", Names(d)) == "A.txt,b.txt", string.Join(",", Names(d)));
                Assert(Text(d, "A.txt") == "content of a.txt");
            });
            Run("Engine: case-only swap of neighbours (a.txt to B.TXT, b.txt to A.TXT)", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "B.TXT"), Op("b.txt", "A.TXT") });
                Assert(r.Success, r.Error);
                Assert(Text(d, "B.TXT") == "content of a.txt" && Text(d, "A.TXT") == "content of b.txt");
            });
            Run("Engine: refuses to overwrite an existing file, changes nothing", () =>
            {
                var d = MakeFiles("a.txt", "b.txt", "keep.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "x.txt"), Op("b.txt", "keep.txt") });
                Assert(!r.Success && r.NothingChanged && r.Error.Contains("keep.txt"));
                Assert(string.Join(",", Names(d)) == "a.txt,b.txt,keep.txt");
                Assert(Text(d, "keep.txt") == "content of keep.txt");
            });
            Run("Engine: refuses a name that matches a sub-folder, and never touches the sub-folder", () =>
            {
                var d = MakeFiles("a.txt");
                Directory.CreateDirectory(Path.Combine(d, "sub"));
                File.WriteAllText(Path.Combine(d, "sub", "inner.txt"), "inner");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "SUB") });
                Assert(!r.Success && r.NothingChanged);
                Assert(File.Exists(Path.Combine(d, "a.txt")) && File.ReadAllText(Path.Combine(d, "sub", "inner.txt")) == "inner");
            });
            Run("Engine: sub-folder contents are never renamed", () =>
            {
                var d = MakeFiles("a.txt");
                Directory.CreateDirectory(Path.Combine(d, "sub"));
                File.WriteAllText(Path.Combine(d, "sub", "a.txt"), "inner");
                Assert(Renamer.Execute(d, new[] { Op("a.txt", "b.txt") }).Success);
                Assert(File.Exists(Path.Combine(d, "sub", "a.txt")) && !File.Exists(Path.Combine(d, "sub", "b.txt")));
            });
            Run("Engine: refuses when a source file has disappeared", () =>
            {
                var d = MakeFiles("a.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "x.txt"), Op("gone.txt", "y.txt") });
                Assert(!r.Success && r.NothingChanged && File.Exists(Path.Combine(d, "a.txt")));
            });
            Run("Engine: refuses names with path characters (cannot move a file to another folder)", () =>
            {
                var d = MakeFiles("a.txt");
                var sub = Path.Combine(d, "sub"); Directory.CreateDirectory(sub);
                foreach (var bad in new[] { @"sub\a.txt", "sub/a.txt", @"..\a.txt", "a:b.txt", "" })
                {
                    var r = Renamer.Execute(d, new[] { Op("a.txt", bad) });
                    Assert(!r.Success && r.NothingChanged, bad);
                }
                Assert(File.Exists(Path.Combine(d, "a.txt")) && Directory.GetFiles(sub).Length == 0);
            });
            Run("Engine: refuses two files with the same new name", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "z.txt"), Op("b.txt", "Z.TXT") });
                Assert(!r.Success && r.NothingChanged && string.Join(",", Names(d)) == "a.txt,b.txt");
            });
            Run("Engine: folder that does not exist", () =>
            {
                var r = Renamer.Execute(Path.Combine(_root, "nope"), new[] { Op("a", "b") });
                Assert(!r.Success && r.NothingChanged);
            });
            Run("Engine: a locked file fails midway and everything already done is rolled back", () =>
            {
                var d = MakeFiles("f1.txt", "f2.txt", "f3.txt", "f4.txt", "f5.txt");
                var ops = Enumerable.Range(1, 5).Select(i => Op("f" + i + ".txt", "new_f" + i + ".txt")).ToArray();
                BatchResult r;
                using (new FileStream(Path.Combine(d, "f4.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    r = Renamer.Execute(d, ops);
                Assert(!r.Success && r.RolledBack && r.RollbackProblems.Count == 0, r.Error);
                Assert(r.Error.Contains("f4.txt") && r.Error.Contains("put back"));
                Assert(string.Join(",", Names(d)) == "f1.txt,f2.txt,f3.txt,f4.txt,f5.txt", string.Join(",", Names(d)));
                for (var i = 1; i <= 5; i++) Assert(Text(d, "f" + i + ".txt") == "content of f" + i + ".txt");
            });
            Run("Engine: a locked file during a swap rolls back, no temporary files left", () =>
            {
                var d = MakeFiles("a.txt", "b.txt", "c.txt");
                BatchResult r;
                using (new FileStream(Path.Combine(d, "b.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    r = Renamer.Execute(d, new[] { Op("a.txt", "b.txt"), Op("b.txt", "a.txt"), Op("c.txt", "d.txt") });
                Assert(!r.Success && r.RolledBack && r.RollbackProblems.Count == 0, r.Error);
                Assert(string.Join(",", Names(d)) == "a.txt,b.txt,c.txt", string.Join(",", Names(d)));
                Assert(Text(d, "a.txt") == "content of a.txt" && Text(d, "b.txt") == "content of b.txt" && Text(d, "c.txt") == "content of c.txt");
            });
            Run("Engine: locked first file fails with nothing changed (no rollback needed)", () =>
            {
                var d = MakeFiles("a.txt", "b.txt");
                BatchResult r;
                using (new FileStream(Path.Combine(d, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    r = Renamer.Execute(d, new[] { Op("a.txt", "x.txt"), Op("b.txt", "y.txt") });
                Assert(!r.Success && !r.RolledBack && r.NothingChanged && r.Error.Contains("Nothing was renamed"), r.Error);
                Assert(string.Join(",", Names(d)) == "a.txt,b.txt");
            });
            Run("Engine: read-only files can still be renamed and stay read-only", () =>
            {
                var d = MakeFiles("a.txt");
                var p = Path.Combine(d, "a.txt");
                File.SetAttributes(p, FileAttributes.ReadOnly);
                var r = Renamer.Execute(d, new[] { Op("a.txt", "b.txt") });
                Assert(r.Success, r.Error);
                Assert((File.GetAttributes(Path.Combine(d, "b.txt")) & FileAttributes.ReadOnly) != 0);
                File.SetAttributes(Path.Combine(d, "b.txt"), FileAttributes.Normal);
            });
            Run("Engine: renaming keeps the modified date", () =>
            {
                var d = MakeFiles("a.txt");
                var when = new DateTime(2020, 5, 17, 10, 11, 12);
                File.SetLastWriteTime(Path.Combine(d, "a.txt"), when);
                Renamer.Execute(d, new[] { Op("a.txt", "b.txt") });
                Assert(File.GetLastWriteTime(Path.Combine(d, "b.txt")) == when);
            });
            Run("Engine: no-op entries are ignored", () =>
            {
                var d = MakeFiles("a.txt");
                var r = Renamer.Execute(d, new[] { Op("a.txt", "a.txt") });
                Assert(r.Success && r.Completed.Count == 0 && File.Exists(Path.Combine(d, "a.txt")));
            });
            Run("Undo: restores exact names and contents, including after a swap", () =>
            {
                var d = MakeFiles("a.txt", "b.txt", "c.txt");
                var ops = new[] { Op("a.txt", "b.txt"), Op("b.txt", "a.txt"), Op("c.txt", "C.TXT") };
                var done = Renamer.Execute(d, ops);
                Assert(done.Success);
                var undo = new UndoRecord(d, done.Completed);
                var u = Renamer.Execute(undo.Folder, undo.UndoOps());
                Assert(u.Success, u.Error);
                Assert(string.Join(",", Names(d)) == "a.txt,b.txt,c.txt", string.Join(",", Names(d)));
                foreach (var n in new[] { "a.txt", "b.txt", "c.txt" }) Assert(Text(d, n) == "content of " + n);
            });
            Run("Undo: refuses (and changes nothing) if an old name is now taken by another file", () =>
            {
                var d = MakeFiles("a.txt");
                var done = Renamer.Execute(d, new[] { Op("a.txt", "b.txt") });
                File.WriteAllText(Path.Combine(d, "a.txt"), "someone else's file");
                var undo = new UndoRecord(d, done.Completed);
                var u = Renamer.Execute(d, undo.UndoOps());
                Assert(!u.Success && u.NothingChanged);
                Assert(Text(d, "a.txt") == "someone else's file" && Text(d, "b.txt") == "content of a.txt");
            });
            Run("Undo: a locked file during undo rolls the undo back", () =>
            {
                var d = MakeFiles("a.txt", "b.txt", "c.txt");
                var done = Renamer.Execute(d, new[] { Op("a.txt", "x.txt"), Op("b.txt", "y.txt"), Op("c.txt", "z.txt") });
                BatchResult u;
                using (new FileStream(Path.Combine(d, "z.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                    u = Renamer.Execute(d, new UndoRecord(d, done.Completed).UndoOps());
                Assert(!u.Success && u.RolledBack);
                Assert(string.Join(",", Names(d)) == "x.txt,y.txt,z.txt");
            });
            Run("Copy list: one 'old to new' line per file", () =>
            {
                var s = Renamer.FormatList(new[] { Op("a.txt", "b.txt"), Op("c", "d") });
                Assert(s == "a.txt \u2192 b.txt" + Environment.NewLine + "c \u2192 d");
            });
            Run("Folder scan: files only, hidden and system skipped, sub-folders counted and their names kept", () =>
            {
                var d = MakeFiles("a.txt", "b.txt", "hid.txt", "sys.txt");
                File.SetAttributes(Path.Combine(d, "hid.txt"), FileAttributes.Hidden);
                File.SetAttributes(Path.Combine(d, "sys.txt"), FileAttributes.System);
                Directory.CreateDirectory(Path.Combine(d, "folder1"));
                File.WriteAllText(Path.Combine(d, "folder1", "deep.txt"), "x");
                var l = FolderScanner.Read(d);
                Assert(string.Join(",", l.Files.Select(f => f.Name).OrderBy(x => x)) == "a.txt,b.txt");
                Assert(l.HiddenSkipped == 2 && l.FolderCount == 1 && l.AllNames.Count == 5 && l.AllNames.Contains("folder1") && l.AllNames.Contains("hid.txt"));
                Assert(l.Files.All(f => f.Length > 0));
                File.SetAttributes(Path.Combine(d, "hid.txt"), FileAttributes.Normal);
                File.SetAttributes(Path.Combine(d, "sys.txt"), FileAttributes.Normal);
            });
            Run("Folder guard: Windows, program folders and drive roots are refused; normal folders are not", () =>
            {
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                Assert(FolderGuard.WhyProtected(win) != null);
                Assert(FolderGuard.WhyProtected(Path.Combine(win, "System32") + "\\") != null);
                Assert(FolderGuard.WhyProtected(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) != null);
                Assert(FolderGuard.WhyProtected(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Any App")) != null);
                Assert(FolderGuard.WhyProtected(Path.GetPathRoot(win)) != null);
                Assert(FolderGuard.WhyProtected(win + "2") == null, "only whole folder names match");
                Assert(FolderGuard.WhyProtected(NewFolder()) == null);
                Assert(FolderGuard.WhyProtected("bad|name") != null);
            });
            Run("Folder scan: a missing folder throws", () => Throws<DirectoryNotFoundException>(() => FolderScanner.Read(Path.Combine(_root, "missing"))));
            Run("Sample data (WUH_SAMPLE) builds a tidy plan and a plan with problems, without any disk access", () =>
            {
                var l = Samples.Listing();
                var tidy = RenamePlanner.Build(Samples.Rules("1"), l.Files, l.AllNames, l.Folder);
                Assert(tidy.CanRename && tidy.Items.Count == 9, Dump(tidy));
                var bad = RenamePlanner.Build(Samples.Rules("problems"), l.Files, l.AllNames, l.Folder);
                Assert(!bad.CanRename && bad.ProblemCount >= 2, Dump(bad));
            });
        }

        // ───────────────────────── plan + engine + undo together ─────────────────────────

        private static void EndToEndTests()
        {
            Run("Whole flow: 60 files, filter, numbering, rename, undo restores everything", () =>
            {
                var names = Enumerable.Range(1, 60).Select(i => "IMG_" + (1000 + i) + ".JPG").Concat(new[] { "notes.txt", "readme.md" }).ToArray();
                var d = MakeFiles(names);
                var before = names.ToDictionary(n => n, n => Text(d, n));
                var listing = FolderScanner.Read(d);
                var rules = new RenameRules { Filter = "*.jpg", Find = "IMG_", ReplaceWith = "Trip ", Number = true, Digits = 3, Separator = " #", Extension = ExtensionMode.Lowercase };
                var plan = RenamePlanner.Build(rules, listing.Files, listing.AllNames, d);
                Assert(plan.CanRename && plan.ChangedCount == 60, Dump(plan));
                var r = Renamer.Execute(d, plan.Ops());
                Assert(r.Success, r.Error);
                var after = Names(d);
                Assert(after.Length == 62 && after.Contains("Trip 1001 #001.jpg") && after.Contains("Trip 1060 #060.jpg") && after.Contains("notes.txt"));
                var u = Renamer.Execute(d, new UndoRecord(d, r.Completed).UndoOps());
                Assert(u.Success, u.Error);
                Assert(string.Join(",", Names(d)) == string.Join(",", names.OrderBy(n => n, StringComparer.Ordinal)));
                foreach (var n in names) Assert(Text(d, n) == before[n], n);
                Assert(Directory.GetFiles(d).All(f => !Path.GetFileName(f).StartsWith("~wuh")), "no temporary files");
            });
            Run("Whole flow: reordering by date renames through temporary names and undoes cleanly", () =>
            {
                var d = MakeFiles("1.txt", "2.txt", "3.txt");
                File.SetLastWriteTime(Path.Combine(d, "1.txt"), new DateTime(2026, 1, 1));
                File.SetLastWriteTime(Path.Combine(d, "2.txt"), new DateTime(2026, 1, 2));
                File.SetLastWriteTime(Path.Combine(d, "3.txt"), new DateTime(2026, 1, 3));
                var listing = FolderScanner.Read(d);
                var rules = new RenameRules { RemoveCharacters = "123", Number = true, Digits = 1, Separator = "", Sort = NumberOrder.DateNewestFirst };
                var plan = RenamePlanner.Build(rules, listing.Files, listing.AllNames, d);
                Assert(plan.CanRename, Dump(plan));
                var r = Renamer.Execute(d, plan.Ops());
                Assert(r.Success, r.Error);
                Assert(Text(d, "1.txt") == "content of 3.txt" && Text(d, "3.txt") == "content of 1.txt" && Text(d, "2.txt") == "content of 2.txt");
                Assert(Renamer.Execute(d, new UndoRecord(d, r.Completed).UndoOps()).Success);
                Assert(Text(d, "1.txt") == "content of 1.txt" && Text(d, "3.txt") == "content of 3.txt");
            });
        }

        // ───────────────────────── tiny runner ─────────────────────────

        private static void Run(string name, Action test)
        {
            try { test(); _passed++; Console.WriteLine("  ok   " + name); }
            catch (Exception ex) { Failures.Add(name + ": " + ex.Message); Console.WriteLine("  FAIL " + name + ": " + ex.Message); }
        }

        private static void Assert(bool condition, string detail = "") { if (!condition) throw new Exception("assertion failed " + detail); }

        private static void Throws<T>(Action a) where T : Exception
        {
            try { a(); }
            catch (T) { return; }
            throw new Exception("expected " + typeof(T).Name);
        }
    }
}
