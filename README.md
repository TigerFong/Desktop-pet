# 叢雨桌寵 (SmartDesktopPet)

一個基於 WPF 的 AI 桌面寵物，預設整合智譜 GLM 大模型，也支援自訂任何 OpenAI 兼容模型（OpenAI、DeepSeek、OpenRouter、Ollama 本地模型等），能夠與你對話、執行系統指令、操作瀏覽器、進行語音輸入，並擁有豐富的互動功能。

## 📥 下载

- **官方网站**：https://tigerfong.github.io/Desktop-pet/（角色介绍、互动演示、换装预览）
- **直接下载 v3.0.0**：[Desktop-pet.zip](https://github.com/TigerFong/Desktop-pet/releases/download/v3.0.0/Desktop-pet.zip)（约 138 MB，Windows 10/11 64 位）
- **更新日志 / 历史版本**：https://github.com/TigerFong/Desktop-pet/releases/tag/v3.0.0

> 发布包为框架依赖版，需先安装 [.NET 10 桌面运行时](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。
> SHA-256：`3662da455cdfeeffd9a0df5f62924d636f8472b9cd056c249a22a2c228c89733`

## 📖 專案簡介

「叢雨」是一位古風傲嬌的桌面寵物，她不只是陪你聊天，還能幫你：

- 打開網站、搜尋資料、播放 YouTube 音樂
- 開啟電腦中的軟體、遊戲或檔案
- 截取螢幕畫面並進行視覺吐槽
- 透過語音輸入與你互動
- 在對話框直接說「提醒我…」設定待辦提醒，由 LLM 判斷是普通對話還是設定提醒
- 好感度系統，與你培養感情（且防止篡改）

本專案使用 .NET 10 (Windows) + WPF 開發，結合 Playwright 實現瀏覽器自動化，並使用 Whisper.net 進行高準確度的離線語音辨識。

## ✨ 功能特性

- **AI 對話**：預設智譜 GLM，可自訂任何 OpenAI 兼容模型，支援工具呼叫（Function Calling）
- **瀏覽器自動化**：使用 Playwright 操作真實 Chromium，可開啟網站、搜尋、播放 YouTube、點擊與輸入
- **系統指令**：開啟本機軟體、遊戲、檔案（自動搜尋桌面、文件、下載區等）
- **螢幕視覺分析**：截取全螢幕並發送給視覺模型進行描述與吐槽
- **語音輸入**：整合 Whisper.net 進行離線中文語音辨識（需下載模型）
- **好感度系統**：
  - 每日簽到、對話增加好感度
  - 好感度里程碑解鎖特殊對話
  - **HMAC-SHA256 簽章防篡改**，手動修改檔案將導致好感度歸零
- **待辦事項**：直接在對話框輸入（例如「提醒我明天下午三點開會」），由 LLM 判斷是普通對話還是設定提醒；時間到會彈出通知，右鍵選單的「待辦事項」可查看或刪除
- **服裝切換**：多套服裝（神道、制服、浴衣、便服）
- **表情系統**：根據對話內容自動切換表情（開心、生氣、害羞、驚訝、嫌棄）
- **系統監控**：監控 CPU、記憶體、電池電量，過高時會提醒你
- **系統狀態面板**：右鍵選單「系统状态」查看 CPU、内存、GPU、网速与 C/D/E/F 等固定磁盘占用，每秒自动刷新；也可以在对话框直接问「现在 CPU 多少」「C 盘还剩多少空间」
- **縮放模式**：按住 Shift + 滾輪即可調整寵物大小
- **拖曳移動**：按住寵物即可拖動位置

## 🛠️ 技術棧

| 類別 | 技術 |
|------|------|
| 框架 | .NET 10 (Windows), WPF |
| AI 模型 | 智譜 GLM / 任何 OpenAI 兼容模型（可自訂） |
| 瀏覽器自動化 | Microsoft.Playwright |
| 語音辨識 | Whisper.net + NAudio |
| 語音合成 | System.Speech（舊版，可選） |
| 影像處理 | System.Drawing.Common |
| GIF 播放 | WpfAnimatedGif |
| 加密 | HMAC-SHA256（System.Security.Cryptography） |

## 📋 環境需求

- Windows 10 / 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（或將專案目標框架改為 `net8.0-windows`）
- Visual Studio 2022（建議）
- 網路連線（用於呼叫 GLM API）
- 麥克風（若需語音輸入）

## 🚀 快速開始

### 1. 配置模型與 API Key

推荐直接在程序里配置：首次启动会弹出「自定义模型」窗口；之后也可以右键点击宠物 →「🧠 自定义模型」随时更换。

窗口里可以选择预设服务商（智谱 GLM / 魔搭 ModelScope / OpenAI / DeepSeek / OpenRouter / Ollama 本地），也可以选「自定义（OpenAI 兼容）」手动填写：

| 字段 | 说明 |
|------|------|
| 服务商 | 预设服务商，或自定义（OpenAI 兼容） |
| API 地址 | 完整的 `chat/completions` 接口地址，例如 `https://api.deepseek.com/chat/completions` |
| API Key | 通过 Windows DPAPI（当前用户作用域）加密保存，按接口地址分别存储；本地模型可留空 |
| 文字模型 | 对话使用的模型名 |
| 视觉模型 | 截图分析使用的模型名，留空则不启用视觉功能 |

点「测试连接」可以先验证地址、Key 和模型是否可用，再点「保存」立即生效。保存的配置写入 `%APPDATA%\CongYuPet\modelconfig.json`（不含 Key），Key 加密写入 `%APPDATA%\CongYuPet\apikeys.dat`，不会以明文出现在项目目录里，也不会被重新构建覆盖。

也可以使用环境变量（优先级最高，适合开发机临时覆盖）：

```powershell
setx PET_API_KEY "你的_API_Key"          # 任何服务商通用
setx ZHIPU_API_KEY "你的_API_Key"        # 仅服务商为智谱时生效
setx MODELSCOPE_API_KEY "你的_Token"     # 仅服务商为魔搭 ModelScope 时生效
```

`appsettings.json` 只作为默认配置（可从 `appsettings.example.json` 复制，文件已加入 `.gitignore`）：

```json
{
  "ZhipuApi": {
    "Provider": "zhipu",
    "ApiKey": "",
    "ApiUrl": "https://open.bigmodel.cn/api/paas/v4/chat/completions",
    "TextModel": "glm-4.5-flash",
    "VisionModel": "glm-4.6v-flash"
  }
}
```

> **读取优先级**：环境变量 > `%APPDATA%\CongYuPet\modelconfig.json`（界面保存的配置）> 程序目录 `appsettings.json` > 内置默认值。
>
> **旧配置兼容**：旧版 `%APPDATA%\CongYuPet\apikey.dat` 中的 Key 会自动迁移为智谱（`open.bigmodel.cn`）的加密 Key；`appsettings.json` 中的明文 `ApiKey` 也会在启动时迁移到 DPAPI 并抹掉明文。
>
> **模型更换说明**：使用界面保存即可立即生效；也可以手动修改 `appsettings.json` 的 `ApiUrl` / `TextModel` / `VisionModel`（未通过界面保存过配置时生效）。

### 2. 下載 Whisper 模型（可選）

若要使用語音輸入，請下載 `ggml-small.bin` 模型：

- [下載連結](https://huggingface.co/sandrohanea/whisper.net/resolve/main/classic/ggml-small.bin)
- 將檔案放在輸出目錄（與 `.exe` 同層）

### 3. 構建與執行

```bash
git clone <你的倉庫網址>
cd Desktop-pet/AI桌寵
dotnet restore
dotnet build
dotnet run
```

首次啟動時，Playwright 會自動下載 Chromium（約 150MB），請耐心等待。

### 4. 發佈（導出給他人使用）

```bash
# 框架依賴發佈（推薦）：目標機需安裝 .NET 10 Desktop Runtime
dotnet publish "Desktop-pet/AI桌寵/AI桌寵.csproj" -c Release -r win-x64 --self-contained false -o publish

# 自包含發佈：免裝運行時，但體積更大（約 100MB+）
dotnet publish "Desktop-pet/AI桌寵/AI桌寵.csproj" -c Release -r win-x64 --self-contained true -o publish
```

發佈注意事項：

- **不要使用單文件（`PublishSingleFile`）或裁剪（`PublishTrimmed`）發佈**：Playwright 依賴輸出目錄下的 `.playwright/` 與 `playwright.ps1`，Whisper.net.Runtime 依賴 `runtimes/win-x64/` 原生庫，單文件會丟失這些文件。
- 發佈前後確認輸出目錄包含：`Frames/`（四套服裝幀素材）、`SystemPrompt.txt`、`.playwright/`、`playwright.ps1`、`runtimes/`。
- 發佈到**全新空目錄**，不要直接拷貝 `bin\Release`，否則會帶上本機生成的 `favorability.dat`、`todos.json`、`last_checkin.txt` 等存檔與 `*.pdb` 調試符號（後者可刪）。
- `appsettings.json` 發佈前確認 `ApiKey` 為空；`%APPDATA%\CongYuPet` 下的密鑰（DPAPI 加密）與模型配置**不要**一起打包。
- 語音模型 `ggml-small.bin` 不會隨發佈複製，需要手動放到 `.exe` 同層；不放則語音輸入不可用，其餘功能正常。
- 存檔寫在程式所在目錄，建議放在綠色目錄或使用者目錄，不要安裝到 `Program Files`（無寫入權限）。
- 首次啟動仍會聯網下載 Chromium（約 150MB）到 `%LOCALAPPDATA%\ms-playwright`，離線環境瀏覽器功能不可用。

## ⚙️ 配置說明

### `appsettings.json`

| 欄位 | 說明 |
|------|------|
| `Provider` | 服务商标识：`zhipu` / `modelscope` / `openai` / `deepseek` / `openrouter` / `ollama` / `custom` |
| `ApiKey` | API 金鑰（仅兼容旧配置，建议通过界面保存，启动时会自动迁移并抹掉明文） |
| `ApiUrl` | 完整的 `chat/completions` 接口地址，默认为智谱端点 |
| `TextModel` | 文字對話模型，預設 `glm-4.5-flash` |
| `VisionModel` | 視覺模型，預設 `glm-4.6v-flash`；留空则不启用截图分析 |

### `SystemPrompt.txt`

自訂叢雨的系統提示詞（角色設定、語氣規則等）。若檔案不存在，會載入預設提示詞。

## 🎮 使用說明

| 操作 | 功能 |
|------|------|
| 雙擊寵物 | 開啟輸入框 |
| 右鍵點擊寵物 | 開啟選單（換裝、縮放、好感度、自定义模型、待辦事項清單、關閉） |
| 拖曳寵物 | 移動視窗 |
| Shift + 滾輪 | 調整寵物大小（需先在選單開啟縮放模式） |
| 點擊麥克風按鈕 | 開始/停止語音錄音（需 Whisper 模型） |
| 輸入文字後按 Enter | 發送訊息（包含設定提醒，例如「半小時後叫我關火」） |

### 支援的語音/文字指令範例

- 「打開柚子社官網」
- 「幫我播放周杰倫的歌」
- 「看看我的螢幕」
- 「打開記事本」
- 「搜尋天氣」

## 🔐 好感度防篡改機制

好感度存檔位於程式目錄下的 `favorability.dat`，內容格式為：

```
<數值>|<HMAC-SHA256簽章>
```

例如：`999|wLXUFxvUrpcyVp0MqVbu6mClz6bVB2B0b/+Vfu4qDyY=`

- **若手動修改數值**，簽章將無法匹配，程式啟動時會自動歸零並顯示警告。
- **開發者**可使用獨立的 `PetDevTool.exe` 合法修改好感度（自動計算正確簽章）。

### 開發者工具：PetDevTool

專案中包含一個獨立的 WinForms 工具 `PetDevTool`，用於合法修改好感度。

**使用方式**：

1. 將 `PetDevTool.exe` 複製到與桌寵 `.exe` 相同的資料夾。
2. 關閉桌寵。
3. 執行 `PetDevTool.exe`，輸入新的好感度數值（0~999）。
4. 重新啟動桌寵。

> 注意：`PetDevTool` 中的密鑰 `FavorabilitySecret` 必須與主程式完全一致。
> 路徑 `FavorabilityFilePath` 也必須與主程式的 `_favorabilityFilePath` 一致（均使用 `AppDomain.CurrentDomain.BaseDirectory`）。

## 📁 專案結構

```
Desktop-pet/
├── AI桌寵.slnx                  # 解决方案文件
├── AI桌寵/                      # 主專案（WPF）
│   ├── AI桌寵.csproj            # 主專案檔
│   ├── App.xaml / App.xaml.cs   # 應用程式入口
│   ├── MainWindow.xaml(.cs)     # 主視窗 UI 與主邏輯（對話、好感度、系統監控等）
│   ├── GlmApiService.cs         # LLM API 封裝（OpenAI 兼容）
│   ├── ApiKeyStore.cs           # API Key 加密存儲（DPAPI）
│   ├── ModelSettingsWindow.xaml(.cs)    # 自定义模型设置窗口
│   ├── PlaywrightBrowserService.cs      # Playwright 瀏覽器操作
│   ├── WhisperSpeechService.cs          # Whisper 語音辨識
│   ├── FavorabilitySystem.cs            # 好感度系統（HMAC 防篡改）
│   ├── FavorabilityCardWindow.xaml(.cs) # 好感度卡片視窗
│   ├── TodoWindow.xaml(.cs)             # 待辦事項清單視窗
│   ├── SystemStatusService.cs           # 系統狀態採集（CPU、記憶體、GPU、磁碟、網速）
│   ├── SystemStatusWindow.xaml(.cs)     # 系統狀態面板視窗
│   ├── PetAnimator.cs           # 逐帧动画播放（换装、表情、动作演出）
│   ├── PetFx.cs                 # 粒子/特效
│   ├── appsettings.example.json # 配置模板（appsettings.json 已 gitignore）
│   ├── SystemPrompt.txt         # 系統提示詞
│   └── Images/                  # 內嵌寵物圖片資源
├── 神刀服/ 學生制服/ 常服/ 浴衣/  # 逐帧动画素材（构建时复制到 Frames/<服装键>/）
└── PetDevTool/                  # 開發者工具（獨立專案）
    ├── PetDevTool.csproj
    └── Program.cs
```

## ⚠️ 注意事項

1. **API Key 請勿外流**，避免被他人盜用。
2. **首次啟動 Playwright 會下載 Chromium**，需保持網路暢通。
3. **Whisper 模型檔案較大**（約 460MB），請確認硬碟空間。
4. **修改好感度請使用 `PetDevTool`**，手動編輯檔案會觸發防篡改機制。
5. 發佈時不要用單文件/裁剪，並確認 `.playwright/`、`runtimes/`、`Frames/`、`SystemPrompt.txt` 齊全；詳見「發佈（導出給他人使用）」。
6. 存檔寫在程式目錄，請勿放到 `Program Files` 等無寫入權限的目錄。
7. 本專案僅供學習與個人使用，請遵守智譜 AI 的服務條款。

## 📄 授權條款

本專案採用 MIT 授權條款，詳見 [LICENSE](LICENSE) 檔案。

## 🙏 致謝

- [Microsoft Playwright](https://playwright.dev/dotnet/) 實現瀏覽器自動化
- [Whisper.net](https://github.com/sandrohanea/whisper.net) 提供離線語音辨識
- [NAudio](https://github.com/naudio/NAudio) 音訊處理

---

**享受與叢雨的每一天吧！** 🌸
