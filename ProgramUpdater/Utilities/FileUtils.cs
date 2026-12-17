using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// 檔案能否被覆蓋或刪除的預檢結果。
    /// </summary>
    internal enum WriteStatus
    {
        /// <summary>可以寫入。</summary>
        Ok,

        /// <summary>檔案被其他程式佔用。</summary>
        Locked,

        /// <summary>檔案設有唯讀屬性。</summary>
        ReadOnly,

        /// <summary>目前身分沒有寫入權限。</summary>
        NoPermission,
    }

    internal static class FileUtils
    {
        public static string GetSha256(string filePath)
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

        /// <summary>
        /// 只以內容判斷兩個檔案是否不同：大小不同即不同，大小相同再比 SHA-256；修改日期不列入判斷。
        /// </summary>
        public static bool ContentDiffers(string pathA, string pathB)
        {
            if (new FileInfo(pathA).Length != new FileInfo(pathB).Length)
                return true;

            return GetSha256(pathA) != GetSha256(pathB);
        }

        /// <summary>
        /// 預檢既有檔案能否被覆蓋或刪除：以獨佔的讀寫模式開啟一次（不截斷內容），
        /// 依例外類型區分「被佔用」與「沒有權限」。
        /// </summary>
        public static WriteStatus CheckWritable(string filePath)
        {
            try
            {
                if ((File.GetAttributes(filePath) & FileAttributes.ReadOnly) != 0)
                    return WriteStatus.ReadOnly;

                using (File.Open(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                }
                return WriteStatus.Ok;
            }
            catch (UnauthorizedAccessException)
            {
                return WriteStatus.NoPermission;
            }
            catch (IOException)
            {
                return WriteStatus.Locked;
            }
        }

        /// <summary>
        /// 預檢能否在指定資料夾建立檔案：資料夾不存在時往上找第一個已存在的資料夾，
        /// 在裡面建立一個關閉即刪除的暫存檔。
        /// </summary>
        public static bool CanCreateIn(string directory)
        {
            string existing = FindExistingDirectory(directory);
            if (existing == null)
                return false;

            string probe = Path.Combine(existing, ".write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>
        /// 回傳 path 本身或最近一層已存在的上層資料夾；連磁碟機都不存在時回傳 null。
        /// </summary>
        public static string FindExistingDirectory(string path)
        {
            string dir = Path.GetFullPath(path);
            while (dir != null && !Directory.Exists(dir))
            {
                dir = Path.GetDirectoryName(dir);
            }
            return dir;
        }

        /// <summary>
        /// 報告用的 CSV 欄位：路徑斜線統一為 /，特殊字元依 RFC 4180 處理。
        /// </summary>
        public static string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            value = value.Replace("\\", "/");
            return QuoteCsv(value);
        }

        /// <summary>
        /// 依 RFC 4180 處理 CSV 欄位，不改動內容（manifest 需原樣保存路徑）。
        /// </summary>
        public static string QuoteCsv(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }
            return value;
        }

        /// <summary>
        /// 解析一行 RFC 4180 格式的 CSV（不支援欄位內換行）。
        /// </summary>
        public static List<string> SplitCsvLine(string line)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;

            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (inQuotes)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else if (c == '"')
                    {
                        inQuotes = false;
                    }
                    else
                    {
                        field.Append(c);
                    }
                }
                else if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }
                else
                {
                    field.Append(c);
                }
            }

            fields.Add(field.ToString());
            return fields;
        }
    }
}
