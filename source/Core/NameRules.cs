using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace BulkRenamer.Core
{
    /// <summary>Windows file name rules and the file filter.</summary>
    public static class NameRules
    {
        public static readonly char[] InvalidChars = Path.GetInvalidFileNameChars();
        public const int MaxNameLength = 255;
        public const int MaxPathLength = 259; // MAX_PATH (260) without the terminating null

        private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        };

        /// <summary>"CON", "nul.txt" and "COM1.anything" are device names Windows will not let you use.</summary>
        public static bool IsReserved(string name)
        {
            var dot = name.IndexOf('.');
            var stem = (dot < 0 ? name : name.Substring(0, dot)).TrimEnd(' ');
            return Reserved.Contains(stem);
        }

        public static string InvalidCharactersIn(string name)
        {
            var bad = name.Where(c => Array.IndexOf(InvalidChars, c) >= 0).Distinct().ToArray();
            return string.Join(" ", bad.Select(c => c < ' ' ? "(control character)" : c.ToString()));
        }

        // ── file filter: "*.jpg; *.png", "holiday" (means *holiday*) ──

        public static List<Regex> ParseFilter(string filter)
        {
            var list = new List<Regex>();
            foreach (var part in (filter ?? "").Split(new[] { ';', ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pattern = part.IndexOfAny(new[] { '*', '?' }) >= 0 ? part : "*" + part + "*";
                var rx = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                list.Add(new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline));
            }
            return list;
        }

        public static bool Matches(List<Regex> patterns, string name) => patterns.Count == 0 || patterns.Any(p => p.IsMatch(name));

        /// <summary>Natural order, so "photo2" comes before "photo10".</summary>
        public static int NaturalCompare(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    var si = i; var sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    var na = a.Substring(si, i - si).TrimStart('0');
                    var nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    var c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    var c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            var rest = (a.Length - i).CompareTo(b.Length - j);
            return rest != 0 ? rest : string.CompareOrdinal(a, b);
        }
    }
}
