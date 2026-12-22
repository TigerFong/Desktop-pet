using Microsoft.VisualBasic.Devices; // 🌸 用於輕鬆獲取記憶體資訊
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics; // 🌸 效能計數器命名空間
using System.IO;
using System.Net.Http; // 🌸 用於背景 HTTP 請求抓取 YouTube 網址
using System.Speech.Recognition; // 🌸 語音命名空間
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FormsMessageBox = System.Windows.Forms.MessageBox;
using FormsPoint = System.Drawing.Point;
using Keyboard = System.Windows.Input.Keyboard;
using WpfMessageBox = System.Windows.MessageBox;
// 🌸 解決 WPF 與 WinForms 命名空間衝突的別名設定
using WpfPoint = System.Windows.Point;
using System.Drawing; // 🌸 需要引用 System.Drawing 命名空間
using System.Drawing.Imaging;
using System.Security.Cryptography;
using MediaColor = System.Windows.Media.Color;
using MediaColorConverter = System.Windows.Media.ColorConverter;
using MediaGradientBrush = System.Windows.Media.LinearGradientBrush;
using MediaSolidBrush = System.Windows.Media.SolidColorBrush;
using MediaGeometry = System.Windows.Media.Geometry;
using MediaDrawingBrush = System.Windows.Media.DrawingBrush;
using MediaDrawingGroup = System.Windows.Media.DrawingGroup;
using MediaGeometryDrawing = System.Windows.Media.GeometryDrawing;

namespace SmartDesktopPet
{
    public partial class MainWindow : Window
    {
        private readonly GlmApiService _glmService = new GlmApiService();
        private readonly List<GlmMessage> _chatHistory = new List<GlmMessage>();
        private string _systemPrompt = string.Empty;

        private bool _isThinking = false;
        private bool _isTalking = false;

        private bool _isMathMode = false;

        private bool _isDragging = false;
        private System.Drawing.Point _dragStartCursor;
        private double _dragStartLeft;
        private double _dragStartTop;
        private SpeechRecognitionEngine? _speechRecognizer;
        private bool _isListening = false;
        private int _favorability = 0;
        private FavorSaveData _favorData = new FavorSaveData();
        private FavorabilityCardWindow? _favorCardWindow;

        // 🌸 Galgame 劇情演出狀態
        private StoryEvent? _activeStoryEvent;
        private readonly Queue<StoryLine> _activeStoryQueue = new Queue<StoryLine>();
        private bool _isStoryReplay = false;
        private bool _isShowingChoices = false;
        private bool _awaitingStoryChoices = false;

        // 🌸 好感度防篡改密鑰（這串要記住，開發者工具要用一樣的）
        private const string FavorabilitySecret = "C0ngYu_2024_S3cr3t_K3y_!@#$%^&*";

        // 🌸 好感度存到程式目錄 favorability.dat（支援 v2 JSON+HMAC 與舊版 value|HMAC 遷移）
        private readonly string _favorabilityFilePath = Path.Combine(
    AppDomain.CurrentDomain.BaseDirectory,
    "favorability.dat");
        private readonly string _lastCheckInFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "last_checkin.txt");
        private WhisperSpeechService? _whisperService;
        private bool _isRecording = false;

        // 🌸 電腦狀態監控變數
        private DispatcherTimer _systemMonitorTimer = null!;
        private PerformanceCounter? _cpuCounter;
        private bool _isMemoryWarned = false;
        private bool _isCpuWarned = false;
        private bool _isBatteryWarned = false;
        private bool _isScaleMode = false;
        // 🌸 Playwright 瀏覽器服務（LLM 專用）
        private readonly PlaywrightBrowserService _browserService = new();


