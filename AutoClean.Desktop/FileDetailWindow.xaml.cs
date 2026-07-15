using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using AutoClean.Desktop.Models;

namespace AutoClean.Desktop;

public partial class FileDetailWindow : Window
{
    private readonly ObservableCollection<LargeFileItem> _files;

    public FileDetailWindow(string categoryName, IEnumerable<LargeFileItem> files)
    {
        InitializeComponent();
        _files = new ObservableCollection<LargeFileItem>(files);
        FileListView.ItemsSource = _files;
        TitleTextBlock.Text = $"{categoryName} - 文件详情";
        FileCountTextBlock.Text = $"共 {_files.Count} 个文件";
        Loaded += (_, _) => FileListView.Focus();
    }

    private void OpenFileLocationButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (FileListView.SelectedItem is not LargeFileItem file)
        {
            MessageBox.Show("请先选择一个文件。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            if (!File.Exists(file.FullPath))
            {
                MessageBox.Show("文件可能已不存在。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{file.FullPath}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            MessageBox.Show("无法打开文件位置，文件可能已不存在或没有权限。", "打开失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
