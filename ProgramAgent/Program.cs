using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Diagnostics;
using IniParser;
using IniParser.Model;

namespace ProgramAgent
{
    internal class Program
    {
        private static readonly string _systemLogPath = "./SystemLog.txt";
        private static readonly FileIniDataParser parser = new FileIniDataParser();
        private static IniData config;
        private static Process managedProcess;
        private static string localFolder;
        private static string remoteFolder;
        private static string programPath;
        private static string status;

        static void Main(string[] args)
        {
#if DEBUG
#else
            if (!IsAdministrator())
            {
                LogError("Program must be run as administrator.");
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
                return;
            }
#endif
            if (File.Exists(_systemLogPath))
            {
                try { File.Delete(_systemLogPath); } catch { }
            }

            LogInfo("=====================================");
            LogInfo("ProgramAgent Started.");
            LogInfo("=====================================");

            LoadConfig();

            // Initial Update check
            if (status == "Inactive")
            {
                ExecuteUpdate();
            }

            StartManagedProgram();

            // Monitoring Loop
            while (true)
            {
                MonitorProgram();
                Thread.Sleep(5000);
            }
        }

        #region Infrastructure

        private static bool IsAdministrator()
        {
            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        private static void LoadConfig()
        {
            string configPath = "Config.ini";
            if (!File.Exists(configPath))
            {
                LogWarn("Config.ini not found. Creating default.");
                config = new IniData();
                config["System"]["LocalFolder"] = "";
                config["System"]["RemoteFolder"] = "";
                config["Program"]["ProgramPath"] = "";
                config["Program"]["Status"] = "Inactive";
                parser.WriteFile(configPath, config);
            }
            else
            {
                config = parser.ReadFile(configPath);
            }

            localFolder = config["System"]["LocalFolder"];
            remoteFolder = config["System"]["RemoteFolder"];
            programPath = config["Program"]["ProgramPath"];
            status = config["Program"]["Status"];
        }

        private static void SaveConfig()
        {
            config["Program"]["Status"] = status;
            parser.WriteFile("Config.ini", config);
        }

        #endregion

        #region Logging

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

                string dailyDir = Path.Combine("AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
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

        #endregion

        #region Program Management

        private static void StartManagedProgram()
        {
            if (string.IsNullOrEmpty(programPath))
            {
                LogInfo("No ProgramPath defined. Skipping program start.");
                return;
            }

            if (!File.Exists(programPath))
            {
                LogError($"ProgramPath not found: {programPath}");
                return;
            }

            string processName = Path.GetFileNameWithoutExtension(programPath);
            if (Process.GetProcessesByName(processName).Any())
            {
                LogError($"Program {processName} is already running. Agent exiting.");
                Environment.Exit(1);
            }

            try
            {
                managedProcess = Process.Start(programPath);
                LogInfo($"Program started. PID: {managedProcess.Id}");
                status = "Active";
                SaveConfig();
            }
            catch (Exception ex)
            {
                LogError($"Failed to start program: {ex.Message}");
            }
        }

        private static void MonitorProgram()
        {
            // Re-read status from config in case it was modified externally
            config = parser.ReadFile("Config.ini");
            string currentConfigStatus = config["Program"]["Status"];

            if (managedProcess != null)
            {
                if (managedProcess.HasExited)
                {
                    LogInfo("Managed program has exited.");
                    managedProcess = null;
                    status = "Inactive";
                    SaveConfig();
                }
                else if (currentConfigStatus == "Inactive")
                {
                    LogWarn("Config status was set to Inactive while program is running. Reverting to Active.");
                    status = "Active";
                    SaveConfig();
                }
            }
            else if (!string.IsNullOrEmpty(programPath))
            {
                // Check if it was started manually or just died
                string processName = Path.GetFileNameWithoutExtension(programPath);
                var processes = Process.GetProcessesByName(processName);
                if (processes.Any())
                {
                    managedProcess = processes.First();
                    if (status != "Active")
                    {
                        LogInfo($"Detected running program. PID: {managedProcess.Id}");
                        status = "Active";
                        SaveConfig();
                    }
                }
                else
                {
                    if (status != "Inactive")
                    {
                        LogInfo("Program is not running.");
                        status = "Inactive";
                        SaveConfig();
                    }
                }
            }
        }

        #endregion

        #region Update Logic

        private static void ExecuteUpdate()
        {
            if (string.IsNullOrEmpty(remoteFolder) || string.IsNullOrEmpty(localFolder))
            {
                LogInfo("RemoteFolder or LocalFolder not defined. Skipping update.");
                return;
            }

            if (!Directory.Exists(remoteFolder))
            {
                LogError($"RemoteFolder not found: {remoteFolder}");
                return;
            }

            LogInfo("Starting update check...");

            string zipPath = "";
            string tempUpdateDir = "TempUpdate";
            List<UpdateItem> itemsToUpdate = new List<UpdateItem>();
            long zipSize = 0;

            try
            {
                var remoteFiles = GetFileList(remoteFolder);
                var localFiles = GetFileList(localFolder);

                foreach (var remoteFile in remoteFiles)
                {
                    string relativePath = remoteFile.Key;
                    string remoteFullPath = remoteFile.Value;
                    string localFullPath = Path.Combine(localFolder, relativePath);

                    if (!File.Exists(localFullPath))
                    {
                        itemsToUpdate.Add(new UpdateItem { Action = "New", RelativePath = relativePath, RemotePath = remoteFullPath, LocalPath = localFullPath });
                    }
                    else if (ShouldUpdate(remoteFullPath, localFullPath))
                    {
                        itemsToUpdate.Add(new UpdateItem { Action = "Replace", RelativePath = relativePath, RemotePath = remoteFullPath, LocalPath = localFullPath });
                    }
                }

                if (itemsToUpdate.Count == 0)
                {
                    LogInfo("No updates needed.");
                    GenerateSummaryReport("Success", "", 0, 0, "", 0);
                    return;
                }

                LogInfo($"Found {itemsToUpdate.Count} items to update.");

                // File Lock Check
                foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                {
                    if (IsFileLocked(item.LocalPath))
                    {
                        string lockMsg = $"File is locked: {item.LocalPath}. Aborting update.";
                        LogError(lockMsg);
                        GenerateUpdateReport(itemsToUpdate, "Fail", lockMsg);
                        GenerateSummaryReport("Fail", lockMsg, 0, 0, "", 0);
                        return;
                    }
                }

                // Backup and Temp Store
                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
                Directory.CreateDirectory(tempUpdateDir);

                string dailyDir = Path.Combine("AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
                Directory.CreateDirectory(dailyDir);

                string zipName = $"{new DirectoryInfo(localFolder).Name}_{DateTime.Now:yyyyMMddHHmmssfff}.zip";
                zipPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dailyDir, zipName);
                
                using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                    {
                        archive.CreateEntryFromFile(item.LocalPath, item.RelativePath);
                        item.BackupArchive = zipPath;
                    }
                }
                zipSize = new FileInfo(zipPath).Length;
                LogInfo($"Backup created: {zipPath}");

                // Download/Merge to TempUpdate
                foreach (var item in itemsToUpdate)
                {
                    string tempPath = Path.Combine(tempUpdateDir, item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(tempPath));

                    if (Path.GetExtension(item.RelativePath).Equals(".ini", StringComparison.OrdinalIgnoreCase) && File.Exists(item.LocalPath))
                    {
                        MergeIniFiles(item.RemotePath, item.LocalPath, tempPath);
                    }
                    else
                    {
                        File.Copy(item.RemotePath, tempPath, true);
                    }
                }

                // Apply
                foreach (var item in itemsToUpdate)
                {
                    string tempPath = Path.Combine(tempUpdateDir, item.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(item.LocalPath));
                    
                    if (Path.GetExtension(item.RelativePath).Equals(".ini", StringComparison.OrdinalIgnoreCase) && File.Exists(item.LocalPath))
                    {
                         MergeIniFiles(tempPath, item.LocalPath, item.LocalPath); // Final merge into local
                    }
                    else
                    {
                        File.Copy(tempPath, item.LocalPath, true);
                    }
                    item.FileSize = new FileInfo(item.LocalPath).Length;
                    item.Hash = GetSha256(item.LocalPath);
                }

                GenerateUpdateReport(itemsToUpdate, "Success", "");
                
                int iniCount = itemsToUpdate.Count(i => i.RelativePath.EndsWith(".ini", StringComparison.OrdinalIgnoreCase));
                int overwriteCount = itemsToUpdate.Count - iniCount;
                GenerateSummaryReport("Success", "", overwriteCount, iniCount, zipPath, zipSize);

                LogInfo("Update completed successfully.");

                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
            }
            catch (Exception ex)
            {
                LogError($"Update failed: {ex.Message}");
                GenerateSummaryReport("Fail", ex.Message, 0, 0, zipPath, zipSize);

                if (!string.IsNullOrEmpty(zipPath) && File.Exists(zipPath))
                {
                    LogInfo("Attempting to restore from backup...");
                    try
                    {
                        using (ZipArchive archive = ZipFile.OpenRead(zipPath))
                        {
                            foreach (ZipArchiveEntry entry in archive.Entries)
                            {
                                string destinationPath = Path.Combine(localFolder, entry.FullName);
                                Directory.CreateDirectory(Path.GetDirectoryName(destinationPath));
                                entry.ExtractToFile(destinationPath, true);
                            }
                        }
                        LogInfo("Restoration completed.");
                    }
                    catch (Exception restoreEx)
                    {
                        LogError($"Restoration failed: {restoreEx.Message}");
                    }
                }
            }
            finally
            {
                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
            }
        }

        private static Dictionary<string, string> GetFileList(string folder)
        {
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            return files.ToDictionary(f => f.Substring(folder.Length).TrimStart(Path.DirectorySeparatorChar), f => f);
        }

        private static bool ShouldUpdate(string remotePath, string localPath)
        {
            if (Path.GetExtension(remotePath).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            {
                var remoteIni = parser.ReadFile(remotePath);
                var localIni = parser.ReadFile(localPath);

                foreach (var section in remoteIni.Sections)
                {
                    if (!localIni.Sections.ContainsSection(section.SectionName)) return true;
                    foreach (var key in section.Keys)
                    {
                        if (!localIni.Sections[section.SectionName].ContainsKey(key.KeyName)) return true;
                    }
                }
                return false;
            }

            return GetSha256(remotePath) != GetSha256(localPath);
        }

        private static string GetSha256(string filePath)
        {
            using (var sha256 = SHA256.Create())
            {
                using (var stream = File.OpenRead(filePath))
                {
                    var hash = sha256.ComputeHash(stream);
                    return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }
            }
        }

        private static bool IsFileLocked(string filePath)
        {
            try
            {
                using (FileStream stream = File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    stream.Close();
                }
            }
            catch (IOException)
            {
                return true;
            }
            return false;
        }

        private static void MergeIniFiles(string sourcePath, string targetPath, string outputPath)
        {
            var sourceIni = parser.ReadFile(sourcePath);
            var targetIni = parser.ReadFile(targetPath);

            foreach (var section in sourceIni.Sections)
            {
                if (!targetIni.Sections.ContainsSection(section.SectionName))
                {
                    targetIni.Sections.AddSection(section.SectionName);
                }
                foreach (var key in section.Keys)
                {
                    targetIni[section.SectionName][key.KeyName] = key.Value;
                }
            }
            parser.WriteFile(outputPath, targetIni);
        }

        private static void GenerateUpdateReport(List<UpdateItem> items, string overallStatus, string overallMemo)
        {
            string dailyDir = Path.Combine("AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
            Directory.CreateDirectory(dailyDir);
            string reportPath = Path.Combine(dailyDir, $"UpdateReportDetail_{DateTime.Now:yyyyMMddHHmmss}.csv");

            StringBuilder csv = new StringBuilder();
            csv.Append('\uFEFF'); // BOM
            csv.AppendLine("Action,LocalPath,RemotePath,FileSize,Hash,BackupArchive,Memo");

            foreach (var item in items)
            {
                string action = overallStatus == "Fail" ? "Fail" : item.Action;
                string memo = overallStatus == "Fail" ? overallMemo : item.Memo;

                csv.AppendLine($"{EscapeCsv(action)},{EscapeCsv(item.LocalPath)},{EscapeCsv(item.RemotePath)},{item.FileSize},{item.Hash},{EscapeCsv(item.BackupArchive)},{EscapeCsv(memo)}");
            }

            File.WriteAllText(reportPath, csv.ToString(), Encoding.UTF8);
            LogInfo($"Detail update report generated: {reportPath}");
        }

        private static void GenerateSummaryReport(string result, string errorMsg, int overwriteCount, int iniCount, string backupPath, long backupSize)
        {
            string reportPath = "./UpdateReport.csv";
            bool exists = File.Exists(reportPath);

            StringBuilder csv = new StringBuilder();
            if (!exists)
            {
                csv.Append('\uFEFF'); // BOM
                csv.AppendLine("Date,Time,Result,ErrorMessage,OverwriteCount,IniChangeCount,BackupPath,BackupSize");
            }

            string date = DateTime.Now.ToString("yyyy/MM/dd");
            string time = DateTime.Now.ToString("HH:mm:ss");

            csv.AppendLine($"{EscapeCsv(date)},{EscapeCsv(time)},{EscapeCsv(result)},{EscapeCsv(errorMsg)},{overwriteCount},{iniCount},{EscapeCsv(backupPath)},{backupSize}");

            File.AppendAllText(reportPath, csv.ToString(), Encoding.UTF8);
            LogInfo("Summary update report updated.");
        }

        private static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            value = value.Replace("\\", "/");
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }

        private class UpdateItem
        {
            public string Action { get; set; }
            public string RelativePath { get; set; }
            public string LocalPath { get; set; }
            public string RemotePath { get; set; }
            public long FileSize { get; set; }
            public string Hash { get; set; }
            public string BackupArchive { get; set; }
            public string Memo { get; set; }
        }

        #endregion
    }
}
