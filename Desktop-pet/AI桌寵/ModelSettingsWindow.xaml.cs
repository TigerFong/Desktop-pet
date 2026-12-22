using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmartDesktopPet
{
    public partial class ModelSettingsWindow : Window
    {
        public ApiConfig ResultConfig { get; private set; } = new ApiConfig();
        public string ResultApiKey { get; private set; } = "";

        private sealed class ProviderOption
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public string ApiUrl { get; set; } = "";
            public string TextModel { get; set; } = "";
            public string VisionModel { get; set; } = "";
        }

        private readonly List<ProviderOption> _options = new List<ProviderOption>
        {
            new ProviderOption
            {
                Id = ModelProviders.Zhipu,
                Name = "智谱 GLM",
                ApiUrl = "https://open.bigmodel.cn/api/paas/v4/chat/completions",
                TextModel = "glm-4.5-flash",
                VisionModel = "glm-4.6v-flash"
            },
            new ProviderOption
            {
                Id = ModelProviders.ModelScope,
                Name = "魔搭 ModelScope（.ai）",
                ApiUrl = "https://api-inference.modelscope.ai/v1/chat/completions",
                TextModel = "Qwen/Qwen3.5-35B-A3B",
                VisionModel = "Qwen/Qwen3.5-35B-A3B"
            },
            new ProviderOption
            {
                Id = ModelProviders.OpenAi,
                Name = "OpenAI",
                ApiUrl = "https://api.openai.com/v1/chat/completions",
                TextModel = "gpt-4o-mini",
                VisionModel = "gpt-4o-mini"
            },
            new ProviderOption
            {
                Id = ModelProviders.DeepSeek,
                Name = "DeepSeek",
                ApiUrl = "https://api.deepseek.com/chat/completions",
                TextModel = "deepseek-chat",
                VisionModel = ""
            },
            new ProviderOption
            {
                Id = ModelProviders.OpenRouter,
                Name = "OpenRouter",
                ApiUrl = "https://openrouter.ai/api/v1/chat/completions",
                TextModel = "openai/gpt-4o-mini",
                VisionModel = "openai/gpt-4o-mini"
            },
            new ProviderOption
            {
                Id = ModelProviders.Ollama,
                Name = "Ollama（本地）",
                ApiUrl = "http://localhost:11434/v1/chat/completions",
                TextModel = "qwen2.5:7b",
                VisionModel = "llava:7b"
            },
            new ProviderOption
            {
                Id = ModelProviders.Custom,
                Name = "自定义（OpenAI 兼容）",
                ApiUrl = "",
                TextModel = "",
                VisionModel = ""
            }
        };

        private bool _initializing = true;

        public ModelSettingsWindow(ApiConfig current)
        {
            InitializeComponent();
            ProviderCombo.ItemsSource = _options;
            ProviderCombo.DisplayMemberPath = "Name";

            ApiUrlBox.Text = current.ApiUrl;
            TextModelBox.Text = current.TextModel;
            VisionModelBox.Text = current.VisionModel;

            string provider = ModelProviders.Infer(current.Provider, current.ApiUrl);
            var option = _options.Find(o => o.Id == provider) ?? _options[_options.Count - 1];
            ProviderCombo.SelectedItem = option;

            KeyBox.Password = ApiKeyStore.Load(GlmApiService.GetKeyScope(current.ApiUrl)) ?? "";
            UpdateKeyHint(option);

            _initializing = false;
        }

        private void UpdateKeyHint(ProviderOption option)
        {
            string hint = "通过 Windows DPAPI 加密保存在当前用户下；本地模型（Ollama）可留空；留空表示不修改已保存的 Key。";
            if (option.Id == ModelProviders.ModelScope)
            {
                hint = "魔搭（modelscope.ai）请填写访问令牌（ms- 开头，登录后在「访问令牌」页面获取）；若用国内版 modelscope.cn，把 API 地址域名改成 api-inference.modelscope.cn 即可。" + hint;
            }
            KeyHintText.Text = hint;
        }

        private void ProviderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing) return;
            if (ProviderCombo.SelectedItem is not ProviderOption option) return;

            if (option.Id != ModelProviders.Custom)
            {
                ApiUrlBox.Text = option.ApiUrl;
                TextModelBox.Text = option.TextModel;
                VisionModelBox.Text = option.VisionModel;
            }

            // 切换到对应服务商时带出它之前保存过的 Key
            KeyBox.Password = ApiKeyStore.Load(GlmApiService.GetKeyScope(ApiUrlBox.Text)) ?? "";
            UpdateKeyHint(option);
            StatusText.Text = "";
        }

        private bool TryReadForm(out ApiConfig cfg, out string apiKey, bool requireKey)
        {
            cfg = new ApiConfig();
            apiKey = KeyBox.Password.Trim();

            string url = ApiUrlBox.Text.Trim();
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowWarning("API 地址格式不正确，请填写 http:// 或 https:// 开头的完整接口地址。");
                return false;
            }

            string textModel = TextModelBox.Text.Trim();
            if (string.IsNullOrEmpty(textModel))
            {
                ShowWarning("请填写文字模型名称。");
                return false;
            }

            bool isLocal = GlmApiService.IsLocalUrl(url);
            if (requireKey && string.IsNullOrEmpty(apiKey) && !isLocal)
            {
                string? existing = ApiKeyStore.Load(GlmApiService.GetKeyScope(url));
                if (string.IsNullOrEmpty(existing))
                {
                    ShowWarning("请填写 API Key（本地模型可留空）。");
                    return false;
                }
            }

            string selectedId = (ProviderCombo.SelectedItem as ProviderOption)?.Id ?? ModelProviders.Custom;
            if (selectedId != ModelProviders.Custom)
            {
                var preset = _options.Find(o => o.Id == selectedId);
                if (preset != null && !string.IsNullOrEmpty(preset.ApiUrl))
                {
                    string presetHost = new Uri(preset.ApiUrl).Host.ToLowerInvariant();
                    if (!string.Equals(uri.Host.ToLowerInvariant(), presetHost, StringComparison.OrdinalIgnoreCase))
                    {
                        // 选了预设但地址改成了别的主机，按自定义服务商处理
                        selectedId = ModelProviders.Custom;
                    }
                }
            }

            cfg.Provider = selectedId;
            cfg.ApiUrl = url;
            cfg.TextModel = textModel;
            cfg.VisionModel = VisionModelBox.Text.Trim();
            return true;
        }

        private void ShowWarning(string message)
        {
            System.Windows.MessageBox.Show(this, message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
        {
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        }

        private async void TestButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TryReadForm(out var cfg, out var apiKey, requireKey: false)) return;

            TestButton.IsEnabled = false;
            StatusText.Foreground = CreateBrush(0x7A, 0x64, 0x70);
            StatusText.Text = "正在测试连接…";

            try
            {
                var (ok, message) = await GlmApiService.TestConnectionAsync(cfg.ApiUrl, apiKey, cfg.TextModel);
                StatusText.Foreground = ok
                    ? CreateBrush(0x2E, 0x7D, 0x32)
                    : CreateBrush(0xC6, 0x28, 0x28);
                StatusText.Text = message;
            }
            catch (Exception ex)
            {
                StatusText.Foreground = CreateBrush(0xC6, 0x28, 0x28);
                StatusText.Text = $"测试失败：{ex.Message}";
            }
            finally
            {
                TestButton.IsEnabled = true;
            }
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (!TryReadForm(out var cfg, out var apiKey, requireKey: true)) return;

            ResultConfig = cfg;
            ResultApiKey = apiKey;
            DialogResult = true;
        }

        private void Header_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
