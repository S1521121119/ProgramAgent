using ProgramUpdater.Utilities;
using System;
using System.Threading;

namespace ProgramUpdater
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

            if (ConfigManager.RequireAdmin && !SystemUtils.IsAdministrator())
            {
                Logger.LogError("Program must be run as administrator.");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }

            // LocalFolder 或 RemoteFolder 未設定時，Agent 無任何可執行的工作，直接結束
            if (string.IsNullOrWhiteSpace(ConfigManager.LocalFolder) || string.IsNullOrWhiteSpace(ConfigManager.RemoteFolder))
            {
                Logger.LogError("LocalFolder or RemoteFolder is not defined in Config.ini. ProgramAgent will exit.");
                return;
            }

            Logger.LogInfo("=====================================");
            Logger.LogInfo("ProgramAgent Started.");
            Logger.LogInfo("=====================================");
            Logger.LogInfo("");

            Logger.LogInfo("========Loaded configuration.========");
            Logger.LogInfo($"  Local Folder:`{ConfigManager.LocalFolder}`");
            Logger.LogInfo($" Remote Folder:`{ConfigManager.RemoteFolder}`");
            Logger.LogInfo($"Check Interval:`{ConfigManager.UpdateCheckIntervalMinutes}` minutes");
            Logger.LogInfo($"   Backup Mode:`{ConfigManager.BackupMode}`");
            Logger.LogInfo("=====================================");
            Logger.LogInfo("");

            TimeSpan updateInterval = TimeSpan.FromMinutes(ConfigManager.UpdateCheckIntervalMinutes);

            // 啟動時立即檢查一次，之後依間隔定期檢查；檔案是否可覆蓋交由 UpdateManager 的佔用檢查判斷
            while (true)
            {
                ConfigManager.Reload();
                UpdateManager.ExecuteUpdate();
                Thread.Sleep(updateInterval);
            }
        }
    }
}