using System.IO;
using System.Windows;
using AutoClean.Desktop.Services;

namespace AutoClean.Desktop;

public partial class AiAnalysisWindow : Window
{
    private readonly string _path;
    private readonly string _displayName;
    private readonly AiAnalysisService _aiService = new();
    private readonly CleanerService _cleanerService = new();
    private CancellationTokenSource? _cts;
    private bool _isRunning;

    public AiAnalysisWindow(string path, string displayName)
    {
        InitializeComponent();
        _path = path;
        _displayName = displayName;
        TargetPathTextBlock.Text = path;
        Title = $"AI 分析 - {displayName}";
        Loaded += AiAnalysisWindow_Loaded;
        Closed += (_, _) => _cts?.Cancel();
    }

    private async void AiAnalysisWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await RunAnalysisAsync();
    }

    private async void RetryButton_OnClick(object sender, RoutedEventArgs e)
    {
        await RunAnalysisAsync();
    }

    private void CopyButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ResultTextBox.Text))
        {
            return;
        }

        Clipboard.SetText(ResultTextBox.Text);
        StatusTextBlock.Text = "分析结果已复制到剪贴板。";
    }

    private void OpenFolderButton_OnClick(object sender, RoutedEventArgs e)
    {
        var target = Directory.Exists(_path)
            ? _path
            : Path.GetDirectoryName(_path);

        if (string.IsNullOrWhiteSpace(target) || !_cleanerService.OpenDirectory(target))
        {
            MessageBox.Show("无法打开目录，可能已不存在或没有权限。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async Task RunAnalysisAsync()
    {
        if (_isRunning)
        {
            return;
        }

        var settings = AiSettingsStore.Load();
        if (!AiSettingsStore.IsConfigured(settings))
        {
            var configWindow = new AiSettingsWindow { Owner = this };
            if (configWindow.ShowDialog() != true)
            {
                StatusTextBlock.Text = "尚未配置 AI 服务。";
                ResultTextBox.Text = "请先点击主界面“AI 配置”完成 API 地址、密钥和模型设置。";
                return;
            }

            settings = AiSettingsStore.Load();
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        _isRunning = true;
        RetryButton.IsEnabled = false;
        CopyButton.IsEnabled = false;
        ResultTextBox.Text = string.Empty;
        SetStatus("正在采样目录并请求 AI 分析...", running: true);

        try
        {
            var progress = new Progress<string>(message => SetStatus(message, running: true));
            var result = await _aiService.AnalyzeDirectoryAsync(
                _path,
                _displayName,
                settings,
                progress,
                _cts.Token);

            ResultTextBox.Text = result;
            CopyButton.IsEnabled = true;
            SetStatus("分析完成。请人工复核后再执行删除。", running: false);
        }
        catch (OperationCanceledException)
        {
            SetStatus("分析已取消。", running: false);
        }
        catch (Exception ex)
        {
            ResultTextBox.Text = $"分析失败：\n{ex.Message}";
            SetStatus("分析失败。", running: false);
        }
        finally
        {
            _isRunning = false;
            RetryButton.IsEnabled = true;
        }
    }

    private void SetStatus(string message, bool running)
    {
        StatusTextBlock.Text = message;
        StatusDot.Fill = running
            ? new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F59E0B"))
            : new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#39DDC7"));
    }
}
