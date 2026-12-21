namespace Docsum.Infrastructure.Ai;

public class AiOptions
{
    public const string SectionName = "Ai";

    public string BaseUrl { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 120;

    public string SectionLabel { get; set; } = SectionName;
}
