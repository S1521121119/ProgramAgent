# ProgramAgent

Windows 程式資料夾更新工具：將來源資料夾的新版檔案同步到目標資料夾，更新前自動備份，並可依履歷退版。

> Windows folder-sync updater for .NET Framework 4.8: scheduled or on-demand updates with INI merging, backups, and rollback.

## 組成

| 程式 | 用途 |
| --- | --- |
| `ProgramUpdater.exe` | 更新工具本體：比對、更新、查看履歷、退版。可單獨使用，提供互動選單與命令列。 |
| `ProgramAgent.exe` | 常駐排程器：啟動時及之後每隔固定時間，執行同資料夾的 `ProgramUpdater.exe update -F`。 |

只需要手動更新時，使用 `ProgramUpdater.exe` 即可；需要定期自動更新時，再搭配 `ProgramAgent.exe`。

## 功能

- 以檔案內容判斷差異，不看修改日期
- `.ini` 以 section / key 為單位合併，並維持目標檔案原本的編碼
- 更新前檢查檔案佔用與寫入權限，有檔案被擋下時不變更任何檔案
- 每次更新與退版都會建立備份及履歷；套用失敗時自動還原
- 以 glob 規則設定要同步或排除的檔案
- 同一資料夾只允許一個實例執行

## 快速開始

1. 將 `ProgramUpdater.exe`（需要定期更新時加上 `ProgramAgent.exe`）放在同一個資料夾，建議與目標資料夾分開。
2. 執行一次 `ProgramUpdater.exe`，會在旁邊產生 `Config.ini`。
3. 填入來源與目標資料夾：

   ```ini
   [System]
   SourceFolder = D:\Release\MyApp
   TargetFolder = C:\MyApp
   HistoryFolder =
   ```

4. 執行 `ProgramUpdater.exe check` 確認異動清單，再執行 `ProgramUpdater.exe update`。
5. 需要定期更新時，啟動 `ProgramAgent.exe` 並保持執行。

## 指令

不帶參數執行 `ProgramUpdater.exe` 會進入互動選單。

| 指令 | 說明 |
| --- | --- |
| `ProgramUpdater check` | 列出異動，不修改目標資料夾 |
| `ProgramUpdater update [--force\|-F]` | 執行更新；有 `M` 檔案時會先詢問，加上 `-F` 則直接覆蓋 |
| `ProgramUpdater history` | 列出更新與退版履歷 |
| `ProgramUpdater rollback [#\|id] [--force\|-F]` | 退到指定履歷之前的狀態，預設為最新一筆 |
| `ProgramUpdater help` | 顯示用法（需先設定 `TargetFolder`） |

### 異動符號

| 符號 | 意義 |
| --- | --- |
| `+` | 新增的檔案 |
| `M` | 內容不同，更新時會覆蓋（`.ini` 則為既有 key 的值不同） |
| `E` | `.ini` 只新增 section / key |
| `D` | 只存在於目標資料夾；僅列出，更新時不會刪除 |
| `-` | 退版時會刪除的檔案（在被退掉的更新中新增） |

### Exit code

| 代碼 | 意義 |
| --- | --- |
| `0` | 成功，或沒有需要處理的項目 |
| `1` | `check` 發現待更新的異動 |
| `2` | 錯誤 |
| `3` | 使用者取消，或因檔案佔用、沒有權限而未執行 |

## 設定

### Config.ini

兩支程式共用執行檔旁的 `Config.ini`，相對路徑以執行檔資料夾為基準。

| Section | Key | 說明 |
| --- | --- | --- |
| `System` | `SourceFolder` | 更新檔的來源資料夾 |
| `System` | `TargetFolder` | 要被更新的資料夾 |
| `System` | `HistoryFolder` | 備份與履歷的位置，留白時使用執行檔旁的 `History` |
| `Timer` | `UpdateCheckIntervalMinutes` | `ProgramAgent` 的執行間隔（分鐘），預設 `5` |

### IncludeList.txt / ExcludeList.txt

首次比對時自動產生，每行一條 glob 規則，檔案內附語法說明。排除規則優先；預設同步所有檔案，但排除 `*.log`。

### INI 合併規則

- 來源有、目標沒有的 section / key：新增
- 兩邊都有但值不同的 key：**以來源的值覆蓋**
- 只有目標有的 key：保留
- 無法解析的 `.ini`：視為一般檔案，整個覆蓋

> **注意**：`ProgramAgent` 以 `-F` 執行更新，不會詢問就覆蓋。若目標端的 `.ini` 含有不應被覆蓋的設定，請從來源檔移除那些 key，或將該檔案加入 `ExcludeList.txt`。

## 輸出檔案

以下檔案預設都在執行檔旁（`History` 的位置可由 `HistoryFolder` 變更）：

| 路徑 | 內容 |
| --- | --- |
| `History\<時間>\` | 每次更新或退版的備份（`backup.zip`）、異動清單（`manifest.csv`）與資訊（`info.ini`） |
| `UpdateReport.csv` | 每次更新或退版的結果摘要 |
| `UpdaterLog\` | `ProgramUpdater` 的每日 log |
| `AgentLog\` | `ProgramAgent` 的每日 log |
| `SystemLog.txt` | `ProgramAgent` 本次執行的 log |

履歷不會自動清除，請視磁碟空間自行整理。

## 建置

需要 Windows、Visual Studio（含 .NET Framework 4.8 開發工具）。

1. 以 Visual Studio 開啟 `ProgramAgent.sln`
2. 還原 NuGet 套件
3. 以 `Release` 組態建置

執行檔分別輸出至 `ProgramAgent\bin\Release` 與 `ProgramUpdater\bin\Release`。相依的 DLL 已由 [Costura.Fody](https://github.com/Fody/Costura) 內嵌至執行檔。

單元測試位於 `ProgramAgentTests`，可由 Visual Studio 的 Test Explorer 執行。
