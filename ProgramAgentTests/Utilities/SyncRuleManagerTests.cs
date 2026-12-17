using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProgramUpdater.Utilities;
using System;
using System.IO;

namespace ProgramAgentTests.Utilities
{
    [TestClass]
    public class SyncRuleManagerTests
    {
        private string _tempBaseDir;
        private SyncRuleManager _manager;

        /// <summary>
        /// 每個測試執行前：建立暫存的根目錄與模擬的檔案結構
        /// </summary>
        [TestInitialize]
        public void Setup()
        {
            // 建立隨機暫存目錄
            _tempBaseDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(_tempBaseDir);

            // 初始化 Manager
            _manager = new SyncRuleManager();

            // 建立模擬的檔案結構
            // 1. 根目錄檔案
            File.WriteAllText(Path.Combine(_tempBaseDir, "MyProgram.exe"), "dummy exe");
            File.WriteAllText(Path.Combine(_tempBaseDir, "Config.ini"), "dummy config");

            // 2. AgentLog 子目錄與檔案
            string logDir = Path.Combine(_tempBaseDir, "AgentLog");
            Directory.CreateDirectory(logDir);
            File.WriteAllText(Path.Combine(logDir, "trace.log"), "dummy log");

            // 3. Temp 子目錄與檔案
            string tempDir = Path.Combine(_tempBaseDir, "Temp");
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(Path.Combine(tempDir, "cache.tmp"), "dummy temp");
        }

        /// <summary>
        /// 每個測試執行後：刪除暫存目錄，保持環境乾淨
        /// </summary>
        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(_tempBaseDir))
            {
                Directory.Delete(_tempBaseDir, true);
            }
        }
    }
}