using System;
using System.IO;

namespace ProgramAgent.Utilities
{
    internal static class Logger
    {
        private static readonly string _systemLogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SystemLog.txt");

        public static void Initialize()
        {
            if (File.Exists(_systemLogPath))
            {
                try { File.Delete(_systemLogPath); } catch { }
            }
        }

        private static void Log(string level, string msg, ConsoleColor color)
        {
            string time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string logLine = $"[{time}] [{level}] {msg}";

            Console.ForegroundColor = color;
            Console.WriteLine(logLine);
            Console.ResetColor();

            try
            {
                File.AppendAllText(_systemLogPath, logLine + Environment.NewLine);

                string dailyDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
                Directory.CreateDirectory(dailyDir);
                string dailyLogPath = Path.Combine(dailyDir, $"SystemLog_{DateTime.Now:yyyyMMdd}.txt");
                File.AppendAllText(dailyLogPath, logLine + Environment.NewLine);
            }
            catch { }
        }

        public static void LogTrace(string msg) => Log("T", msg, ConsoleColor.DarkBlue);

        public static void LogDebug(string msg) => Log("D", msg, ConsoleColor.DarkGray);

        public static void LogInfo(string msg) => Log("I", msg, ConsoleColor.Gray);

        public static void LogWarn(string msg) => Log("W", msg, ConsoleColor.DarkYellow);

        public static void LogError(string msg) => Log("E", msg, ConsoleColor.DarkRed);

        public static void LogFatal(string msg) => Log("F", msg, ConsoleColor.DarkMagenta);
    }
}