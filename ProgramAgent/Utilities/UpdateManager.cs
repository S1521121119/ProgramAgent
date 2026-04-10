using IniParser;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ProgramAgent.Utilities
{
    internal static class UpdateManager
    {
        private static readonly FileIniDataParser _parser = new FileIniDataParser();

        public static bool CheckForUpdates()
        {
            if (!ValidateFolders(out string remoteFolder, out string localFolder, logErrors: false))
            {
                return false;
            }

            try
            {
                // 使用 Any() 配合 yield return，只要找到一個需要更新的檔案就會提早結束掃描，提升效能
                return GetPendingUpdates(remoteFolder, localFolder).Any();
            }
            catch (Exception ex)
            {
                Logger.LogError($"Check update failed: {ex.Message}");
            }

            return false;
        }

        public static bool ExecuteUpdate()
        {
            if (!ValidateFolders(out string remoteFolder, out string localFolder, logErrors: true))
            {
                Logger.LogInfo("Skipping update due to invalid folder configuration.");
                return false;
            }

            Logger.LogInfo("Starting update check...");

            string zipPath = "";
            string updateDetailReportPath = "";
            string tempUpdateDir = "TempUpdate";

            try
            {
                List<UpdateItem> itemsToUpdate = GetPendingUpdates(remoteFolder, localFolder).ToList();

                if (itemsToUpdate.Count == 0)
                {
                    Logger.LogInfo("No updates needed.");
                    return false;
                }

                Logger.LogInfo($"Found {itemsToUpdate.Count} items to update.");

                // 1. File Lock Check
                foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                {
                    if (FileUtils.IsFileLocked(item.LocalPath))
                    {
                        string lockMsg = $"File is locked: {item.LocalPath}. Aborting update.";
                        Logger.LogError(lockMsg);
                        GenerateUpdateReport(itemsToUpdate, "Fail", lockMsg);
                        GenerateSummaryReport("Fail", lockMsg, 0, 0, "", "");
                        return false;
                    }
                }

                // 2. Backup and Temp Store

                if (itemsToUpdate.Where(i => i.Action == "Replace").Any())
                {
                    if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
                    Directory.CreateDirectory(tempUpdateDir);

                    string dailyDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
                    Directory.CreateDirectory(dailyDir);

                    string zipName = $"{new DirectoryInfo(localFolder).Name}_{DateTime.Now:yyyyMMddHHmmssfff}.zip";
                    zipPath = Path.Combine(dailyDir, zipName);

                    using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                    {
                        foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                        {
                            archive.CreateEntryFromFile(item.LocalPath, item.RelativePath);
                            item.BackupArchive = zipPath;
                        }
                    }

                    Logger.LogInfo($"Backup created: {zipPath}");
                }

                // 3. Download/Merge to TempUpdate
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
                        File.SetLastWriteTime(tempPath, File.GetLastWriteTime(item.RemotePath));
                    }
                }

                // 4. Apply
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
                        // Sync LastWriteTime to avoid repeated updates due to Forced Update condition
                        File.SetLastWriteTime(item.LocalPath, File.GetLastWriteTime(item.RemotePath));
                    }
                    item.FileSize = new FileInfo(item.LocalPath).Length;
                    item.Hash = FileUtils.GetSha256(item.LocalPath);
                }

                updateDetailReportPath = GenerateUpdateReport(itemsToUpdate, "Success", "");

                int iniCount = itemsToUpdate.Count(i => i.RelativePath.EndsWith(".ini", StringComparison.OrdinalIgnoreCase));
                int overwriteCount = itemsToUpdate.Count - iniCount;
                GenerateSummaryReport("Success", "", overwriteCount, iniCount, updateDetailReportPath, zipPath);

                Logger.LogInfo("Update completed successfully.");

                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError($"Update failed: {ex.Message}");
                GenerateSummaryReport("Fail", ex.Message, 0, 0, updateDetailReportPath, zipPath);

                if (!string.IsNullOrEmpty(zipPath) && File.Exists(zipPath))
                {
                    Logger.LogInfo("Attempting to restore from backup...");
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
                        Logger.LogInfo("Restoration completed.");
                    }
                    catch (Exception restoreEx)
                    {
                        Logger.LogError($"Restoration failed: {restoreEx.Message}");
                    }
                }
                return false;
            }
            finally
            {
                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
            }
        }

        private static bool ValidateFolders(out string remoteFolder, out string localFolder, bool logErrors)
        {
            remoteFolder = ConfigManager.RemoteFolder;
            localFolder = ConfigManager.LocalFolder;

            if (string.IsNullOrEmpty(remoteFolder) || string.IsNullOrEmpty(localFolder))
            {
                if (logErrors) Logger.LogInfo("RemoteFolder or LocalFolder not defined.");
                return false;
            }

            if (!Directory.Exists(remoteFolder))
            {
                if (logErrors) Logger.LogError($"RemoteFolder not found: {remoteFolder}");
                return false;
            }

            return true;
        }

        private static IEnumerable<UpdateItem> GetPendingUpdates(string remoteFolder, string localFolder)
        {
            var remoteFiles = GetFileList(remoteFolder);
            var syncRuleManager = new SyncRuleManager();

            // 過濾遠端檔案
            var filteredRemoteRelativePaths = syncRuleManager.FilterFiles(remoteFiles.Keys).ToList();

            foreach (var relativePath in filteredRemoteRelativePaths)
            {
                string remoteFullPath = remoteFiles[relativePath];
                string localFullPath = Path.Combine(localFolder, relativePath);

                if (!File.Exists(localFullPath))
                {
                    yield return new UpdateItem { Action = "New", RelativePath = relativePath, RemotePath = remoteFullPath, LocalPath = localFullPath };
                }
                else if (ShouldUpdate(remoteFullPath, localFullPath))
                {
                    yield return new UpdateItem { Action = "Replace", RelativePath = relativePath, RemotePath = remoteFullPath, LocalPath = localFullPath };
                }
            }
        }

        public static Dictionary<string, string> GetFileList(string folder)
        {
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            return files.ToDictionary(f => f.Substring(folder.Length).TrimStart(Path.DirectorySeparatorChar), f => f);
        }

        public static bool ShouldUpdate(string remotePath, string localPath)
        {
            if (Path.GetExtension(remotePath).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            {
                var remoteIni = _parser.ReadFile(remotePath);
                var localIni = _parser.ReadFile(localPath);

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

            FileInfo remoteInfo = new FileInfo(remotePath);
            FileInfo localInfo = new FileInfo(localPath);

            if (remoteInfo.LastWriteTime != localInfo.LastWriteTime)
            {
                return true;
            }

            if (remoteInfo.Length != localInfo.Length)
            {
                return true;
            }

            return FileUtils.GetSha256(remotePath) != FileUtils.GetSha256(localPath);
        }

        public static void MergeIniFiles(string sourcePath, string targetPath, string outputPath)
        {
            var sourceIni = _parser.ReadFile(sourcePath);
            var targetIni = _parser.ReadFile(targetPath);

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
            _parser.WriteFile(outputPath, targetIni);
        }

        private static string GenerateUpdateReport(List<UpdateItem> items, string overallStatus, string overallMemo)
        {
            string dailyDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
            Directory.CreateDirectory(dailyDir);
            string reportPath = Path.Combine(dailyDir, $"UpdateReportDetail_{DateTime.Now:yyyyMMddHHmmss}.csv");

            StringBuilder csv = new StringBuilder();
            csv.Append('\uFEFF'); // BOM
            csv.AppendLine("Action,LocalPath,RemotePath,FileSize,Hash,BackupArchive,Memo");

            foreach (var item in items)
            {
                string action = overallStatus == "Fail" ? "Fail" : item.Action;
                string memo = overallStatus == "Fail" ? overallMemo : item.Memo;

                csv.AppendLine($"{FileUtils.EscapeCsv(action)},{FileUtils.EscapeCsv(item.LocalPath)},{FileUtils.EscapeCsv(item.RemotePath)},{item.FileSize},{item.Hash},{FileUtils.EscapeCsv(item.BackupArchive)},{FileUtils.EscapeCsv(memo)}");
            }

            File.WriteAllText(reportPath, csv.ToString(), Encoding.UTF8);
            Logger.LogInfo($"Detail update report generated: {reportPath}");
            return reportPath;
        }

        private static void GenerateSummaryReport(string result, string errorMsg, int overwriteCount, int iniCount, string detailReportPath, string backupPath)
        {
            string reportPath = "./UpdateReport.csv";
            bool exists = File.Exists(reportPath);

            StringBuilder csv = new StringBuilder();
            if (!exists)
            {
                csv.Append('\uFEFF'); // BOM
                csv.AppendLine("Date,Time,Result,ErrorMessage,OverwriteCount,IniChangeCount,BackupHash,BackupSize,BackupPath,DetailReportPath");
            }

            string date = DateTime.Now.ToString("yyyy/MM/dd");
            string time = DateTime.Now.ToString("HH:mm:ss");
            var backupSize = File.Exists(backupPath) ? new FileInfo(backupPath).Length : 0;
            var backupHash = File.Exists(backupPath) ? FileUtils.GetSha256(backupPath) : "";

            csv.AppendLine($"{FileUtils.EscapeCsv(date)},{FileUtils.EscapeCsv(time)},{FileUtils.EscapeCsv(result)},{FileUtils.EscapeCsv(errorMsg)},{overwriteCount},{iniCount},{backupHash},{backupSize},{FileUtils.EscapeCsv(backupPath)},{FileUtils.EscapeCsv(detailReportPath)}");

            File.AppendAllText(reportPath, csv.ToString(), Encoding.UTF8);
            Logger.LogInfo("Summary update report updated.");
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
    }
}