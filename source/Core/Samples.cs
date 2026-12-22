using System;
using System.Collections.Generic;

namespace BulkRenamer.Core
{
    /// <summary>
    /// Made-up files and rules used when the environment variable WUH_SAMPLE is set
    /// (for website screenshots, so no real file names from the PC are shown). Never touches the disk.
    /// </summary>
    public static class Samples
    {
        public const string FolderName = "Holiday photos";
        public const string FolderPath = @"C:\Sample\Holiday photos";

        public static FolderListing Listing()
        {
            var l = new FolderListing { Folder = FolderPath };
            var t = new DateTime(2026, 7, 14, 9, 30, 0);
            var names = new[]
            {
                "beach sunset.JPG", "dinner on the terrace.jpg", "harbour  at night.jpg", "hotel view.JPG", "market stalls.jpg",
                "old town.jpg", "IMG_4031.jpg", "IMG_4032.jpg", "IMG_4033.jpg", "Trip notes.txt",
            };
            for (var i = 0; i < names.Length; i++)
            {
                l.Files.Add(new FileEntry(names[i], 2_400_000 + i * 131_000, t.AddMinutes(i * 17)));
                l.AllNames.Add(names[i]);
            }
            return l;
        }

        /// <summary>Any value: a tidy batch. "problems": a batch with name clashes, to show the warnings.</summary>
        public static RenameRules Rules(string kind)
        {
            if (string.Equals(kind, "problems", StringComparison.OrdinalIgnoreCase))
                return new RenameRules { Filter = "*.jpg", RemoveCharacters = "0123456789" };
            return new RenameRules
            {
                Filter = "*.jpg",
                TidySpaces = true,
                Case = CaseMode.Title,
                Prefix = "Holiday - ",
                Number = true,
                StartNumber = 1,
                Digits = 2,
                NumberPosition = NumberPosition.After,
                Separator = " ",
                Extension = ExtensionMode.Lowercase,
            };
        }
    }
}
