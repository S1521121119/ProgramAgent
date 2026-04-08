using ProgramAgent.Utilities;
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
            Logger.LogInfo("ProgramAgent started.");
            Logger.LogInfo("=====================================");

            ConfigManager.Load();

            // Initial Update check
            if (ConfigManager.Status == "Inactive")
            {
                UpdateManager.ExecuteUpdate();
            }

            LifecycleManager.Start();

            // Monitoring Loop
            while (true)
            {
                LifecycleManager.Monitor();
                Thread.Sleep(5000);
            }
        }
    }
}