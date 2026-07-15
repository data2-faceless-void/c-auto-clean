namespace AutoClean.Desktop.Models;

public sealed class CleanupCategory
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Accent { get; init; }
    public required string[] Paths { get; init; }
    public bool DefaultChecked { get; init; }
}
