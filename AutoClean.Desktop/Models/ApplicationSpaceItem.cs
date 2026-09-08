namespace AutoClean.Desktop.Models;

public sealed class ApplicationSpaceItem
{
    public required string Name { get; init; }
    public required string Source { get; init; }
    public required string FullPath { get; init; }
    public required long Bytes { get; init; }
    public required string Size { get; init; }
    public required int FileCount { get; init; }
    public required string DriveShare { get; init; }

    public string ImpactLabel => Bytes switch
    {
        >= 10L * 1024 * 1024 * 1024 => "重点关注",
        >= 2L * 1024 * 1024 * 1024 => "占用较大",
        _ => "一般"
    };

    public string ImpactColor => Bytes switch
    {
        >= 10L * 1024 * 1024 * 1024 => "#E5484D",
        >= 2L * 1024 * 1024 * 1024 => "#F59E0B",
        _ => "#12A992"
    };
}
