using System;
using System.Diagnostics;
using System.IO;

namespace ProgramAgent.Utilities
{
    /// <summary>
    /// 呼叫同資料夾的 ProgramUpdater.exe 執行更新，依 exit code 記錄結果。
    /// </summary>
    internal static class UpdaterRunner
    {
        private const string UpdaterFileName = "ProgramUpdater.exe";
        private const string UpdateArguments = "update -F";

        // 對應 ProgramUpdater 的 exit code
        private const int ExitOk = 0;

        private const int ExitBlocked = 3;

        /// <summary>
        /// ProgramUpdater.exe 的完整路徑（與 ProgramAgent 同一個資料夾）。
        /// </summary>
        public static string UpdaterPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, UpdaterFileName);

        /// <summary>
        /// 執行 <c>ProgramUpdater.exe update -F</c> 並等待結束；任何失敗只記錄，不拋出例外。
        /// </summary>
        /// <returns>ProgramUpdater 的 exit code；找不到或無法啟動時回傳 null。</returns>
        public static int? Run()
        {
            string updaterPath = UpdaterPath;
            if (!File.Exists(updaterPath))
            {
                Logger.LogError($"{UpdaterFileName} not found: {updaterPath}");
                return null;
            }

            var startInfo = new ProcessStartInfo(updaterPath, UpdateArguments)
            {
                // 不導向輸出，讓 ProgramUpdater 的輸出直接顯示在 Agent 的視窗
                UseShellExecute = false,
                WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
            };

            int exitCode;
            try
            {
                using (Process process = Process.Start(startInfo))
                {
                    process.WaitForExit();
                    exitCode = process.ExitCode;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Cannot start {UpdaterFileName}: {ex.Message}");
                return null;
            }

            switch (exitCode)
            {
                case ExitOk:
                    Logger.LogInfo($"{UpdaterFileName} finished: updated or nothing to do.");
                    break;

                case ExitBlocked:
                    Logger.LogWarn($"{UpdaterFileName} was blocked (file in use or no permission). Will retry next time.");
                    break;

                default:
                    Logger.LogError($"{UpdaterFileName} failed with exit code {exitCode}. See UpdaterLog for details.");
                    break;
            }

            return exitCode;
        }
    }
}