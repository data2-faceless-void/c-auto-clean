namespace AutoClean.Desktop.Models;

public sealed class CategoryScanResult : ObservableObject
{
    public required CleanupCategory Category { get; init; }

    private long _sizeBytes;
    public long SizeBytes
    {
        get => _sizeBytes;
        set => SetProperty(ref _sizeBytes, value);
    }

    private int _fileCount;
    public int FileCount
    {
        get => _fileCount;
        set => SetProperty(ref _fileCount, value);
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    private string _formattedSize = "待扫描";
    public string FormattedSize
    {
        get => _formattedSize;
        set => SetProperty(ref _formattedSize, value);
    }

    private List<LargeFileItem> _files = [];
    public List<LargeFileItem> Files
    {
        get => _files;
        set => SetProperty(ref _files, value);
    }
}
