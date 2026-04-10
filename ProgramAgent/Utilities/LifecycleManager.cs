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
                UpdateManager.ExecuteUpdate();
                return;
            }

            if (!File.Exists(programPath))
            {
                Logger.LogError($"ProgramPath not found: {programPath}");
                UpdateManager.ExecuteUpdate();
                return;
            }

            string processName = Path.GetFileNameWithoutExtension(programPath);
            var process = Process.GetProcessesByName(processName).FirstOrDefault();
            if (process == null)
            {
                UpdateManager.ExecuteUpdate();
                try
                {
                    _managedProcess = Process.Start(programPath);
                    Logger.LogInfo($"Program started. PID: {_managedProcess.Id}");
                    ConfigManager.ProgramStatus = Status.Active;
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Failed to start program: {ex.Message}");
                }
            }
            else
            {
                _managedProcess = process;
                Logger.LogInfo($"Program {processName} is already running. PID: {_managedProcess.Id}");
                if (UpdateManager.CheckForUpdates())
                {
                    Logger.LogWarn("Updates available! Please restart the program to apply updates.");
                }
                else
                {
                    Logger.LogInfo("No updates needed.");
                }
            }
        }

        public static void Monitor()
        {
            ConfigManager.Reload();
            var currentConfigStatus = ConfigManager.ProgramStatus;

            if (_managedProcess != null)
            {
                if (_managedProcess.HasExited)
                {
                    Logger.LogInfo("Managed program has exited.");
                    _managedProcess = null;
                    ConfigManager.ProgramStatus = Status.Inactive;
                }
                else if (currentConfigStatus == Status.Inactive)
                {
                    Logger.LogWarn("Config status was set to Inactive while program is running. Reverting to Active.");
                    ConfigManager.ProgramStatus = Status.Active;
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
                        if (ConfigManager.ProgramStatus != Status.Active)
                        {
                            Logger.LogInfo($"Detected running program. PID: {_managedProcess.Id}");
                            ConfigManager.ProgramStatus = Status.Active;
                        }
                    }
                    else
                    {
                        if (ConfigManager.ProgramStatus != Status.Inactive)
                        {
                            Logger.LogInfo("Program is not running.");
                            ConfigManager.ProgramStatus = Status.Inactive;
                        }
                    }
                }
            }
        }
    }
}