        // 🌸 待辦事項變數
        private List<TodoItem> _todoList = new List<TodoItem>();
        private DispatcherTimer _todoTimer = null!;
        private readonly string _todoFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "todos.json");

        // 系统状态采集（窗口与对话查询共用）
        private readonly SystemStatusService _systemStatusService = new();

        public MainWindow()
        {
            InitializeComponent();
            ApplyDialogTheme(_currentCostume);   // 🌸 对话框配色跟随默认服装

            // 🌸 預設放在螢幕工作區右下角（避開工作列）
            var workArea = SystemParameters.WorkArea;
            this.Left = workArea.Right - this.Width - 16;
            this.Top = workArea.Bottom - this.Height - 16;

            if (!DesignerProperties.GetIsInDesignMode(this))
            {
                // 🌸 首次啟動會自動下載 Chromium（若已安裝就秒過）
                PlaywrightBrowserService.EnsureBrowsersInstalled();

                LoadFavorability();
                UpdateCostumeMenuLocks();
                CheckDailyCheckIn();
                SetPetExpression(PetExpression.Normal);
                InitPetAnimation();
                InitSpeechRecognizer();
                InitSystemMonitor();
                InitTodoSystem();
                LoadSystemPrompt();
                EnsureApiKeyConfigured();
                // 🌸 初始化 Whisper 語音服務（模型路徑請根據實際位置調整）
                string modelPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ggml-small.bin");
                if (File.Exists(modelPath))
                {
                    _whisperService = new WhisperSpeechService(modelPath);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("[Whisper] 未找到模型文件，語音功能停用");
                }
            }
        }

        // 🌸 待辦事項資料結構 (改用 string 儲存自訂格式時間)
        public class TodoItem
        {
            public string Task { get; set; } = "";
            public string ReminderTimeStr { get; set; } = ""; // 格式：yyyy/MM/dd/HH/mm
            public bool IsCompleted { get; set; } = false;
        }

        public enum PetExpression
        {
            Normal,
            Happy,
            Angry,
            Shy,
            Surprise,
            Dislike
        }

        /// <summary>
        /// 🌸 擷取全螢幕、縮放至最大 1024 像素以內，並確保 JPEG 檔案 &lt; 5MB 後轉 Base64
        /// </summary>
        private string CaptureScreenAsBase64()
        {
            try
            {
                var primaryScreen = System.Windows.Forms.Screen.PrimaryScreen;
                int screenWidth = primaryScreen.Bounds.Width;
                int screenHeight = primaryScreen.Bounds.Height;

                // 🌸 1. 擷取原始全螢幕
                using (Bitmap fullBitmap = new Bitmap(screenWidth, screenHeight))
                {
                    using (Graphics g = Graphics.FromImage(fullBitmap))
                    {
                        g.CopyFromScreen(0, 0, 0, 0, new System.Drawing.Size(screenWidth, screenHeight));
                    }

                    // 🌸 2. 計算等比例縮放尺寸（長或寬最大不超過 1024 像素）
                    int targetWidth = screenWidth;
                    int targetHeight = screenHeight;
                    const int maxDimension = 1024;

                    if (screenWidth > maxDimension || screenHeight > maxDimension)
                    {
                        if (screenWidth > screenHeight)
                        {
                            targetWidth = maxDimension;
                            targetHeight = (int)((double)screenHeight / screenWidth * maxDimension);
                        }
                        else
                        {
                            targetHeight = maxDimension;
                            targetWidth = (int)((double)screenWidth / screenHeight * maxDimension);
                        }
                    }

                    // 🌸 3. 縮放到目標尺寸
                    using (Bitmap resizedBitmap = new Bitmap(targetWidth, targetHeight))
                    {
                        using (Graphics g = Graphics.FromImage(resizedBitmap))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(fullBitmap, 0, 0, targetWidth, targetHeight);
                        }

                        ImageCodecInfo? jpegEncoder = GetEncoder(System.Drawing.Imaging.ImageFormat.Jpeg);
                        if (jpegEncoder == null) return string.Empty;

                        // 🌸 4. 從品質 85 開始，若超過 5MB 就逐步降 10，最低降到 20
                        const long maxBytes = 5L * 1024 * 1024;   // 5 MB
                        long quality = 85L;
                        byte[] imageBytes = Array.Empty<byte>();

                        while (true)
                        {
                            using (MemoryStream ms = new MemoryStream())
                            using (EncoderParameters ep = new EncoderParameters(1))
                            {
                                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                                resizedBitmap.Save(ms, jpegEncoder, ep);
                                imageBytes = ms.ToArray();
                            }

                            if (imageBytes.Length <= maxBytes || quality <= 20L)
                                break;

                            quality -= 10L;
                        }

                        string base64 = Convert.ToBase64String(imageBytes);
                        System.Diagnostics.Debug.WriteLine(
                            $"[截圖成功] 尺寸: {targetWidth}x{targetHeight}, " +
                            $"檔案大小: {imageBytes.Length / 1024.0:F1} KB, " +
                            $"品質: {quality}, Base64 長度: {base64.Length}"
                        );

                        return base64;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[截圖失敗]: {ex.Message}");
                return string.Empty;
            }
        }
        private ImageCodecInfo? GetEncoder(System.Drawing.Imaging.ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                {
                    return codec;
                }
            }
            return null;
        }

        /// <summary>
        /// 提醒工具：每次对话都会提供给模型，由模型自行判断是普通聊天还是设定提醒
        /// </summary>
        private GlmTool CreateReminderTool()
        {
            return new GlmTool
            {
                Type = "function",
                Function = new GlmFunction
                {
                    Name = "set_reminder",
                    Description =
                        "【設定待辦提醒專用】只有當使用者明確要求在某個時間提醒他做某件事時才呼叫，例如「提醒我明天下午三點開會」、" +
                        "「半小時後叫我關火」、「今天晚上八點記得提醒我繳費」。\n" +
                        "⚠️ 一般聊天、問問題、假設性語句（例如「如果明天要開會該準備什麼」）都不要呼叫。\n" +
                        "⚠️ 必須先依【系統時間】把「明天」「半小時後」「下週三」等相對時間換算成絕對時間，再填入 remind_at。",
                    Parameters = new
                    {
                        type = "object",
                        properties = new
                        {
                            task = new { type = "string", description = "要提醒的事項，簡短一句話，例如「開會」「關火」「繳電費」" },
                            remind_at = new { type = "string", description = "提醒的絕對時間，格式固定為 yyyy-MM-dd HH:mm（24 小時制，當地時間），例如 2026-12-23 15:00" }
                        },
                        required = new[] { "task", "remind_at" }
                    }
                }
            };
        }

        /// <summary>
        /// 系统状态工具：每次对话都会提供给模型，让主人可以直接在对话里问 CPU、内存、GPU、磁盘、网速
        /// </summary>
        private GlmTool CreateSystemStatusTool()
        {
            return new GlmTool
            {
                Type = "function",
                Function = new GlmFunction
                {
                    Name = "get_system_status",
                    Description =
                        "【查詢電腦系統狀態專用】當使用者問到電腦的即時狀態時呼叫，例如 CPU 使用率、記憶體/RAM 用量、GPU/顯示卡使用率、" +
                        "磁碟（C 盤、D 盤、E 盤、F 盤等）已用與剩餘空間、網路下載/上傳速度、電腦卡不卡等。\n" +
                        "⚠️ 只有使用者真的在問電腦目前的即時狀態時才呼叫；一般聊天、問電腦知識、假設性問題都不要呼叫。",
                    Parameters = new
                    {
                        type = "object",
                        properties = new { },
                        required = new string[] { }
                    }
                }
            };
        }

        /// <summary>
        /// 🌸 定義叢雨可以使用的智能電腦工具
        /// </summary>
        private List<GlmTool> GetPetTools()
        {
            return new List<GlmTool>
    {
        // 提醒与系统状态工具放最前面：即使不是指令意图也会单独提供给模型
        CreateReminderTool(),
        CreateSystemStatusTool(),
        // 🌸 工具 1：用「名稱」打開網站（最常用，不知道網址也能用）
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "browser_open_site",
                Description =
                    "【打開網站專用】當使用者說「打開 XX 網站」、「去 XX 官網」、「進入 XX」、" +
                    "「幫我開 XX 的網頁」時呼叫。傳入網站名稱即可，不需要完整網址。" +
                    "例如：'打開勞校中學'、'去 YouTube'、'開 Google'、'進入巴哈姆特'。",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        site_name = new { type = "string", description = "網站名稱，例如「勞校中學」「YouTube」「巴哈姆特」" }
                    },
                    required = new[] { "site_name" }
                }
            }
        },
        // 🌸 工具 2：已知完整網址時直接打開（少用）
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "browser_open_url",
                Description = "【開啟完整網址專用】僅當使用者直接說出完整網址（含 .com、.org、http 等）時呼叫。",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        url = new { type = "string", description = "完整網址，例如 https://www.google.com" }
                    },
                    required = new[] { "url" }
                }
            }
        },
        // 🌸 工具 3：搜尋引擎（收緊觸發條件）
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "browser_search",
                Description =
                    "【搜尋引擎專用】僅當使用者明確說「搜尋」、「查」、「找資料」、「Google 一下」時才呼叫。" +
                    "⚠️ 若使用者說的是「打開 XX 網站」、「去 XX」，請改用 browser_open_site，不要用這個工具！",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        query = new { type = "string", description = "搜尋關鍵字" },
                        engine = new { type = "string", description = "google / bing / youtube，預設 google" }
                    },
                    required = new[] { "query" }
                }
            }
        },
        // 🌸 工具 4：YouTube 點歌
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "browser_play_youtube",
                Description = "【播放音樂專用】當使用者說「幫我放歌」、「點歌」、「播放 [歌曲/歌手]」、「聽 [歌名]」時呼叫。",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        song_name = new { type = "string", description = "歌曲名稱或歌手關鍵字" }
                    },
                    required = new[] { "song_name" }
                }
            }
        },
        // 🌸 工具 5：通用網頁操作
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "browser_action",
                Description = "【操作目前瀏覽器分頁】當使用者要求在目前頁面點擊按鈕、填寫表單、或問「現在在哪一頁」時呼叫。",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        action = new { type = "string", description = "click / type / get_title / get_url" },
                        selector = new { type = "string", description = "CSS 選擇器（click / type 時需要）" },
                        text = new { type = "string", description = "要輸入的文字（type 時需要）" },
                        submit = new { type = "boolean", description = "輸入後是否按 Enter（type 時可選）" }
                    },
                    required = new[] { "action" }
                }
            }
        },
        // 🌸 原本保留的工具
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "execute_system_command",
                Description = "【開啟電腦軟體或檔案專用】當使用者要開啟電腦程式、遊戲、檔案時呼叫！",
                Parameters = new
                {
                    type = "object",
                    properties = new
                    {
                        command = new { type = "string", description = "要開啟的軟體名稱、遊戲或檔案名稱" }
                    },
                    required = new[] { "command" }
                }
            }
        },
        new GlmTool
        {
            Type = "function",
            Function = new GlmFunction
            {
                Name = "capture_screen_and_see",
                Description = "【觀看螢幕畫面專用】當使用者發出「看看我的螢幕」、「幫我看這個」時呼叫！",
                Parameters = new
                {
                    type = "object",
                    properties = new { },
                    required = new string[] { }
                }
            }
        }
    };
        }

        /// <summary>
        /// 🌸 執行 AI 決定的工具指令 (改為 async)
        /// </summary>
        private async Task ExecuteToolCallAsync(string functionName, string argumentsJson)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(argumentsJson);
                var root = doc.RootElement;

                // 🌸 1. 用「名稱」智慧打開網站（主要入口）
                if (functionName == "browser_open_site" && root.TryGetProperty("site_name", out var siteEl))
                {
                    string siteName = siteEl.GetString()?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(siteName))
                    {
                        ShowBubbleMessage($"（叢雨幫你打開「{siteName}」…）");

                        // 🌸 給 Playwright 45 秒，超過就放棄並提示
                        var openTask = _browserService.OpenSiteByNameAsync(siteName);
                        var completed = await Task.WhenAny(openTask, Task.Delay(TimeSpan.FromSeconds(45)));

                        if (completed == openTask)
                        {
                            bool ok = await openTask;
                            if (ok)
                                ShowBubbleMessage($"（「{siteName}」已經打開囉，主人請看！）");
                            else
                                ShowBubbleMessage($"（唔…叢雨找不到「{siteName}」的官網，幫你搜尋了一下，請自己點進去吧。）");
                        }
                        else
                        {
                            ShowBubbleMessage($"（瀏覽器那邊好像卡住了，主人稍等一下再看看網頁吧。）");
                        }
                    }
                }
                // 🌸 2. 直接開完整網址
                else if (functionName == "browser_open_url" && root.TryGetProperty("url", out var urlElement))
                {
                    string url = urlElement.GetString()?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(url))
                    {
                        await _browserService.NavigateAsync(url);
                        ShowBubbleMessage($"（叢雨已幫你開啟：{url}）");
                    }
                }
                // 🌸 2. 搜尋引擎查詢
                else if (functionName == "browser_search" && root.TryGetProperty("query", out var queryElement))
                {
                    string query = queryElement.GetString()?.Trim() ?? "";
                    string engine = root.TryGetProperty("engine", out var engineElement)
                        ? engineElement.GetString() ?? "google"
                        : "google";

                    if (!string.IsNullOrEmpty(query))
                    {
                        await _browserService.SearchAsync(query, engine);
                        ShowBubbleMessage($"（叢雨在 {engine} 上幫你搜尋「{query}」囉！）");
                    }
                }
                // 🌸 3. YouTube 點歌
                else if (functionName == "browser_play_youtube" && root.TryGetProperty("song_name", out var songElement))
                {
                    string songName = songElement.GetString()?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(songName))
                    {
                        ShowBubbleMessage($"（叢雨正在 YouTube 找「{songName}」…）");
                        await _browserService.PlayYoutubeAsync(songName);
                        ShowBubbleMessage($"（找到了！開始播放「{songName}」囉，主人好好享受吧～）");
                    }
                }
                // 🌸 4. 通用網頁操作
                else if (functionName == "browser_action" && root.TryGetProperty("action", out var actionElement))
                {
                    string action = actionElement.GetString()?.ToLowerInvariant() ?? "";
                    string selector = root.TryGetProperty("selector", out var selEl) ? selEl.GetString() ?? "" : "";
                    string text = root.TryGetProperty("text", out var txtEl) ? txtEl.GetString() ?? "" : "";
                    bool submit = root.TryGetProperty("submit", out var subEl) && subEl.GetBoolean();

                    switch (action)
                    {
                        case "click":
                            if (!string.IsNullOrEmpty(selector))
                            {
                                await _browserService.ClickAsync(selector);
                                ShowBubbleMessage($"（叢雨點擊了 {selector}）");
                            }
                            break;

                        case "type":
                            if (!string.IsNullOrEmpty(selector))
                            {
                                await _browserService.TypeAsync(selector, text, submit);
                                ShowBubbleMessage($"（叢雨在 {selector} 輸入了「{text}」{(submit ? " 並送出！" : "")}）");
                            }
                            break;

                        case "get_title":
                            {
                                string title = await _browserService.GetPageTitleAsync();
                                ShowBubbleMessage($"（目前頁面標題：{title}）");
                                break;
                            }

                        case "get_url":
                            {
                                string url = await _browserService.GetPageUrlAsync();
                                ShowBubbleMessage($"（目前頁面網址：{url}）");
                                break;
                            }
                    }
                }
                // 🌸 3. 處理開啟系統軟體 / 遊戲 / 檔案
                else if (functionName == "execute_system_command" && root.TryGetProperty("command", out var cmdElement))
                {
                    string cmd = cmdElement.GetString()?.Trim() ?? "";
                    if (string.IsNullOrEmpty(cmd)) return;

                    if (TryStartProcess(cmd)) return;

                    string filePath = FindFileOrShortcutPath(cmd);
                    if (!string.IsNullOrEmpty(filePath))
                    {
                        TryStartProcess(filePath);
                        return;
                    }

                    System.Diagnostics.Debug.WriteLine($"[開啟失敗]: 找不到名為 '{cmd}' 的應用程式或檔案");
                }
                else if (functionName == "capture_screen_and_see")
                {
                    string base64Image = CaptureScreenAsBase64();

                    if (!string.IsNullOrEmpty(base64Image))
                    {
                        ShowBubbleMessage("（叢雨正在認真看你的螢幕…）");

                        string visionPrompt = "這是使用者目前的螢幕畫面，請精準描述你看到的軟體或內容並進行吐槽。";

                        // 🌸 1. 發送圖片並取得視覺分析結果
                        string visionResponse = await _glmService.SendImageMessageAsync(_systemPrompt, base64Image, visionPrompt);

                        // 🌸 2. 清理情緒與好感標籤
                        var (cleanText, visionFavorDelta) = FavorabilitySystem.ParseAndStripTags(visionResponse);
                        if (string.IsNullOrWhiteSpace(cleanText))
                        {
                            cleanText = "（叢雨盯著螢幕看了半天，什麼都沒看出…）";
                        }

                        // 🌸 3. 更新表情、套用好感變化並顯示在氣泡
                        UpdateExpressionFromText(visionResponse);
                        if (visionFavorDelta.HasValue && visionFavorDelta.Value != 0)
                        {
                            ApplyChatFavorabilityDelta(visionFavorDelta.Value);
                        }
                        BubbleText.Text = FormatMathText(cleanText);
                        BubbleScrollViewer.ScrollToEnd();
                        _chatHistory.Add(new GlmMessage { Role = "assistant", Content = visionResponse });
                    }
                    else
                    {
                        ShowBubbleMessage("（叢雨嘗試看螢幕，但擷取畫面失敗了…）");
                    }
                }
            }
            catch (Exception ex)
            {
                // 🌸 針對超時與 1305 伺服器繁忙進行美化處理
                if (ex.Message.Contains("1305") || ex.Message.Contains("TooManyRequests") || ex.Message.Contains("访问量过大"))
                {
                    SetPetExpression(PetExpression.Surprise);
                    ShowBubbleMessage("（現在找叢雨的人太多了，本座的大腦稍微卡住了一下，請等幾秒再試試吧！）");
                }
                else if (ex.Message.Contains("逾時") || ex.Message.Contains("Timeout") || ex.Message.Contains("TaskCanceledException"))
                {
                    SetPetExpression(PetExpression.Surprise);
                    ShowBubbleMessage("（叢雨剛才想得太入神發呆了…再跟本座說一次吧！）");
                }
                else
                {
                    SetPetExpression(PetExpression.Dislike);
                    ShowBubbleMessage($"（本座出錯了：{ex.Message}）");
                }
            }
            finally
            {
                _isThinking = false;
                SendButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 🌸 啟動進程的輔助方法
        /// </summary>
        private bool TryStartProcess(string targetPath)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = targetPath,
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 🌸 自動搜尋桌面、我的文件、下載區與開始選單中的捷徑 (.lnk) 與常見檔案
        /// </summary>
        private string FindFileOrShortcutPath(string targetName)
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloadsFolder = Path.Combine(userProfile, "Downloads");

            string[] searchFolders = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),      // 個人桌面
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),// 公用桌面
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),           // 我的文件
                downloadsFolder,                                                             // 下載資料夾
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)              // 開始選單
            };

            string[] supportedExtensions = new string[] { "*.lnk", "*.docx", "*.xlsx", "*.pdf", "*.txt", "*.png", "*.jpg", "*.mp4", "*.zip" };

            foreach (var folder in searchFolders)
            {
                if (!Directory.Exists(folder)) continue;

                foreach (var ext in supportedExtensions)
                {
                    try
                    {
                        var files = Directory.GetFiles(folder, ext, SearchOption.TopDirectoryOnly);
                        foreach (var file in files)
                        {
                            string fileNameWithoutExt = Path.GetFileNameWithoutExtension(file);

                            if (fileNameWithoutExt.ToLower().Contains(targetName.ToLower()))
                            {
                                return file;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return string.Empty;
        }

        private void LoadSystemPrompt()
        {
            try
            {
                string promptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SystemPrompt.txt");

                if (File.Exists(promptPath))
                {
                    _systemPrompt = File.ReadAllText(promptPath, Encoding.UTF8);
                }
                else
                {
                    _systemPrompt = "你現在是桌寵「丛雨」，請以古風傲嬌口吻回答主人。每次回答最開頭請附帶 [EMOTION:情緒] 標籤。";
                    WpfMessageBox.Show("未找到 SystemPrompt.txt，已載入預設提示詞。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                WpfMessageBox.Show($"讀取 SystemPrompt.txt 失敗: {ex.Message}", "錯誤", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void MenuToggleScaleMode_Click(object sender, RoutedEventArgs e)
        {
            _isScaleMode = MenuToggleScaleMode.IsChecked;

            if (_isScaleMode)
            {
                SetPetExpression(PetExpression.Happy);
                ShowBubbleMessage("【缩放模式已开启】现在按住 Shift + 滚轮 即可在窗口任意位置调整大小（45% ~ 200%）！");
            }
            else
            {
                SetPetExpression(PetExpression.Normal);
                ShowBubbleMessage("【缩放模式已关闭】");
            }
        }

        // 🌸 窗口基准逻辑尺寸（缩放比例 1.0 时）；实际窗口尺寸 = 基准 × 缩放比例
        private const double BaseWindowWidth = 320;
        private const double BaseWindowHeight = 512;
        private const double MinUiScale = 0.45;
        private const double MaxUiScale = 2.0;

        /// <summary>
        /// 应用整体 UI 缩放：同步调整窗口尺寸（否则 LayoutTransform 放大后会被窗口裁掉），
        /// 并以窗口底边中点为锚点，让桌宠看起来是从原地放大/缩小。
        /// </summary>
        private void ApplyUiScale(double scale)
        {
            scale = Math.Round(Math.Max(MinUiScale, Math.Min(MaxUiScale, scale)), 2);
            double newW = BaseWindowWidth * scale;
            double newH = BaseWindowHeight * scale;

            // 底边中点保持不动：横向补一半宽度差，纵向补全部高度差
            this.Left -= (newW - this.Width) / 2.0;
            this.Top -= (newH - this.Height);

            UiScaleTransform.ScaleX = scale;
            UiScaleTransform.ScaleY = scale;
            this.Width = newW;
            this.Height = newH;

            // 放大后别把窗口顶出屏幕外
            double minLeft = SystemParameters.VirtualScreenLeft;
            double minTop = SystemParameters.VirtualScreenTop;
            double maxLeft = minLeft + SystemParameters.VirtualScreenWidth - newW;
            double maxTop = minTop + SystemParameters.VirtualScreenHeight - newH;
            if (maxLeft >= minLeft) this.Left = Math.Max(minLeft, Math.Min(maxLeft, this.Left));
            if (maxTop >= minTop) this.Top = Math.Max(minTop, Math.Min(maxTop, this.Top));
        }

        private void Window_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            bool isShiftPressed = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

            if (_isScaleMode && isShiftPressed)
            {
                ApplyUiScale(UiScaleTransform.ScaleX + (e.Delta > 0 ? 0.05 : -0.05));
                e.Handled = true;
            }
        }

        private void InitTodoSystem()
        {
            LoadTodos();

            _todoTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(30)
            };
            _todoTimer.Tick += CheckTodoList;
            _todoTimer.Start();
        }

        private void LoadTodos()
        {
            try
            {
                if (File.Exists(_todoFilePath))
                {
                    string json = File.ReadAllText(_todoFilePath);
                    var items = System.Text.Json.JsonSerializer.Deserialize<List<TodoItem>>(json);
                    if (items != null) _todoList = items;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[讀取待辦失敗] {ex.Message}");
            }
        }

        private void MenuScale_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.MenuItem menuItem && menuItem.Tag != null)
            {
                if (double.TryParse(menuItem.Tag.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double scale))
                {
                    ApplyUiScale(scale);
                }
            }
        }

        private void SaveTodos()
        {
            try
            {
                string json = System.Text.Json.JsonSerializer.Serialize(_todoList);
                File.WriteAllText(_todoFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[儲存待辦失敗] {ex.Message}");
            }
        }

        private void CheckTodoList(object? sender, EventArgs e)
        {
            if (_isThinking || SpeechBubble.Visibility == Visibility.Visible) return;

            DateTime now = DateTime.Now;
            bool needSave = false;

            for (int i = _todoList.Count - 1; i >= 0; i--)
            {
                var todo = _todoList[i];
                if (DateTime.TryParseExact(todo.ReminderTimeStr, "yyyy/MM/dd/HH/mm",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out DateTime targetTime))
                {
                    if (now >= targetTime)
                    {
                        SetPetExpression(PetExpression.Surprise);
                        ShowBubbleMessage($"叮咚！時間到了！主人你交代的事情：「{todo.Task}」已經到期囉，趕快去處理！");

                        _todoList.RemoveAt(i);
                        needSave = true;
                        break;
                    }
                }
            }

            if (needSave)
            {
                SaveTodos();
            }
        }

        /// <summary>
        /// 選單入口改為查看／刪除待辦提醒清單；新增提醒改在對話框裡直接說
        /// </summary>
        private void MenuTodo_Click(object sender, RoutedEventArgs e)
        {
            var pending = new List<TodoItem>();
            foreach (var item in _todoList)
            {
                if (!string.IsNullOrWhiteSpace(item.Task)) pending.Add(item);
            }
            pending.Sort((a, b) => string.CompareOrdinal(a.ReminderTimeStr, b.ReminderTimeStr));

            var todoWindow = new TodoWindow(pending, item =>
            {
                _todoList.Remove(item);
                SaveTodos();
            });
            todoWindow.ShowDialog();
        }

        /// <summary>
        /// 打开系统状态窗口（CPU、内存、GPU、磁盘、网速）
        /// </summary>
        private void MenuSystemStatus_Click(object sender, RoutedEventArgs e)
        {
            var window = new SystemStatusWindow(_systemStatusService);
            window.ShowDialog();
        }

        /// <summary>
        /// 讀取模型傳入的字串參數，容忍模型偶爾用別名或數字型別
        /// </summary>
        private static string ReadToolString(System.Text.Json.JsonElement root, params string[] names)
        {
            foreach (string name in names)
            {
                if (!root.TryGetProperty(name, out var el)) continue;
                if (el.ValueKind == System.Text.Json.JsonValueKind.String) return el.GetString() ?? "";
                if (el.ValueKind == System.Text.Json.JsonValueKind.Number) return el.ToString();
            }
            return "";
        }

        private static string GetChineseWeekday(DayOfWeek day) => day switch
        {
            DayOfWeek.Monday => "星期一",
            DayOfWeek.Tuesday => "星期二",
            DayOfWeek.Wednesday => "星期三",
            DayOfWeek.Thursday => "星期四",
            DayOfWeek.Friday => "星期五",
            DayOfWeek.Saturday => "星期六",
            _ => "星期日"
        };

        /// <summary>
        /// 解析模型給的提醒時間，主要格式為 yyyy-MM-dd HH:mm，同時容忍常見變體
        /// </summary>
        private static bool TryParseReminderTime(string raw, out DateTime time)
        {
            time = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string text = raw.Trim();
            string[] formats =
            {
                "yyyy-MM-dd HH:mm", "yyyy-M-d H:mm", "yyyy-MM-dd HH:mm:ss",
                "yyyy/MM/dd HH:mm", "yyyy/M/d H:mm", "yyyy/MM/dd/HH/mm",
                "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss",
                "yyyy年M月d日 HH:mm", "yyyy年M月d日 H:mm", "yyyy年M月d日H时mm分"
            };

            if (DateTime.TryParseExact(text, formats,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out time))
            {
                return true;
            }

            // 容錯：模型偶爾會夾帶多餘字樣，退回到通用解析
            return DateTime.TryParse(text, System.Globalization.CultureInfo.CurrentCulture,
                System.Globalization.DateTimeStyles.None, out time);
        }

        /// <summary>
        /// 執行 LLM 呼叫的 set_reminder 工具，回傳給模型的結果文字與失敗時的備用氣泡文案
        /// </summary>
        private (bool Ok, string ToolResult, string FallbackText) ExecuteSetReminder(string argumentsJson)
        {
            string task = "";
            string rawTime = "";
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(argumentsJson);
                var root = doc.RootElement;
                task = ReadToolString(root, "task", "title", "content", "thing").Trim();
                rawTime = ReadToolString(root, "remind_at", "time", "datetime", "reminder_time").Trim();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[解析提醒參數失敗] {ex.Message}");
            }

            DateTime now = DateTime.Now;

            if (string.IsNullOrEmpty(task))
            {
                return (false,
                    "設定失敗：缺少提醒事項（task）。請用角色口吻問主人要提醒什麼事，不要假裝已設定。",
                    "（唔…主人要本座提醒什麼事呢？再說清楚一點吧。）");
            }

            if (!TryParseReminderTime(rawTime, out DateTime remindTime))
            {
                return (false,
                    $"設定失敗：無法解析提醒時間「{rawTime}」。請改用 yyyy-MM-dd HH:mm 格式重新呼叫 set_reminder，或依角色口吻請主人說清楚時間。",
                    "（本座聽不明白那個時間呢…主人再說一次要提醒的時間吧。）");
            }

            if (remindTime <= now)
            {
                return (false,
                    $"設定失敗：提醒時間 {remindTime:yyyy-MM-dd HH:mm} 已經過去了（目前時間 {now:yyyy-MM-dd HH:mm}）。請依角色口吻告訴主人時間已過，並請他重新說一個將來的時間，不要假裝已設定。",
                    $"（{remindTime:yyyy-MM-dd HH:mm} 已經過去了，本座可沒辦法回到過去提醒主人呢。）");
            }

            string timeStr = remindTime.ToString("yyyy/MM/dd/HH/mm", System.Globalization.CultureInfo.InvariantCulture);
            bool exists = _todoList.Exists(t => t.Task == task && t.ReminderTimeStr == timeStr);
            if (!exists)
            {
                _todoList.Add(new TodoItem { Task = task, ReminderTimeStr = timeStr });
                SaveTodos();
            }

            string timeText = remindTime.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            string weekday = GetChineseWeekday(remindTime.DayOfWeek);
            string toolResult = exists
                ? $"相同的提醒已經存在，未重複新增。事項：{task}；提醒時間：{timeText}（{weekday}）。請依角色口吻告訴主人這個提醒早就記下了。"
                : $"已成功設定提醒。事項：{task}；提醒時間：{timeText}（{weekday}）。請依角色口吻簡短確認，可以覆述事項和時間。";

            SetPetExpression(PetExpression.Happy);
            return (true, toolResult, $"（已記下提醒：「{task}」，{timeText}（{weekday}）會準時提醒主人。）");
        }

        /// <summary>
        /// 把工具执行结果交回模型生成角色回覆；模型失败时退回固定文案
        /// </summary>
        private async Task ShowToolFollowupAsync(string systemPrompt, string userText, GlmToolCall call, bool ok, string toolResult, string fallbackText)
        {
            string reply = "";
            try
            {
                reply = await _glmService.SendToolResultFollowupAsync(systemPrompt, _chatHistory, userText, call, toolResult);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[提醒回覆生成失敗] {ex.Message}");
            }

            var (cleanText, favorDelta) = FavorabilitySystem.ParseAndStripTags(reply ?? "");
            if (string.IsNullOrWhiteSpace(cleanText))
            {
                cleanText = fallbackText;
                SetPetExpression(ok ? PetExpression.Happy : PetExpression.Surprise);
            }
            else
            {
                UpdateExpressionFromText(reply);
                if (favorDelta.HasValue && favorDelta.Value != 0)
                {
                    ApplyChatFavorabilityDelta(favorDelta.Value);
                }
            }

            BubbleText.Text = FormatMathText(cleanText);
            BubbleScrollViewer.ScrollToEnd();

            _chatHistory.Add(new GlmMessage { Role = "user", Content = userText });
            _chatHistory.Add(new GlmMessage { Role = "assistant", Content = string.IsNullOrWhiteSpace(reply) ? cleanText : reply });
        }

        /// <summary>
        /// 采集一次系统状态并整理成给模型看的文字与失败时的备用气泡文案
        /// </summary>
        private async Task<(string ToolResult, string FallbackText)> BuildSystemStatusToolResultAsync()
        {
            // 先取一次基准，等 700ms 再取一次，让 CPU 与网速是当下的即时值
            _systemStatusService.Sample();
            await Task.Delay(700);
            var s = _systemStatusService.Sample();

            var sb = new StringBuilder();
            sb.AppendLine($"【系统即时状态】（取样时间 {s.SampledAt:yyyy-MM-dd HH:mm:ss}）");
            sb.AppendLine($"- CPU 使用率：{s.CpuUsagePercent:0}%");
            sb.AppendLine($"- 内存：已用 {SystemStatusService.FormatBytes(s.MemoryUsedBytes)} / {SystemStatusService.FormatBytes(s.MemoryTotalBytes)}（{s.MemoryUsagePercent:0}%）");

            if (s.GpuUsagePercent.HasValue)
            {
                string vram = s.GpuMemoryUsedBytes.HasValue
                    ? $"（显存已用 {SystemStatusService.FormatBytes(s.GpuMemoryUsedBytes.Value)}）"
                    : "";
                sb.AppendLine($"- GPU 使用率：{s.GpuUsagePercent.Value:0}%{vram}");
            }
            else
            {
                sb.AppendLine("- GPU 使用率：无法读取（此系统不支持 GPU 性能计数器）");
            }

            sb.AppendLine($"- 网络速度：下载 {SystemStatusService.FormatSpeed(s.NetworkDownBytesPerSec)}，上传 {SystemStatusService.FormatSpeed(s.NetworkUpBytesPerSec)}");

            if (s.Drives.Count == 0)
            {
                sb.AppendLine("- 磁盘：未检测到固定磁盘");
            }
            else
            {
                foreach (var d in s.Drives)
                {
                    ulong free = d.TotalBytes > d.UsedBytes ? d.TotalBytes - d.UsedBytes : 0;
                    sb.AppendLine($"- 磁盘 {d.Name}：已用 {SystemStatusService.FormatBytes(d.UsedBytes)} / {SystemStatusService.FormatBytes(d.TotalBytes)}，剩余 {SystemStatusService.FormatBytes(free)}（使用率 {d.UsagePercent:0}%）");
                }
            }

            sb.Append("请只依上面数据、用角色口吻简短回答主人问到的项目；如果主人问整体状态，就挑重点说。不要提到工具或系统提示。");

            var fb = new StringBuilder();
            fb.Append($"（CPU {s.CpuUsagePercent:0}%｜内存 {s.MemoryUsagePercent:0}%（{SystemStatusService.FormatBytes(s.MemoryUsedBytes)}/{SystemStatusService.FormatBytes(s.MemoryTotalBytes)}）");
            fb.Append(s.GpuUsagePercent.HasValue ? $"｜GPU {s.GpuUsagePercent.Value:0}%" : "｜GPU 无法读取");
            fb.Append($"｜网速 ↓{SystemStatusService.FormatSpeed(s.NetworkDownBytesPerSec)} ↑{SystemStatusService.FormatSpeed(s.NetworkUpBytesPerSec)}");
            foreach (var d in s.Drives)
            {
                fb.Append($"｜{d.Name} {d.UsagePercent:0}%");
            }
            fb.Append("）");

            return (sb.ToString(), fb.ToString());
        }

        /// <summary>
        /// 把當前日期時間與提醒規則附在系統提示詞後面，讓模型能換算「明天」「半小時後」等相對時間
        /// </summary>
        private string BuildSystemPromptWithTime()
        {
            DateTime now = DateTime.Now;
            TimeSpan offset = TimeZoneInfo.Local.GetUtcOffset(now);
            string offsetText = (offset < TimeSpan.Zero ? "-" : "+") + offset.Duration().ToString(@"hh\:mm");
            string weekday = GetChineseWeekday(now.DayOfWeek);

            return _systemPrompt +
                FavorabilitySystem.BuildFavorabilityPromptSection(_favorData.Score, _favorData.AngerLevel, _currentCostume) +
                $"\n\n【系統時間】現在是 {now:yyyy-MM-dd HH:mm}（{weekday}，UTC{offsetText}，使用者所在時區的當地時間）。\n" +
                "【提醒設定規則】\n" +
                "1. 使用者要求在某個時間提醒他做某件事時，呼叫 set_reminder 工具：task 填要提醒的事項，remind_at 填換算後的絕對時間（格式 yyyy-MM-dd HH:mm，24 小時制）。\n" +
                "2. 相對時間（例如「半小時後」「明天早上八點」「下週三下午三點」）必須以【系統時間】為基準換算。\n" +
                "3. 一般聊天、問問題、假設性語句（例如「如果明天要開會該準備什麼」）、或只是提到某件事，都不要呼叫 set_reminder，直接正常回覆。\n" +
                "4. 使用者沒有說清楚要做什麼或沒有給出時間時，不要呼叫工具，先用角色口吻追問。\n" +
                "5. 使用者詢問電腦即時狀態（CPU、記憶體、GPU、磁碟空間、網速等）時，呼叫 get_system_status 取得即時數據再回答，不要憑空猜測。\n" +
                "6. 工具執行完畢後，系統會把結果告訴你，請依角色口吻簡短回覆主人，不要提到工具或系統。";
        }

        private void LoadFavorability()
        {
            System.Diagnostics.Debug.WriteLine($"[好感度路徑] {_favorabilityFilePath}");
            try
            {
                // 🌸 舊檔遷移：若沒有 favorability.dat，但有舊的 favorability.txt
                string oldPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "favorability.txt");
                if (!File.Exists(_favorabilityFilePath) && File.Exists(oldPath))
                {
                    try
                    {
                        string oldContent = File.ReadAllText(oldPath).Trim();
                        if (int.TryParse(oldContent, out int oldValue))
                        {
                            _favorData = new FavorSaveData { Score = Math.Clamp(oldValue, 0, FavorabilitySystem.MaxScore) };
                            _favorability = _favorData.Score;
                            SaveFavorability();
                            File.Delete(oldPath);
                            System.Diagnostics.Debug.WriteLine($"[好感度遷移] 從舊檔讀取 {oldValue} 並轉存為 v2 格式");
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[好感度遷移失敗] {ex.Message}");
                    }
                }

                if (!File.Exists(_favorabilityFilePath))
                {
                    _favorData = new FavorSaveData();
                    _favorability = 0;
                    return;
                }

                string content = File.ReadAllText(_favorabilityFilePath, Encoding.UTF8).Trim();
                var parts = content.Split('|');

                // 🌸 v2 格式：v2|<base64_json>|<hmac>（所有欄位含 unlockedEvents 一併納入 HMAC 簽章）
                if (parts.Length == 3 && parts[0] == "v2")
                {
                    string payloadBase64 = parts[1];
                    string savedSign = parts[2];
                    string expectedSign = ComputeHmac($"v2|{payloadBase64}");

                    if (savedSign != expectedSign)
                    {
                        ResetTamperedFavorability();
                        return;
                    }

                    string json = Encoding.UTF8.GetString(Convert.FromBase64String(payloadBase64));
                    var loaded = FavorabilitySystem.DeserializePayload(json);
                    if (loaded == null)
                    {
                        _favorData = new FavorSaveData();
                        _favorability = 0;
                        SaveFavorability();
                        return;
                    }

                    loaded.Score = Math.Clamp(loaded.Score, 0, FavorabilitySystem.MaxScore);
                    loaded.UnlockedEvents ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    loaded.AngerLevel = Math.Clamp(loaded.AngerLevel, 0, FavorabilitySystem.MaxAngerLevel);
                    _favorData = loaded;
                    _favorability = _favorData.Score;
                    return;
                }

                // 🌸 舊版 v1 格式相容遷移：數值|簽章
                if (parts.Length == 2)
                {
                    string valueStr = parts[0];
                    string savedSign = parts[1];
                    string expectedSign = ComputeHmac(valueStr);

                    if (savedSign != expectedSign)
                    {
                        ResetTamperedFavorability();
                        return;
                    }

                    int savedScore = int.TryParse(valueStr, out int s) ? Math.Clamp(s, 0, FavorabilitySystem.MaxScore) : 0;
                    _favorData = new FavorSaveData { Score = savedScore };
                    _favorability = savedScore;
                    SaveFavorability();
                    return;
                }

                _favorData = new FavorSaveData();
                _favorability = 0;
                SaveFavorability();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[好感度讀取失敗] {ex.Message}");
                _favorData = new FavorSaveData();
                _favorability = 0;
            }
        }

        private void ResetTamperedFavorability()
        {
            _favorData = new FavorSaveData();
            _favorability = 0;
            SetPetExpression(PetExpression.Angry);
            ShowBubbleMessage("哼！你竟敢偷改本座的好感度？既然如此，一切歸零，從頭來過吧！");
            SaveFavorability();
        }

        private void CheckDailyCheckIn()
        {
            try
            {
                string todayStr = DateTime.Now.ToString("yyyy-MM-dd");
                string yesterdayStr = DateTime.Now.AddDays(-1).ToString("yyyy-MM-dd");

                string lastCheckIn = _favorData.LastCheckInDate;
                if (string.IsNullOrEmpty(lastCheckIn) && File.Exists(_lastCheckInFilePath))
                {
                    lastCheckIn = File.ReadAllText(_lastCheckInFilePath).Trim();
                }

                if (lastCheckIn != todayStr)
                {
                    if (lastCheckIn == yesterdayStr)
                        _favorData.StreakDays = Math.Max(1, _favorData.StreakDays + 1);
                    else
                        _favorData.StreakDays = 1;

                    _favorData.LastCheckInDate = todayStr;
                    File.WriteAllText(_lastCheckInFilePath, todayStr);

                    int streakBonus = Math.Min(5, Math.Max(0, _favorData.StreakDays - 1));
                    int totalGain = 5 + streakBonus;

                    SetPetExpression(PetExpression.Happy);
                    string streakMsg = _favorData.StreakDays > 1
                        ? $"（連續簽到第 {_favorData.StreakDays} 天，額外 +{streakBonus}！）"
                        : "";
                    ShowBubbleMessage($"啊，主人今天也有來看本座呢！這是今天的每日簽到獎勵，好感度 +{totalGain} 點！{streakMsg}");
                    AddFavorability(totalGain, showPopup: true, triggerUnlock: true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[每日簽到失敗] {ex.Message}");
            }
        }

        private void SaveFavorability()
        {
            try
            {
                _favorData.Version = 2;
                _favorData.Score = Math.Clamp(_favorData.Score, 0, FavorabilitySystem.MaxScore);
                _favorability = _favorData.Score;

                string? dir = Path.GetDirectoryName(_favorabilityFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string json = FavorabilitySystem.SerializePayload(_favorData);
                string payloadBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
                string sign = ComputeHmac($"v2|{payloadBase64}");

                File.WriteAllText(_favorabilityFilePath, $"v2|{payloadBase64}|{sign}", Encoding.UTF8);

                _favorCardWindow?.Refresh(_favorData);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[好感度儲存失敗] {ex.Message}");
            }
        }

        /// <summary>
        /// 🌸 用密鑰計算 HMAC-SHA256 簽章
        /// </summary>
        private static string ComputeHmac(string value)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(FavorabilitySecret));
            byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(value));
            return Convert.ToBase64String(hash);
        }

        /// <summary>
        /// 🌸 套用 LLM 對話互動產生的好感增減（含單次上限、每日加分上限、生氣連擊與飄字回饋）
        /// </summary>
        private void ApplyChatFavorabilityDelta(int rawDelta)
        {
            int delta = Math.Clamp(rawDelta, FavorabilitySystem.MinChatFavorDelta, FavorabilitySystem.MaxChatFavorDelta);
            if (delta == 0) return;

            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (_favorData.DailyChatDate != today)
            {
                _favorData.DailyChatDate = today;
                _favorData.DailyChatGain = 0;
            }

            if (delta > 0)
            {
                // 鬧彆扭狀態下正分同時能慢慢哄好
                if (_favorData.AngerLevel > 0)
                {
                    _favorData.AngerLevel = Math.Max(0, _favorData.AngerLevel - (delta >= 2 ? 2 : 1));
                }

                int remaining = Math.Max(0, FavorabilitySystem.DailyChatGainCap - _favorData.DailyChatGain);
                int applied = Math.Min(delta, remaining);
                if (applied <= 0)
                {
                    SaveFavorability();
                    _animator?.ShowFavorPopup(0, "今日上限");
                    return;
                }

                _favorData.DailyChatGain += applied;
                AddFavorability(applied, showPopup: true, triggerUnlock: true);
            }
            else
            {
                _favorData.AngerLevel = Math.Min(FavorabilitySystem.MaxAngerLevel, _favorData.AngerLevel + 1);
                AddFavorability(delta, showPopup: true, triggerUnlock: false);

                if (_favorData.AngerLevel >= FavorabilitySystem.AngerThreshold)
                {
                    _animator?.ShowFavorPopup(delta, $"{delta} 💔 鬧彆扭");
                }
            }
        }

        private void AddFavorability(int amount, bool showPopup = false, bool triggerUnlock = true)
        {
            int before = _favorData.Score;
            _favorData.Score = Math.Clamp(_favorData.Score + amount, 0, FavorabilitySystem.MaxScore);
            _favorability = _favorData.Score;
            int actualDelta = _favorData.Score - before;

            SaveFavorability();
            UpdateCostumeMenuLocks();

            if (showPopup && amount != 0)
            {
                _animator?.ShowFavorPopup(actualDelta != 0 ? actualDelta : amount);
            }

            if (triggerUnlock && actualDelta > 0)
            {
                CheckFavorabilityUnlock();
            }
        }

        private void UpdateCostumeMenuLocks()
        {
            if (MenuCostumeCasual != null)
            {
                bool ok = FavorabilitySystem.IsCostumeUnlocked("Casual", _favorData.Score);
                MenuCostumeCasual.Header = ok ? "常服" : "🔒 常服（好感 30 解鎖）";
            }
            if (MenuCostumeYukata != null)
            {
                bool ok = FavorabilitySystem.IsCostumeUnlocked("Yukata", _favorData.Score);
                MenuCostumeYukata.Header = ok ? "浴衣" : "🔒 浴衣（好感 100 解鎖）";
            }
        }

        private void CheckFavorabilityUnlock()
        {
            // 如果目前正在播放劇情，等結束再觸發下一個
            if (_activeStoryEvent != null) return;

            foreach (var ev in FavorabilitySystem.Milestones)
            {
                if (_favorData.Score >= ev.RequiredScore && !_favorData.UnlockedEvents.Contains(ev.Id))
                {
                    _favorData.UnlockedEvents.Add(ev.Id);
                    SaveFavorability();
                    StartStoryEvent(ev.Id, isReplay: false);
                    return;
                }
            }
        }

        public void StartStoryEvent(string eventId, bool isReplay = false)
        {
            var ev = FavorabilitySystem.GetEventById(eventId);
            if (ev == null) return;

            _activeStoryEvent = ev;
            _isStoryReplay = isReplay;
            _isShowingChoices = false;
            _awaitingStoryChoices = true;
            _activeStoryQueue.Clear();

            foreach (var line in ev.IntroLines)
                _activeStoryQueue.Enqueue(line);

            AdvanceStory();
        }

        private void AdvanceStory()
        {
            if (_activeStoryQueue.Count > 0)
            {
                var line = _activeStoryQueue.Dequeue();
                SetPetExpression(line.Expression);
                ShowBubbleMessage(line.Text);
                RenderStoryContinueButton(_activeStoryQueue.Count == 0 && _awaitingStoryChoices ? "做出選擇 ▸" : "繼續 ▸");
                return;
            }

            if (_awaitingStoryChoices && _activeStoryEvent != null && _activeStoryEvent.Choices.Count > 0)
            {
                _awaitingStoryChoices = false;
                _isShowingChoices = true;
                RenderStoryChoices(_activeStoryEvent.Choices);
                return;
            }

            EndStoryEvent();
        }

        private void RenderStoryContinueButton(string text)
        {
            StoryChoicePanel.Children.Clear();
            var btn = new System.Windows.Controls.Button
            {
                Content = text,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Padding = new Thickness(12, 4, 12, 4),
                Style = (Style)FindResource("StoryChoiceButtonStyle")
            };
            btn.Click += (_, _) => AdvanceStory();
            StoryChoicePanel.Children.Add(btn);
            StoryChoicePanel.Visibility = Visibility.Visible;
        }

        private void RenderStoryChoices(List<StoryChoice> choices)
        {
            StoryChoicePanel.Children.Clear();
            foreach (var choice in choices)
            {
                var c = choice;
                var btn = new System.Windows.Controls.Button
                {
                    Content = c.Label,
                    Style = (Style)FindResource("StoryChoiceButtonStyle")
                };
                btn.Click += (_, _) => OnStoryChoiceSelected(c);
                StoryChoicePanel.Children.Add(btn);
            }
            StoryChoicePanel.Visibility = Visibility.Visible;
        }

        private void OnStoryChoiceSelected(StoryChoice choice)
        {
            _isShowingChoices = false;
            StoryChoicePanel.Visibility = Visibility.Collapsed;
            StoryChoicePanel.Children.Clear();

            if (!_isStoryReplay && choice.FavorDelta != 0)
            {
                AddFavorability(choice.FavorDelta, showPopup: true, triggerUnlock: false);
            }
            else if (_isStoryReplay && choice.FavorDelta != 0)
            {
                _animator?.ShowFavorPopup(choice.FavorDelta, $"回憶 {(choice.FavorDelta > 0 ? "+" : "")}{choice.FavorDelta}");
            }

            _activeStoryQueue.Clear();
            foreach (var line in choice.ResponseLines)
                _activeStoryQueue.Enqueue(line);

            AdvanceStory();
        }

        private void EndStoryEvent()
        {
            _activeStoryEvent = null;
            _activeStoryQueue.Clear();
            _isShowingChoices = false;
            _awaitingStoryChoices = false;
            StoryChoicePanel.Children.Clear();
            StoryChoicePanel.Visibility = Visibility.Collapsed;

            // 若還有下一個達標但未播過的里程碑，接著解鎖
            if (!_isStoryReplay)
            {
                CheckFavorabilityUnlock();
            }
        }

        private void InitSystemMonitor()
        {
            try
            {
                _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                _cpuCounter.NextValue();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[效能計數器初始化失敗] {ex.Message}");
            }

            _systemMonitorTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(10)
            };
            _systemMonitorTimer.Tick += CheckSystemStatus;
            _systemMonitorTimer.Start();
        }

        private void CheckSystemStatus(object? sender, EventArgs e)
        {
            if (_isThinking || SpeechBubble.Visibility == Visibility.Visible || _activeStoryEvent != null) return;

            // 🌸 高好感度解鎖：晨間 / 深夜主動陪伴問候（每時段每日一次）
            if (_favorData.Score >= 80)
            {
                var now = DateTime.Now;
                string periodKey = "";
                string? greetText = null;
                PetExpression greetExpr = PetExpression.Happy;

                if (now.Hour >= 6 && now.Hour <= 10)
                {
                    periodKey = $"{now:yyyy-MM-dd}-morning";
                    if (_favorData.LastGreetingPeriod != periodKey)
                    {
                        greetExpr = _favorData.Score >= 500 ? PetExpression.Shy : PetExpression.Happy;
                        greetText = _favorData.Score >= 500
                            ? "早安，親愛的主人……睡得好嗎？今天本座也會一直在這裡陪著你喔！"
                            : _favorData.Score >= 150
                                ? "唔姆，早安呀主人！本座等你醒來好久了，今天也要一起加油喔。"
                                : "早安！本座可是很稱職的人形鬧鐘，記得吃早餐別賴床啦。";
                    }
                }
                else if (now.Hour >= 23 || now.Hour <= 2)
                {
                    periodKey = $"{now:yyyy-MM-dd}-night";
                    if (_favorData.LastGreetingPeriod != periodKey)
                    {
                        greetExpr = PetExpression.Shy;
                        greetText = _favorData.Score >= 500
                            ? "都這麼晚了呢……主人，再陪本座一下下就去睡好不好？本座會守護你的夢喔。"
                            : _favorData.Score >= 150
                                ? "夜深了喔主人，早點休息對身體比較好……雖然本座也捨不得你去睡就是了。"
                                : "喂，已經很晚囉！熬夜會讓精神變差的，趕快收一收去休息啦。";
                    }
                }

                if (greetText != null)
                {
                    _favorData.LastGreetingPeriod = periodKey;
                    SaveFavorability();
                    SetPetExpression(greetExpr);
                    ShowBubbleMessage(greetText);
                    return;
                }
            }

            try
            {
                var powerStatus = System.Windows.Forms.SystemInformation.PowerStatus;
                float batteryLifePercent = powerStatus.BatteryLifePercent;
                var batteryChargeStatus = powerStatus.BatteryChargeStatus;

                if (!batteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.Charging) &&
                    batteryLifePercent <= 0.2f && batteryLifePercent > 0)
                {
                    if (!_isBatteryWarned)
                    {
                        _isBatteryWarned = true;
                        int percentInt = (int)(batteryLifePercent * 100);
                        SetPetExpression(PetExpression.Surprise);
                        ShowBubbleMessage($"欸！主人的電腦快沒電啦（剩 {percentInt}%），趕快去接電源，聽到沒有！");
                    }
                    return;
                }
                else if (batteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.Charging) || batteryLifePercent > 0.25f)
                {
                    _isBatteryWarned = false;
                }

                var computerInfo = new ComputerInfo();
                ulong totalMemory = computerInfo.TotalPhysicalMemory;
                ulong freeMemory = computerInfo.AvailablePhysicalMemory;
                double usedMemoryPercent = (double)(totalMemory - freeMemory) / totalMemory * 100;

                if (usedMemoryPercent > 85.0)
                {
                    if (!_isMemoryWarned)
                    {
                        _isMemoryWarned = true;
                        SetPetExpression(PetExpression.Surprise);
                        ShowBubbleMessage($"喂！主人的記憶體都被吃掉 {(int)usedMemoryPercent}% 了！到底是開了多少分頁或是奇怪的程式，快去清理一下啦！");
                    }
                    return;
                }
                else if (usedMemoryPercent < 75.0)
                {
                    _isMemoryWarned = false;
                }

                if (_cpuCounter != null)
                {
                    float cpuUsage = _cpuCounter.NextValue();
                    if (cpuUsage > 85.0f)
                    {
                        if (!_isCpuWarned)
                        {
                            _isCpuWarned = true;
                            SetPetExpression(PetExpression.Angry);
                            ShowBubbleMessage($"哼！CPU 燒成這樣（{(int)cpuUsage}%），主人到底在背後偷偷執行什麼大工程？小心電腦過熱壞掉喔！");
                        }
                        return;
                    }
                    else if (cpuUsage < 70.0f)
                    {
                        _isCpuWarned = false;
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private void EnsureApiKeyConfigured()
        {
            if (_glmService.IsReady) return;

            var dialog = new ModelSettingsWindow(_glmService.Config);
            if (dialog.ShowDialog() == true)
            {
                if (_glmService.SaveSettings(dialog.ResultConfig, dialog.ResultApiKey))
                {
                    SetPetExpression(PetExpression.Happy);
                    ShowBubbleMessage($"模型配置好了，现在用的是 {_glmService.ProviderName} 的 {_glmService.TextModel}，本座可以开工啦。");
                }
                else
                {
                    SetPetExpression(PetExpression.Dislike);
                    ShowBubbleMessage("模型配置已生效，但写入本地配置文件失败，下次启动可能需要重新设置。");
                }
                return;
            }

            ShowBubbleMessage("还没有配置模型呢，右键点本座 →「自定义模型」可以随时设置。");
        }

        private void MenuModelSettings_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ModelSettingsWindow(_glmService.Config);
            if (dialog.ShowDialog() != true) return;

            if (_glmService.SaveSettings(dialog.ResultConfig, dialog.ResultApiKey))
            {
                SetPetExpression(PetExpression.Happy);
                ShowBubbleMessage($"已切换到 {_glmService.ProviderName} 的 {_glmService.TextModel}。");
            }
            else
            {
                SetPetExpression(PetExpression.Dislike);
                ShowBubbleMessage("模型配置已生效，但写入本地配置文件失败，下次启动可能需要重新设置。");
            }
        }

        private void MenuShowFavorability_Click(object sender, RoutedEventArgs e)
        {
            if (_favorCardWindow != null && _favorCardWindow.IsVisible)
            {
                _favorCardWindow.Refresh(_favorData);
                _favorCardWindow.Activate();
                return;
            }

            _favorCardWindow = new FavorabilityCardWindow(_favorData, eventId =>
            {
                StartStoryEvent(eventId, isReplay: true);
            });
            _favorCardWindow.Closed += (_, _) => _favorCardWindow = null;
            _favorCardWindow.Show();
        }

        private void InitSpeechRecognizer()
        {
            try
            {
                _speechRecognizer = new SpeechRecognitionEngine();
                _speechRecognizer.LoadGrammar(new DictationGrammar());

                _speechRecognizer.SpeechRecognized += (s, e) =>
                {
                    if (e.Result != null && !string.IsNullOrEmpty(e.Result.Text))
                    {
                        Dispatcher.Invoke(() =>
                        {
                            InputTextBox.Text += e.Result.Text;
                            InputTextBox.CaretIndex = InputTextBox.Text.Length;
                        });
                    }
                };

                _speechRecognizer.SetInputToDefaultAudioDevice();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[語音初始化失敗] {ex.Message}");
            }
        }

        private async void MicButton_Click(object sender, RoutedEventArgs e)
        {
            if (_whisperService == null)
            {
                FormsMessageBox.Show("語音模型未載入，請確認 ggml-small.bin 是否存在。", "語音提示");
                return;
            }

            if (!_isRecording)
            {
                // 🌸 開始錄音
                try
                {
                    _whisperService.StartRecording();
                    _isRecording = true;
                    SetMicVisual(true);
                    MicButton.ToolTip = "正在录音… 再点一次结束";
                    InputPlaceholder.Text = "正在聆听，说完后再点一次麦克风…";
                }
                catch (Exception ex)
                {
                    FormsMessageBox.Show($"无法启动麦克风: {ex.Message}", "错误");
                }
            }
            else
            {
                // 🌸 停止錄音並辨識
                _isRecording = false;
                MicButton.IsEnabled = false; // 辨識期間禁用按鈕
                SetMicVisual(false);
                MicButton.ToolTip = "点击开始语音输入";
                InputPlaceholder.Text = "丛雨正在理解你的话…";

                try
                {
                    string recognizedText = await _whisperService.StopRecordingAndTranscribeAsync();

                    if (!string.IsNullOrWhiteSpace(recognizedText))
                    {
                        InputPlaceholder.Text = "和丛雨说点什么…";
                        InputTextBox.Text = recognizedText;
                        InputTextBox.CaretIndex = InputTextBox.Text.Length;

                        // 🌸 可選：自動發送
                        // await SendMessageAsync();
                    }
                    else
                    {
                        InputPlaceholder.Text = "丛雨没听清楚，再说一次吧…";
                    }
                }
                catch (Exception ex)
                {
                    InputPlaceholder.Text = $"识别出错了：{ex.Message}";
                }
                finally
                {
                    MicButton.IsEnabled = true;
                    _isRecording = false;
                    InputTextBox.Focus();
                }
            }
        }

        private void StopListening()
        {
            if (_speechRecognizer != null && _isListening)
            {
                _speechRecognizer.RecognizeAsyncStop();
                _isListening = false;
                SetMicVisual(false);
                MicButton.ToolTip = "点击开始语音输入";
                SpeechBubble.Visibility = Visibility.Collapsed;
            }
        }

        private PetExpression _currentExpression = PetExpression.Normal;

        private void SetPetExpression(PetExpression expression)
        {
            _currentExpression = expression;
            string exprName = expression switch
            {
                PetExpression.Happy => "happy",
                PetExpression.Angry => "angry",
                PetExpression.Shy => "shy",
                PetExpression.Surprise => "surprise",
                PetExpression.Dislike => "dislike",
                _ => "normal"
            };

            if (_animator != null)
            {
                // 非普通表情 → 播放对应情绪动作 + 漫画特效（欢呼 / 叉腰 / 比心 / 惊讶跳起 / 嫌弃汗线），
                // 动作结束后停留在该表情帧；普通表情直接淡入 normal 帧
                _animator.SetExpression(exprName, animate: expression != PetExpression.Normal);
                return;
            }

            SetFlatPetImage(exprName + ".png");
        }

        // 🌸 逐帧动画：素材来自 Desktop-pet/<服装文件夹>/（神刀服 / 學生制服 / 常服 / 浴衣），
        //    构建时由 csproj 复制到输出目录 Frames/<Outfit>/；演出逻辑见 PetAnimator.cs / PetFx.cs
        private DispatcherTimer? _idleTimer;
        private System.Windows.Media.TranslateTransform? _idleTransform;
        private readonly Stopwatch _idleWatch = new Stopwatch();
        private PetAnimator? _animator;

        private void InitPetAnimation()
        {
            try
            {
                _animator = new PetAnimator(PetXf, PetSlotA, PetImage, PetOverlayA, PetSlotB, PetFrameB, PetOverlayB, BlinkOverlay, FxCanvas);
                _animator.Load(_currentCostume, "normal");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[逐幀動畫] 初始化失敗，回退整圖模式: {ex.Message}");
                _animator = null;
                PetSlotA.Opacity = 1;
                PetSlotB.Opacity = 0;
                PetOverlayA.Visibility = Visibility.Collapsed;
                BlinkOverlay.Opacity = 0;
                _idleTransform = new System.Windows.Media.TranslateTransform(0, 0);
                PetRoot.RenderTransform = _idleTransform;
                SetFlatPetImage("normal.png");
            }

            _idleWatch.Start();
            _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _idleTimer.Tick += (s, e) =>
            {
                if (_animator != null)
                {
                    _animator.Tick();
                    return;
                }
                if (_idleTransform == null) return;
                // 回退模式：呼吸起伏
                double t = _idleWatch.Elapsed.TotalSeconds;
                _idleTransform.Y = Math.Sin(t * 1.9) * 3.0;
                _idleTransform.X = Math.Sin(t * 0.95) * 0.8;
            };
            _idleTimer.Start();

            // 启动招呼：双帧挥手
            _animator?.PlayGreeting();
        }

        /// <summary>整圖回退（逐幀動畫初始化失敗時才用）</summary>
        private void SetFlatPetImage(string fileName)
        {
            try
            {
                string cleanName = Path.GetFileName(fileName);
                string packUri = $"pack://application:,,,/Images/{_currentCostume}/{cleanName}";

                var bitmap = new BitmapImage(new Uri(packUri, UriKind.Absolute));
                PetImage.Source = bitmap;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[換裝失敗] 套裝: {_currentCostume}, 檔名: {fileName}, 錯誤: {ex.Message}");

                if (_currentCostume != "Shendao")
                {
                    _currentCostume = "Shendao";
                    ApplyDialogTheme("Shendao");
                    SetFlatPetImage("normal.png");
                }
            }
        }

        private void UpdateExpressionFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            var match = Regex.Match(text, @"\[EMOTION:(Happy|Angry|Shy|Surprise|Dislike|Normal)\]", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                string emotionStr = match.Groups[1].Value;
                if (Enum.TryParse<PetExpression>(emotionStr, true, out var parsedExpression))
                {
                    SetPetExpression(parsedExpression);
                    return;
                }
            }

            if (text.Contains("笨蛋") || text.Contains("討厭") || text.Contains("少來") || text.Contains("哼！"))
                SetPetExpression(PetExpression.Angry);
            else if (text.Contains("謝謝") || text.Contains("太好了") || text.Contains("嘻嘻") || text.Contains("真厲害") || text.Contains("好開心"))
                SetPetExpression(PetExpression.Happy);
            else if (text.Contains("臉紅") || text.Contains("害羞") || text.Contains("才沒有") || text.Contains("可別誤會"))
                SetPetExpression(PetExpression.Shy);
            else if (text.Contains("真的嗎") || text.Contains("嚇死") || text.Contains("竟然") || text.Contains("？！"))
                SetPetExpression(PetExpression.Surprise);
            else if (text.Contains("略略略") || text.Contains("才不要") || text.Contains("走開"))
                SetPetExpression(PetExpression.Dislike);
        }

        private string _currentCostume = "Shendao";

        private void MenuCostume_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.MenuItem menuItem && menuItem.Tag is string costumeName)
            {
                if (!FavorabilitySystem.IsCostumeUnlocked(costumeName, _favorData.Score))
                {
                    int req = FavorabilitySystem.GetCostumeRequiredScore(costumeName);
                    string displayName = FavorabilitySystem.GetCostumeDisplayName(costumeName);
                    SetPetExpression(PetExpression.Shy);
                    ShowBubbleMessage($"哼哼，「{displayName}」可是特別服裝，要好感度達到 {req} 點才解鎖喔！（目前 {_favorData.Score} 點）");
                    return;
                }

                _currentCostume = costumeName;
                ApplyDialogTheme(costumeName);   // 🌸 换装同时切换对话框主题色
                _currentExpression = PetExpression.Normal;
                if (_animator != null)
                {
                    _animator.SwitchCostume(costumeName);       // 淡入新服裝（保留目前動作/表情）
                    _animator.PlayGreet();                      // 等淡入完成後再優雅問好
                }
                else
                {
                    SetFlatPetImage("normal.png");
                }

                string specialLine = FavorabilitySystem.GetCostumeSwitchLine(costumeName, _favorData.Score);
                if (_favorData.Score >= 150 && (costumeName == "Casual" || costumeName == "Yukata"))
                {
                    SetPetExpression(PetExpression.Shy);
                }
                ShowBubbleMessage(specialLine);
            }
        }

        private DispatcherTimer? _clickTimer;

        private void PetImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                _clickTimer?.Stop();   // 取消前一下單擊觸發的互動動作，避免雙擊開輸入框時亂動
                if (_isThinking) return;
                e.Handled = true;
                SwitchToInputMode();
            }
            // 單擊不處理：冒泡到 RootGrid 由統一的拖動邏輯接管
        }

        // 按住角色或視窗透明區域都能自由拖動（上下左右皆可）
        private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject src &&
                (IsDescendantOf(src, SpeechBubble) || IsDescendantOf(src, InputPanel)))
            {
                return;
            }
            if (System.Windows.Input.Mouse.LeftButton != MouseButtonState.Pressed) return;
            _isDragging = true;
            _dragStartCursor = System.Windows.Forms.Cursor.Position;
            _dragStartLeft = this.Left;
            _dragStartTop = this.Top;
            // 只有從角色身上按下的才算「點擊角色」（空白區域按下放開不觸發互動動作）
            bool onPet = e.OriginalSource is DependencyObject src0 && IsDescendantOf(src0, PetRoot);
            _animator?.OnDragStart(onPet);
            RootGrid.CaptureMouse();
            e.Handled = true;
        }

        private void RootGrid_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!_isDragging) return;
            if (System.Windows.Input.Mouse.LeftButton != MouseButtonState.Pressed)
            {
                EndDrag();
                return;
            }
            var cur = System.Windows.Forms.Cursor.Position;
            // 螢幕座標是裝置像素，換算成 WPF 的 DIP 位移
            double sx = 1.0, sy = 1.0;
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                var m = source.CompositionTarget.TransformFromDevice;
                sx = m.M11;
                sy = m.M22;
            }
            double prevLeft = this.Left;
            double prevTop = this.Top;
            this.Left = _dragStartLeft + (cur.X - _dragStartCursor.X) * sx;
            this.Top = _dragStartTop + (cur.Y - _dragStartCursor.Y) * sy;
            // 限制在桌面（所有螢幕的虛擬桌面）範圍內，避免被拖出畫面找不回來
            double minLeft = SystemParameters.VirtualScreenLeft;
            double minTop = SystemParameters.VirtualScreenTop;
            double maxLeft = minLeft + SystemParameters.VirtualScreenWidth - this.ActualWidth;
            double maxTop = minTop + SystemParameters.VirtualScreenHeight - this.ActualHeight;
            if (maxLeft >= minLeft) this.Left = Math.Max(minLeft, Math.Min(maxLeft, this.Left));
            if (maxTop >= minTop) this.Top = Math.Max(minTop, Math.Min(maxTop, this.Top));
            // 逐帧动画：按横向移动速度倾斜摆动
            _animator?.OnDragMove(this.Left - prevLeft, this.Top - prevTop);
        }

        private void RootGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            EndDrag();
        }

        private void EndDrag()
        {
            if (!_isDragging) return;
            _isDragging = false;
            RootGrid.ReleaseMouseCapture();
            // 沒移動且點在角色上 → 延遲 260ms 判斷是否為單擊（避免與雙擊開輸入框衝突）
            if (_animator?.OnDragEnd() == true)
            {
                if (_clickTimer == null)
                {
                    _clickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
                    _clickTimer.Tick += (_, _) =>
                    {
                        _clickTimer.Stop();
                        if (!_isThinking) _animator?.OnPetClicked();
                    };
                }
                _clickTimer.Stop();
                _clickTimer.Start();
            }
        }

        private static bool IsDescendantOf(DependencyObject? d, DependencyObject ancestor)
        {
            while (d != null)
            {
                if (ReferenceEquals(d, ancestor)) return true;
                d = System.Windows.Media.VisualTreeHelper.GetParent(d) ?? (d as FrameworkElement)?.Parent;
            }
            return false;
        }

        private void RootGrid_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            bool isShiftPressed = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

            if (_isScaleMode || isShiftPressed)
            {
                ApplyUiScale(UiScaleTransform.ScaleX + (e.Delta > 0 ? 0.05 : -0.05));
                e.Handled = true;
            }
        }

        private void BubbleScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            bool isShiftPressed = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

            if (_isScaleMode || isShiftPressed)
            {
                return;
            }

            if (sender is ScrollViewer scrollViewer)
            {
                scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta);
                e.Handled = true;
            }
        }

        private void InputPanel_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            bool isShiftPressed = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);

            if (_isScaleMode || isShiftPressed)
            {
                return;
            }
        }

        private void ShowBubbleMessage(string text)
        {
            SpeechBubble.Visibility = Visibility.Visible;
            InputPanel.Visibility = Visibility.Collapsed;
            BubbleText.Text = text;
        }


        // 🌸 气泡/输入框出现时的弹性浮现动画（从尾巴处向上弹起 + 淡入）
        private void SpeechBubble_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (SpeechBubble.Visibility == Visibility.Visible)
                PlayPopIn(SpeechBubble, BubbleScale, BubbleRotate, -1.3);
        }

        private void InputPanel_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (InputPanel.Visibility == Visibility.Visible)
                PlayPopIn(InputPanel, InputScale, InputRotate, -1.2);
        }

        private static void PlayPopIn(UIElement target, System.Windows.Media.ScaleTransform? scale,
            System.Windows.Media.RotateTransform? rotate = null, double restAngle = 0)
        {
            if (scale == null) return;

            var popEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 };
            var popDuration = TimeSpan.FromMilliseconds(280);

            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(0.86, 1, popDuration) { EasingFunction = popEase });
            scale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(0.86, 1, popDuration) { EasingFunction = popEase });
            // 贴纸“啪”一下贴上来的效果：从更歪的角度回弹到静止倾角
            if (rotate != null)
            {
                var tiltEase = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 };
                rotate.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
                    new DoubleAnimation(restAngle - 8, restAngle, TimeSpan.FromMilliseconds(360)) { EasingFunction = tiltEase });
            }
            target.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }

        // 🌸 麦克风按钮状态配色（空闲：浅粉底玫红图标；录音：珊瑚红底白图标）
        private void SetMicVisual(bool recording)
        {
            MicButton.Background = (System.Windows.Media.Brush)FindResource(recording ? "MicRecordingBrush" : "MicIdleBrush");
            MicButton.Foreground = (System.Windows.Media.Brush)FindResource(recording ? "MicIconRecordingBrush" : "MicIconIdleBrush");
        }

        // ══════════ 对话框主题：一套贴纸风对话框，配色 + 纹章随当前服装自动切换 ══════════
        private sealed class DialogPalette
        {
            public string CardTop = "", CardMid = "", CardBottom = "";
            public string BorderStart = "", BorderMid = "", BorderEnd = "";
            public string ChipStart = "", ChipEnd = "";
            public string SendStart = "", SendEnd = "";
            public string MicIdleBg = "", MicIdleIcon = "", MicRecBg = "", MicRecIcon = "";
            public string Accent = "", AccentDeep = "";
            /// <summary>柔光底影颜色（主题深色）</summary>
            public string Shadow = "";
            /// <summary>服装纹章（24×24 视口 SVG 路径数据），同时用于名牌图标与卡片右下角水印</summary>
            public string Motif = "";
        }

        // 纹章路径
        private const string MotifButterfly = "M12,7.6 C9.6,2.8 2.2,1.6 2.4,6.2 C2.6,10 8,11.8 12,11.8 C16,11.8 21.4,10 21.6,6.2 C21.8,1.6 14.4,2.8 12,7.6 Z M12,12.2 C8.6,12.2 4.6,13.8 5.3,17.6 C5.9,20.5 9.6,19.2 12,15.4 C14.4,19.2 18.1,20.5 18.7,17.6 C19.4,13.8 15.4,12.2 12,12.2 Z M11.2,8 L12.8,8 L13.3,17.6 L12,19.8 L10.7,17.6 Z";
        private const string MotifBow = "M9.4,12 C6.5,8.2 2,5.6 2,8.8 L2,15.2 C2,18.4 6.5,15.8 9.4,12 Z M14.6,12 C17.5,8.2 22,5.6 22,8.8 L22,15.2 C22,18.4 17.5,15.8 14.6,12 Z M9.4,12 A2.6,2.6 0 1 1 14.6,12 A2.6,2.6 0 1 1 9.4,12 Z";
        private const string MotifHeart = "M12,20.4 C4.6,15 2.4,10.8 2.4,7.8 C2.4,4.8 4.8,2.8 7.4,3 C9.4,3.2 11,4.6 12,6.8 C13,4.6 14.6,3.2 16.6,3 C19.2,2.8 21.6,4.8 21.6,7.8 C21.6,10.8 19.4,15 12,20.4 Z";
        private const string MotifFlower = "M8.7,6.4 A3.3,3.3 0 1 1 15.3,6.4 A3.3,3.3 0 1 1 8.7,6.4 Z M14,10.2 A3.3,3.3 0 1 1 20.6,10.2 A3.3,3.3 0 1 1 14,10.2 Z M12,16.4 A3.3,3.3 0 1 1 18.6,16.4 A3.3,3.3 0 1 1 12,16.4 Z M5.4,16.4 A3.3,3.3 0 1 1 12,16.4 A3.3,3.3 0 1 1 5.4,16.4 Z M3.4,10.2 A3.3,3.3 0 1 1 10,10.2 A3.3,3.3 0 1 1 3.4,10.2 Z";

        private static readonly Dictionary<string, DialogPalette> DialogPalettes = new(StringComparer.OrdinalIgnoreCase)
        {
            // 神刀服：深紫 + 绯红 + 金橙，纹章 = 蝴蝶（发饰上的紫蝶）
            ["Shendao"] = new DialogPalette
            {
                CardTop = "#FFFFFDFC", CardMid = "#FFFDF4F3", CardBottom = "#FFFBE9EC",
                BorderStart = "#FFE9A45E", BorderMid = "#FFC495E3", BorderEnd = "#FFE0708F",
                ChipStart = "#FF8A5BD0", ChipEnd = "#FFD9577F",
                SendStart = "#FF9A6ADB", SendEnd = "#FFE0668A",
                MicIdleBg = "#FFF1E6FB", MicIdleIcon = "#FF8A5BD0",
                MicRecBg = "#FFE0457B", MicRecIcon = "#FFFFFFFF",
                Accent = "#FFD25C86", AccentDeep = "#FFB8446C", Shadow = "#FF4E2F72",
                Motif = MotifButterfly,
            },
            // 学生制服：藏青 + 天蓝 + 领结红，纹章 = 蝴蝶结（水手服领结）
            ["Uniform"] = new DialogPalette
            {
                CardTop = "#FFFDFEFF", CardMid = "#FFF2F7FD", CardBottom = "#FFE9F1FA",
                BorderStart = "#FF8FC4EC", BorderMid = "#FFA7B6EE", BorderEnd = "#FFE98C9C",
                ChipStart = "#FF3F66A8", ChipEnd = "#FF6C9BD9",
                SendStart = "#FF4F7CC4", SendEnd = "#FF7FA0E6",
                MicIdleBg = "#FFE4EEFB", MicIdleIcon = "#FF4F7CC4",
                MicRecBg = "#FFE8556E", MicRecIcon = "#FFFFFFFF",
                Accent = "#FF6C9BD9", AccentDeep = "#FF4F7CC4", Shadow = "#FF2C3F6B",
                Motif = MotifBow,
            },
            // 常服：樱粉 + 奶油白 + 薄荷，纹章 = 爱心
            ["Casual"] = new DialogPalette
            {
                CardTop = "#FFFFFEFC", CardMid = "#FFFFF4F8", CardBottom = "#FFFFEDF4",
                BorderStart = "#FFFFB9D0", BorderMid = "#FFE0C4F0", BorderEnd = "#FFB4E4CC",
                ChipStart = "#FFFF86A8", ChipEnd = "#FFFFA9C4",
                SendStart = "#FFFF8CAD", SendEnd = "#FFC58CE8",
                MicIdleBg = "#FFFFE2EB", MicIdleIcon = "#FFE0608A",
                MicRecBg = "#FFFF5C7A", MicRecIcon = "#FFFFFFFF",
                Accent = "#FFFF7FA3", AccentDeep = "#FFE85C86", Shadow = "#FF6E4A7A",
                Motif = MotifHeart,
            },
            // 浴衣：淡紫 + 樱粉 + 水蓝，纹章 = 小花（浴衣上的碎花）
            ["Yukata"] = new DialogPalette
            {
                CardTop = "#FFFFFDFE", CardMid = "#FFF9F4FC", CardBottom = "#FFF3ECFA",
                BorderStart = "#FFC3A8EC", BorderMid = "#FFF1A6C6", BorderEnd = "#FFA6D6E8",
                ChipStart = "#FFAE84DE", ChipEnd = "#FFEE8FB4",
                SendStart = "#FFB08AE0", SendEnd = "#FFF08FB4",
                MicIdleBg = "#FFEFE7FB", MicIdleIcon = "#FFA47BDB",
                MicRecBg = "#FFFF6B93", MicRecIcon = "#FFFFFFFF",
                Accent = "#FFB58AE0", AccentDeep = "#FF9870C8", Shadow = "#FF57447E",
                Motif = MotifFlower,
            },
        };

        /// <summary>按服装切换对话框与全局弹出 UI 主题：替换 Application 资源画刷并切换纹章图案</summary>
        private void ApplyDialogTheme(string costume)
        {
            if (!DialogPalettes.TryGetValue(costume ?? "", out var p))
                p = DialogPalettes["Shendao"];

            var appRes = System.Windows.Application.Current.Resources;

            // 卡片底色：竖向渐变；粗描边：对角渐变；名牌/发送钮：横向渐变
            appRes["BubbleCardBrush"] = CreateGradient(0, 0, 0, 1, p.CardTop, p.CardMid, p.CardBottom);
            appRes["BubbleBorderBrush"] = CreateGradient(0, 0, 1, 1, p.BorderStart, p.BorderMid, p.BorderEnd);
            appRes["NameChipBrush"] = CreateGradient(0, 0, 1, 0, p.ChipStart, p.ChipEnd);
            appRes["SendButtonBrush"] = CreateGradient(0, 0, 1, 0, p.SendStart, p.SendEnd);

            appRes["BubbleCardBottomBrush"] = new MediaSolidBrush(ParseColor(p.CardBottom));
            appRes["MicIdleBrush"] = new MediaSolidBrush(ParseColor(p.MicIdleBg));
            appRes["MicIconIdleBrush"] = new MediaSolidBrush(ParseColor(p.MicIdleIcon));
            appRes["MicRecordingBrush"] = new MediaSolidBrush(ParseColor(p.MicRecBg));
            appRes["MicIconRecordingBrush"] = new MediaSolidBrush(ParseColor(p.MicRecIcon));
            appRes["BubbleAccentBrush"] = new MediaSolidBrush(ParseColor(p.Accent));
            appRes["BubbleAccentDeepBrush"] = new MediaSolidBrush(ParseColor(p.AccentDeep));

            var accent = ParseColor(p.Accent);
            var accentDeep = ParseColor(p.AccentDeep);
            appRes["BubbleScrollThumbBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x66, accent.R, accent.G, accent.B));
            appRes["BubbleSelectionBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x44, accent.R, accent.G, accent.B));
            appRes["BubbleMotifBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x28, accent.R, accent.G, accent.B));
            appRes["MenuHoverBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x1F, accent.R, accent.G, accent.B));
            appRes["MenuHoverBorderBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x40, accent.R, accent.G, accent.B));
            appRes["MenuSeparatorBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x33, accent.R, accent.G, accent.B));
            appRes["InputBorderBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x44, accent.R, accent.G, accent.B));
            // 贴纸硬投影：用主题深色的半透明色块，像印刷错位一样向右下偏移
            appRes["BubbleStickerShadowBrush"] = new MediaSolidBrush(MediaColor.FromArgb(0x55, accentDeep.R, accentDeep.G, accentDeep.B));
            appRes["BubbleDotsBrush"] = CreateDotsBrush(accent);
            appRes["TapeBrush"] = CreateTapeBrush(accent);

            // 柔光底影：用主题深色，让卡片从桌面浮起来
            var softShadow = ParseColor(p.Shadow);
            appRes["BubbleSoftShadowColor"] = softShadow;
            if (BubbleSoftShadow != null) BubbleSoftShadow.Color = softShadow;
            if (InputSoftShadow != null) InputSoftShadow.Color = softShadow;

            // 纹章：名牌小图标 + 卡片右下角水印 + 全局菜单/弹窗纹章
            var motif = MediaGeometry.Parse(p.Motif);
            appRes["BubbleMotifGeometry"] = motif;
            if (NameMotifPath != null) NameMotifPath.Data = motif;
            if (WatermarkMotifPath != null) WatermarkMotifPath.Data = motif;

            // 麦克风按钮的底色/图标色是代码里直接赋值的本地值，换主题后需要重新取一次资源
            if (MicButton != null) SetMicVisual(_isRecording);
        }

        private static MediaColor ParseColor(string hex) => (MediaColor)MediaColorConverter.ConvertFromString(hex);

        private static MediaGradientBrush CreateGradient(double sx, double sy, double ex, double ey, params string[] hexColors)
        {
            var brush = new MediaGradientBrush
            {
                StartPoint = new System.Windows.Point(sx, sy),
                EndPoint = new System.Windows.Point(ex, ey),
            };
            double step = hexColors.Length > 1 ? 1.0 / (hexColors.Length - 1) : 1.0;
            for (int i = 0; i < hexColors.Length; i++)
                brush.GradientStops.Add(new System.Windows.Media.GradientStop(ParseColor(hexColors[i]), i * step));
            return brush;
        }

        /// <summary>网点纸纹：9px 平铺的漫画网点（主题色低透明度小圆点）</summary>
        private static MediaDrawingBrush CreateDotsBrush(MediaColor accent)
        {
            var dot = new MediaGeometryDrawing(
                new MediaSolidBrush(MediaColor.FromArgb(0x1F, accent.R, accent.G, accent.B)), null,
                new System.Windows.Media.EllipseGeometry(new System.Windows.Point(4.5, 4.5), 1.0, 1.0));
            return new MediaDrawingBrush(dot)
            {
                TileMode = System.Windows.Media.TileMode.Tile,
                ViewportUnits = System.Windows.Media.BrushMappingMode.Absolute,
                ViewboxUnits = System.Windows.Media.BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 9, 9),
                Viewbox = new Rect(0, 0, 9, 9),
            };
        }

        /// <summary>和纸胶带：半透明主题色底 + 斜条纹</summary>
        private static MediaDrawingBrush CreateTapeBrush(MediaColor accent)
        {
            var group = new MediaDrawingGroup();
            group.Children.Add(new MediaGeometryDrawing(
                new MediaSolidBrush(MediaColor.FromArgb(0x2E, accent.R, accent.G, accent.B)), null,
                new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 10, 10))));
            group.Children.Add(new MediaGeometryDrawing(
                new MediaSolidBrush(MediaColor.FromArgb(0x7A, accent.R, accent.G, accent.B)), null,
                MediaGeometry.Parse("M0,10 L10,0 L12,0 L2,10 Z M10,10 L20,0 L22,0 L12,10 Z")));
            return new MediaDrawingBrush(group)
            {
                TileMode = System.Windows.Media.TileMode.Tile,
                ViewportUnits = System.Windows.Media.BrushMappingMode.Absolute,
                ViewboxUnits = System.Windows.Media.BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, 10, 10),
                Viewbox = new Rect(0, 0, 10, 10),
            };
        }

        private void SwitchToInputMode()
        {
            SpeechBubble.Visibility = Visibility.Collapsed;
            SetPetExpression(PetExpression.Normal);
            InputPanel.Visibility = Visibility.Visible;
            InputTextBox.Clear();
            InputPlaceholder.Text = "和丛雨说点什么…";
            SetMicVisual(false);
            MicButton.ToolTip = "点击开始语音输入";
            InputTextBox.Focus();
        }

        private void CloseBubbleButton_Click(object sender, RoutedEventArgs e)
        {
            SpeechBubble.Visibility = Visibility.Collapsed;
            SetPetExpression(PetExpression.Normal);
        }

        private void MenuClose_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void InputTextBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _ = SendMessageAsync();
                e.Handled = true;
            }
        }

        private async void SendButton_Click(object sender, RoutedEventArgs e)
        {
            await SendMessageAsync();
        }

        private async Task SendMessageAsync()
        {
            string userText = InputTextBox.Text.Trim();
            if (string.IsNullOrEmpty(userText) || _isThinking) return;

            _isThinking = true;
            _animator?.SetThinking(true);   // 托腮思考 +「?」
            SendButton.IsEnabled = false;
            InputPanel.Visibility = Visibility.Collapsed;

            BubbleText.Text = "（丛雨思考中…）";
            SpeechBubble.Visibility = Visibility.Visible;

            try
            {
                string systemPrompt = BuildSystemPromptWithTime();

                // 提醒与系统状态工具每次都会提供，由 LLM 自己判断是普通对话还是调用工具；
                // 其他电脑操作工具仍只在偵測到指令意圖時才提供
                List<GlmTool> activeTools = IsCommandIntent(userText)
                    ? GetPetTools()
                    : new List<GlmTool> { CreateReminderTool(), CreateSystemStatusTool() };

                var (responseText, toolCalls) = await _glmService.SendMessageWithToolsAsync(
                    systemPrompt,
                    _chatHistory,
                    userText,
                    activeTools
                );

                if (toolCalls != null && toolCalls.Count > 0)
                {
                    foreach (var call in toolCalls)
                    {
                        if (call.Function != null && !string.IsNullOrEmpty(call.Function.Name))
                        {
                            // 提醒：執行後把結果交回模型，由模型用角色口吻回覆主人
                            if (call.Function.Name == "set_reminder")
                            {
                                var result = ExecuteSetReminder(call.Function.Arguments);
                                await ShowToolFollowupAsync(systemPrompt, userText, call, result.Ok, result.ToolResult, result.FallbackText);
                                return;
                            }

                            // 系统状态：取樣後把即時數據交回模型回答
                            if (call.Function.Name == "get_system_status")
                            {
                                var status = await BuildSystemStatusToolResultAsync();
                                await ShowToolFollowupAsync(systemPrompt, userText, call, true, status.ToolResult, status.FallbackText);
                                return;
                            }

                            await ExecuteToolCallAsync(call.Function.Name, call.Function.Arguments);
                            _chatHistory.Add(new GlmMessage { Role = "user", Content = userText });
                            _chatHistory.Add(new GlmMessage { Role = "assistant", Content = $"[已執行指令: {call.Function.Name}]" });
                            return;
                        }
                    }
                }

                var (cleanText, favorDelta) = FavorabilitySystem.ParseAndStripTags(responseText);
                if (string.IsNullOrWhiteSpace(cleanText))
                {
                    cleanText = "（叢雨正在想事情…）";
                }

                UpdateExpressionFromText(responseText);
                BubbleText.Text = FormatMathText(cleanText);
                BubbleScrollViewer.ScrollToEnd();

                if (favorDelta.HasValue && favorDelta.Value != 0)
                {
                    ApplyChatFavorabilityDelta(favorDelta.Value);
                }

                _chatHistory.Add(new GlmMessage { Role = "user", Content = userText });
                _chatHistory.Add(new GlmMessage { Role = "assistant", Content = responseText });
            }
            catch (OperationCanceledException)
            {
                SetPetExpression(PetExpression.Surprise);
                ShowBubbleMessage("（回應時間過長，叢雨剛才發呆卡住了…請再試一次吧！）");
            }
            catch (Exception ex)
            {
                SetPetExpression(PetExpression.Dislike);
                ShowBubbleMessage($"（執行錯誤: {ex.Message}）");
            }
            finally
            {
                // 🌸 無論成功或失敗，一定要確保重置思考狀態與按鈕啟用
                _isThinking = false;
                _animator?.SetThinking(false);   // 若已切到情緒動作則無效；仍在托腮則回到表情幀
                SendButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 🌸 檢查使用者輸入是否包含「執行指令」或「看螢幕」的意圖關鍵字
        /// </summary>
        private bool IsCommandIntent(string text)
        {
            string lowerText = text.ToLower().Trim();

            string[] commonGreetings = { "你好", "您好", "哈囉", "hello", "hi", "在嗎", "你是誰", "早安", "午安", "晚安", "笨蛋" };
            foreach (var greeting in commonGreetings)
            {
                if (lowerText == greeting) return false;
            }

            // 🌸 1. 看螢幕 / 識圖意圖（放最前面優先判斷，避免被其他關鍵字誤導）
            string[] visionKeywords = {
        "看螢幕", "看畫面", "看屏幕", "看下螢幕", "看下畫面",
        "螢幕畫面", "螢幕上", "畫面中", "屏幕上", "螢幕內容", "畫面內容",
        "幫我看", "幫我瞧", "瞧瞧", "看一下", "看看我", "看我螢幕", "看我畫面",
        "識圖", "認圖", "這是什麼", "這是啥", "這在寫什麼", "這在幹嘛",
        "看這個", "看下這個", "看我這個", "幫我看看", "看一下螢幕"
    };
            foreach (var keyword in visionKeywords)
            {
                if (lowerText.Contains(keyword)) return true;
            }

            // 🌸 2. 一般指令關鍵字（開程式、搜尋、放歌…）
            string[] commandKeywords = {
                "開", "開啟", "打開", "搜尋", "查", "找", "播放", "啟動", "點歌", "聽歌", "聽", "放",
                "官網", "網站", "網頁", "頁面", "進入", "去",
                "run", "launch", ".html", ".js", ".css", ".cs"
            };
            foreach (var keyword in commandKeywords)
            {
                if (lowerText.Contains(keyword)) return true;
            }

            return false;
        }

        private string FormatMathText(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;

            string formatted = text;

            formatted = Regex.Replace(formatted, @"\\frac\{([^}]+)\}\{([^}]+)\}", "($1 / $2)");

            formatted = Regex.Replace(formatted, @"\^\{?([0-9\+\-\=]+)\}?", m =>
            {
                string digits = m.Groups[1].Value;
                string superscripts = "⁰¹²³⁴⁵⁶⁷⁸⁹⁺⁻⁼";
                string normal = "0123456789+-=";
                char[] result = new char[digits.Length];
                for (int i = 0; i < digits.Length; i++)
                {
                    int idx = normal.IndexOf(digits[i]);
                    result[i] = idx >= 0 ? superscripts[idx] : digits[i];
                }
                return new string(result);
            });

            formatted = Regex.Replace(formatted, @"_\{?([0-9\+\-\=]+)\}?", m =>
            {
                string digits = m.Groups[1].Value;
                string subscripts = "₀₁₂₃₄⁵⁶₇₈₉₊₋₌";
                string normal = "0123456789+-=";
                char[] result = new char[digits.Length];
                for (int i = 0; i < digits.Length; i++)
                {
                    int idx = normal.IndexOf(digits[i]);
                    result[i] = idx >= 0 ? subscripts[idx] : digits[i];
                }
                return new string(result);
            });

            formatted = formatted
                .Replace("###", "").Replace("##", "").Replace("**", "")
                .Replace("\\[", "").Replace("\\]", "")
                .Replace("\\(", "").Replace("\\)", "")
                .Replace("$", "");

            var symbolMap = new Dictionary<string, string>
            {
                { "\\times", "×" }, { "\\div", "÷" }, { "\\pm", "±" },
                { "\\le", "≤" }, { "\\ge", "≥" }, { "\\neq", "≠" },
                { "\\approx", "≈" }, { "\\infty", "∞" }, { "\\sqrt", "√" },
                { "\\alpha", "α" }, { "\\beta", "β" }, { "\\gamma", "γ" },
                { "\\theta", "θ" }, { "\\pi", "π" }, { "\\Delta", "Δ" },
                { "\\cdot", "·" }, { "\\sum", "∑</" }, { "\\int", "∫" }
            };

            foreach (var pair in symbolMap)
            {
                formatted = formatted.Replace(pair.Key, pair.Value);
            }

            return formatted;
        }
        protected override void OnClosed(EventArgs e)
        {
            try
            {
                _browserService.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(2));
                _whisperService?.Dispose(); // 🌸 釋放 Whisper
                _systemStatusService.Dispose();
            }
            catch { }

            base.OnClosed(e);
        }
    }
}