namespace AutoClean.Desktop.Models;

public sealed class AiSettings
{
    public string ApiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o-mini";
    public double Temperature { get; set; } = 0.2;
    public int TimeoutSeconds { get; set; } = 90;
}
