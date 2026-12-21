namespace Docsum.Infrastructure.Ai;

public class VisionOptions
{
    public const string SectionName = "Vision";

    public bool Enabled { get; set; } = true;

    public string Model { get; set; } = string.Empty;

    public string BaseUrl { get; set; } = string.Empty;

    public string ApiKey { get; set; } = string.Empty;

    public int Dpi { get; set; } = 150;

    public int MaxPages { get; set; } = 10;

    public int MaxOutputTokens { get; set; } = 1000;

    public int MaxRateLimitWaitSeconds { get; set; } = 90;

    public int TimeoutSeconds { get; set; } = 120;

    public string PdftoppmPath { get; set; } = "pdftoppm";
}
