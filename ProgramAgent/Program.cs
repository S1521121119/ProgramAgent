using ProgramAgent.Utilities;
using System;
using System.Diagnostics;
using System.Threading;

namespace ProgramAgent
{
    public class Program
    {
        static void Main(string[] args)
        {
#if DEBUG
#else
            if (!SystemUtils.IsAdministrator())
            {
                Logger.LogError("Program must be run as administrator.");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }
#endif
            Logger.Initialize();

            Logger.LogInfo("=====================================");
            Logger.LogInfo("ProgramAgent Started.");
            Logger.LogInfo("=====================================");

            ConfigManager.Load();
            Logger.LogInfo("========Loaded configuration.========");
            Logger.LogInfo($" Local Folder:`{ConfigManager.LocalFolder}`");
            Logger.LogInfo($"Remote Folder:`{ConfigManager.RemoteFolder}`");
            Logger.LogInfo("=====================================");

            LifecycleManager.Start();

            Logger.LogInfo("=====================================");

            Stopwatch updateTimer = Stopwatch.StartNew();
            TimeSpan updateInterval = TimeSpan.FromMinutes(5);
            TimeSpan checkInterval = TimeSpan.FromSeconds(5);

            // Monitoring Loop
            while (true)
            {
                string oldStatus = ConfigManager.Status;
                LifecycleManager.Monitor();
                string newStatus = ConfigManager.Status;

                bool justExited = (oldStatus == "Active" && newStatus == "Inactive");
                bool justLaunch = (oldStatus == "Inactive" && newStatus == "Active");
                bool timeForPeriodicCheck = updateTimer.Elapsed >= updateInterval;

                // 當程式處於 Inactive 時，若滿足「剛關閉」或「時間到」任一條件，便觸發更新
                if (newStatus == "Inactive" && (justExited || timeForPeriodicCheck))
                {
                    string triggerReason = justExited ? "Program exited" : "Periodic check (5 minutes)";
                    Logger.LogInfo($"{triggerReason}. Triggering update check...");

                    UpdateManager.ExecuteUpdate();
                    // 檢查完畢後，歸零重新計時
                    updateTimer.Restart();
                }

                // 當程式處於 Active 時，若滿足「剛關閉」或「時間到」任一條件，便觸發更新
                if (newStatus == "Active" && (justLaunch || timeForPeriodicCheck))
                {
                    string triggerReason = justLaunch ? "Program started" : "Periodic check (5 minutes)";
                    Logger.LogInfo($"{triggerReason}. Triggering update check...");
                    if (UpdateManager.CheckForUpdates())
                    {
                        Logger.LogWarn("Updates available! Please restart the program to apply updates.");
                    }
                    else
                    {
                        Logger.LogInfo("No updates needed.");
                    }
                    updateTimer.Restart();
                }

                Thread.Sleep(checkInterval);
            }
        }
    }
}