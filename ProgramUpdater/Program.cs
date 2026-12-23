using ProgramUpdater.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace ProgramUpdater
{
    public class Program
    {
        private const string Usage =
            "Usage:\r\n" +
            "  ProgramUpdater                              Interactive menu\r\n" +
            "  ProgramUpdater check                        List changes (+ new, M modified, E ini keys added, D only in target)\r\n" +
            "  ProgramUpdater update [--force|-F]          Update; asks before overwriting M files unless --force\r\n" +
            "  ProgramUpdater history                      List update/rollback history\r\n" +
            "  ProgramUpdater rollback [#|id] [--force|-F] Roll back to the state before an entry (default: latest)\r\n" +
            "\r\n" +
            "Exit codes: 0 OK / nothing to do, 1 check found changes, 2 error, 3 cancelled or blocked (in use / no permission)";

        static int Main(string[] args)
        {
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch { }

            bool interactive = args.Length == 0;
            int exitCode;

            using (Mutex singleInstance = SystemUtils.TryAcquireSingleInstanceMutex())
            {
                if (singleInstance == null)
                {
                    Logger.LogError("Another ProgramUpdater instance is already running from this folder.");
                    exitCode = Commands.ExitError;
                }
                else
                {
                    exitCode = Run(args);
                }
            }

            // 雙擊執行時，讓使用者看得到啟動失敗的訊息
            if (interactive && exitCode == Commands.ExitError && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press Enter to exit...");
                Console.ReadLine();
            }

            return exitCode;
        }

        private static int Run(string[] args)
        {
            try
            {
                ConfigManager.Load();
            }
            catch (Exception ex)
            {
                Logger.LogError($"Cannot load {ConfigManager.ConfigFilePath}: {ex.Message}");
                return Commands.ExitError;
            }

            if (ConfigManager.TargetFolder == null)
            {
                Logger.LogError($"TargetFolder is not set in {ConfigManager.ConfigFilePath}");
                return Commands.ExitError;
            }

            if (args.Length == 0)
                return Menu();

            string command = args[0].ToLowerInvariant();
            List<string> options = args.Skip(1).Where(a => a.StartsWith("-")).ToList();
            List<string> positional = args.Skip(1).Where(a => !a.StartsWith("-")).ToList();

            bool force = options.Any(IsForce);
            string unknownOption = options.FirstOrDefault(o => !IsForce(o));

            if (command == "help" || command == "-h" || command == "--help" || command == "/?")
            {
                Console.WriteLine(Usage);
                return Commands.ExitOk;
            }

            if (unknownOption != null)
                return UsageError($"Unknown option: {unknownOption}");

            switch (command)
            {
                case "check":
                    return Execute(() => Commands.Check(), "check");

                case "update":
                    return Execute(() => Commands.Update(force), "update");

                case "history":
                    return Execute(() => Commands.History(), "history");

                case "rollback":
                    if (positional.Count > 1)
                        return UsageError("rollback takes at most one history entry.");
                    return Execute(() => Commands.Rollback(positional.FirstOrDefault(), force, false), "rollback");

                default:
                    return UsageError($"Unknown command: {args[0]}");
            }
        }

        private static bool IsForce(string option) => option == "-F" || option == "-f" || option.Equals("--force", StringComparison.OrdinalIgnoreCase);

        private static int UsageError(string message)
        {
            Logger.LogError(message);
            Console.WriteLine(Usage);
            return Commands.ExitError;
        }

        /// <summary>
        /// 執行一個指令，記錄開始與結果；未預期的例外轉成 exit code 2。
        /// </summary>
        private static int Execute(Func<int> command, string name)
        {
            Logger.LogInfo($"=== {name} ===");
            try
            {
                int exitCode = command();
                Logger.LogInfo($"{name} finished with exit code {exitCode}.");
                return exitCode;
            }
            catch (Exception ex)
            {
                Logger.LogError($"{name} failed: {ex.Message}");
                Logger.LogDebug(ex.ToString());
                return Commands.ExitError;
            }
        }

        private static int Menu()
        {
            string source = ConfigManager.SourceFolder;
            string target = ConfigManager.TargetFolder;

            while (true)
            {
                ConsoleUi.PrintHeader(source, target);

                ConsoleUi.Line("===== ProgramUpdater =====", ConsoleColor.Cyan);
                Console.WriteLine("  1. Check     (list changes)");
                Console.WriteLine("  2. Update");
                Console.WriteLine("  3. History");
                Console.WriteLine("  4. Rollback");
                Console.WriteLine("  0. Exit");
                Console.WriteLine("");
                string choice = ConsoleUi.Prompt("Select: ");

                Console.WriteLine();
                switch (choice)
                {
                    case null:
                    case "0":
                        return Commands.ExitOk;

                    case "1":
                        Execute(() => Commands.Check(), "check");
                        break;

                    case "2":
                        Execute(() => Commands.Update(false), "update");
                        break;

                    case "3":
                        Execute(() => Commands.History(), "history");
                        break;

                    case "4":
                        Execute(() => Commands.Rollback(null, false, true), "rollback");
                        break;

                    default:
                        continue;
                }

                Console.WriteLine();
                if (ConsoleUi.Prompt("Press Enter to return to the menu...") == null)
                    return Commands.ExitOk;
                Console.Clear();
            }
        }
    }
}