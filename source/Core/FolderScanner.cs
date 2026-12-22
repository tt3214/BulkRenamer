using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BulkRenamer.Core
{
    public sealed class FolderListing
    {
        public string Folder;
        /// <summary>Normal files directly in the folder (hidden and system files are left alone).</summary>
        public List<FileEntry> Files = new List<FileEntry>();
        /// <summary>Every name in the folder: files, hidden files and sub-folders. Used to spot name clashes.</summary>
        public List<string> AllNames = new List<string>();
        public int HiddenSkipped;
        public int FolderCount;
    }

    public static class FolderScanner
    {
        /// <summary>Reads one folder. Does not look inside sub-folders. Throws IOException, UnauthorizedAccessException, ArgumentException.</summary>
        public static FolderListing Read(string folder)
        {
            var dir = new DirectoryInfo(folder);
            if (!dir.Exists) throw new DirectoryNotFoundException();
            var listing = new FolderListing { Folder = dir.FullName };
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                listing.AllNames.Add(entry.Name);
                if (entry is DirectoryInfo) { listing.FolderCount++; continue; }
                var file = (FileInfo)entry;
                if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) { listing.HiddenSkipped++; continue; }
                listing.Files.Add(new FileEntry(file.Name, file.Length, file.LastWriteTime));
            }
            return listing;
        }
    }
}
