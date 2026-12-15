# Project Handoff：整合式影像處理軟體

文件更新日：2026-12-15
程式碼基準：GitHub `main`，含 VisionAuto DLL 直連、歷史資料庫修正與軟體操作手冊。發布交接 ZIP 時的 Git 基線為 `1021e73`。
Solution：MyApp4.sln
工作目錄：此文件所在專案根目錄

## 下一位 AI 從這裡接手

Windows x64 執行版及離線建置相依檔已發布於 [GitHub Release](https://github.com/falcomu-lang/my-app-4/releases/tag/handoff-2026-12-09-direct-sdk)。這版由主程式直接載入 VisionAuto DLL，SDK 目錄在「全域設定 → 內部參數」設定。[完整操作手冊 PDF](docs/exports/USER_MANUAL.pdf) · [Word 原檔](docs/exports/USER_MANUAL.docx)。

2026-12-09 後續已修正每日歷史資料庫首次同時讀寫的建欄競爭。`InspectionHistoryStore` 用 SQLite 的 `BEGIN IMMEDIATE` 保護版本重查、建表與補欄，完成後同一交易寫入 `user_version=1`。現行版本的查詢直接讀取，單筆摘要和逐片明細使用同一讀取快照。較早的 VisionAuto 交接 ZIP 早於此修正。12 份隔離資料庫結果見[驗證紀錄](docs/VALIDATION_AND_LIMITATIONS.md)。全軟體操作手冊見[操作手冊原稿](docs/USER_MANUAL.md)。

1. 取得 GitHub `main` 後，在含有 `MyApp4.sln` 的根目錄執行 `git status --short --untracked-files=normal`，閱讀 [AGENTS.md](AGENTS.md)。SDK 供應商套件位於 Release 交接 ZIP。相機與 SDK 二進位檔的授權及供應來源請隨部署另行確認。
2. 先按任務找入口。操作問題看[全程操作手冊](docs/USER_MANUAL.md)與[正式 SDK 和原圖逐片驗收](docs/VISIONAUTO_OPERATOR_GUIDE.md)。程式變更看[目前架構](docs/CURRENT_ARCHITECTURE.md)及下表。驗收結果看[驗收與已知限制](docs/VALIDATION_AND_LIMITATIONS.md)內各日期的紀錄。
3. 使用 VS MSBuild 及 .NET Framework 4.7.2 Developer Pack，依 [README 的建置步驟](README.md#建置) 還原 NuGet 並指定 SDK 路徑。原工作目錄的 Debug 和 Release 已成功建置，各 0 警告、0 錯誤。兩個舊式專案均有明確的 Compile 清單。

| 交接範圍 | 從哪裡追 | 修改時要維持的行為 |
|---|---|---|
| 檔案載圖／相機入口 | `Forms/MainForm.ImageLoading.cs`、`MainForm.CameraCapture.cs`、`MainForm.InspectionOverview.cs` | 八個控制項共用來源。相機從記憶體取得 Mono8，忙碌略過影格並顯示狀態。 |
| 檢測設定與逐片快照 | `MainForm.ExecutionSnapshot.cs`、`MainForm.DetectionParameter.ResultReview.cs`、`MainForm.InspectionLifetime.cs` | 一次執行固定設定及精度，每個物件各自保存尺寸、缺陷與綜合判定。 |
| VisionAuto | `MainForm.VisionAuto.cs`、`Services/VisionAutoSession.cs` | 依 ROI ID 從每片原圖取 Mono8，依相同座標轉換回畫。主程式在指定目錄的 AppDomain 載入 SDK。STUB 僅供試檢。 |
| 歷史、補寫與重跑 | `MainForm.InspectionHistory.cs`、`MainForm.Persistence.cs`、`Services/InspectionHistoryStore.cs` | 批次與參數使用穩定 ID。可重跑的歷史需保存原圖與參數快照。重跑結果留在本機。 |
| TCP 總控與發送 | `MainForm.ConnectionController.cs`、`MainForm.TcpDelivery.cs`、`Services/InspectionTcpResultStore.cs` | 相機和手動結果各依其來源發布；封包送逐片摘要，缺陷四角保存在本機歷史。 |

表內的 MainForm 檔案位於 `IntegratedImageProcessingApp/Forms`，Services 位於同專案。傳給下一台電腦時，也要盤點執行目錄中的 `config`、`recipe`、歷史與原圖，以及外部 JSON 和其相依樣板。這些資料可能只存在於本機，含站點設定或密碼的檔案應透過內部管道交接。不同電腦需確認原圖與外部配方儲存路徑。

**目前驗收到哪裡。** 2026-12-09 以兩片合成物件、供應商 STUB、隔離 SQLite 及本機 TCP 驗證 ROI 像素、旋轉回畫、待確認與逐片映射。本機原始輸出在 `TestResults/VisionAuto-d09/results.txt`，該目錄由 Git 忽略。可轉交的摘要已收入[驗證文件](docs/VALIDATION_AND_LIMITATIONS.md)。下一個驗收點是取得正式 SDK、產品 JSON 與樣板、已標註每片結果的原圖，先比對「執行 ROI 試檢」及「執行確認」。相機取像、產線速度與跨站網路分別留待設備驗收。

**使用交接 ZIP。** 從 GitHub Release 的 Assets 下載 Windows x64 交接版。解壓到新的資料夾後，根目錄的 `00_先讀我.txt` 有啟動與離線重建步驟。`handoff-info/WORKTREE.txt` 記載封裝當時的 Git 基線與檔案狀態，`handoff-info/SHA256.txt` 列出包內檔案的指紋，並附有建置及 VisionAuto 驗證輸出。現場 Recipe、校正、原圖與歷史資料需另外從設備移轉。

## 1. 專案定位與目前結論

### VisionAuto SDK 部署

外部缺陷框合併更新後的原始碼快照為 `handoff/my-app-4-source-2026-12-09-vision-merge.zip`。設定頁順序為外部 Recipe、結果整合。DefectIntegrationIncludeVisionAuto 預設為 true，決定是否把 SDK 框的原圖外接矩形列入同片距離合併。試檢結果依原圖、物件及 ROI 驗證有效性；正式檢測取當次結果。SDK 判級與缺陷四角明細仍各自保存。合併離線核對見[驗證紀錄](docs/VALIDATION_AND_LIMITATIONS.md)。

缺陷量測的「外部 Recipe」按物件讀取原始 Mono8 ROI。MainForm.VisionAuto 使用同一個座標轉換執行取樣和回畫。VisionAutoSession 在主程式內建立以 SDK 目錄為基底的 AppDomain，讓 SDK 載入其受控相依檔。試檢和完整檢測共用序列化的 Inspector 呼叫，直接以固定在記憶體中的 Mono8 位址執行 InspectRaw。切換 Recipe 時，新 Inspector 載入成功才替換舊資料。

- 建置方案預設讀取專案根目錄的 `VisionAuto_廠外開發包_v0.8.20.0/SDK_模擬版`。DLL 與配套檔案會放在主程式輸出目錄的 `VisionAuto` 子目錄。可透過 MSBuild 屬性 `VisionAutoSdkDirectory` 指定同介面的 SDK 套件。
- 部署正式 v0.8.20.0 SDK 時，解壓完整正式 SDK 並找出含 `VisionAuto.Sdk.dll` 的目錄，在「全域設定 → 內部參數」套用該路徑。設備 INI 的 `[Processing] VisionAutoSdkDirectory` 優先於環境變數 `VISIONAUTO_SDK_DIR`，再回退到執行檔旁的 `VisionAuto`。完整檢測在開始時固定目錄設定，同目錄可重用 SDK 載入環境，相同 Recipe 可重用 Inspector。核心版本可從外部 Recipe 分頁和 `logs/visionauto/yyyyMMdd.log` 核對。同步 DLL 呼叫返回後才處理取消與逾時。超過 300 秒的結果會捨棄，門檻可用 `VISIONAUTO_TIMEOUT_SECONDS` 調整。原生程式庫與主程式共用程序，部署正式 SDK 時須核對 OpenCV 原生相依版本並以實際原圖驗收。
- 檢測參數 INI 及歷史設定快照保存外部 JSON 路徑、SHA-256、缺陷 ROI ID 和是否納入判定。換電腦時需部署同一版產品 JSON 及樣板。歷史重跑會核對 JSON 指紋，外部樣板等相依檔需由部署端按版本保存。

總控頁的收件封存及即時顯示共用 InspectionTcpResultStore.CompareResultOrder。背景讀取完成後更新已建立的站點卡片。個別檔案讀取失敗時，MainForm.ConnectionController 保留路徑供下次開頁或頁面開啟期間重試。MainForm.Persistence 將最近一輪歷史補寫異常寫入 `history/last-recovery-errors.txt`，含時間、批次或檔名及原因，供操作員對帳。

歷史保存入口先預留工作名額，在背景準備 Recipe、選用的手動原圖與批次 JSON。原子寫入 history/pending 成功後才回報接納，再由單一工作者寫 SQLite。相機 TIFF 以暫存檔完成後重新命名，未完成的存圖可與批次接納並行。啟動與每 30 秒會排入補寫工作，依原 BatchId 提交批次及物件。拒收紀錄存於 history/rejected/yyyyMMdd，以 BatchId、CameraSequence 和 ParameterId 對帳。

小圖載入由八個顯示來源槽共同持有一個 SharedDisplayBitmap。繪圖與複製會同步存取底層 Bitmap，最後一個持有者釋放時才回收。歷史頁在開啟或按下查詢時從背景讀取每日 SQLite。一般保存及補寫成功時只傳遞批次摘要，由 UI 依已套用的篩選條件插入並累計統計。查詢期間收到的批次依 BatchId 合併去重。
2026-11-23 追溯修正涵蓋兩種影像所有權。InspectionImageFile 在準備檔案時複製編碼內容到 Windows 暫存目錄。原圖控制項、執行快照及已接納的手動歷史保存工作持有各自需要的參照，最後一個參照釋放時刪除暫存檔。相機仍直接使用記憶體影格。暫存空間須能容納同時使用的來源；程序若異常終止，可能留下暫存檔。

MainForm.ImageLoading 在套用歷史原圖時把交換下來的八個來源及完整灰階快取交給 MainForm.InspectionHistory。離開重跑頁先透過 InspectionLifetime 排空影像工作，再還原來源與設定。MainForm.ConnectionController 從指定的結果快照建立 TCP 摘要；相機收尾與手動成功確認各有發布入口，歷史重跑留在本機。兩個專案已完成 Debug 建置，實際影像、硬體及跨站驗收仍待執行。

2026-11-05 本輪驗收紀錄見 [EXECUTION_VALIDATION_2026-11-05.md](docs/EXECUTION_VALIDATION_2026-11-05.md)。先前確認的切頁提前返回與 Recipe 取消／快取交接問題已加入程式修正：隱藏的保留頁面可接受本次計算結果；切換前透過 MainForm.InspectionLifetime 等待背景運算及已排入的 UI 收尾。隔離副本的空狀態操作是修改前檢查；本輪程式修改後僅建置驗證，完整影像／相機驗收仍待執行。

本輪加入 `Forms/MainForm.ExecutionSnapshot.cs`：每次執行確認（含相機共用途徑）先深複製完整 SystemParameterSettings，保留 Original 供結果／歷史，Working 供既有運算正規化。AsyncLocal 讓本次呼叫鏈的 systemParameters 查詢使用 Working；獨立 UI 編輯仍使用 editableSystemParameters。涵蓋上游 ROI、前處理、影像關聯、物件定義及檢測條件，另固定設備精度、Recipe ID／名稱與 RunId。編輯觸發的主要快取清理延後到本次完成；獨立物件／缺陷／頻域執行入口在檢測中暫拒重入。明確換圖或切換 Recipe 仍保留原有取消規則。它尚不是獨立 pipeline，UI 欄位與快取仍共用，需依修正對照文件驗收重入與取消情境。

最新風險修正對照：[REVIEW_REMEDIATION_2026-11-05.md](docs/REVIEW_REMEDIATION_2026-11-05.md)。新增 PersistenceQueue、MainForm.Persistence 與 MainForm.TcpDelivery；第二輪另補可取消的關閉等待、history/pending 批次補寫、inbox-receipts 內容索引及暫時 I/O 錯誤重試；已接入跨頁取像保留、逐站回執、背景批次重送、計算結果歷史、精度執行快照及正常關閉排空。原 review 分數為修正前快照，未重新評分。

2026-11-04 最新全檔靜態掃描與重點呼叫鏈審查見 [CODE_DEEP_REVIEW_CURRENT.html](docs/CODE_DEEP_REVIEW_CURRENT.html)，20 面向合計 57／100，涵蓋 111 個 C# 檔。歷史精度快照、INI 原子寫入、角色啟動驗證、TCP 持久結果及命令 HMAC 已在目前來源中覆核；部分較早文件仍有過期敘述，當前實作以這次來源證據為準。優先風險為跨頁影格轉送、ACK 信任邊界、主程式無界存圖、單項 worker 上限捷徑與執行快照固定時機。評分不是實機或影像驗收。

這是一套以單台線掃描攝影機為本機取像來源的 Windows 灰階影像檢測程式。單一執行個體控制一台本機攝影機；總控頁可連接多個被控站點，收集各站的相機狀態與逐物件判定。

目前有完整的找物件、Recipe、尺寸／缺陷檢測、結果確認、檢測總覽、相機整合、歷史資料與 TCP/IP 通訊介面。程式仍由 WinForms 主視窗協調大部分流程；相機實機、公司影像、長時間負載、歷史資料保存故障處理與跨設備通訊尚未完成整體驗收。因此目前具備檢測軟體主要流程，但不能只憑程式碼存在或成功建置就認定已達產線驗收狀態。

Solution 目前含兩個專案，沒有獨立的測試專案：

- IntegratedImageProcessingApp：主檢測程式、影像處理、參數、總覽與 TCP/IP 總控。
- CameraCaptureModule：從相機擷取程式整合進來的線掃描相機 UI、Sapera 取像和米輪控制模組。

## 2. 使用流程與資料流

### 2.1 找物件與檢測設定

~~~
讀取影像
  -> 指定影像 ROI
  -> 找尋物件流程（可收合）
       -> 影像前處理
       -> 影像處理
       -> 影像關聯
       -> 整合成區塊
       -> 物件定義
  -> 檢測參數設定
       -> 尺寸量測與尺寸良品條件
       -> 平場校正
       -> 缺陷範圍與 ROI 群組
       -> 平場缺陷核心、條件一至六
       -> 頻域異常一、二
       -> 結果整合
  -> 參數結果確認
  -> 檢測總覽
~~~

「找尋物件流程」之前的影像及 ROI 設定用來建立物件搜尋結果。物件定義包含連通元件、面積／尺寸篩選、排序、編號及格位資料；尺寸與缺陷檢測以找到的每枚物件為單位。影像大小或 Recipe 改變時，相關流程需要重新確認或執行。

### 2.2 尺寸、缺陷與總判定

- 尺寸量測使用檢測參數指定的物件定義與 MASK 來源；可用全域 X/Y mm-per-pixel 轉換尺寸。
- 尺寸良品判斷以每枚物件的量測資料評估。A 規全部符合時判 A；A 未符合後才評估 B；兩者都不符合時判 NG。實際規則仍須以代表性尺寸資料驗收。
- 一般缺陷有平場影像加條件一至六，共七個核心；每核心有啟用開關、用途標籤、影像來源／對比、前處理、淡色缺陷增強、暗／亮門檻、MASK 形態處理、物件篩選與顯示選項。
- 缺陷範圍由全物件共用 ROI 定義和 ROI 群組組成。ROI 具有穩定 ID 和唯一名稱；群組保存 ROI ID 清單。各核心及頻域一／二可選不同群組。群組內重疊 ROI 以聯集方式處理，避免重疊區重複計算。啟用的條件未選有效群組時，流程會拒絕開始。
- 結果整合會依目前設定彙整暗／亮缺陷及已選擇納入的頻域結果。檢測總覽每枚物件分別顯示尺寸、缺陷、綜合判定；任何一枚物件 NG 不會把同張其他物件一併改判 NG。
- 「頻域異常」目前實際計算每格影像的加窗能量，並可選擇比較鄰近格；程式碼沒有 FFT／DFT 計算。名稱沿用既有 UI／參數命名。
- 紋理異常與自動方向線分析目前已從 UI、運算和參數模型移除。

### 2.3 結果確認與結果保留

「參數結果確認」可選檢測參數、載入影像並執行確認。尺寸量測與缺陷分析可同時運算；已啟用且需要整合或鄰格比較的頻域分析也會加入排程，並重用有效結果。各缺陷核心和 ROI 層內仍可能使用平行迴圈。

最近一次成功的結果快照含參數、影像來源、物件、量測／缺陷／整合結果及影像頁檢視狀態。切換主功能後可從記憶體還原。來源影像、參數簽章或相關設定改變時，舊結果需要失效並重新執行。這是程式執行期間的記憶體保存，不是跨程式重啟的歷史資料保存。

### 2.4 相機影格路徑

~~~
CameraCaptureModule / Sapera
  -> 取出 Mono8 8-bit 灰階 frame
  -> CameraGrayscaleFrame（影格 byte[]、寬、高、stride）
  -> LargeImageSource 固定 byte[] 並建立 OpenCV Mat view
  -> 使用目前選取的檢測參數執行物件、尺寸、平場、缺陷與頻域流程
  -> 成功或待確認的逐物件狀態交給檢測總覽
~~~

檢測輸入直接使用記憶體灰階緩衝區，不需先寫 TIFF 再讀回來。相機檢測路徑以 LargeImageSource 的參照生命週期保護影格，並在背景把原始大圖保存到主程式根目錄的 CameraCapture/yyyyMMdd；這份 TIFF 是保存／歷史來源，不會再讀回作為演算法輸入。保存失敗會記錄診斷，不應中斷目前影格的檢測。相機模組自身的自動存圖仍是另一條取像存檔設定。

總覽的操作語意：

- 「連結攝影機」在相機程式已開啟後連線並啟動 Start Preview；已連線時按鈕變成「斷開連線」。
- Software Trigger 模式連線前會要求確認機台原點，並執行 Meter Wheel Encoder Clear。
- 「連續取像」只更新總覽中的原始影像，不啟動判定。
- 「檢測」開始持續接收並判定後續影格；再次按下「停止檢測」後不再啟動新判定，已開始的影像仍會完成。
- 同一時間只處理一張影像；忙碌時收到的新影格會略過，不進入佇列。這是明確的丟棄策略，尚未以實機最大取像速率驗收。
- 若影格尺寸不符、沒有可用 Recipe 或判定未完成，總覽仍保留影像並以待確認狀態呈現。

### 2.5 TCP/IP 總控與被控

主程式依全域設定啟動本機 TCP listener，也可在「連線總控角色」連接多個被控站。設定可指定本機站點 ID、監聽 IPv4／Port、允許連線、站點 ID／名稱／IP／Port、重連、心跳逾時及進入總控頁自動連線。

目前以換行分隔 JSON 傳輸，包含 hello、station-status、command、command-ack、inspection-result、result-ack 等類型。總控端可傳送取像／檢測命令，被控端回傳狀態與逐物件等級。檢測結果先寫入 `tcp-results/outbox`。相容總控端將結果寫入 `tcp-results/inbox/yyyyMMdd` 後回 ACK。發送端以 `.delivery` 記錄已登記站台及簽收進度，全部簽收後先刪結果再刪回執。InspectionTcpResultStore 在啟動後的首次背景掃描列出既有回執，分批核對，刪檔失敗會排入重試。MainForm.TcpDelivery 即使沒有已連線站台也會執行清理。接收端依站點與 ResultId 去重。隔離環境已用本機 TCP 雙接收站確認鎖檔、重啟及部分簽收補送。跨實體電腦的連線仍待現場驗證。

被控端可選擇要求命令驗證。啟用時，被控端的 `RequireAuthenticatedCommands=true` 與總控端相對應站點的 `CommandSecret` 必須使用相同金鑰（至少 16 字元、不含空白）；命令以 HMAC-SHA256 簽章，綁定命令 ID、命令、來源／目標站點與 UTC 時間，接受時間偏差為 ±2 分鐘。接受過的命令 ID 會以日資料夾持久化在 `tcp-results/accepted-commands/yyyyMMdd`，防止重播。舊設定預設不強制驗證以維持相容。金鑰以明文存在設定檔，TCP 沒有 TLS；驗證目前只保護 command，不保護狀態／結果來源，也不提供傳輸加密或完整設備安全認證。需確保兩端時間同步。

### 2.6 角色切換與密碼

啟動時直接依 `LastSelectedRole` 初始化目前角色、下拉選單及可見功能，再由 `MainForm_Load` 開啟該角色的首頁。四種角色均免啟動密碼；手動按「套用」切換時依下表驗證。

左側角色控制分為「目前角色」標籤、候選角色下拉選單及「套用」按鈕；選下拉項目不會立即變更權限。取消密碼視窗或驗證失敗時，會還原下拉選擇並維持原角色。成功套用才更新頁面可見項目並保存 `LastSelectedRole` 至 `config/device-settings.ini`。

| 角色變更 | 驗證方式 |
|---|---|
| 切換至操作員 | 一般免密碼；若目前角色是總監控模式，需輸入 `[Password] operator`，預設 `op0000`。 |
| 切換至工程師 | `[Password] Engineer`，預設 `engineer0000`。 |
| 切換至管理者 | `[Password] Admin`，預設 `admin0000`。 |
| 切換至總監控模式 | `[Password] Monitor`，預設 `monitor0000`。 |

密碼保存於主程式執行目錄的 `SystemParameters.ini`，檔案以明文保存。根目錄同名檔只在輸出目錄尚無設定檔時作為初始檔複製；設定服務重寫主要參數、建立空白參數、載入 Recipe 時都會保留 `[Password]`。這是本機角色切換門檻，不提供個人帳號或操作紀錄；TCP 命令驗證另由設備設定的共享金鑰控制。

## 3. 功能進度與待驗收項目

| 功能 | 程式現況 | 尚待確認 |
|---|---|---|
| 大型影像顯示 | 支援影像分塊、預覽層級、縮放／平移、overlay 及大圖來源參照計數。 | 公司大圖在不同縮放倍率的清晰度、拖移流暢度、峰值記憶體。 |
| 找物件流程 | 前處理、影像處理、關聯、區塊判定、物件定義等流程已接入。 | 不同產品、影像規格、ROI 邊界與誤檢漏檢表現。 |
| Recipe 管理 | 可新建、讀取加入、選擇套用、更新、另存；清單有 ID、名稱、說明和排序。一次只有一組作用中 Recipe。 | 多組差異參數 A→B→A 重複切換、舊檔相容、現場設定保留。 |
| 平場校正 | 平場曲線、校正影像和相關 MASK 可設定及保存於檢測參數。 | 不同照明、不同曝光及重新載入參數後的完整結果。 |
| 尺寸量測 | 可建立量測線、依 MASK 範圍裁切、依設備精度顯示 pixel／mm，並產生量測紀錄。 | 標準件 X/Y 標定、斜線誤差、量測速度及規格邊界。 |
| 尺寸良品判定 | A 優先、A 不符再評估 B 的規則模型及結果表已存在。 | A/B/NG、缺量測、規則錯誤及多物件格位完整 GUI 驗收。 |
| 一般缺陷 | 平場＋條件一至六可個別設定、套用、顯示 MASK／紅框／橘框及併入結果整合。 | 代表性良／不良品的誤報率、漏檢率、時間與記憶體。 |
| ROI 定義／群組 | 全物件共用 ROI、唯一名稱、穩定 ID、群組成員排序及核心群組選擇已接入。 | 物件相對幾何差異、旋轉、比例與群組框位和運算遮罩一致性。 |
| 頻域異常一／二 | 兩組可獨立啟用、設定影像來源／對比、前處理、掃描高度、步距、垂直縮放、門檻及鄰格比較；有熱圖和異常框。 | 目標公司影像檢出率、背景誤報、ROI 邊界、速度及效果穩定性。 |
| 紋理／方向線分析 | 已移除。 | 無。 |
| 參數結果確認 | 影像與處理結果在主功能切換後以記憶體快照保留；支援尺寸／缺陷平行及結果顯示。 | 大圖記憶體生命週期、切頁／改參數／換圖失效流程與全 UI 驗收。 |
| 檢測總覽 | 原始影像、物件格位、尺寸／缺陷／綜合結果、篩選、選取聚焦、回復全圖及相機操作已接入。 | 真正相機觸發、持續檢測壓力、缺件／無效參數與現場顯示。 |
| 相機模組 | 嵌入主程式，保留相機原本設定、波形、米輪彈出視窗；具備 Mono8 frame event。 | Sapera 驅動、相機、米輪、Software／External Trigger 的實機完整驗收。 |
| TCP/IP | 本機 listener、總控多站卡片、心跳、重連、狀態／命令、結果持久 outbox／inbox／ACK／重送及 ResultId 去重已接入；命令 HMAC 可選啟用。 | 防火牆、多機、多站 ID、斷線／重啟恢復、舊版相容、命令驗證及長時間連線驗收；無 TLS，狀態／結果不驗簽。 |
| 歷史資料 | 已有日期、Recipe、判定狀態查詢、摘要卡、檢測清單、尺寸／缺陷明細及右鍵歷史重跑；相機紀錄自動保存，手動結果確認可獨立設定是否記錄及是否另存圖片。 | 驗收每日 DB、兩種記錄路徑、圖片保存失敗、舊 schema 遷移、長期容量與備份。未保留圖片時仍保存判定明細，但該筆無法用歷史原圖重新檢測。歷史重跑依批次 ParameterId 精確選擇 Recipe 快照中的參數；舊資料含多參數而無 ID 時拒絕猜測。 |

## 4. 平行運算與效能解讀

- 結果確認會把尺寸量測工作和缺陷工作同時啟動；尺寸量測可按物件平行。
- 開啟缺陷平行選項時，一般條件與啟用且需要運算的頻域一／二可一同排程；共用來源準備和鄰格比較相依仍需遵守。
- 一般缺陷、頻域及量測內部也能按物件／ROI 平行。這些是 Task Parallel Library 的工作，不等於固定建立「物件數 × 核心數」條 OS 執行緒。
- 一般缺陷、頻域、前處理及量測使用 `InspectionParallelism.For` 管理應用程式自有的平行迴圈；巢狀迴圈在現有工作內依序執行。全域設定的「最大並行工作數」1–32 可調整上限，0 為自動：不高於邏輯處理器數，最多 8。
- 此上限限制的是這些迴圈同時執行的工作 body，不是整個程序的 CPU／RAM 上限。OpenCV 原生執行緒、背景 TIFF 存檔、UI 與其他非 `InspectionParallelism` 工作不在此計數；影像副本與預覽快取也沒有因此取得記憶體預算。
- 目前沒有本次硬體的效能基準；提高上限不保證縮短牆鐘時間，需以固定大圖、Recipe 和機器量測中位數／P95、CPU 與峰值 RAM。
- 頻域每格以 OpenCV 建立的加窗影像能量為基礎，直接遍歷影像資料計算；名稱中的「頻域」不表示目前執行 DFT。
- 舊交接紀錄曾記載 2026-10-23 的合成影像比對與排程檢查。這些是當時版本的證據，不代表目前版本的公司產品影像或實機節拍已驗收。
- 舊版曾有替代輸出目錄的建置成功紀錄，不能當作目前版本的證據。2026-10-30 的建置嘗試因環境無 dotnet CLI，改用 VS2019 MSBuild 後停在方案組態階段並中止，未取得成功編譯證據。本次文件核對未再進行相機／GUI 驗收。

## 5. 設定檔、資料夾與保存語意

所有相對路徑以主程式輸出目錄為基準，除非欄位明確標出 LocalAppData。

| 檔案／路徑 | 寫入者與內容 | 重要語意 |
|---|---|---|
| SystemParameters.ini | SystemParameterIniService 保存目前正在編輯的完整檢測設定及 `[Password]` 角色密碼。 | 新建參數會重設檢測設定但保留角色密碼；它與 recipe 目錄的快照分開。 |
| recipe/parameterList.json | DetectionRecipeCatalogService 保存 Recipe ID、顯示名稱、說明與排序。 | 名稱可編輯，關聯以 ID 為主。 |
| recipe/{ID}.ini | 每個 Recipe 的完整參數快照。 | 一次只有一組載入為作用中設定；套用 Recipe 會以快照更新目前流程。 |
| config/device-settings.ini | CameraDeviceSettingsIniService 保存設備名稱／站點 ID、X/Y mm-per-pixel、換算開關、本機監聽 IP／Port、允許連線、命令驗證開關／金鑰、最大並行工作數、手動結果確認歷史記錄及圖片保留開關。 | 缺檔預設精度 1、換算關閉、ID 1、0.0.0.0:5000、允許連線及命令驗證關閉；worker 上限 0（自動），圖片保留預設開啟。程式只在輸出目錄缺少時複製初始檔。 |
| config/connection-controller-settings.xml | ConnectionControllerSettingsService 保存總控監控、進入頁面自動連線、重連、timeout、heartbeat、站點表及每站 command secret。 | MonitorCamera 預設關閉，ConnectWhenOpened 亦關閉。 |
| captureSetting.ini | CameraCaptureModule 的 SettingsService 保存相機、觸發、預覽、自動存圖、格式與米輪欄位。 | 儲存於執行檔目錄；缺少時嘗試複製同目錄的 settings.ini 或 setting.ini。 |
| CameraCapture/yyyyMMdd | 主程式相機檢測影格保存的原始灰階 TIFF；CameraCaptureModule 也會依其自動存圖設定保存影像。 | 主程式相機流程背景保存，演算法直接用記憶體 frame，不讀回 TIFF。 |
| snapshot/yyyyMMdd | 手動載入圖片執行確認後，供歷史記錄連結與重跑的影像副本。 | 由歷史紀錄功能按需複製；若複製失敗會保留來源路徑並記錄診斷。 |
| history/yyyyMMdd.db | 每日 SQLite 批次與逐物件明細。 | 使用 Windows winsqlite3.dll；啟用 WAL 與交易，schema 會補上 parameter_id 欄位以相容舊 DB。 |
| history/recipe-snapshots/{SHA256}.ini | 歷史批次對應的完整 Recipe／參數快照。 | 正規化後以 SHA-256 去重；歷史重跑以批次保存的 ParameterId 找當時使用的參數。 |
| tcp-results/outbox | 每筆檢測結果 JSON 及逐站 ACK 的 .delivery 回執。 | 全部已登記站台簽收後清理，暫時鎖檔可於解鎖或重啟後補清。待簽收資料沒有保留期限。 |
| tcp-results/inbox/yyyyMMdd | 總控端已落盤的逐筆檢測結果 JSON。 | ResultId 去重；這是 TCP 接收封存，不是每日檢測歷史 DB。 |
| tcp-results/accepted-commands/yyyyMMdd | 被控端已接受的簽章命令 ID。 | 僅在啟用命令驗證時使用，防止相同 ID 被重播。 |
| logs/camera/app.log | CameraCaptureModule 的 AppLogger 記錄相機模組例外。 | 寫在執行檔目錄下 logs/camera。 |

**存圖需求差異：** CameraSettings.SaveFolder 有模型欄位及 INI 讀寫，但目前程式存圖路徑沒有讀取該欄位。一般手動單張圖也沒有日期目錄。若現場要求所有影像固定依日期分流或指定根目錄，需另做程式修改。

## 6. 原始碼檔案職責

下表以專案內相對路徑表示。Designer 檔負責 WinForms 產生的控制項配置；事件與流程邏輯在相對應的非 Designer 檔。舊式 csproj 使用明確 Compile 清單，新增 C# 檔要一併加入專案檔。

### 6.1 Solution 與主程式根檔案

| 檔案 | 職責 |
|---|---|
| MyApp4.sln | 同時載入主程式與相機模組。 |
| .gitignore | 排除 bin／obj、Visual Studio 狀態、使用者本機檔、測試輸出、NuGet packages 及 log。 |
| IntegratedImageProcessingApp/IntegratedImageProcessingApp.csproj | 主程式 x64／.NET Framework 4.7.2 設定、NuGet／SDK／LSI DLL 參考、明確 C# Compile 清單。 |
| CameraCaptureModule/CameraCaptureModule.csproj | CameraCaptureModule x64／.NET Framework 4.7.2 設定及 Sapera managed DLL 參考。 |
| IntegratedImageProcessingApp/packages.config | OpenCvSharp、Windows runtime 與相依套件版本。 |
| IntegratedImageProcessingApp/App.config | .NET Framework runtime 目標設定。 |
| IntegratedImageProcessingApp/Program.cs | 主程式啟動、WinForms 執行環境與例外處理入口。 |
| IntegratedImageProcessingApp/config/device-settings.ini | 設備精度、軟體 ID 及本機網路 listener 初始值。 |
| IntegratedImageProcessingApp/config/connection-controller-settings.xml | 連線總控行為及站點清單初始值。 |

WinForms 的 `.resx` 資源檔保存對應表單／控制項的字串、圖示和設計器資源，不承載檢測流程邏輯：

| 檔案 | 職責 |
|---|---|
| `IntegratedImageProcessingApp/Forms/MainForm.resx` | 主檢測程式 MainForm 的 WinForms 資源。 |
| `CameraCaptureModule/Controls/CameraDisplayControl.resx` | 相機顯示控制項資源。 |
| `CameraCaptureModule/Forms/MainForm.resx` | CameraCaptureModule 主視窗資源。 |
| `CameraCaptureModule/Forms/CameraSettingsForm.resx` | 相機設定視窗資源。 |
| `CameraCaptureModule/Forms/MeterWheelControlForm.resx` | 米輪控制視窗資源。 |
| `CameraCaptureModule/Forms/MeterWheelExtensionCompareForm.resx` | 米輪多組 Compare 視窗資源。 |
| `CameraCaptureModule/Sapera/AcqConfigDlg.resx` | Sapera acquisition 設定視窗資源。 |

### 6.2 主程式 Controls

| 檔案 | 職責 |
|---|---|
| IntegratedImageProcessingApp/Controls/ImageDisplayControl.cs | 單張／大型影像檢視、縮放平移、ROI 編輯、overlay、視圖狀態與影像來源生命週期。 |
| IntegratedImageProcessingApp/Controls/ImageDisplayControl.Designer.cs | ImageDisplayControl 的 WinForms 控制項配置。 |
| IntegratedImageProcessingApp/Controls/LargeImageSource.cs | 檔案／Mat／相機 byte[] 大圖來源、tile／preview、Mat view 及參照計數。相機 buffer 由此固定後零拷貝包裝。 |
| IntegratedImageProcessingApp/Controls/CameraCaptureHostControl.cs | 延遲建立並嵌入相機 MainForm；依相機設定、總覽及遠端命令切換影格事件訂閱。 |
| IntegratedImageProcessingApp/Controls/BufferedRenderPanel.cs | 降低自繪 WinForms 面板閃爍的雙緩衝基底。 |

### 6.3 主程式 Forms

| 檔案 | 職責 |
|---|---|
| IntegratedImageProcessingApp/Forms/MainForm.cs | 主視窗狀態、參數服務初始化、功能選單結構、目前影像載入與主要生命週期協調。 |
| IntegratedImageProcessingApp/Forms/MainForm.Designer.cs | 主視窗設計器產生的三欄版面與基本控制項。 |
| IntegratedImageProcessingApp/Forms/MainForm.Navigation.cs | 左側選單導覽、功能切換、角色權限篩選、角色套用與密碼視窗、鍵盤操作及重複選取處理。 |
| IntegratedImageProcessingApp/Forms/MainForm.FunctionTree.cs | 找物件流程、影像處理步驟／群組及 ROI 清單的情境選單與清單操作。 |
| IntegratedImageProcessingApp/Forms/MainForm.GlobalSettings.cs | 全域設定頁、CameraCaptureHostControl、設備精度／IP／Port／站點 ID、命令驗證金鑰、並行工作上限、歷史選項及總控設定 UI。 |
| IntegratedImageProcessingApp/Forms/MainForm.ConnectionController.cs | TCP listener／station 連線、站點卡片、心跳狀態、命令簽章／授權、遠端取像與檢測命令、逐物件結果發布及 ACK 協調。 |
| IntegratedImageProcessingApp/Forms/MainForm.CameraCapture.cs | 接收本機相機影格、忙碌丟棄、建立記憶體影像來源、背景保存原始 TIFF、安排結果確認流程及回報總覽／歷史資料。 |
| IntegratedImageProcessingApp/Forms/MainForm.InspectionOverview.cs | 檢測總覽原圖、逐物件矩陣／選取／篩選、連線與連續取像／持續檢測按鈕。 |
| IntegratedImageProcessingApp/Forms/MainForm.InspectionHistory.cs | 歷史頁 UI、查詢／摘要／明細、手動與相機紀錄建立、手動圖片副本保留控制、歷史參數快照重跑及返回前工作狀態還原。 |
| IntegratedImageProcessingApp/Forms/MainForm.ImageView.cs | 多影像頁縮放／平移同步、視圖狀態更新及顯示模式切換。 |
| IntegratedImageProcessingApp/Forms/MainForm.Preprocessing.cs | 前處理參數 UI、步驟排序及 OpenCV 灰階前處理排程。 |
| IntegratedImageProcessingApp/Forms/MainForm.ImageProcessing.cs | 影像處理步驟運算、遮罩、來源解析與二值 MASK 快取。 |
| IntegratedImageProcessingApp/Forms/MainForm.LargeImageProcessing.cs | 大圖分塊影像處理、處理後大型預覽、MASK 建立及大型 overlay。 |
| IntegratedImageProcessingApp/Forms/MainForm.ImageRelations.cs | 影像關聯清單、步驟新增／選擇／套用 UI。 |
| IntegratedImageProcessingApp/Forms/MainForm.Relation.cs | 影像關聯群組的建置、成員管理、排序及關聯設定。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectJudgement.cs | 整合成區塊的顯示頁、來源 MASK overlay 及區塊判定 UI。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectJudgementProcessing.cs | 區塊處理方法、形態學／參數面板、區塊來源處理與結果更新。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectDefinition.cs | 物件定義清單、物件定義設定與選取管理。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectDefinitionProcessing.cs | 解析影像處理／關聯／區塊來源並啟動物件搜尋流程。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectDefinitionMaskSources.cs | 物件搜尋來源 MASK 解析、合成與快取。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectDefinitionComponents.cs | OpenCV 連通元件建立、尺寸篩選、方向／旋轉資訊及物件排序。 |
| IntegratedImageProcessingApp/Forms/MainForm.ObjectDefinitionDisplay.cs | 物件結果影像、編號框、處理計時及可見檢視更新。 |
| IntegratedImageProcessingApp/Forms/MainForm.RoiEditing.cs | 大圖上的 ROI 新增、選取、修改和座標轉換。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.cs | 檢測參數主頁協調、物件來源有效性及數量／狀態摘要。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.Management.cs | 檢測參數清單、多選、選取及動態導覽項目管理。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.Recipes.cs | 新建、匯入、套用、更新及另存 Recipe；generation 取消／防過期流程。 |
| IntegratedImageProcessingApp/Forms/DetectionRecipeDialogs.cs | Recipe 名稱、說明、選擇、管理等獨立對話框。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.GoodCondition.cs | 尺寸良品條件規則編輯、算式說明及規則表格。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.Measurement.cs | 量測工具與幾何編輯器主面板、量測設定和影像頁整合。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.MeasurementRecords.cs | 量測線／量測紀錄建立、更新、排序及表格呈現。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.MeasurementCalculation.cs | 尺寸量測計算、MASK 裁切幾何及裁切快取簽章。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.MeasurementDrawing.cs | 量測線繪製、方向限制、平行線操作與滑鼠座標轉換。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.MaskSource.cs | 尺寸／缺陷共同需要的來源 MASK、影像處理 MASK 與大型 ROI MASK 組合／快取。 |
| IntegratedImageProcessingApp/Forms/MainForm.FlatFieldCalibration.cs | 平場校正頁、取樣狀態、預覽顯示與結果狀態。 |
| IntegratedImageProcessingApp/Forms/MainForm.FlatFieldCalibration.Profile.cs | 平場取樣曲線計算、平滑、設定簽章及保存／載入。 |
| IntegratedImageProcessingApp/Forms/MainForm.FlatFieldCalibration.Correction.cs | 校正後預覽準備、分塊校正與設定／MASK 世代檢查。 |
| IntegratedImageProcessingApp/Forms/MainForm.FlatFieldCalibration.Masks.cs | 平場來源／使用位置 MASK 管理、套用、取消與 overlay。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectDisplay.cs | 各缺陷條件影像分頁的建立、啟用判斷與顯示索引。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectRegion.cs | 共用 ROI 定義、ROI 群組成員／排序、條件指派、有效性驗證及框位顯示。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectCores.cs | 平場及條件一至六的核心設定 UI、對比、前處理、門檻、MASK 及用途標籤。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectProcessing.cs | 一般缺陷 MASK 分析、物件尺寸篩選、一般核心／頻域排程及平行協調。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectIntegration.cs | 暗／亮／頻域候選合併、ROI 群組結果表、套用／取消及雙擊聚焦。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.DefectFrequency.cs | 頻域異常一／二 UI、掃描工作區、MASK 視窗查詢、加窗能量、鄰格比較、快取、計時與 overlay。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.ResultReview.cs | 結果確認 UI、載圖／選參數、執行工作協調、記憶體快照及顯示時間。 |
| IntegratedImageProcessingApp/Forms/MainForm.InspectionLifetime.cs | 影像工作／UI 收尾租約、取消後非阻塞等待、Recipe 切換接納閘門、執行參數身份檢查。新增編譯單元已列入 csproj。 |
| IntegratedImageProcessingApp/Forms/MainForm.BitmapTransfer.cs | 五條大圖預覽工作之 Bitmap 所有權移交、排程失敗／過期結果清理、UI 快取接收。以 overlay generation 防止舊工作回填已清理的快取。 |
| IntegratedImageProcessingApp/Forms/MainForm.ImageLoading.cs | 檔案來源兩階段準備／套用、八個顯示來源交換、成功後的快取失效及大圖灰階資料移交。PreparedOriginalImage 明確持有未套用或交換後的舊資源。 |
| IntegratedImageProcessingApp/Controls/ImageDisplayControl.SourceExchange.cs | 顯示來源與檢視狀態的無事件交換槽；交換期間保留舊來源，失敗可反向交換，成功後再更新畫面。 |
| IntegratedImageProcessingApp/Forms/MainForm.DetectionParameter.ResultReview.GoodJudgement.cs | 結果確認中的逐物件 A/B/NG 尺寸判定、公式運算及狀態按鈕。 |

### 6.4 主程式 Services

| 檔案 | 職責 |
|---|---|
| IntegratedImageProcessingApp/Services/SystemParameterSettings.cs | 所有找物件、物件定義、Recipe、尺寸、平場、缺陷、ROI 群組與頻域參數模型。 |
| IntegratedImageProcessingApp/Services/SystemParameterIniService.cs | SystemParameters.ini 與 Recipe INI 的欄位讀寫、預設值、正規化與舊欄位相容處理。 |
| IntegratedImageProcessingApp/Services/DetectionRecipeCatalogService.cs | Recipe 清單 JSON、參數檔加入、名稱／說明／排序及 ID 對應。 |
| IntegratedImageProcessingApp/Services/InspectionHistoryStore.cs | 每日 SQLite schema／遷移、批次與逐物件明細交易、Recipe 快照 SHA-256 去重、路徑轉換與舊資料讀取。 |
| IntegratedImageProcessingApp/Services/CameraDeviceSettingsIniService.cs | 全域設備精度、站點 ID、本機網路、命令驗證、平行工作上限及歷史選項的 INI 讀寫／預設值。 |
| IntegratedImageProcessingApp/Services/ConnectionControllerSettingsService.cs | 總控站點表、連線行為及每站 command secret 的 XML 讀寫。 |
| IntegratedImageProcessingApp/Services/InspectionTcpTransport.cs | TCP listener/client、JSON line 訊息、peer／heartbeat／連線事件與傳送。 |
| IntegratedImageProcessingApp/Services/InspectionTcpCommandSecurity.cs | HMAC-SHA256 command 簽章、常數時間比對與持久命令 ID 防重播。 |
| IntegratedImageProcessingApp/Services/InspectionTcpResultStore.cs | TCP 結果持久 outbox／inbox、ACK 清除、ResultId 去重與重送資料載入。 |
| IntegratedImageProcessingApp/Services/InspectionParallelism.cs | 應用程式自有 Parallel.For 的共同 worker 上限；巢狀工作 inline 執行。 |
| IntegratedImageProcessingApp/Services/AtomicFileWriter.cs | 以暫存檔與替換／移動方式寫入，降低設定及歷史快照被中途寫入破壞的風險。 |
| IntegratedImageProcessingApp/Services/OpenCvImageProcessingService.cs | 通用 OpenCV 影像處理函式。 |
| IntegratedImageProcessingApp/Services/OpenCvThresholdService.cs | OpenCV 門檻與二值影像處理函式。 |
| IntegratedImageProcessingApp/Services/OpenCvEdgeDetectionService.cs | OpenCV 邊緣偵測函式。 |
| IntegratedImageProcessingApp/Services/ProcessedBinaryMaskCache.cs | 已處理二值遮罩快取。 |
| IntegratedImageProcessingApp/Services/LargeImageMaskCache.cs | 大型影像 MASK 結果與 generation 快取。 |
| IntegratedImageProcessingApp/Services/LargeRoiMaskBuilder.cs | 建立大型影像 ROI／來源 MASK。 |
| IntegratedImageProcessingApp/Services/LargeRoiGrayscaleCache.cs | 大圖 ROI 灰階來源及解碼快取。 |
| IntegratedImageProcessingApp/Services/LargeImageGrayscaleDecoder.cs | 大圖灰階像素解碼及格式轉換。 |

### 6.5 CameraCaptureModule Controls、Forms、Models、Services

| 檔案或檔案組 | 職責 |
|---|---|
| CameraCaptureModule/Controls/CameraDisplayControl.cs、CameraCaptureModule/Controls/CameraDisplayControl.Designer.cs | 相機即時影像、取像顯示與原相機操作區 UI。 |
| CameraCaptureModule/Controls/LargeImageSource.cs | CameraCaptureModule 自己的分塊／大圖顯示來源；與主程式 Controls/LargeImageSource 是不同專案中的兩個類別。 |
| CameraCaptureModule/Controls/BufferedRenderPanel.cs | 相機畫面雙緩衝面板。 |
| CameraCaptureModule/Forms/MainForm.cs、CameraCaptureModule/Forms/MainForm.Designer.cs | 相機連線、預覽、擷取、相機設定／波形／米輪視窗、事件轉發及模組內存圖控制。 |
| CameraCaptureModule/Forms/CameraSettingsForm.cs、CameraCaptureModule/Forms/CameraSettingsForm.Designer.cs | 觸發模式、曝光、增益、影像格式、自動保存、顯示預覽、轉送檢測等設定 UI。 |
| CameraCaptureModule/Forms/MeterWheelControlForm.cs、CameraCaptureModule/Forms/MeterWheelControlForm.Designer.cs | 米輪連線、Encoder、Compare 等一般控制。 |
| CameraCaptureModule/Forms/MeterWheelExtensionCompareForm.cs、CameraCaptureModule/Forms/MeterWheelExtensionCompareForm.Designer.cs | 多組米輪 Compare 輸出設定。 |
| CameraCaptureModule/Forms/GrayScaleWaveformForm.cs、CameraCaptureModule/Forms/GrayScaleWaveformForm.Designer.cs | 灰階波形與取像結果檢視。 |
| CameraCaptureModule/Forms/GrayScaleWaveformSelectForm.cs、CameraCaptureModule/Forms/GrayScaleWaveformSelectForm.Designer.cs | 灰階波形／取樣位置選擇。 |
| CameraCaptureModule/Forms/GrayWaveformConfirmForm.cs、CameraCaptureModule/Forms/GrayWaveformConfirmForm.Designer.cs | 波形選擇確認流程。 |
| CameraCaptureModule/Forms/SaveProgressForm.cs | 相機程式存圖進度視窗。 |
| CameraCaptureModule/Sapera/AcqConfigDlg.cs、CameraCaptureModule/Sapera/AcqConfigDlg.Designer.cs | Sapera acquisition 設定視窗。 |
| CameraCaptureModule/Models/CameraSettings.cs | 相機、觸發、自動存圖、影像顯示與米輪設定模型。 |
| CameraCaptureModule/Models/CameraStatus.cs | 相機連線、擷取、預覽與錯誤狀態模型。 |
| CameraCaptureModule/Models/ImageSaveFormat.cs | 影像存檔格式列舉。 |
| CameraCaptureModule/Models/RollingCaptureDirection.cs | 滾動取像的方向列舉。 |
| CameraCaptureModule/Models/TriggerMode.cs | Continuous、Software、External、Single Frame 觸發模式。 |
| CameraCaptureModule/Native/Lsi8181Native.cs | LSI8181 測速輪 native DLL P/Invoke 宣告。 |
| CameraCaptureModule/Services/CameraService.cs | Sapera 相機生命週期、SDK 取像、Mono8 buffer 轉 frame、狀態及 SDK 特徵設定。 |
| CameraCaptureModule/Services/ICameraService.cs | 相機服務操作與事件介面。 |
| CameraCaptureModule/Services/ICameraImageSource.cs | 完整影格事件來源介面。 |
| CameraCaptureModule/Services/CameraImageAcquiredEventArgs.cs | 完整灰階 frame、寬高／stride、序號／時間及 Bitmap 複本產生。 |
| CameraCaptureModule/Services/CameraFrameEventArgs.cs | 相機預覽 Bitmap 事件資料。 |
| CameraCaptureModule/Services/FrameRecorder.cs | 最新／滾動影格緩衝、合成與灰階影像存檔。 |
| CameraCaptureModule/Services/IGrayPixelSource.cs | FrameRecorder 使用的灰階像素來源抽象。 |
| CameraCaptureModule/Services/SettingsService.cs | captureSetting.ini 讀寫與舊設定檔遷移。 |
| CameraCaptureModule/Services/ISettingsService.cs | 相機設定保存介面。 |
| CameraCaptureModule/Services/Lsi8181MeterWheelService.cs | LSI 米輪卡初始化、Encoder、Compare 及硬體輸出封裝。 |
| CameraCaptureModule/Services/GrayWaveformSelectionEventArgs.cs | 波形選取事件資料。 |
| CameraCaptureModule/Services/AppLogger.cs | logs/camera/app.log 檔案記錄。 |
| CameraCaptureModule/Services/UiExceptionHandler.cs | CameraCaptureModule 未處理 UI 例外的集中處理。 |
| CameraCaptureModule/Properties/AssemblyInfo.cs | 相機模組組件中繼資料。 |

## 7. 架構觀察與主要風險

### 已具備的基礎

- 主要設定使用型別化模型；ROI、Recipe、站點使用穩定 ID，減少只靠畫面文字做關聯的問題。
- 大型影像、灰階來源、OpenCV 服務、ROI／MASK 快取及相機模組已拆成獨立檔案或類別。
- 相機 Mono8 frame 有序號、時間、尺寸與 stride；LargeImageSource 固定來源 buffer，透過 OpenCV Mat view 讀取。
- Recipe、目前編輯設定、設備內部設定及總控設定有不同保存檔。

### 需要持續處理的風險

1. **主流程仍與 WinForms UI 緊密耦合。** MainForm partial 共享欄位和可變狀態。partial 只是分檔，尚未形成可單獨重用／測試的 pipeline。
2. **少數檔案承載過多責任。** 目前有 107 個 C# 檔案；MainForm 有 44 個 partial 宣告。主要大檔約為 ResultReview 3,372 行、CameraService 3,303 行、DefectFrequency 3,216 行、DefectRegion 2,877 行、SystemParameterIniService 2,763 行、MainForm 2,658 行。這些行數是 2026-10-28 檢視值；拆分應按責任界線，不設硬性行數門檻。
3. **平行工作只有應用程式迴圈上限，沒有程序級資源預算。** `InspectionParallelism` 已限制自有迴圈，仍未控制 OpenCV 原生平行化、存圖工作、影像快取及程序總 RAM；需量測 CPU、記憶體峰值及 UI 延遲。
4. **相機忙碌策略會丟影格。** 目前沒有等待佇列；這符合「忙碌時跳過新影像」的需求，但要驗收設備訊號頻率和略過計數。
5. **相機檢測路徑仍依賴結果確認頁狀態。** MainForm.CameraCapture 目前直接安排結果確認頁的物件／尺寸／缺陷流程，再將結果交給總覽與歷史紀錄。影像演算法輸入已是記憶體 frame，另在背景保存 CameraCapture/yyyyMMdd 原圖。後續應逐步抽出接受不可變 frame 與 Recipe／Parameter snapshot、回傳 InspectionResult 的共用服務，避免把 UI 頁面當成執行引擎。
6. **設定檔缺少明確 schema 版本。** SystemParameterIniService 手動維護許多鍵；Recipe 欄位新增時要檢查舊檔預設、遷移及往返讀寫。
7. **歷史功能已接入，但仍需營運級驗收。** 每日 SQLite、逐物件明細、Recipe 快照、圖片路徑及 ParameterId 重跑已存在；尚需驗收 DB 損毀復原、硬碟滿、圖片遺失、跨日切檔、保留期限、備份與多個程式同時存取。
8. **TCP 尚缺部署級協定保護。** 遠端命令可選擇 HMAC 驗證，結果有持久 ACK／重送；但無 TLS、狀態／結果訊息認證、協定版本和佇列保留期限管理。共享金鑰明文保存，需依整合程式規格評估。
9. **存圖設定與實作有差異。** CameraSettings.SaveFolder 會讀寫但目前存圖路徑不使用它；一般手動單張存圖也沒有日期目錄。
10. **測試與硬體證據不足。** Solution 沒有測試專案。離線合成資料不能代表公司影像；成功編譯也不代表相機、米輪、TCP 或算法品質已驗收。

## 8. 接手後建議順序

1. 先以代表性影像驗證找物件、ROI 群組映射、尺寸標定、缺陷誤報／漏檢和逐物件判定。
2. 用目標相機與米輪驗收連線、Software Trigger 原點確認／Encoder Clear、External Trigger、預覽開關、連續取像、持續檢測與忙碌略過。
3. 用兩台以上實際執行個體驗收 TCP 站點 ID、listener IP／port、命令 ack、重連、心跳與每站逐物件資料。
4. 驗收已實作的歷史資料流程：相機成功／待確認紀錄、手動結果確認勾選保存、每日資料庫、圖片路徑、Recipe 快照、ParameterId 遷移及多參數歷史重跑。
5. 先建立明確的檢測輸入／輸出資料契約，再抽離相機、手動載圖共用的 InspectionPipeline；禁止讓頁面切換決定檢測是否執行。
6. 擴充目前應用程式平行迴圈上限到程序級 CPU／RAM 預算（含 OpenCV 原生執行緒與存圖）；以真實大圖測量每張牆鐘時間、CPU、RAM、落後／丟棄影格數。
7. 逐步拆出純計算／序列化元件，並為 Recipe 舊檔、尺寸公式、ROI 群組、缺陷結果和歷史重跑建立可重複驗證。
8. 確認相機 SaveFolder 實際使用方式、影像保存失敗行為、歷史圖片保留期限及現場 config 更新策略。

## 9. 建置與維護

環境需求：

- Visual Studio／MSBuild 與 .NET Framework 4.7.2 Developer Pack。
- NuGet 套件；OpenCvSharp4 與 OpenCvSharp4.runtime.win 版本為 4.10.0.20240616。
- Sapera SDK 的 DALSA.SaperaLT.SapClassBasic.dll。
- LSI8181_64.dll 與相容的相機／米輪驅動和硬體。

兩個專案在 Any CPU 方案組態下均設定為 x64。相機與米輪預設 SDK 搜尋位置位於相鄰的使用者專案路徑，換開發機時應設定 CameraSdkDirectory 和 LsiNativeDirectory。VisionAuto 另有建置用的 VisionAutoSdkDirectory 與執行時的 VISIONAUTO_SDK_DIR。

~~~powershell
msbuild .\MyApp4.sln /t:Build /p:Configuration=Debug /p:Platform="Any CPU" /p:CameraSdkDirectory="C:\path\to\Sapera" /p:LsiNativeDirectory="C:\path\to\LSI\x64"
~~~

2026-11-04 已以 VS2019 MSBuild 對 `IntegratedImageProcessingApp\IntegratedImageProcessingApp.csproj` 執行 Debug Build，CameraCaptureModule 與主程式均成功輸出。這只證明編譯通過；本次未執行自動化測試、GUI、相機／米輪、公司影像、TCP 斷線重連或效能驗收。2026-10-30 的舊建置失敗紀錄只反映當日環境，不代表目前這次建置。

維護注意事項：

- 修改 SystemParameterSettings 時，同步檢查 SystemParameterIniService、Recipe 序列化、預設值、舊檔相容及 UI 綁定。
- 新增 .cs 時同步更新對應 csproj 的 Compile 清單。
- OpenCV Mat、Bitmap、大型影像來源和外部 pinned buffer 必須明確釋放；勿讓預覽、overlay 或快取長期持有不必要的大圖。
- 套用 Recipe、切換圖片或修改 ROI 後，確認相關 generation／signature／結果快照確實失效。
- 設備 config 位於執行檔旁；部署更新要避免覆蓋現場值。缺少精度時 1 mm/pixel 是預設值，不是實際校正值。
- 建置／檢視文件不等同現場驗收。本次 Debug 建置已成功；未執行 GUI、相機、米輪、公司影像、TCP 網路或效能驗收。

## 10. 大檔案拆分評估與建議

### 結論

可以拆，而且值得逐步拆。現在的主要問題不是單純「檔案多」，而是少數檔案同時包 UI 建構、流程協調、計算、快取／生命週期和資料保存。另一方面，44 個 MainForm partial 仍共用同一批欄位；只把方法搬到另一個 partial 或換檔名，會減少單檔行數，但不會降低模組耦合。

因此建議先抽出有明確輸入／輸出的純計算或持久化責任，讓 UI 收集參數、呼叫服務、顯示結果。每一步都保留既有參數與畫面行為，避免一次重寫檢測流程。現有方案沒有自動化測試專案，拆分演算法前應先建立少量可重播的合成影像與歷史資料案例；這是降低回歸風險的前置工作，不應把「編譯成功」當作結果等價證明。

### 建議優先順序

| 優先 | 目標檔案／責任 | 建議邊界 | 風險 |
|---|---|---|---|
| 1 | MainForm.DetectionParameter.DefectFrequency.cs（3,216 行） | 將掃描格座標、加窗能量、統計尺度、鄰格比較抽成 FrequencyAnomalyAnalyzer；輸入明確的來源、ROI work items 與設定，輸出候選格／分數／計時資料。WinForms 控制項、預覽和繪圖留在頁面層。先搬資料型別，再搬純計算，保持 ROI 邊界與縮放規則不變。 | 中高。這是影像檢出核心，任何座標、邊界填補、計分順序差異都可能改變結果。 |
| 2 | MainForm.DetectionParameter.ResultReview.cs（3,372 行） | 先抽「尺寸量測計算」與良品公式 parser 為獨立服務；再把執行確認協調抽成 ResultReviewRunner，回傳不可變結果快照。頁面只負責參數選擇、進度、取消與呈現。歷史 ParameterId 固定後再動這條主線。 | 高。它控制取消世代、參數 ID、物件搜尋等待、尺寸／缺陷平行、影像 generation 和 UI snapshot；不宜一次搬整檔。 |
| 3 | SystemParameterIniService.cs（2,763 行） | 保留外部 Load／Save façade，內部分成 INI 文件 parser／writer、Object Definition codec、Detection Parameter codec、共用 migration／reference repair。先抽不改格式的 helper，再驗證舊檔載入與保存往返一致。 | 中高。預設值、舊鍵遷移、ID 修復及引用關聯都集中在此；需要舊 Recipe 範例作回歸。 |
| 4 | MainForm.DetectionParameter.DefectRegion.cs（2,877 行） | 把 ROI group membership、名稱唯一性、ID 解析和啟用條件驗證抽成純 DefectRoiGroupResolver／Validator；畫框、拖曳、overlay 再考慮移到專用 UserControl。 | 中。ROI 編輯座標和運算範圍必須一致；先抽資料規則比搬滑鼠互動安全。 |
| 5 | CameraCaptureModule/Services/CameraService.cs（3,303 行） | 分開 Sapera 裝置探索／診斷、相機 feature 設定、取像生命週期；CameraService 留作協調器。不要只按行數切 helper，先用實機覆蓋 Software／External Trigger、Encoder Clear、connect／disconnect 和故障復原。 | 很高。SDK 資源生命週期與硬體設定相依，必須有可用相機／米輪才能可靠驗證。 |
| 6 | MainForm.cs、ImageDisplayControl.cs、ObjectJudgementProcessing.cs（約 2,100–2,658 行） | MainForm 保持視窗組裝與導航，將共享狀態逐步移到功能控制器／狀態物件；影像控制項分開 renderer、viewport input 與 overlay；區塊處理分開純 OpenCV 運算與 UI。 | 高。畫面狀態、快取、影像參照計數及跨頁同步容易被破壞。 |

歷史頁目前已分成 MainForm.InspectionHistory.cs（1,331 行 UI／協調）與 InspectionHistoryStore.cs（508 行 SQLite／資料模型）；這個界線比把 DB SQL 留在 MainForm 更清楚。下一步若再拆，可把歷史記錄 DTO 獨立成 model，但不應為了湊小檔而過度拆成大量單用途檔。

### 不建議的拆法與實作順序

- 不要為降低行數，把 private helper 搬到另一個 MainForm partial 後宣稱已完成模組化；它仍然共享主視窗全部狀態。
- 不要一次重寫頻域、ResultReview、CameraService。先從 pure function／DTO／codec 開始，維持公開呼叫介面。
- Designer 產生檔（如 MainForm.Designer.cs）不應手動大幅重排；版面重構應用 WinForms designer 或新增專用 UserControl。
- 新 .cs 檔須加入舊式 csproj 的 Compile 清單，並一併更新此文件檔案職責表。
- 建議每次只拆一個責任，先記錄代表性輸入的結果與計時，再搬移、比對輸出、建置並用實際 UI／影像驗收。先把 History 的 ParameterId 選擇與舊 DB 遷移驗收完成，再碰共用參數／Recipe 持久化。

### 此前版本的程式檔案修改

以下修改已包含於目前程式，不再是工作目錄未提交內容：

- MainForm.InspectionHistory.cs：增加摘要卡下方留白並使用單一框線；手動結果確認關閉圖片保留時，仍寫入歷史判定及明細但不另存圖片副本。
- MainForm.GlobalSettings.cs：歷史紀錄群組新增「保留參數結果確認的圖片」核取方塊及套用保存。
- CameraDeviceSettingsIniService.cs、config/device-settings.ini：保存圖片保留設定；舊設定檔缺少此鍵時預設保留，以延續原本行為。

上述功能仍需以實際畫面驗收。角色權限為：操作員只看參數選擇、檢測總覽、歷史資料；工程師可看其他功能但不含連線總控與全域設定；管理者可看全部；總監控模式只看連線總控。角色切換需按套用；工程師、管理者、總監控模式需各自密碼，總監控模式切回操作員需 `operator` 密碼。密碼放在 `SystemParameters.ini` 的 `[Password]`，預設為 `op0000`、`engineer0000`、`admin0000`、`monitor0000`。這只是角色切換驗證，尚無使用者帳號及操作稽核。

## 11 本次新增的規格與來源核對

- 操作手冊及功能規格以 b512791 為準，對應 58 個來源錨點；完整檔案職責仍沿用本文件與 ARCHITECTURE_REVIEW 的 107 檔盤點。
- 全域 Y 高度限制目前僅在相機入口；手動結果確認依參數參考寬高拒絕不符圖，且不保證拒收歷史。應列為後續入口一致性工作。
- 尺寸 mm 開關只控制尺寸換算，缺陷 X/Y mm 篩選直接使用全域精度。歷史快照未保存當時精度，重跑可能改值。
- TCP inspection-result 已採持久 outbox／inbox、逐站 ACK、重送與 ResultId 去重。回執以已登記站台 ID 為單位。TCP 同站 peer 清理已依連線實例比對，仍需重疊重連實測。
- 總覽持續取像／檢測跨頁的生命週期、歷史標定快照、TCP 加密與處理效能仍需驗收。驗收狀態見 docs/VALIDATION_AND_LIMITATIONS.md；其中案例是待執行計畫，不是測試通過紀錄。

### 圖文版文件 1.1

- 新增 18 張操作示意圖與 2 張目前／目標架構圖，含主畫面、全域設定、Recipe、找物件、量測與分級、平場、ROI 編輯／分組、一般缺陷、頻域、整合、結果確認、總覽、相機、歷史及總控。
- 操作手冊 27 頁、規格書 18 頁，Word 與 PDF 已同步插圖與圖說，逐頁檢視共 45 頁。圖解索引為 [docs/ILLUSTRATED_GUIDE.md](docs/ILLUSTRATED_GUIDE.md)，各圖列出程式來源。
- 圖片是依 b512791 繪製的教學示意，配置與數值為範例；不代表實際截圖或檢出效果驗證。此次未修改 C#、參數或硬體控制程式。
- 重畫與同步入口為 docs/tools/build_documents.py；不要只改 PNG，應修改 build_illustrations.py 的原稿及章節對照後重建。核對記錄與雜湊在 docs/DOCUMENTATION_VERIFICATION.json。

## 2026-11-23 逐片判定與歷史選取

- 一般缺陷核心在 ROI 交集遮罩建立後計算有效像素，完成分析後依物件編號歸入核心結果。結果確認和快照使用同一個逐片判級方法，總覽、歷史與 TCP 使用快照品級。
- 設備設定以 0 表示缺乏有效校正。保存其他設備設定時會保留缺漏的鍵或原有無效字串。歷史快照中已保存的有效正數仍依原值使用；舊版曾補成 1.0 的值與手動填入的 1.0 無法事後區分。
- 歷史頁共用選取批次的背景讀取工作，同時最多讀取一筆明細。切換選取或離頁會使舊請求失效。連續新增摘要時保留選取與已載入的明細。

### 小圖結果確認

- 頁首依逐片尺寸與缺陷品級統計，優先順序為不良、待確認、良品。
- 同次量測的工作共用一張小圖 Bitmap。建立量測遮罩時依該 Bitmap 互斥讀取，各工作取得自己的遮罩後可平行量測。
- 一般缺陷與頻域分析共用已校正影像的取得流程。小圖在目前影像、參數與遮罩版本均符合時，從校正後的小圖建立記憶體來源。結果確認可在開啟參數編輯頁之前執行。

### Recipe 更新與站點狀態

- DetectionRecipeCatalogService 依清單的絕對路徑建立具名互斥鎖，協調同一 Windows 工作階段內的清單編輯、參數載入及復原。沿用既有 Recipe ID、INI 路徑與 JSON 格式。更新期間的 `*.recipe-update` 保存舊參數或標記原檔缺漏，清單的 UpdatedUtc 是提交依據。下次讀取時可完成中斷的復原。
- TCP 的 IsInspecting 代表本機總覽或遠端持續檢測正在運作。本機啟動成功、停止、啟動失敗或斷線時會立即發布狀態。站點卡片收到回報後會把模式與狀態文字一併顯示。
