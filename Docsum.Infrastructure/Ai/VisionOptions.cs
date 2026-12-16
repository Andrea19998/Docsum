namespace Docsum.Infrastructure.Ai;

/// <summary>
/// The AI vision model that reads scanned pages. BaseUrl and ApiKey default to the Ai section,
/// so with Groq only the model has to be set.
/// </summary>
public class VisionOptions
{
    public const string SectionName = "Vision";

    public bool Enabled { get; set; } = true;

    /// <summary>A vision-capable model, e.g. qwen/qwen3.8-27b on Groq. Empty disables vision.</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>Empty: use Ai:BaseUrl.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Empty: use Ai:ApiKey.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Vision models downscale large images anyway; 150 dpi keeps small print legible.</summary>
    public int Dpi { get; set; } = 150;

    /// <summary>Pages after this keep their OCR text.</summary>
    public int MaxPages { get; set; } = 10;

    /// <summary>
    /// Per page. Groq's free plan allows 1,000 output tokens per minute for its vision model, so
    /// a larger value is rejected there. A page that hits this limit keeps its OCR text.
    /// </summary>
    public int MaxOutputTokens { get; set; } = 1000;

    /// <summary>How long to wait out a rate limit between pages (free plans: about a minute).</summary>
    public int MaxRateLimitWaitSeconds { get; set; } = 90;

    public int TimeoutSeconds { get; set; } = 120;

    public string PdftoppmPath { get; set; } = "pdftoppm";
}
