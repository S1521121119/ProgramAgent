using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ProgramAgent.Utilities
{
    internal static class LifecycleManager
    {
        private static Process _managedProcess;

        public static void Start()
        {
            string programPath = ConfigManager.ProgramPath;

            if (string.IsNullOrEmpty(programPath))
            {
                Logger.LogInfo("No ProgramPath defined. Skipping program start.");
                return;
            }

            if (!File.Exists(programPath))
            {
                Logger.LogError($"ProgramPath not found: {programPath}");
                return;
            }

            string processName = Path.GetFileNameWithoutExtension(programPath);
            if (Process.GetProcessesByName(processName).Any())
            {
                Logger.LogError($"Program {processName} is already running. Agent exiting.");
                Environment.Exit(1);
            }

            try
            {
                _managedProcess = Process.Start(programPath);
                Logger.LogInfo($"Program started. PID: {_managedProcess.Id}");
                ConfigManager.Status = "Active";
            }
            catch (Exception ex)
            {
                Logger.LogError($"Failed to start program: {ex.Message}");
            }
        }

        public static void Monitor()
        {
            ConfigManager.Reload();
            string currentConfigStatus = ConfigManager.Status;

            if (_managedProcess != null)
            {
                if (_managedProcess.HasExited)
                {
                    Logger.LogInfo("Managed program has exited.");
                    _managedProcess = null;
                    ConfigManager.Status = "Inactive";
                }
                else if (currentConfigStatus == "Inactive")
                {
                    Logger.LogWarn("Config status was set to Inactive while program is running. Reverting to Active.");
                    ConfigManager.Status = "Active";
                }
            }
            else
            {
                string programPath = ConfigManager.ProgramPath;
                if (!string.IsNullOrEmpty(programPath))
                {
                    string processName = Path.GetFileNameWithoutExtension(programPath);
                    var processes = Process.GetProcessesByName(processName);
                    if (processes.Any())
                    {
                        _managedProcess = processes.First();
                        if (ConfigManager.Status != "Active")
                        {
                            Logger.LogInfo($"Detected running program. PID: {_managedProcess.Id}");
                            ConfigManager.Status = "Active";
                        }
                    }
                    else
                    {
                        if (ConfigManager.Status != "Inactive")
                        {
                            Logger.LogInfo("Program is not running.");
                            ConfigManager.Status = "Inactive";
                        }
                    }
                }
            }
        }
    }
}