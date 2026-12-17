using System;
using System.IO;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 每日 log 寫在執行檔旁的 UpdaterLog\yyyy\MM\dd\SystemLog_yyyyMMdd.txt。
    /// 一般訊息只寫檔（畫面由 ConsoleUi 負責）；警告以上同時輸出到畫面。
    /// </summary>
    internal static class Logger
    {
        private static void Log(string level, string msg, ConsoleColor? consoleColor)
        {
            string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string logLine = $"[{time}] [{level}] {msg}";

            if (consoleColor.HasValue)
            {
                Console.ForegroundColor = consoleColor.Value;
                Console.WriteLine(msg);
                Console.ResetColor();
            }

            try
            {
                string dailyDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "UpdaterLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
                Directory.CreateDirectory(dailyDir);
                string dailyLogPath = Path.Combine(dailyDir, $"SystemLog_{DateTime.Now:yyyyMMdd}.txt");
                File.AppendAllText(dailyLogPath, logLine + Environment.NewLine);
            }
            catch { }
        }

        public static void LogTrace(string msg) => Log("T", msg, null);

        public static void LogDebug(string msg) => Log("D", msg, null);

        public static void LogInfo(string msg) => Log("I", msg, null);

        public static void LogWarn(string msg) => Log("W", msg, ConsoleColor.DarkYellow);

        public static void LogError(string msg) => Log("E", msg, ConsoleColor.Red);

        public static void LogFatal(string msg) => Log("F", msg, ConsoleColor.Magenta);
    }
}
