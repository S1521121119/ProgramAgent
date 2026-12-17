using System;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace ProgramUpdater.Utilities
{
    internal static class SystemUtils
    {
        /// <summary>
        /// 取得單一實例鎖；同一執行檔資料夾已有 Agent 執行中時回傳 null。
        /// 呼叫端需持有回傳的 Mutex 直到程式結束。
        /// </summary>
        public static Mutex TryAcquireSingleInstanceMutex()
        {
            // 以執行檔資料夾區分實例：同資料夾共用 Config.ini、TempUpdate 與報告檔，必須互斥；不同資料夾可各自部署
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\').ToLowerInvariant();
            string hash;
            using (SHA256 sha256 = SHA256.Create())
            {
                hash = BitConverter.ToString(sha256.ComputeHash(Encoding.UTF8.GetBytes(baseDirectory))).Replace("-", "").Substring(0, 16);
            }

            try
            {
                // Global\ 讓不同登入工作階段 (如遠端桌面) 也能互相偵測
                Mutex mutex = new Mutex(true, $@"Global\ProgramAgent_{hash}", out bool createdNew);
                if (createdNew)
                    return mutex;

                mutex.Dispose();
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                // Mutex 已由其他權限 (如系統管理員) 的實例建立，視為已在執行
                return null;
            }
        }

        public static bool IsAdministrator()
        {
            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}