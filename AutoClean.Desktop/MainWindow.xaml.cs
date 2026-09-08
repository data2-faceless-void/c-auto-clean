using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using AutoClean.Desktop.Models;
using AutoClean.Desktop.Services;

namespace AutoClean.Desktop;

public partial class MainWindow : Window
{
    private readonly CleanerService _cleanerService = new();
    private readonly ObservableCollection<CategoryScanResult> _categories = [];
    private readonly ObservableCollection<CategoryScanResult> _reportCategories = [];
    private readonly ObservableCollection<LargeFileItem> _largeFiles = [];
    private CancellationTokenSource? _scanCts;
    private string? _lastExportedReportPath;

    private readonly ObservableCollection<DirectorySizeItem> _diskItems = [];
    private readonly ObservableCollection<ApplicationSpaceItem> _applicationSpaceItems = [];
    private readonly Stack<string> _pathHistory = new();
    private string _currentDiskPath = @"C:\";
    private CancellationTokenSource? _diskScanCts;
    private bool _isApplicationSpaceView;

    public MainWindow()
    {
        InitializeComponent();
        CategoryItemsControl.ItemsSource = _categories;
        ReportCategoryItemsControl.ItemsSource = _reportCategories;
        ReportLargeFileItemsControl.ItemsSource = _largeFiles;
        LargeFileListView.ItemsSource = _largeFiles;
        DiskSpaceListView.ItemsSource = _diskItems;
        ApplicationSpaceListView.ItemsSource = _applicationSpaceItems;
        UpdateLargeFileButtons();
        UpdateReportFolderButton();
        UpdateDriveUsageSummary();
        SetDiskSpaceView(showApplications: false);
        SetReportView(showTextReport: false);
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ShowPage("home");
        await ScanAsync();
    }

    private async void ScanButton_OnClick(object sender, RoutedEventArgs e)
    {
        await ScanAsync();
    }

