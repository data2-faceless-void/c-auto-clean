using System.Windows;
using System.Windows.Media;
using AutoClean.Desktop.Models;
using AutoClean.Desktop.Services;

namespace AutoClean.Desktop;

public partial class AiSettingsWindow : Window
{
    private string _selectedProvider = "custom";

    public AiSettingsWindow()
    {
        InitializeComponent();
        var settings = AiSettingsStore.Load();
        ApiBaseUrlTextBox.Text = settings.ApiBaseUrl;
        ApiKeyPasswordBox.Password = settings.ApiKey;
        ModelTextBox.Text = settings.Model;
        TemperatureTextBox.Text = settings.Temperature.ToString("0.##");
        TimeoutTextBox.Text = settings.TimeoutSeconds.ToString();

        _selectedProvider = DetectProvider(settings.ApiBaseUrl);
        HighlightProvider(_selectedProvider);

        if (AiSettingsStore.IsConfigured(settings))
        {
            SetStatus(
                "配置已加载",
                $"可直接测试或修改后保存。\n路径：{AiSettingsStore.SettingsPath}",
                "#12A992",
                "#F3FBFA",
                "#CDEEE8",
                "#0F7668");
        }
        else
        {
            SetStatus(
                "待完善配置",
                "请填写 API 地址、密钥和模型，保存后即可在空间分析中使用 AI 分析。",
                "#F59E0B",
                "#FFF9F0",
                "#F5E2C4",
                "#B45309");
        }
    }

    private void ProviderOpenAiButton_OnClick(object sender, RoutedEventArgs e)
        => ApplyProvider("openai", "https://api.openai.com/v1", "gpt-4o-mini");

    private void ProviderDeepSeekButton_OnClick(object sender, RoutedEventArgs e)
        => ApplyProvider("deepseek", "https://api.deepseek.com", "deepseek-chat");

