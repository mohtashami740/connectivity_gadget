using System;
using System.Diagnostics;
using System.Text;

namespace ConnectivityGadget.Services
{
    /// <summary>
    /// Runs a target's click action (on double-click on the gadget): a command line such as "putty -ssh %s".
    ///
    /// Placeholders: %s = the target's address, %a = its alias (the address
    /// when no alias is defined), %% = a literal %. Any other % is kept as is.
    ///
    /// The first word (or the first "quoted" part) is the program, the rest
    /// is passed to it as arguments. The program is started through the
    /// Windows shell, so programs on the PATH (putty, ssh, mstsc, …),
    /// documents and URLs all work, and console programs get their own
    /// window. Shell features (pipes, built-ins) need "cmd /c …".
    /// </summary>
    public static class ClickActionRunner
    {
        /// <summary>Replaces %s, %a and %% in <paramref name="command"/>.</summary>
        public static string Expand(string command, string address, string alias)
        {
            string aliasOrAddress = string.IsNullOrWhiteSpace(alias) ? address : alias.Trim();
            var sb = new StringBuilder(command.Length + 32);
            for (int i = 0; i < command.Length; i++)
            {
                char c = command[i];
                if (c == '%' && i + 1 < command.Length)
                {
                    char next = command[i + 1];
                    if (next == 's' || next == 'S') { sb.Append(address); i++; continue; }
                    if (next == 'a' || next == 'A') { sb.Append(aliasOrAddress); i++; continue; }
                    if (next == '%') { sb.Append('%'); i++; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Splits a command line into the program and its arguments.</summary>
        public static (string Program, string Arguments) Split(string commandLine)
        {
            string s = commandLine.Trim();
            if (s.Length == 0) return ("", "");

            if (s[0] == '"')
            {
                int close = s.IndexOf('"', 1);
                if (close < 0) return (s.Substring(1), "");
                return (s.Substring(1, close - 1), s.Substring(close + 1).Trim());
            }

            int space = s.IndexOfAny(new[] { ' ', '\t' });
            if (space < 0) return (s, "");
            return (s.Substring(0, space), s.Substring(space + 1).Trim());
        }

        /// <summary>
        /// Expands and starts the command. Throws if the program cannot be
        /// started (e.g. not found); the caller shows the error.
        /// </summary>
        public static void Run(string command, string address, string alias)
        {
            string expanded = Expand(command, address, alias);
            var (program, arguments) = Split(expanded);
            if (program.Length == 0) return;

            GadgetLog.Write($"ClickAction: starting '{program}' with arguments '{arguments}'");
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = program,
                Arguments = arguments,
                UseShellExecute = true,
            });
        }
    }
}