    private async void CleanButton_OnClick(object sender, RoutedEventArgs e)
    {
        var selected = _categories.Where(item => item.IsSelected && item.SizeBytes > 0).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("当前没有可清理且已勾选的项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var summary = string.Join("、", selected.Select(item => item.Category.Name));
        var selectedBytes = selected.Sum(item => item.SizeBytes);
        var confirm = MessageBox.Show(
            $"将清理以下项目：\n{summary}\n\n预计释放空间：{CleanerService.FormatSize(selectedBytes)}\n\n是否继续？",
            "确认清理",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.OK)
        {
            return;
        }

        SetBusyState(true);
        StatusTextBlock.Text = "正在清理已选项目...";

        try
        {
            var skippedCategories = await _cleanerService.CleanupAsync(selected, CancellationToken.None);
            await ScanAsync();
            var skippedMessage = skippedCategories.Count == 0
                ? string.Empty
                : $"\n\n以下项目因相关办公软件仍在运行而跳过：\n{string.Join("、", skippedCategories)}";
            MessageBox.Show($"清理完成。建议关闭浏览器等占用缓存的程序后再扫描一次，以获得更完整的结果。{skippedMessage}", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void ExportButton_OnClick(object sender, RoutedEventArgs e)
    {
        var path = _cleanerService.ExportReport(ReportPreviewTextBox.Text);
        if (path is null)
        {
            MessageBox.Show("报告导出失败，当前没有可写入的位置。", "导出失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _lastExportedReportPath = path;
        UpdateReportFolderButton();
        MessageBox.Show($"报告已导出到：\n{path}", "导出完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenReportFolderButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastExportedReportPath))
        {
            MessageBox.Show("当前还没有已导出的报告。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var directory = Path.GetDirectoryName(_lastExportedReportPath);
        if (string.IsNullOrWhiteSpace(directory) || !_cleanerService.OpenDirectory(directory))
        {
            MessageBox.Show("无法打开报告目录，目录可能已不存在。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void NavHomeButton_OnClick(object sender, RoutedEventArgs e) => ShowPage("home");

    private void NavLargeFilesButton_OnClick(object sender, RoutedEventArgs e) => ShowPage("large");

    private void NavReportButton_OnClick(object sender, RoutedEventArgs e) => ShowPage("report");

    private void NavDiskSpaceButton_OnClick(object sender, RoutedEventArgs e) => ShowPage("disk");

    private async void DiskStartScanButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_isApplicationSpaceView)
        {
            await ScanApplicationSpaceAsync();
            return;
        }

        _currentDiskPath = @"C:\";
        _pathHistory.Clear();
        await ScanDiskSpaceAsync(_currentDiskPath);
    }

    private void CategorySelectionChanged(object sender, RoutedEventArgs e)
    {
        UpdateSummary();
        RefreshReport();
    }

    private void ShowCategoryDetail_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: CategoryScanResult result })
        {
            return;
        }

        if (result.Files.Count == 0)
        {
            MessageBox.Show("该类别下没有可显示的文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var window = new FileDetailWindow(result.Category.Name, result.Files)
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void LargeFileListView_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateLargeFileButtons();
        UpdateFileDetailPanel();
    }

    private void OpenFileLocationButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (LargeFileListView.SelectedItem is not LargeFileItem file)
        {
            MessageBox.Show("请先选择一个文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!_cleanerService.OpenFileLocation(file.FullPath))
        {
            MessageBox.Show("无法打开文件位置，文件可能已不存在或没有权限。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowFileDetailButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (LargeFileListView.SelectedItem is not LargeFileItem)
        {
            MessageBox.Show("请先选择一个文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SetFileDetailPanelVisibility(FileDetailPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible);
    }

    private void UpdateFileDetailPanel()
    {
        if (LargeFileListView.SelectedItem is not LargeFileItem file)
        {
            SetFileDetailPanelVisibility(Visibility.Collapsed);
            return;
        }

        SetFileDetailPanelVisibility(Visibility.Visible);
        DetailFileName.Text = file.Name;
        DetailFileSize.Text = file.Size;
        DetailFileType.Text = string.IsNullOrEmpty(file.Extension) ? "未知" : file.Extension.ToUpperInvariant();
        DetailCreationTime.Text = file.CreationTime.ToString("yyyy-MM-dd HH:mm:ss");
        DetailLastWriteTime.Text = file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
        DetailLastAccessTime.Text = file.LastAccessTime.ToString("yyyy-MM-dd HH:mm:ss");
        DetailIsReadOnly.Text = file.IsReadOnly ? "是" : "否";
        DetailDirectoryPath.Text = file.DirectoryPath;
    }

    private void SetFileDetailPanelVisibility(Visibility visibility)
    {
        FileDetailPanel.Visibility = visibility;
        FileDetailColumn.Width = visibility == Visibility.Visible
            ? new GridLength(330)
            : new GridLength(0);
    }

    private void DeleteLargeFileButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (LargeFileListView.SelectedItem is not LargeFileItem file)
        {
            MessageBox.Show("请先选择一个文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"即将删除文件：\n{file.FullPath}\n\n是否继续？",
            "确认删除",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.OK)
        {
            return;
        }

        if (!_cleanerService.DeleteLargeFile(file.FullPath))
        {
            MessageBox.Show("删除失败，文件可能正被占用或没有权限。", "删除失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _largeFiles.Remove(file);
        LargeFileStatusTextBlock.Text = _largeFiles.Count == 0
            ? "当前列表中的大文件已处理完成。"
            : $"已列出用户目录中最大的 {_largeFiles.Count} 个文件，可据此手动删除或转移。";
        UpdateLargeFileButtons();
        RefreshReport();
        MessageBox.Show("文件已删除。建议重新扫描以更新完整排序。", "删除完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async Task ScanAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();

        SetBusyState(true);
        StatusTextBlock.Text = "正在扫描常见垃圾文件位置，请稍等...";
        LargeFileStatusTextBlock.Text = "正在分析大文件，这一步会比普通缓存扫描稍慢...";

        try
        {
            var categoryResults = await _cleanerService.ScanCategoriesAsync(_scanCts.Token);
            var existingSelection = _categories.ToDictionary(item => item.Category.Id, item => item.IsSelected);
            _categories.Clear();

            foreach (var result in categoryResults)
            {
                if (existingSelection.TryGetValue(result.Category.Id, out var selected))
                {
                    result.IsSelected = selected;
                }

                _categories.Add(result);
            }

            var largeFiles = await _cleanerService.ScanLargeFilesAsync(15, _scanCts.Token);
            _largeFiles.Clear();
            foreach (var file in largeFiles)
            {
                _largeFiles.Add(file);
            }

            LargeFileStatusTextBlock.Text = _largeFiles.Count == 0
                ? "未发现可展示的大文件，或者相关目录无法访问。"
                : $"已列出用户目录中最大的 {_largeFiles.Count} 个文件，可据此手动删除或转移。";

            UpdateLargeFileButtons();
            UpdateSummary();
            RefreshReport();
            StatusTextBlock.Text = "扫描完成。勾选你要清理的项目后，点击一键清理。";
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void UpdateSummary()
    {
        var totalAvailable = _categories.Sum(item => item.SizeBytes);
        var totalSelected = _categories.Where(item => item.IsSelected).Sum(item => item.SizeBytes);
        TotalSpaceTextBlock.Text = $"可释放 {CleanerService.FormatSize(totalAvailable)}，已选 {CleanerService.FormatSize(totalSelected)}";

        var ratio = totalAvailable > 0 ? (double)totalSelected / totalAvailable : 0;
        SelectionBar.Width = 540 * ratio;
    }

    private void RefreshReport()
    {
        var report = _cleanerService.BuildReport(_categories, _largeFiles);
        ReportPreviewTextBox.Text = report;

        _reportCategories.Clear();
        foreach (var item in _categories.OrderByDescending(static item => item.SizeBytes))
        {
            _reportCategories.Add(item);
        }

        var totalAvailable = _categories.Sum(static item => item.SizeBytes);
        var selectedItems = _categories.Where(static item => item.IsSelected).ToList();
        var selectedBytes = selectedItems.Sum(static item => item.SizeBytes);
        var cleanupFileCount = _categories.Sum(static item => item.FileCount);
        var largestCategory = _categories.MaxBy(static item => item.SizeBytes);
        var largestFile = _largeFiles.MaxBy(static item => item.Bytes);

        ReportTotalCleanupTextBlock.Text = CleanerService.FormatSize(totalAvailable);
        ReportSelectedCleanupTextBlock.Text = CleanerService.FormatSize(selectedBytes);
        ReportCleanupFileCountTextBlock.Text = cleanupFileCount.ToString("N0");
        ReportLargeFileCountTextBlock.Text = _largeFiles.Count.ToString("N0");
        ReportSelectedCategoryCountTextBlock.Text = $"已选 {selectedItems.Count} 项";
        ReportStatusTextBlock.Text = totalAvailable == 0
            ? "扫描完成，当前没有发现明显的可清理文件。"
            : $"扫描完成：发现 {CleanerService.FormatSize(totalAvailable)} 可清理空间，其中已选择 {CleanerService.FormatSize(selectedBytes)}。";

        ReportInsightTextBlock.Text = largestCategory is { SizeBytes: > 0 }
            ? $"主要清理来源：{largestCategory.Category.Name} {largestCategory.FormattedSize}"
            : largestFile is not null
                ? $"当前最大文件：{largestFile.Name} {largestFile.Size}"
                : "扫描结果正常，暂无重点关注项目";
    }

    private void ReportDashboardTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        SetReportView(showTextReport: false);
    }

    private void ReportTextTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        SetReportView(showTextReport: true);
    }

    private void SetReportView(bool showTextReport)
    {
        ReportDashboardView.Visibility = showTextReport ? Visibility.Collapsed : Visibility.Visible;
        ReportTextView.Visibility = showTextReport ? Visibility.Visible : Visibility.Collapsed;
        ReportDashboardTabButton.Background = CreateBrush(showTextReport ? "#00000000" : "#173A52");
        ReportDashboardTabButton.Foreground = CreateBrush(showTextReport ? "#64748B" : "#FFFFFF");
        ReportTextTabButton.Background = CreateBrush(showTextReport ? "#173A52" : "#00000000");
        ReportTextTabButton.Foreground = CreateBrush(showTextReport ? "#FFFFFF" : "#64748B");
    }

    private void ShowPage(string page)
    {
        HomePage.Visibility = page == "home" ? Visibility.Visible : Visibility.Collapsed;
        LargeFilesPage.Visibility = page == "large" ? Visibility.Visible : Visibility.Collapsed;
        ReportPage.Visibility = page == "report" ? Visibility.Visible : Visibility.Collapsed;
        DiskSpacePage.Visibility = page == "disk" ? Visibility.Visible : Visibility.Collapsed;

        var isCleanupPage = page == "home";
        TotalSpaceTextBlock.Visibility = isCleanupPage ? Visibility.Visible : Visibility.Collapsed;
        StatusTextBlock.Visibility = isCleanupPage ? Visibility.Visible : Visibility.Collapsed;
        SelectionBarParent.Visibility = isCleanupPage ? Visibility.Visible : Visibility.Collapsed;
        ScanButton.Visibility = isCleanupPage ? Visibility.Visible : Visibility.Collapsed;
        CleanButton.Visibility = isCleanupPage ? Visibility.Visible : Visibility.Collapsed;

        PageTitleTextBlock.Text = page switch
        {
            "large" => "大文件分析",
            "report" => "扫描报告",
            "disk" => "空间分析",
            _ => "清理扫描"
        };

        UpdateNavButtonStyles(page);

        if (page == "disk")
        {
            UpdateDriveUsageSummary();
        }
    }

    private void UpdateNavButtonStyles(string activePage)
    {
        var selectedBg = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#183852"));
        var normalBg = System.Windows.Media.Brushes.Transparent;
        var selectedFg = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#55E3D1"));
        var normalFg = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#9EB2CA"));

        NavHomeBorder.Background = activePage == "home" ? selectedBg : normalBg;
        NavHomeButton.Foreground = activePage == "home" ? selectedFg : normalFg;
        NavHomeButton.FontWeight = activePage == "home" ? FontWeights.SemiBold : FontWeights.Normal;

        NavLargeFilesBorder.Background = activePage == "large" ? selectedBg : normalBg;
        NavLargeFilesButton.Foreground = activePage == "large" ? selectedFg : normalFg;
        NavLargeFilesButton.FontWeight = activePage == "large" ? FontWeights.SemiBold : FontWeights.Normal;

        NavReportBorder.Background = activePage == "report" ? selectedBg : normalBg;
        NavReportButton.Foreground = activePage == "report" ? selectedFg : normalFg;
        NavReportButton.FontWeight = activePage == "report" ? FontWeights.SemiBold : FontWeights.Normal;

        NavDiskSpaceBorder.Background = activePage == "disk" ? selectedBg : normalBg;
        NavDiskSpaceButton.Foreground = activePage == "disk" ? selectedFg : normalFg;
        NavDiskSpaceButton.FontWeight = activePage == "disk" ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void UpdateLargeFileButtons()
    {
        var hasSelection = LargeFileListView.SelectedItem is LargeFileItem;
        OpenFileLocationButton.IsEnabled = hasSelection;
        DeleteLargeFileButton.IsEnabled = hasSelection;
    }

    private void UpdateReportFolderButton()
    {
        OpenReportFolderButton.IsEnabled =
            !string.IsNullOrWhiteSpace(_lastExportedReportPath) &&
            File.Exists(_lastExportedReportPath);
    }

    private void SetBusyState(bool isBusy)
    {
        ScanButton.IsEnabled = !isBusy;
        CleanButton.IsEnabled = !isBusy;
        ExportButton.IsEnabled = !isBusy;
        if (!isBusy)
        {
            UpdateReportFolderButton();
        }

        if (isBusy)
        {
            OpenFileLocationButton.IsEnabled = false;
            DeleteLargeFileButton.IsEnabled = false;
            OpenReportFolderButton.IsEnabled = false;
            return;
        }

        UpdateLargeFileButtons();
    }

    private async Task ScanDiskSpaceAsync(string path)
    {
        _diskScanCts?.Cancel();
        _diskScanCts = new CancellationTokenSource();
        var cancellationToken = _diskScanCts.Token;
        DiskLogTextBox.Text = $"开始扫描 {path} ...\n";
        DiskBackButton.IsEnabled = _pathHistory.Count > 0;
        DiskOpenFolderButton.IsEnabled = false;
        DiskStartScanButton.IsEnabled = false;

        try
        {
            var progress = new Progress<string>(msg =>
            {
                DiskLogTextBox.AppendText(msg + "\n");
                DiskLogTextBox.ScrollToEnd();
            });

            var items = await _cleanerService.ScanDirectoryAsync(path, progress, cancellationToken);
            _diskItems.Clear();
            foreach (var item in items)
            {
                _diskItems.Add(item);
            }

            _currentDiskPath = path;
            UpdateBreadcrumb();
            DiskBackButton.IsEnabled = _pathHistory.Count > 0;
            var directoryCount = _diskItems.Count(static item => !item.IsFileAggregate);
            DiskLogTextBox.AppendText($"扫描完成，共 {directoryCount} 个子目录。\n");
            DiskLogTextBox.ScrollToEnd();
            DiskAnalysisSummaryTextBlock.Text = $"已统计 {directoryCount} 个目录及当前层文件，按占用空间降序排列";
            DiskStartScanButton.Content = "重新分析";
            UpdateDriveUsageSummary();
        }
        catch (OperationCanceledException)
        {
            DiskLogTextBox.AppendText("扫描已取消。\n");
        }
        catch
        {
            DiskLogTextBox.AppendText("扫描失败，可能没有访问权限。\n");
            DiskLogTextBox.ScrollToEnd();
        }
        finally
        {
            DiskStartScanButton.IsEnabled = true;
        }
    }

    private async Task ScanApplicationSpaceAsync()
    {
        _diskScanCts?.Cancel();
        _diskScanCts = new CancellationTokenSource();
        var cancellationToken = _diskScanCts.Token;
        DiskLogTextBox.Text = "开始分析应用安装目录和应用数据，请稍等...\n";
        DiskStartScanButton.IsEnabled = false;
        DiskOpenFolderButton.IsEnabled = false;
        ApplicationEmptyState.Visibility = Visibility.Collapsed;

        try
        {
            var progress = new Progress<string>(message =>
            {
                DiskLogTextBox.Text = message;
                DiskLogTextBox.ScrollToEnd();
            });

            var items = await _cleanerService.ScanApplicationSpaceAsync(progress, cancellationToken);
            _applicationSpaceItems.Clear();
            foreach (var item in items)
            {
                _applicationSpaceItems.Add(item);
            }

            var analyzedBytes = _applicationSpaceItems.Sum(static item => item.Bytes);
            DiskLogTextBox.Text = $"分析完成，共识别 {_applicationSpaceItems.Count} 个应用或数据目录。";
            DiskAnalysisSummaryTextBlock.Text = _applicationSpaceItems.Count == 0
                ? "未发现可统计的应用目录，部分系统位置可能没有访问权限"
                : $"已定位 {_applicationSpaceItems.Count} 项，扫描范围合计 {CleanerService.FormatSize(analyzedBytes)}";
            ApplicationEmptyState.Visibility = _applicationSpaceItems.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            DiskStartScanButton.Content = "重新分析";
            UpdateDriveUsageSummary();
        }
        catch (OperationCanceledException)
        {
            DiskLogTextBox.Text = "应用占用分析已取消。";
        }
        catch
        {
            DiskLogTextBox.Text = "应用占用分析失败，部分目录可能没有访问权限。";
            ApplicationEmptyState.Visibility = Visibility.Visible;
        }
        finally
        {
            DiskStartScanButton.IsEnabled = true;
            UpdateDiskOpenFolderButton();
        }
    }

    private void DiskDirectoryTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        _diskScanCts?.Cancel();
        SetDiskSpaceView(showApplications: false);
    }

    private void DiskApplicationTabButton_OnClick(object sender, RoutedEventArgs e)
    {
        _diskScanCts?.Cancel();
        SetDiskSpaceView(showApplications: true);
    }

    private void SetDiskSpaceView(bool showApplications)
    {
        _isApplicationSpaceView = showApplications;
        DirectorySpaceView.Visibility = showApplications ? Visibility.Collapsed : Visibility.Visible;
        ApplicationSpaceView.Visibility = showApplications ? Visibility.Visible : Visibility.Collapsed;
        DirectoryBreadcrumbBorder.Visibility = showApplications ? Visibility.Collapsed : Visibility.Visible;
        DiskBackButton.Visibility = showApplications ? Visibility.Collapsed : Visibility.Visible;
        DiskDirectoryTabButton.Background = CreateBrush(showApplications ? "#00000000" : "#173A52");
        DiskDirectoryTabButton.Foreground = CreateBrush(showApplications ? "#64748B" : "#FFFFFF");
        DiskApplicationTabButton.Background = CreateBrush(showApplications ? "#173A52" : "#00000000");
        DiskApplicationTabButton.Foreground = CreateBrush(showApplications ? "#FFFFFF" : "#64748B");
        DiskStartScanButton.Content = showApplications
            ? (_applicationSpaceItems.Count == 0 ? "分析应用占用" : "重新分析")
            : (_diskItems.Count == 0 ? "开始分析" : "重新分析");
        DiskAnalysisSummaryTextBlock.Text = showApplications
            ? (_applicationSpaceItems.Count == 0
                ? "覆盖桌面应用、Store 应用、游戏和用户应用数据"
                : $"已定位 {_applicationSpaceItems.Count} 个应用或数据目录")
            : (_diskItems.Count == 0
                ? "逐级查看每个目录的实际文件大小"
                : $"当前目录包含 {_diskItems.Count(static item => !item.IsFileAggregate)} 个子目录");
        DiskHelpTextBlock.Text = showApplications
            ? "应用占用按安装目录和数据目录归类；可点“AI 分析”判断可删内容。双击打开位置，请勿直接删除未知目录。"
            : "双击进入子目录；每行可点“AI 分析”判断可删文件。统计值可能因权限/硬链接与系统已用空间略有差异。";
        ApplicationEmptyState.Visibility = showApplications && _applicationSpaceItems.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateDiskOpenFolderButton();
    }

    private void UpdateDriveUsageSummary()
    {
        try
        {
            var drive = new DriveInfo(@"C:\");
            if (!drive.IsReady)
            {
                return;
            }

            var usedBytes = drive.TotalSize - drive.AvailableFreeSpace;
            var usedRatio = drive.TotalSize > 0 ? (double)usedBytes / drive.TotalSize : 0;
            DiskTotalTextBlock.Text = CleanerService.FormatSize(drive.TotalSize);
            DiskUsedTextBlock.Text = CleanerService.FormatSize(usedBytes);
            DiskFreeTextBlock.Text = CleanerService.FormatSize(drive.AvailableFreeSpace);
            DiskUsagePercentTextBlock.Text = $"{usedRatio:P0}";
            DiskUsageBar.Width = 250 * usedRatio;
            DiskUsageBar.Background = CreateBrush(usedRatio switch
            {
                >= 0.9 => "#E5484D",
                >= 0.75 => "#F59E0B",
                _ => "#16C7AF"
            });
        }
        catch
        {
        }
    }

    private static System.Windows.Media.Brush CreateBrush(string color)
    {
        return new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));
    }

    private async void DiskSpaceListView_OnMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DiskSpaceListView.SelectedItem is not DirectorySizeItem item)
        {
            return;
        }

        if (item.IsFileAggregate)
        {
            OpenDiskAnalysisPath(item.FullPath);
            return;
        }

        _pathHistory.Push(_currentDiskPath);
        await ScanDiskSpaceAsync(item.FullPath);
    }

    private async void DiskBackButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (_pathHistory.Count == 0)
        {
            return;
        }

        var parentPath = _pathHistory.Pop();
        await ScanDiskSpaceAsync(parentPath);
    }

    private void UpdateBreadcrumb()
    {
        BreadcrumbPanel.Children.Clear();

        var segments = _currentDiskPath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        var accumulated = "";

        for (var i = 0; i < segments.Length; i++)
        {
            if (i == 0)
            {
                accumulated = segments[i] + Path.DirectorySeparatorChar;
            }
            else
            {
                accumulated = Path.Combine(accumulated, segments[i]);
            }

            if (i > 0)
            {
                var separator = new System.Windows.Controls.TextBlock
                {
                    Text = " > ",
                    FontSize = 15,
                    Foreground = System.Windows.Media.Brushes.Gray,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 4, 0)
                };
                BreadcrumbPanel.Children.Add(separator);
            }

            var pathCopy = accumulated;
            var segmentButton = new System.Windows.Controls.Button
            {
                Content = segments[i],
                FontSize = 15,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#3E7CE0")),
                Cursor = System.Windows.Input.Cursors.Hand,
                Padding = new Thickness(4, 2, 4, 2),
                Tag = pathCopy
            };
            segmentButton.Click += BreadcrumbSegment_OnClick;
            BreadcrumbPanel.Children.Add(segmentButton);
        }
    }

    private async void BreadcrumbSegment_OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string targetPath })
        {
            return;
        }

        if (string.Equals(targetPath, _currentDiskPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _pathHistory.Push(_currentDiskPath);
        await ScanDiskSpaceAsync(targetPath);
    }

    private void DiskSpaceListView_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateDiskOpenFolderButton();
    }

    private void ApplicationSpaceListView_OnSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateDiskOpenFolderButton();
    }

    private void ApplicationSpaceListView_OnMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ApplicationSpaceListView.SelectedItem is ApplicationSpaceItem item)
        {
            OpenDiskAnalysisPath(item.FullPath);
        }
    }

    private void UpdateDiskOpenFolderButton()
    {
        DiskOpenFolderButton.IsEnabled = _isApplicationSpaceView
            ? ApplicationSpaceListView.SelectedItem is ApplicationSpaceItem
            : DiskSpaceListView.SelectedItem is DirectorySizeItem;
    }

    private void DiskOpenFolderButton_OnClick(object sender, RoutedEventArgs e)
    {
        var path = _isApplicationSpaceView
            ? (ApplicationSpaceListView.SelectedItem as ApplicationSpaceItem)?.FullPath
            : (DiskSpaceListView.SelectedItem as DirectorySizeItem)?.FullPath;

        if (string.IsNullOrWhiteSpace(path))
        {
            MessageBox.Show("请先选择一个文件夹。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        OpenDiskAnalysisPath(path);
    }

    private void OpenDiskAnalysisPath(string path)
    {
        if (!_cleanerService.OpenDirectory(path))
        {
            MessageBox.Show("无法打开文件夹，可能已不存在或没有权限。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AiSettingsButton_OnClick(object sender, RoutedEventArgs e)
    {
        var window = new AiSettingsWindow
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void DirectoryAiAnalyzeButton_OnClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: DirectorySizeItem item })
        {
            return;
        }

        OpenAiAnalysisWindow(item.FullPath, item.Name);
    }

    private void ApplicationAiAnalyzeButton_OnClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: ApplicationSpaceItem item })
        {
            return;
        }

        OpenAiAnalysisWindow(item.FullPath, item.Name);
    }

    private void OpenAiAnalysisWindow(string path, string displayName)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            MessageBox.Show("无效路径，无法分析。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!AiSettingsStore.IsConfigured())
        {
            var settingsWindow = new AiSettingsWindow { Owner = this };
            if (settingsWindow.ShowDialog() != true || !AiSettingsStore.IsConfigured())
            {
                MessageBox.Show("请先完成 AI 服务配置后再分析。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }

        var window = new AiAnalysisWindow(path, displayName)
        {
            Owner = this
        };
        window.Show();
    }
}