    private void ProviderQwenButton_OnClick(object sender, RoutedEventArgs e)
        => ApplyProvider("qwen", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-plus");

    private void ProviderMoonshotButton_OnClick(object sender, RoutedEventArgs e)
        => ApplyProvider("moonshot", "https://api.moonshot.cn/v1", "moonshot-v1-8k");

    private void ProviderCustomButton_OnClick(object sender, RoutedEventArgs e)
    {
        _selectedProvider = "custom";
        HighlightProvider(_selectedProvider);
        SetStatus(
            "自定义服务商",
            "请手动填写兼容 OpenAI Chat Completions 的 Base URL 与模型名。",
            "#4D8DFF",
            "#F3F8FF",
            "#D5E6FF",
            "#1D4ED8");
    }

    private void ApplyProvider(string provider, string baseUrl, string model)
    {
        _selectedProvider = provider;
        ApiBaseUrlTextBox.Text = baseUrl;
        if (string.IsNullOrWhiteSpace(ModelTextBox.Text)
            || IsKnownDefaultModel(ModelTextBox.Text))
        {
            ModelTextBox.Text = model;
        }

        HighlightProvider(provider);
        SetStatus(
            "已填充服务商模板",
            $"已写入 {provider.ToUpperInvariant()} 默认地址与模型，请补充 API Key 后测试连接。",
            "#4D8DFF",
            "#F3F8FF",
            "#D5E6FF",
            "#1D4ED8");
    }

    private static bool IsKnownDefaultModel(string model)
    {
        string[] defaults =
        [
            "gpt-4o-mini",
            "deepseek-chat",
            "qwen-plus",
            "moonshot-v1-8k"
        ];
        return defaults.Any(item => string.Equals(item, model.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string DetectProvider(string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return "custom";
        }

        if (baseUrl.Contains("openai.com", StringComparison.OrdinalIgnoreCase))
        {
            return "openai";
        }

        if (baseUrl.Contains("deepseek.com", StringComparison.OrdinalIgnoreCase))
        {
            return "deepseek";
        }

        if (baseUrl.Contains("dashscope.aliyuncs.com", StringComparison.OrdinalIgnoreCase))
        {
            return "qwen";
        }

        if (baseUrl.Contains("moonshot.cn", StringComparison.OrdinalIgnoreCase))
        {
            return "moonshot";
        }

        return "custom";
    }

    private void HighlightProvider(string provider)
    {
        SetChipSelected(ProviderOpenAiButton, provider == "openai");
        SetChipSelected(ProviderDeepSeekButton, provider == "deepseek");
        SetChipSelected(ProviderQwenButton, provider == "qwen");
        SetChipSelected(ProviderMoonshotButton, provider == "moonshot");
        SetChipSelected(ProviderCustomButton, provider == "custom");
    }

    private static void SetChipSelected(System.Windows.Controls.Button button, bool selected)
    {
        if (selected)
        {
            button.Background = CreateBrush("#13C8B0");
            button.BorderBrush = CreateBrush("#0EA38F");
            button.Foreground = Brushes.White;
            return;
        }

        button.Background = CreateBrush("#EEF5FB");
        button.BorderBrush = CreateBrush("#D7E5F2");
        button.Foreground = CreateBrush("#3E5F7F");
    }

    private void SaveButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSettings(out var settings, out var error))
        {
            SetStatus("配置无效", error, "#E5484D", "#FFF5F5", "#F8D0D3", "#B42318");
            MessageBox.Show(error, "配置无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        AiSettingsStore.Save(settings);
        DialogResult = true;
        Close();
    }

    private void CancelButton_OnClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private async void TestButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (!TryBuildSettings(out var settings, out var error))
        {
            SetStatus("配置无效", error, "#E5484D", "#FFF5F5", "#F8D0D3", "#B42318");
            MessageBox.Show(error, "配置无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TestButton.IsEnabled = false;
        SetStatus("正在测试连接...", "向服务端发送探测请求，请稍候。", "#F59E0B", "#FFF9F0", "#F5E2C4", "#B45309");

        try
        {
            var probe = new AiAnalysisService();
            await probe.TestConnectionAsync(settings, CancellationToken.None);
            SetStatus("连接成功", "对话接口可用，可以开始使用 AI 分析。", "#12A992", "#F3FBFA", "#CDEEE8", "#0F7668");
            MessageBox.Show("连接成功。", "测试结果", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            SetStatus("连接失败", ex.Message, "#E5484D", "#FFF5F5", "#F8D0D3", "#B42318");
            MessageBox.Show($"连接失败：\n{ex.Message}", "测试结果", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            TestButton.IsEnabled = true;
        }
    }

    private bool TryBuildSettings(out AiSettings settings, out string error)
    {
        settings = new AiSettings();
        error = string.Empty;

        var baseUrl = ApiBaseUrlTextBox.Text.Trim();
        var apiKey = ApiKeyPasswordBox.Password.Trim();
        var model = ModelTextBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            error = "请填写 API Base URL。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            error = "请填写 API Key。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            error = "请填写模型名称。";
            return false;
        }

        if (!double.TryParse(TemperatureTextBox.Text.Trim(), out var temperature)
            || temperature < 0
            || temperature > 2)
        {
            error = "温度请填写 0~2 之间的数字。";
            return false;
        }

        if (!int.TryParse(TimeoutTextBox.Text.Trim(), out var timeout)
            || timeout < 15
            || timeout > 300)
        {
            error = "超时秒数请填写 15~300。";
            return false;
        }

        settings = new AiSettings
        {
            ApiBaseUrl = baseUrl,
            ApiKey = apiKey,
            Model = model,
            Temperature = temperature,
            TimeoutSeconds = timeout
        };
        return true;
    }

    private void SetStatus(
        string title,
        string message,
        string dotColor,
        string background,
        string border,
        string titleColor)
    {
        StatusTitleTextBlock.Text = title;
        StatusTitleTextBlock.Foreground = CreateBrush(titleColor);
        StatusTextBlock.Text = message;
        StatusDot.Fill = CreateBrush(dotColor);
        StatusCard.Background = CreateBrush(background);
        StatusCard.BorderBrush = CreateBrush(border);
    }

    private static SolidColorBrush CreateBrush(string color)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
}
