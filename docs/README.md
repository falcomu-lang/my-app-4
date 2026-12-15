# 整合式影像處理軟體文件

主文件集原版為 1.2，核對日期 2026-11-04。2026-12-09 新增正式 SDK 部署與無相機操作分冊，並更新接手入口。各項實測依[驗收與已知限制](VALIDATION_AND_LIMITATIONS.md)的日期與使用環境判讀。

本文件集供操作人員、調機工程師與後續維護者使用。程式已具備單攝影機檢測的主要流程；正式設備適用性仍需依代表影像、實機觸發、連續運轉與通訊的驗收結果判斷。目標架構中的類別與模組是改善建議。

本次風險修正見 [2026-11-05 修正對照](REVIEW_REMEDIATION_2026-11-05.md)，包含新版 TCP 回執相容性、已接入防護及仍待驗收範圍。

## 文件入口

最新審查請閱讀 [CODE_DEEP_REVIEW_CURRENT.html](CODE_DEEP_REVIEW_CURRENT.html)：20 面向、總分 57／100；完整掃描與評分資料在 `audit-2026-11-04-current`。舊 `CODE_DEEP_REVIEW.html` 及 `audit-2026-11-04` 保留作改版前快照，不能直接作為當前待辦清單。

| 文件 | 適用對象 | 內容 |
|---|---|---|
| [新 AI 接手入口](../PROJECT_HANDOFF.md#下一位-ai-從這裡接手) | 維護者 | 工作目錄、程式入口、建置、要帶走的現場資料與下一個驗收點 |
| [VisionAuto 正式 SDK 部署與離線操作](VISIONAUTO_OPERATOR_GUIDE.md) · [列印版 PDF](exports/VISIONAUTO_OPERATOR_GUIDE.pdf) | 調機與驗收人員 | SDK 資料夾、兩種 Recipe、原圖逐片試檢、完整判定及歷史對帳 |
| [交接圖解 HTML](PROJECT_HANDOFF.html) | 接手開發者、設備整合與調機工程師 | 五種現況圖解：架構、循序、流程、資料流與部署；單檔離線，含放大、SVG 匯出及列印功能。這是 2026-11-03 / 9aa7c8c 的快照；最新實作狀態請以根目錄 handoff 與本版規格為準。 |
| [圖解操作指南](ILLUSTRATED_GUIDE.md) | 所有讀者 | 18 張操作圖解及 2 張目前／目標架構圖，附章節與程式來源 |
| [操作手冊](USER_MANUAL.md) | 操作員、調機工程師 | 設備設定、Recipe、找物件、尺寸與缺陷、取像、歷史與總控操作 |
| [功能規格書](SYSTEM_SPECIFICATION.md) | 工程師、系統整合者 | 輸入輸出、判定、設定預設值、記錄、通訊與限制 |
| [目前架構](CURRENT_ARCHITECTURE.md) | 維護者 | 現有依賴、資料流、排程與影像生命週期 |
| [目標架構與遷移計畫](TARGET_ARCHITECTURE.md) | 維護者、規劃者 | 模組邊界、拆分順序與完成條件 |
| [驗收與已知限制](VALIDATION_AND_LIMITATIONS.md) | 驗收與維護人員 | 已知風險、可執行的驗收案例與證據格式 |
| [程式對照表](SOURCE_TRACE.md) | 開發人員 | 文件規則對應的程式位置及檢查方法 |
| [既有完整交接](../PROJECT_HANDOFF.md) | 接手人員 | 檔案職責、現況及建置資訊 |
| [完整架構檢視](../ARCHITECTURE_REVIEW.md) | 開發人員 | 107 個自有 C# 檔案盤點、大型方法與拆分候選 |

## 可交付版本

操作手冊與規格書的 Word、PDF 放在 exports 目錄。Markdown 是維護原稿；內容修改後應重新產出 Word／PDF，避免多個版本不同步。

全軟體操作手冊為 2026-12-09 的 1.3 版，含 17 章、18 張操作示意圖。Word 已由目前原稿產生，含 SDK 路徑設定的 34 頁 PDF 由同一份 Word 匯出。功能規格書 Word／PDF 仍為 1.1 版的 18 頁快照。圖中配置與數值供說明操作。

- [操作手冊 Word](exports/USER_MANUAL.docx)
- [操作手冊 PDF](exports/USER_MANUAL.pdf)
- [功能規格書 Word](exports/SYSTEM_SPECIFICATION.docx)
- [功能規格書 PDF](exports/SYSTEM_SPECIFICATION.pdf)

## 如何判讀狀態

「已實作」表示目前原始碼中可以追到對應路徑。「待驗證」表示仍需實際影像、GUI、硬體或網路確認。「已知風險」表示靜態追讀發現具體問題，尚未藉由這次文件工作修正。「目標」表示後續建議。

近期離線實測及其環境見[驗收與已知限制](VALIDATION_AND_LIMITATIONS.md)。相機、米輪、公司產品影像、跨電腦通訊及產線速度依實際設備與產品另行驗收。

## 維護方式

每次功能調整，先更新對應手冊章節與規格，再更新程式對照表及驗收案例。文件需記錄程式提交與核對日期。已知問題只有在完成修正並有驗證證據後才能標示結案。效能數字需附影像規格、參數、電腦及測量範圍。

docs/tools/build_documents.py 可從 Markdown 重新產出兩份 Word。PDF 應由同一份 Word 轉出並逐頁檢視；匯出與檢視方法見 [文件產出說明](tools/README.md)。
