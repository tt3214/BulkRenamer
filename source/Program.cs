using System;
using BulkRenamer.UI;
using WUH.Shared;

namespace BulkRenamer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args) => UtilityForm.RunApp("Bulk File Renamer", () => new MainForm(args));
    }
}
