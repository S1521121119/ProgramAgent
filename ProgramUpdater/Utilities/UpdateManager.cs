using IniParser;

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ProgramUpdater.Utilities
{
    internal static class UpdateManager
    {
        private static readonly FileIniDataParser _parser = new FileIniDataParser();

        public static bool ExecuteUpdate()
        {
            if (!ValidateFolders(out string remoteFolder, out string localFolder))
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

                // 1. File Lock Check：檔案被佔用代表程式仍在使用中，屬於正常等待狀態，不記錄為失敗，待下次檢查再試
                foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                {
                    if (FileUtils.IsFileLocked(item.LocalPath))
                    {
                        Logger.LogWarn($"File is in use: {item.LocalPath}. Update postponed to next check.");
                        return false;
                    }
                }

                // 2. Backup and Temp Store
                if (Directory.Exists(tempUpdateDir)) Directory.Delete(tempUpdateDir, true);
                Directory.CreateDirectory(tempUpdateDir);

                // Incremental：只備份即將被覆蓋的檔案；Full：只要有任何差異，就備份本機所有受管理的檔案 (完整快照)
                BackupMode backupMode = ConfigManager.BackupMode;
                List<KeyValuePair<string, string>> backupFiles = backupMode == BackupMode.Full
                    ? GetManagedLocalFiles(localFolder)
                    : itemsToUpdate.Where(i => i.Action == "Replace").Select(i => new KeyValuePair<string, string>(i.RelativePath, i.LocalPath)).ToList();

                if (backupFiles.Count > 0)
                {
                    string dailyDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AgentLog", DateTime.Now.ToString("yyyy"), DateTime.Now.ToString("MM"), DateTime.Now.ToString("dd"));
                    Directory.CreateDirectory(dailyDir);

                    string zipName = $"{new DirectoryInfo(localFolder).Name}_{DateTime.Now:yyyyMMddHHmmssfff}.zip";
                    zipPath = Path.Combine(dailyDir, zipName);

                    using (ZipArchive archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                    {
                        foreach (var file in backupFiles)
                        {
                            archive.CreateEntryFromFile(file.Value, file.Key);
                        }
                    }

                    foreach (var item in itemsToUpdate.Where(i => i.Action == "Replace"))
                    {
                        item.BackupArchive = zipPath;
                    }

                    Logger.LogInfo($"Backup created ({backupMode}, {backupFiles.Count} files): {zipPath}");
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
                        // 保持本機檔案日期與遠端一致（僅供識別，不影響比對結果）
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

        private static bool ValidateFolders(out string remoteFolder, out string localFolder)
        {
            remoteFolder = ConfigManager.RemoteFolder;
            localFolder = ConfigManager.LocalFolder;

            if (string.IsNullOrEmpty(remoteFolder) || string.IsNullOrEmpty(localFolder))
            {
                Logger.LogInfo("RemoteFolder or LocalFolder not defined.");
                return false;
            }

            if (!Directory.Exists(remoteFolder))
            {
                Logger.LogError($"RemoteFolder not found: {remoteFolder}");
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

        /// <summary>
        /// 取得本機資料夾中符合 IncludeList / ExcludeList 規則的檔案 (相對路徑, 完整路徑)。
        /// </summary>
        private static List<KeyValuePair<string, string>> GetManagedLocalFiles(string localFolder)
        {
            if (!Directory.Exists(localFolder))
                return new List<KeyValuePair<string, string>>();

            var localFiles = GetFileList(localFolder);
            return new SyncRuleManager().FilterFiles(localFiles.Keys)
                .Select(relativePath => new KeyValuePair<string, string>(relativePath, localFiles[relativePath]))
                .ToList();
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

            // 只以內容判斷：大小不同即更新，大小相同再比 Hash；修改日期不列入判斷
            if (new FileInfo(remotePath).Length != new FileInfo(localPath).Length)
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