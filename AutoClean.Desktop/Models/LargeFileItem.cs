namespace AutoClean.Desktop.Models;

public sealed class LargeFileItem
{
    public required string Name { get; init; }
    public required string Size { get; init; }
    public required string FullPath { get; init; }
    public long Bytes { get; init; }
    public string Extension { get; init; } = "";
    public DateTime CreationTime { get; init; }
    public DateTime LastWriteTime { get; init; }
    public DateTime LastAccessTime { get; init; }
    public string DirectoryPath { get; init; } = "";
    public bool IsReadOnly { get; init; }
}
