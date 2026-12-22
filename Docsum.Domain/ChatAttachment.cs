namespace Docsum.Domain;

public class ChatAttachment
{
    public int Id { get; set; }
    public int ChatMessageId { get; set; }
    public ChatMessage ChatMessage { get; set; } = null!;

    public string FileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string MediaType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string Text { get; set; } = string.Empty;
}
