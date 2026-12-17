using IniParser;
using IniParser.Exceptions;
using IniParser.Model;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ProgramUpdater.Utilities
{
    /// <summary>
    /// ini 檔的讀寫、比對與合併。
    /// ini-parser 的 ReadFile(path) 預設以 ASCII 讀取，會把中文變成問號，
    /// 因此一律先偵測檔案編碼，再以相同編碼寫回。
    /// </summary>
    internal static class IniUtils
    {
        public static bool IsIni(string path) => Path.GetExtension(path).Equals(".ini", StringComparison.OrdinalIgnoreCase);

        public static IniData Read(string path, out Encoding encoding)
        {
            encoding = DetectEncoding(path);
            return new FileIniDataParser().ReadFile(path, encoding);
        }

        public static void Write(string path, IniData data, Encoding encoding)
        {
            new FileIniDataParser().WriteFile(path, data, encoding);
        }

        /// <summary>
        /// 偵測編碼：有 BOM 依 BOM；沒有 BOM 時能以 UTF-8 正確解碼就視為 UTF-8，否則視為系統 ANSI 編碼（例如 Big5）。
        /// </summary>
        public static Encoding DetectEncoding(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return new UTF8Encoding(true);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode;
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode;

            try
            {
                new UTF8Encoding(false, true).GetString(bytes);
                return new UTF8Encoding(false);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default;
            }
        }

        /// <summary>
        /// 以 section/key 比對兩個 ini：Source 多出的 section/key 放進 added，同一個 key 的 value 不同放進 modified。
        /// 只有 Target 有的 key 不列出。任一檔案無法解析時回傳 false，由呼叫端改用一般檔案比對。
        /// </summary>
        public static bool TryCompareFiles(string sourcePath, string targetPath, List<string> added, List<string> modified)
        {
            IniData source;
            IniData target;
            try
            {
                source = Read(sourcePath, out _);
                target = Read(targetPath, out _);
            }
            catch (ParsingException)
            {
                return false;
            }

            CompareKeys(source.Global, target.Global, "", added, modified);

            foreach (SectionData section in source.Sections)
            {
                if (!target.Sections.ContainsSection(section.SectionName))
                {
                    added.Add($"+[{section.SectionName}]");
                    continue;
                }
                CompareKeys(section.Keys, target.Sections[section.SectionName], $"[{section.SectionName}]", added, modified);
            }

            return true;
        }

        private static void CompareKeys(KeyDataCollection source, KeyDataCollection target, string prefix, List<string> added, List<string> modified)
        {
            foreach (KeyData key in source)
            {
                if (!target.ContainsKey(key.KeyName))
                {
                    added.Add($"+{prefix}{key.KeyName}");
                }
                else if (!string.Equals(target[key.KeyName], key.Value, StringComparison.Ordinal))
                {
                    modified.Add($"{prefix}{key.KeyName}: {target[key.KeyName]} -> {key.Value}");
                }
            }
        }

        /// <summary>
        /// 將 Source 的 section/key/value 合併進 Target：新增缺少的 section/key（連同註解），
        /// 既有 key 以 Source 的值覆蓋；只有 Target 有的 key 與註解保留。以 Target 原本的編碼寫回。
        /// </summary>
        public static void MergeFiles(string sourcePath, string targetPath)
        {
            IniData source = Read(sourcePath, out _);
            IniData target = Read(targetPath, out Encoding encoding);

            MergeKeys(source.Global, target.Global);

            foreach (SectionData section in source.Sections)
            {
                if (!target.Sections.ContainsSection(section.SectionName))
                {
                    target.Sections.Add((SectionData)section.Clone());
                    continue;
                }
                MergeKeys(section.Keys, target.Sections[section.SectionName]);
            }

            Write(targetPath, target, encoding);
        }

        private static void MergeKeys(KeyDataCollection source, KeyDataCollection target)
        {
            foreach (KeyData key in source)
            {
                if (target.ContainsKey(key.KeyName))
                    target[key.KeyName] = key.Value;
                else
                    target.AddKey((KeyData)key.Clone());
            }
        }
    }
}
