using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BulkRenamer.Core
{
    public enum CaseMode { Keep, Lower, Upper, Title }
    public enum ExtensionMode { Keep, Lowercase, Change }
    public enum NumberPosition { Before, After }
    public enum NumberOrder { Name, DateOldestFirst, DateNewestFirst }

    /// <summary>
    /// What the user chose. Rules are applied to the name part only (never the extension), in this order:
    /// find and replace, remove characters, tidy spaces, change case, prefix and suffix, numbering.
    /// The extension is then kept, lower-cased or replaced.
    /// </summary>
    public sealed class RenameRules
    {
        public string Find = "";
        public string ReplaceWith = "";
        public bool MatchCase;

        public string RemoveCharacters = "";
        public bool TidySpaces;

        public CaseMode Case = CaseMode.Keep;

        public string Prefix = "";
        public string Suffix = "";

        public bool Number;
        public long StartNumber = 1;
        public int Digits = 3;
        public NumberPosition NumberPosition = NumberPosition.After;
        public string Separator = "_";

        public ExtensionMode Extension = ExtensionMode.Keep;
        public string NewExtension = "";

        /// <summary>Which files to include, e.g. "*.jpg; *.png". Empty means all files.</summary>
        public string Filter = "";
        public NumberOrder Sort = NumberOrder.Name;

        /// <summary>Returns a plain-English problem with the rules themselves, or null when they are usable.</summary>
        public string Validate()
        {
            if (Number)
            {
                if (StartNumber < 0 || StartNumber > 999999999) return "The start number must be between 0 and 999999999.";
                if (Digits < 1 || Digits > 9) return "The number of digits must be between 1 and 9.";
            }
            if (Extension == ExtensionMode.Change)
            {
                var ext = CleanExtension(NewExtension);
                if (ext.Length == 0) return "Type the new extension (for example jpg), or choose \"Keep the extension\".";
                if (ext.IndexOfAny(NameRules.InvalidChars) >= 0 || ext.EndsWith(" ")) return "The new extension contains a character Windows does not allow.";
            }
            return null;
        }

        public static string CleanExtension(string text) => (text ?? "").Trim().TrimStart('.').Trim();
    }

    /// <summary>Builds new names from rules. Pure text work: nothing here touches the disk.</summary>
    public static class NameBuilder
    {
        /// <summary>Splits "photo.final.jpg" into "photo.final" and ".jpg". ".gitignore" has no extension.</summary>
        public static void Split(string name, out string baseName, out string extension)
        {
            var dot = name.LastIndexOf('.');
            if (dot <= 0 || dot == name.Length - 1) { baseName = name; extension = ""; return; }
            baseName = name.Substring(0, dot);
            extension = name.Substring(dot);
        }

        /// <param name="number">The number for this file (already offset by the start number).</param>
        public static string Build(RenameRules r, string name, long number)
        {
            Split(name, out var b, out var ext);

            if (!string.IsNullOrEmpty(r.Find)) b = Replace(b, r.Find, r.ReplaceWith ?? "", r.MatchCase);
            if (!string.IsNullOrEmpty(r.RemoveCharacters))
            {
                var sb = new StringBuilder();
                foreach (var c in b) if (r.RemoveCharacters.IndexOf(c) < 0) sb.Append(c);
                b = sb.ToString();
            }
            if (r.TidySpaces) b = Tidy(b);
            switch (r.Case)
            {
                case CaseMode.Lower: b = b.ToLowerInvariant(); break;
                case CaseMode.Upper: b = b.ToUpperInvariant(); break;
                case CaseMode.Title: b = TitleCase(b); break;
            }
            b = (r.Prefix ?? "") + b + (r.Suffix ?? "");
            if (r.Number)
            {
                var n = number.ToString("D" + Math.Max(1, r.Digits));
                var sep = r.Separator ?? "";
                if (b.Length == 0) b = n;
                else b = r.NumberPosition == NumberPosition.Before ? n + sep + b : b + sep + n;
            }

            switch (r.Extension)
            {
                case ExtensionMode.Lowercase: ext = ext.ToLowerInvariant(); break;
                case ExtensionMode.Change: ext = "." + RenameRules.CleanExtension(r.NewExtension); break;
            }
            return b + ext;
        }

        /// <summary>Case-insensitive (or exact) replace of every occurrence. string.Replace cannot ignore case on .NET Framework.</summary>
        public static string Replace(string text, string find, string with, bool matchCase)
        {
            if (string.IsNullOrEmpty(find)) return text;
            var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            var sb = new StringBuilder();
            var i = 0;
            while (true)
            {
                var hit = text.IndexOf(find, i, cmp);
                if (hit < 0) { sb.Append(text, i, text.Length - i); break; }
                sb.Append(text, i, hit - i).Append(with);
                i = hit + find.Length;
            }
            return sb.ToString();
        }

        /// <summary>Trims the ends and turns runs of spaces into one space.</summary>
        public static string Tidy(string text)
        {
            var sb = new StringBuilder();
            var lastSpace = false;
            foreach (var c in text.Trim())
            {
                if (c == ' ') { if (!lastSpace) sb.Append(c); lastSpace = true; }
                else { sb.Append(c); lastSpace = false; }
            }
            return sb.ToString();
        }

        /// <summary>"my holiday-photo_01" becomes "My Holiday-Photo_01". Apostrophes do not start a new word.</summary>
        public static string TitleCase(string text)
        {
            var sb = new StringBuilder(text.Length);
            var startOfWord = true;
            foreach (var c in text)
            {
                if (char.IsLetter(c))
                {
                    sb.Append(startOfWord ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
                    startOfWord = false;
                }
                else
                {
                    sb.Append(c);
                    startOfWord = !(char.IsDigit(c) || c == '\'' || c == '\u2019');
                }
            }
            return sb.ToString();
        }
    }
}
