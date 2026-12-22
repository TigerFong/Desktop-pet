using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace SmartDesktopPet
{
    public class ApiConfig
    {
        /// <summary>服务商标识：zhipu / openai / deepseek / openrouter / ollama / custom</summary>
        public string Provider { get; set; } = "";
        public string ApiKey { get; set; } = "";
        public string ApiUrl { get; set; } = ModelProviders.DefaultZhipuApiUrl;
        public string TextModel { get; set; } = "glm-4.5-flash";
        public string VisionModel { get; set; } = "glm-4.6v-flash";
    }

    public class ApiConfigWrapper
    {
        public ApiConfig ZhipuApi { get; set; } = new ApiConfig();
    }

    /// <summary>
    /// 预设服务商与显示名。所有服务商都走 OpenAI 兼容的 /chat/completions 接口。
    /// </summary>
    public static class ModelProviders
    {
        public const string Zhipu = "zhipu";
        public const string ModelScope = "modelscope";
        public const string OpenAi = "openai";
        public const string DeepSeek = "deepseek";
        public const string OpenRouter = "openrouter";
        public const string Ollama = "ollama";
        public const string Custom = "custom";

        public const string DefaultZhipuApiUrl = "https://open.bigmodel.cn/api/paas/v4/chat/completions";

        public static string Infer(string? provider, string? apiUrl)
        {
            if (!string.IsNullOrWhiteSpace(provider))
            {
                string p = provider.Trim().ToLowerInvariant();
                if (p is Zhipu or ModelScope or OpenAi or DeepSeek or OpenRouter or Ollama or Custom) return p;
            }

            string host = "";
            try { host = new Uri(apiUrl ?? "").Host.ToLowerInvariant(); } catch { }

            if (host.EndsWith("bigmodel.cn")) return Zhipu;
            if (host.EndsWith("modelscope.cn") || host.EndsWith("modelscope.ai")) return ModelScope;
            if (host == "api.openai.com") return OpenAi;
            if (host.EndsWith("deepseek.com")) return DeepSeek;
            if (host.EndsWith("openrouter.ai")) return OpenRouter;
            if (host == "localhost" || host == "127.0.0.1" || host == "::1") return Ollama;
            return Custom;
        }

        public static string GetDisplayName(string provider) => provider switch
        {
            Zhipu => "智谱 GLM",
            ModelScope => "魔搭 ModelScope",
            OpenAi => "OpenAI",
            DeepSeek => "DeepSeek",
            OpenRouter => "OpenRouter",
            Ollama => "Ollama（本地）",
            _ => "自定义（OpenAI 兼容）"
        };
    }

    /// <summary>
    /// 对话/视觉模型服务。虽然类名沿用 GlmApiService，但实际只依赖 OpenAI 兼容协议，
    /// 可通过配置切换任意兼容服务商（智谱、OpenAI、DeepSeek、OpenRouter、Ollama 等）。
    /// </summary>
    public class GlmApiService
    {
        // 🌸 HttpClient 本身设一个宽松的天花板；
        //    实际每次呼叫的逾时由 CancellationTokenSource 动态控制
        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };

        private string _apiKey = "";

        public ApiConfig Config { get; private set; } = new ApiConfig();

        public string ApiKey => _apiKey;
        public bool HasApiKey => !string.IsNullOrEmpty(_apiKey);
        public bool IsLocalEndpoint => IsLocalUrl(ApiUrl);
        public bool NeedsApiKey => !IsLocalEndpoint;
        public bool IsReady => HasApiKey || !NeedsApiKey;
        public string ApiUrl => Config.ApiUrl;
        public string TextModel => Config.TextModel;
        public string VisionModel => Config.VisionModel;
        public string Provider => Config.Provider;
        public string ProviderName => ModelProviders.GetDisplayName(Provider);

        /// <summary>
        /// 界面里保存的模型配置（不含 Key），放在 AppData，避免重新构建时被 appsettings.json 覆盖。
        /// </summary>
        private static string AppDataConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CongYuPet", "modelconfig.json");

        public GlmApiService()
        {
            LoadConfig();
        }

        public void LoadConfig()
        {
            string configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "appsettings.json");

            // 1. 先读程序目录下的 appsettings.json（默认值 / 手工配置）
            if (File.Exists(configPath))
            {
                try
                {
                    string json = File.ReadAllText(configPath);
                    var wrapper = JsonSerializer.Deserialize<ApiConfigWrapper>(json);
                    if (wrapper?.ZhipuApi != null)
                    {
                        Config = wrapper.ZhipuApi;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[读取 appsettings.json 失败]: {ex.Message}");
                }
            }
            else
            {
                PersistConfig(configPath);
            }

            // 2. AppData 里的界面配置优先
            if (File.Exists(AppDataConfigPath))
            {
                try
                {
                    string json = File.ReadAllText(AppDataConfigPath);
                    var wrapper = JsonSerializer.Deserialize<ApiConfigWrapper>(json);
                    if (wrapper?.ZhipuApi != null)
                    {
                        Config = wrapper.ZhipuApi;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[读取 modelconfig.json 失败]: {ex.Message}");
                }
            }

            NormalizeConfig();
            ResolveApiKey(configPath);
        }

        private void NormalizeConfig()
        {
            Config.ApiUrl = string.IsNullOrWhiteSpace(Config.ApiUrl)
                ? ModelProviders.DefaultZhipuApiUrl
                : Config.ApiUrl.Trim();
            Config.TextModel = string.IsNullOrWhiteSpace(Config.TextModel)
                ? "glm-4.5-flash"
                : Config.TextModel.Trim();
            Config.VisionModel = (Config.VisionModel ?? "").Trim();
            Config.Provider = ModelProviders.Infer(Config.Provider, Config.ApiUrl);
        }

        /// <summary>
        /// 按优先级解析 API Key：
        /// 1. 环境变量 PET_API_KEY（任何服务商通用）
        /// 2. 环境变量 ZHIPU_API_KEY（仅当前服务商为智谱时生效）
        /// 3. %APPDATA%\CongYuPet\apikeys.dat 中该接口地址对应的 DPAPI 加密 Key
        /// 4. 旧版 appsettings.json 明文（迁移到 DPAPI 后自动抹掉明文）
        /// </summary>
        private void ResolveApiKey(string configPath)
        {
            string? genericEnv = Environment.GetEnvironmentVariable("PET_API_KEY")?.Trim();
            if (!string.IsNullOrEmpty(genericEnv))
            {
                _apiKey = genericEnv;
                return;
            }

            if (Config.Provider == ModelProviders.Zhipu)
            {
                string? envKey = Environment.GetEnvironmentVariable("ZHIPU_API_KEY")?.Trim();
                if (!string.IsNullOrEmpty(envKey))
                {
                    _apiKey = envKey;
                    return;
                }
            }

            if (Config.Provider == ModelProviders.ModelScope)
            {
                string? msEnvKey = Environment.GetEnvironmentVariable("MODELSCOPE_API_KEY")?.Trim();
                if (!string.IsNullOrEmpty(msEnvKey))
                {
                    _apiKey = msEnvKey;
                    return;
                }
            }

            string scope = GetKeyScope(Config.ApiUrl);
            string? storedKey = ApiKeyStore.Load(scope);
            if (!string.IsNullOrEmpty(storedKey))
            {
                _apiKey = storedKey;
                return;
            }

            string legacyKey = Config.ApiKey?.Trim() ?? "";
            if (!string.IsNullOrEmpty(legacyKey))
            {
                _apiKey = legacyKey;
                if (ApiKeyStore.Save(scope, legacyKey))
                {
                    Config.ApiKey = "";
                    PersistConfig(configPath);
                    if (File.Exists(AppDataConfigPath))
                    {
                        PersistConfig(AppDataConfigPath);
                    }
                    System.Diagnostics.Debug.WriteLine("[ApiKey] 已把 appsettings.json 中的明文 Key 迁移到 DPAPI 加密存储");
                }
            }
            else
            {
                _apiKey = "";
            }
        }

        /// <summary>
        /// 保存新的 API Key（加密写入 DPAPI 存储，并立即生效）
        /// </summary>
        public bool SetApiKey(string apiKey)
        {
            string trimmed = apiKey?.Trim() ?? "";
            if (string.IsNullOrEmpty(trimmed)) return false;

            bool saved = ApiKeyStore.Save(GetKeyScope(ApiUrl), trimmed);
            _apiKey = trimmed;
            return saved;
        }

        /// <summary>
        /// 保存模型设置并立即生效。配置写入 AppData，Key 加密写入 DPAPI。
        /// newApiKey 为空表示不修改该接口地址已保存的 Key。
        /// </summary>
        public bool SaveSettings(ApiConfig newConfig, string? newApiKey = null)
        {
            Config = new ApiConfig
            {
                Provider = newConfig.Provider,
                ApiUrl = newConfig.ApiUrl?.Trim() ?? "",
                TextModel = newConfig.TextModel?.Trim() ?? "",
                VisionModel = newConfig.VisionModel?.Trim() ?? "",
                ApiKey = ""
            };
            NormalizeConfig();

            bool ok = PersistConfig(AppDataConfigPath);

            if (!string.IsNullOrWhiteSpace(newApiKey))
            {
                string trimmed = newApiKey.Trim();
                ok = ApiKeyStore.Save(GetKeyScope(Config.ApiUrl), trimmed) && ok;
                _apiKey = trimmed;
            }
            else
            {
                _apiKey = ResolveStoredKey(Config.ApiUrl);
            }

            return ok;
        }

        private string ResolveStoredKey(string apiUrl)
        {
            string? genericEnv = Environment.GetEnvironmentVariable("PET_API_KEY")?.Trim();
            if (!string.IsNullOrEmpty(genericEnv)) return genericEnv;

            string? stored = ApiKeyStore.Load(GetKeyScope(apiUrl));
            if (!string.IsNullOrEmpty(stored)) return stored;

            if (Config.Provider == ModelProviders.Zhipu)
            {
                string? envKey = Environment.GetEnvironmentVariable("ZHIPU_API_KEY")?.Trim();
                if (!string.IsNullOrEmpty(envKey)) return envKey;
            }

            if (Config.Provider == ModelProviders.ModelScope)
            {
                string? msEnvKey = Environment.GetEnvironmentVariable("MODELSCOPE_API_KEY")?.Trim();
                if (!string.IsNullOrEmpty(msEnvKey)) return msEnvKey;
            }

            return "";
        }

        /// <summary>根据 API 地址取 Key 作用域（host，或 host:port）</summary>
        public static string GetKeyScope(string apiUrl)
        {
            try
            {
                var uri = new Uri(apiUrl);
                string host = uri.Host.ToLowerInvariant();
                return uri.IsDefaultPort ? host : $"{host}:{uri.Port}";
            }
            catch
            {
                return "default";
            }
        }

        /// <summary>是否为本地/内网接口（例如 Ollama），这类接口不需要 API Key</summary>
        public static bool IsLocalUrl(string apiUrl)
        {
            try
            {
                var uri = new Uri(apiUrl);
                if (uri.IsLoopback) return true;

                string host = uri.Host.ToLowerInvariant();
                if (host == "localhost" || host == "0.0.0.0") return true;

                if (IPAddress.TryParse(host, out var ip))
                {
                    if (IPAddress.IsLoopback(ip)) return true;
                    byte[] b = ip.GetAddressBytes();
                    if (b.Length == 4 &&
                        (b[0] == 10 ||
                         (b[0] == 192 && b[1] == 168) ||
                         (b[0] == 172 && b[1] >= 16 && b[1] <= 31)))
                    {
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private bool PersistConfig(string path)
        {
            try
            {
                var wrapper = new ApiConfigWrapper { ZhipuApi = Config };
                string json = JsonSerializer.Serialize(wrapper, new JsonSerializerOptions { WriteIndented = true });
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, json);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[写入 {path} 失败]: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 🌸 發送純文字對話與工具呼叫（帶工具時給 60 秒逾時）
        /// </summary>
        public async Task<(string ResponseText, List<GlmToolCall>? ToolCalls)> SendMessageWithToolsAsync(
            string systemPrompt,
            List<GlmMessage> history,
            string userText,
            List<GlmTool>? tools = null)
        {
            var messages = new List<object>();

            if (!string.IsNullOrEmpty(systemPrompt))
            {
                messages.Add(new { role = "system", content = systemPrompt });
            }

            foreach (var msg in history)
            {
                if (msg.Content is string textContent)
                {
                    messages.Add(new { role = msg.Role, content = textContent });
                }
                else
                {
                    messages.Add(new { role = msg.Role, content = msg.Content?.ToString() ?? "" });
                }
            }

            messages.Add(new { role = "user", content = userText });

            var payload = new Dictionary<string, object>
            {
                { "model", TextModel },
                { "messages", messages },
                { "max_tokens", 400 }
            };

            bool hasTools = tools != null && tools.Count > 0;
            if (hasTools)
            {
                payload["tools"] = tools!;
                payload["tool_choice"] = "auto";
            }

            // 🌸 完整工具集给 60 秒（模型要读工具定义并思考）；
            //    只有提醒/系统状态这类常驻工具时 30 秒足够；纯聊天 20 秒
            int timeoutSeconds = hasTools ? (tools!.Count > 2 ? 60 : 30) : 20;

            string responseJson;
            try
            {
                responseJson = await PostPayloadAsync(payload, timeoutSeconds);
            }
            catch (HttpRequestException ex) when (hasTools && (ex.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.NotFound))
            {
                // 有些自定义模型不支持 function calling：去掉工具定义后再试一次纯聊天
                payload.Remove("tools");
                payload.Remove("tool_choice");
                responseJson = await PostPayloadAsync(payload, timeoutSeconds);
            }

            return ParseResponse(responseJson);
        }

        /// <summary>
        /// 工具执行完成后，把工具结果回传给模型，让模型用角色口吻生成最终回复。
        /// 本次请求不再携带工具定义，避免模型重复调用。
        /// </summary>
        public async Task<string> SendToolResultFollowupAsync(
            string systemPrompt,
            List<GlmMessage> history,
            string userText,
            GlmToolCall toolCall,
            string toolResult)
        {
            var messages = new List<object>();

            if (!string.IsNullOrEmpty(systemPrompt))
            {
                messages.Add(new { role = "system", content = systemPrompt });
            }

            foreach (var msg in history)
            {
                messages.Add(new { role = msg.Role, content = msg.Content?.ToString() ?? "" });
            }

            messages.Add(new { role = "user", content = userText });

            string callId = string.IsNullOrEmpty(toolCall.Id) ? "call_reminder_1" : toolCall.Id;
            messages.Add(new
            {
                role = "assistant",
                content = (string?)null,
                tool_calls = new object[]
                {
                    new
                    {
                        id = callId,
                        type = "function",
                        function = new
                        {
                            name = toolCall.Function?.Name ?? "",
                            arguments = toolCall.Function?.Arguments ?? "{}"
                        }
                    }
                }
            });
            messages.Add(new { role = "tool", tool_call_id = callId, content = toolResult });

            var payload = new Dictionary<string, object>
            {
                { "model", TextModel },
                { "messages", messages },
                { "max_tokens", 400 }
            };

            string responseJson = await PostPayloadAsync(payload, timeoutSeconds: 30);
            var (text, _) = ParseResponse(responseJson);
            return text;
        }

        /// <summary>
        /// 🌸 發送截圖進行視覺分析（給 30 秒，因為圖片較大）
        /// </summary>
        public async Task<string> SendImageMessageAsync(string systemPrompt, string base64Image, string userText)
        {
            if (string.IsNullOrWhiteSpace(VisionModel))
            {
                return "（当前模型没有配置视觉模型，无法分析屏幕截图。右键点本座 →「自定义模型」里可以填上视觉模型。）";
            }

            string cleanBase64 = base64Image;
            if (cleanBase64.Contains(","))
            {
                cleanBase64 = cleanBase64.Split(',')[1];
            }
            cleanBase64 = cleanBase64.Replace("\r", "").Replace("\n", "").Trim();

            string visionInstruction = "你是一個桌寵，請用古風傲嬌的口吻，精準描述這張螢幕截圖裡看到的軟體、畫面或內容，並進行吐槽。若畫面是程式碼或網頁，請直接說出你看到的關鍵字。";

            var messages = new List<object>
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new
                        {
                            type = "image_url",
                            image_url = new
                            {
                                url = $"data:image/jpeg;base64,{cleanBase64}"
                            }
                        },
                        new
                        {
                            type = "text",
                            text = $"{visionInstruction}\n\n【使用者當下指示】: {userText}"
                        }
                    }
                }
            };

            var payload = new
            {
                model = VisionModel,
                messages = messages,
                max_tokens = 2048
            };

            string responseJson = await PostPayloadAsync(payload, timeoutSeconds: 30);
            var (responseText, _) = ParseResponse(responseJson);
            return responseText;
        }

        /// <summary>
        /// 用当前表单里的参数做一次最小请求，测试地址/Key/模型是否可用（不会改动已保存的配置）。
        /// </summary>
        public static async Task<(bool Ok, string Message)> TestConnectionAsync(string apiUrl, string apiKey, string model)
        {
            string url = apiUrl?.Trim() ?? "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return (false, "API 地址格式不正确，需要 http:// 或 https:// 开头的完整地址。");
            }
            if (string.IsNullOrWhiteSpace(model))
            {
                return (false, "请先填写文字模型名称。");
            }

            try
            {
                var payload = new Dictionary<string, object>
                {
                    ["model"] = model.Trim(),
                    ["messages"] = new object[] { new { role = "user", content = "请只回复两个字：在的" } },
                    ["max_tokens"] = 16
                };

                using var request = new HttpRequestMessage(HttpMethod.Post, uri);
                string key = apiKey?.Trim() ?? "";
                if (!string.IsNullOrEmpty(key))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                }
                request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                using HttpResponseMessage response = await _httpClient.SendAsync(request, cts.Token);
                string body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    return (false, $"HTTP {(int)response.StatusCode}：{ExtractErrorMessage(body)}");
                }

                try
                {
                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("error", out _))
                    {
                        return (false, ExtractErrorMessage(body));
                    }
                }
                catch (JsonException)
                {
                    return (false, $"返回内容不是合法 JSON：{Truncate(body, 120)}");
                }

                var (text, _) = ParseResponse(body);
                string preview = text.Replace("\r", " ").Replace("\n", " ").Trim();
                preview = Truncate(preview, 40);
                return (true, string.IsNullOrEmpty(preview) ? "连接成功（模型已响应）" : $"连接成功，模型回复：{preview}");
            }
            catch (TaskCanceledException)
            {
                return (false, "连接超时（20 秒），请检查网络或接口地址。");
            }
            catch (Exception ex)
            {
                return (false, $"连接失败：{ex.Message}");
            }
        }

        /// <summary>
        /// 🌸 送出 Payload，逾時由 CancellationTokenSource 动态控制
        /// </summary>
        private async Task<string> PostPayloadAsync(object payload, int timeoutSeconds)
        {
            int maxRetries = 3;
            for (int retry = 0; retry < maxRetries; retry++)
            {
                try
                {
                    string jsonPayload = JsonSerializer.Serialize(payload);

                    using var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl);
                    if (!string.IsNullOrEmpty(_apiKey))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
                    }
                    request.Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                    // 🌸 每次呼叫用独立的 CancellationTokenSource 控制逾時
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

                    using HttpResponseMessage response = await _httpClient.SendAsync(request, cts.Token);
                    string responseString = await response.Content.ReadAsStringAsync();

                    if ((int)response.StatusCode == 429 || responseString.Contains("1305"))
                    {
                        if (retry < maxRetries - 1)
                        {
                            await Task.Delay(1500 * (retry + 1));
                            continue;
                        }
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        string err = ExtractErrorMessage(responseString);
                        throw new HttpRequestException($"API 請求失敗 ({response.StatusCode}): {err}", null, response.StatusCode);
                    }

                    return responseString;
                }
                catch (TaskCanceledException)
                {
                    // 🌸 超時直接拋出（不重試，避免使用者等更久）
                    throw new Exception($"請求逾時（超過 {timeoutSeconds} 秒），伺服器反應過慢。");
                }
                catch (HttpRequestException ex) when (ex.StatusCode != null && (int)ex.StatusCode >= 400 && (int)ex.StatusCode < 500)
                {
                    // 4xx 多半是 Key / 模型名 / 地址配置问题，重试没有意义
                    throw;
                }
                catch (Exception)
                {
                    if (retry == maxRetries - 1) throw;
                    await Task.Delay(1000);
                }
            }

            throw new Exception("伺服器繁忙，請稍後再試。");
        }

        private static string ExtractErrorMessage(string responseBody)
        {
            if (string.IsNullOrWhiteSpace(responseBody)) return "（无返回内容）";
            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out var errorElement))
                {
                    if (errorElement.ValueKind == JsonValueKind.String)
                    {
                        return errorElement.GetString() ?? responseBody;
                    }
                    if (errorElement.ValueKind == JsonValueKind.Object)
                    {
                        if (errorElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                            return m.GetString() ?? responseBody;
                        if (errorElement.TryGetProperty("msg", out var m2) && m2.ValueKind == JsonValueKind.String)
                            return m2.GetString() ?? responseBody;
                    }
                }
                if (root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                {
                    return msg.GetString() ?? responseBody;
                }
            }
            catch
            {
            }
            return Truncate(responseBody, 300);
        }

        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Length > maxLength ? text.Substring(0, maxLength) + "…" : text;
        }

        private static (string ResponseText, List<GlmToolCall>? ToolCalls) ParseResponse(string json)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("error", out var errorElement))
                {
                    string errMsg = ExtractErrorMessage(json);
                    System.Diagnostics.Debug.WriteLine($"[模型 API 錯誤]: {errMsg}");
                    return ($"（本座的眼睛出錯了：{errMsg}）", null);
                }

                if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
                {
                    var message = choices[0].GetProperty("message");

                    List<GlmToolCall>? toolCalls = null;
                    if (message.TryGetProperty("tool_calls", out var toolCallsElement) && toolCallsElement.ValueKind == JsonValueKind.Array)
                    {
                        toolCalls = JsonSerializer.Deserialize<List<GlmToolCall>>(toolCallsElement.GetRawText());
                    }

                    string text = "";
                    if (message.TryGetProperty("content", out var contentElement) && contentElement.ValueKind != JsonValueKind.Null)
                    {
                        text = contentElement.GetString() ?? "";
                    }

                    return (text, toolCalls);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[解析 JSON 失敗]: {ex.Message}");
            }

            return ("（本座暫時無法回應…）", null);
        }
    }

    public class GlmMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("content")]
        public object Content { get; set; } = "";
    }

    public class GlmTool
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "function";

        [JsonPropertyName("function")]
        public GlmFunction Function { get; set; } = new GlmFunction();
    }

    public class GlmFunction
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("parameters")]
        public object Parameters { get; set; } = new { };
    }

    public class GlmToolCall
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "function";

        [JsonPropertyName("function")]
        public GlmFunctionCall Function { get; set; } = new GlmFunctionCall();
    }

    public class GlmFunctionCall
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("arguments")]
        public string Arguments { get; set; } = "";
    }
}
