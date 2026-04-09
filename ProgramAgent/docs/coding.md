# ProgramAgent 開發流程

## 0. 專案基礎設定
- [O] 將專案輸出類型確認為 ConsoleApp (.Net Framework 4.8)。
- [O] 引用 `ini-parser v2.5.2` (已存在於 packages)。
- [O] 引用 `System.IO.Compression` 用於 ZIP 備份。
- [O] 實作 Administrator 權限檢查：啟動時若無權限則報錯並結束。
- [O] 實作 Logging 系統：
    - [O] `LogTrace`, `LogDebug`, `LogInfo`, `LogWarn`, `LogError`, `LogFatal`
    - [O] 格式：`[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [T/D/I/W/E/F] {msg}`
    - [O] 顏色對應：T:DarkBlue, D:DarkGray, I:Gray, W:DarkYellow, E:DarkRed, F:DarkMagenta (透過 Console 輸出)。

## 1. SystemLog
- [O] 實作同時 Log 到 `./SystemLog.txt` 和 `./AgentLog/yyyy/MM/dd/SystemLog_{yyyyMMdd}.txt` 的功能。
- [O] 每次啟動程式都會刪掉 `./SystemLog.txt`。

## 2. 設定檔處理 (Config.ini)
- [O] 使用 `ini-parser` 讀取/寫入 `Config.ini`。
- [O] 定義 `[System]`：`LocalFolder`, `RemoteFolder`。
- [O] 定義 `[Program]`：`ProgramPath`, `Status` (Inactive, Active, Idle)。

## 3. 更新流程
- [O] 若偵測到有更新，且當前受控程式處於關閉狀態（或當程式關閉時），應自動啟動更新流程。
- [O] **比對階段**：
    - [O] 遞迴獲取 `RemoteFolder` 與 `LocalFolder` 檔案清單。
    - [O] **篩選規則**：優先比對「修改日期」與「檔案大小」，若兩者皆一致，才進行 Hash (SHA-256) 比對。
    - [O] **強制更新條件**：若「修改日期」不一致，但「檔案大小」與「Hash」皆一致，仍視為需要更新（以確保本地檔案日期與遠端同步）。
    - [O] 篩選出需要更新的檔案（New 或符合上述比對失敗項）。
    - [O] **INI 特殊規則**：若為 .ini 檔案，檢查 Remote 的所有 Key 是否都存在於 Local。若 Key 已存在（不論值），則不視為「SHA-256 不同」以避免備份循環；若有 Key 缺失，則列入更新。
- [O] **檔案佔用檢查 (File Lock Check) **：
    - [O] 在執行任何備份 or 覆蓋動作之前，針對所有即將被覆蓋的 Local 檔案，嘗試以 `FileShare.None` 模式開啟。
    - [O] 若拋出 Exception (代表檔案被佔用)，Log 記錄錯誤並立即中斷更新流程，不進行後續動作。
- [O] **備份與暫存階段**：
    - [O] 建立 `TempUpdate` 資料夾。
    - [O] 將即將被覆蓋的 Local 原始檔案壓縮備份至 `./AgentLog/yyyy/MM/dd/{FolderName}_{yyyyMMddHHmmssfff}.zip`。
    - [O] 將 Remote 新檔案下載/複製到 `TempUpdate`。
    - [O] 針對 .ini 檔案，在 `TempUpdate` 中執行合併邏輯（保持結構，覆蓋 Key，新增 Key）。
- [O] **套用階段**：
    - [O] 確認 `TempUpdate` 準備就緒後，一次性將檔案移入 `LocalFolder`，如果ini檔案存在則使用合併方式。
    - [O] 若為 .ini，強制更新並覆蓋現有 Key，新增不存在的 Key (依賴遠端不放置需保留的本地設定檔來避免衝突)。
    - [O] 記錄壓縮時間、ZIP 大小與更新報告。
- [O] **詳細更新報告 (Update Report Detail)**：
    - [O] **檔案路徑與命名**：每次更新任務產出一份詳細報告，存檔於 `./AgentLog/yyyy/MM/dd/UpdateReportDetail_{yyyyMMddHHmmss}.csv`。
    - [O] **格式規範 (CSV)**：
        - [O] **編碼**：使用 UTF-8 with BOM。
        - [O] **換行**：一個檔案的異動紀錄佔用一行 (Row)。
        - [O] **跳脫字元處理**：路徑斜線統一格式，特殊字元依 RFC 4180 標準處理。
    - [O] **擴充欄位定義 (Header)**：`Action`, `LocalPath`, `RemotePath`, `FileSize`, `Hash`, `BackupArchive`, `Memo`。
- [O] **摘要更新報告 (Update Report Summary)**：
    - [O] **檔案路徑**：於執行檔根目錄維護 `./UpdateReport.csv`。
    - [O] **寫入規則**：每次更新任務完成後（不論成功失敗）皆追加一筆紀錄。
    - [O] **格式規範**：使用 UTF-8 with BOM。
    - [O] **欄位定義 (Header)**：
        1. `Date`：更新日期 (yyyy/MM/dd)。
        2. `Time`：更新時間 (HH:mm:ss)。
        3. `Result`：更新結果 (Success / Fail)。
        4. `ErrorMessage`：失敗原因（若成功則留空）。
        5. `OverwriteCount`：需要覆蓋的檔案數量（不包含 .ini 檔案，亦不包含內容相同的檔案）。
        6. `IniChangeCount`：.ini 檔案的修改數量。
        7. `DetailReportPath`：詳細更新報告的完整路徑。
        8. `BackupPath`：備份 ZIP 的完整路徑(若無則留空)。
        9. `BackupSize`：備份 ZIP 的檔案大小 (Bytes)。

## 4. 程式管理 (Program Lifecycle)
- [O] **啟動檢查**：
    - [O] 啟動前檢查 `ProgramPath` 是否已在執行.
    - [O] 若正在執行，Log 報錯並結束 Agent。
    - [O] **程式尚未啟動**：
        - [O] 更新完成後啟動程式，Log 記錄 Process ID。
    - [O] **程式已經啟動**：
        - [O] 檢查更新，如果有更新需求則Log紀錄提醒使用者。
    - [O] 啟動完成後更新 `Config.ini` 的 `Status = Active`。
- [O] **監控迴圈**：
    - [O] 若 Process 消失 (手動關閉或崩潰)，**不主動重開**，僅更新 `Status = Inactive`，並 Log 記錄。
    - [O] 若 Process 存活但 `Config.ini` 的 Status 被改為 `Inactive`，Agent 應強制改回 `Active`。
    - [O] 若 `Status` 變化則 Log。
    - [O] **監控頻率**：每 5 秒執行一次存活與狀態檢查，每 5 分鐘額外執行一次遠端更新確認。
        - [O] **程式重新啟動**：若有更新項目提示使用者。
        - [O] **程式偵測關閉**：啟動更新流程。

## 5. 異常處理與測試
- [O] 處理 `ProgramPath` 為空的情況 (僅執行更新)。
- [O] 處理資料夾權限與遠端路徑不可達。
- [O] 測試各類路徑深度的檔案更新。
- [O] 測試目標檔案被佔用時的更新阻斷機制。
- [O] 測試更新到一半強制報錯時的 ZIP 還原機制。
- [O] 測試 INI 合併邏輯。