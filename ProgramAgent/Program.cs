using ProgramAgent.Utilities;
using System;
using System.Threading;

namespace ProgramAgent
{
    public class Program
    {
        static void Main(string[] args)
        {
            // 必須在 Logger.Initialize 之前檢查，避免重複啟動的實例刪掉執行中實例的 SystemLog.txt
            using (Mutex singleInstance = SystemUtils.TryAcquireSingleInstanceMutex())
            {
                if (singleInstance != null)
                {
                    Run();
                }
                else
                {
                    Logger.LogError("Another ProgramAgent instance is already running from this folder. ProgramAgent will exit.");
                }
            }
        }

        private static void Run()
        {
            Logger.Initialize();

            ConfigManager.Load();

            Logger.LogInfo("=====================================");
            Logger.LogInfo("ProgramAgent Started.");
            Logger.LogInfo("=====================================");
            Logger.LogInfo("");

            Logger.LogInfo("========Loaded configuration.========");
            Logger.LogInfo($"       Updater:`{UpdaterRunner.UpdaterPath}`");
            Logger.LogInfo($"Check Interval:`{ConfigManager.UpdateCheckIntervalMinutes}` minutes");
            Logger.LogInfo("=====================================");
            Logger.LogInfo("");

            // 啟動時立即更新一次，之後依間隔定期執行；比對、備份、佔用與權限檢查都交給 ProgramUpdater
            while (true)
            {
                ConfigManager.Reload();
                UpdaterRunner.Run();
                Thread.Sleep(TimeSpan.FromMinutes(ConfigManager.UpdateCheckIntervalMinutes));
            }
        }
    }
}