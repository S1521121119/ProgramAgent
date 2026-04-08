using Microsoft.VisualStudio.TestTools.UnitTesting;
using ProgramAgent.Utilities;
using System.IO;

namespace ProgramAgentTests
{
    [TestClass]
    public class ProgramAgentTests
    {
        [TestMethod]
        public void TestGetSha256()
        {
            string path = "test_hash.txt";
            File.WriteAllText(path, "hello world");
            try
            {
                string hash = FileUtils.GetSha256(path);
                Assert.AreEqual("b94d27b9934d3e08a52e52d7da7dabfac484efe37a5380ee9088f7ace2efcde9", hash, "SHA256 calculation failed");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [TestMethod]
        public void TestEscapeCsv()
        {
            Assert.AreEqual("normal", FileUtils.EscapeCsv("normal"));
            Assert.AreEqual("\"with,comma\"", FileUtils.EscapeCsv("with,comma"));
            Assert.AreEqual("\"with\"\"quote\"", FileUtils.EscapeCsv("with\"quote"));
            Assert.AreEqual("C:/Path/Backslash", FileUtils.EscapeCsv("C:\\Path\\Backslash"));
        }

        [TestMethod]
        public void TestMergeIniFiles()
        {
            string source = "test_source.ini";
            string target = "test_target.ini";
            string output = "test_output.ini";

            try
            {
                File.WriteAllText(source, "[Section1]\nKey1=NewValue\nKey2=AddedValue");
                File.WriteAllText(target, "[Section1]\nKey1=OldValue\n[Section2]\nKey3=KeepValue");

                UpdateManager.MergeIniFiles(source, target, output);

                // Use the parser from FileUtils or locally for testing if needed,
                // but UpdateManager uses an internal parser. Let's create a local one.
                var parser = new IniParser.FileIniDataParser();
                var result = parser.ReadFile(output);
                Assert.AreEqual("NewValue", result["Section1"]["Key1"], "INI Merge: Override Key failed");
                Assert.AreEqual("AddedValue", result["Section1"]["Key2"], "INI Merge: Add Key failed");
                Assert.AreEqual("KeepValue", result["Section2"]["Key3"], "INI Merge: Keep existing Section/Key failed");
            }
            finally
            {
                if (File.Exists(source)) File.Delete(source);
                if (File.Exists(target)) File.Delete(target);
                if (File.Exists(output)) File.Delete(output);
            }
        }

        [TestMethod]
        public void TestShouldUpdate()
        {
            string f1 = "f1.txt";
            string f2 = "f2.txt";
            string i1 = "i1.ini";
            string i2 = "i2.ini";

            try
            {
                // Case 1: Non-INI SHA different
                File.WriteAllText(f1, "content1");
                File.WriteAllText(f2, "content2");
                Assert.IsTrue(UpdateManager.ShouldUpdate(f1, f2), "ShouldUpdate: Content different check failed");

                File.WriteAllText(f2, "content1");
                Assert.IsFalse(UpdateManager.ShouldUpdate(f1, f2), "ShouldUpdate: Content same check failed");

                // Case 2: INI special rules
                File.WriteAllText(i1, "[S]\nKey1=Val\nKey2=Val");
                File.WriteAllText(i2, "[S]\nKey1=Val");
                Assert.IsTrue(UpdateManager.ShouldUpdate(i1, i2), "ShouldUpdate: INI missing Key in local check failed");

                File.WriteAllText(i1, "[S]\nKey1=RemoteVal");
                File.WriteAllText(i2, "[S]\nKey1=LocalVal");
                Assert.IsFalse(UpdateManager.ShouldUpdate(i1, i2), "ShouldUpdate: INI keys same check failed (should be false)");
            }
            finally
            {
                if (File.Exists(f1)) File.Delete(f1);
                if (File.Exists(f2)) File.Delete(f2);
                if (File.Exists(i1)) File.Delete(i1);
                if (File.Exists(i2)) File.Delete(i2);
            }
        }

        [TestMethod]
        public void TestIsFileLocked()
        {
            string path = "lock_test.txt";
            File.WriteAllText(path, "lock me");
            try
            {
                Assert.IsFalse(FileUtils.IsFileLocked(path), "IsFileLocked: Not locked check failed");

                using (FileStream fs = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.IsTrue(FileUtils.IsFileLocked(path), "IsFileLocked: Locked by current process check failed");
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}