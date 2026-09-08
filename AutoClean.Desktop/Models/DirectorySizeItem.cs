namespace AutoClean.Desktop.Models;

public sealed class DirectorySizeItem
{
    public required string Name { get; init; }
    public required string FullPath { get; init; }
    public required long Bytes { get; init; }
    public required string Size { get; init; }
    public required int SubDirCount { get; init; }
    public required int FileCount { get; init; }
    public bool IsFileAggregate { get; init; }
}
