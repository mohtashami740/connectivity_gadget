using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ConnectivityGadget.Services
{
    /// <summary>Opens a file in the default text editor.</summary>
    public static class TextEditorLauncher
    {
        private const int AssocStrExecutable = 2;

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(int flags, int str, string assoc, string? extra,
            StringBuilder? result, ref uint length);

        /// <summary>
        /// Uses the program that opens .txt files, because .json files often
        /// belong to a browser or to no program at all. Falls back to Notepad.
        /// </summary>
        public static void Open(string path)
        {
            if (FindTextEditor() is { } editor)
            {
                try
                {
                    Start(editor, path);
                    return;
                }
                catch (Exception ex)
                {
                    GadgetLog.Write($"TextEditorLauncher: {editor} failed ({ex.Message}), using Notepad");
                }
            }
            Start("notepad.exe", path);
        }

        private static void Start(string editor, string path)
        {
            var info = new ProcessStartInfo(editor) { UseShellExecute = true };
            info.ArgumentList.Add(path);
            using var process = Process.Start(info);
        }

        private static string? FindTextEditor()
        {
            uint length = 1024;
            var buffer = new StringBuilder((int)length);
            if (AssocQueryString(0, AssocStrExecutable, ".txt", "open", buffer, ref length) != 0) return null;
            string editor = buffer.ToString();
            // OpenWith.exe = no default program chosen.
            bool usable = File.Exists(editor) &&
                          !Path.GetFileName(editor).Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase);
            return usable ? editor : null;
        }
    }
}
