using Docsum.Application.Abstractions;
using Docsum.Domain;

namespace Docsum.Application.UnitTests.Fakes;

public class FakeChatMessageRepository : IChatMessageRepository
{
    public List<ChatMessage> Items { get; } = [];

    public Exception? Error { get; set; }

    private int _nextId = 1;

    public Task<ChatAttachment?> GetAttachmentAsync(int documentId, int attachmentId, CancellationToken ct) =>
        Task.FromResult(Items.Where(m => m.DocumentId == documentId)
            .SelectMany(m => m.Attachments).FirstOrDefault(a => a.Id == attachmentId));

    public Task<List<string>> ListAttachmentFilesAsync(int documentId, CancellationToken ct) =>
        Task.FromResult(Items.Where(m => m.DocumentId == documentId)
            .SelectMany(m => m.Attachments).Select(a => a.StoredFileName).ToList());

    public Task<List<ChatMessage>> ListAsync(int documentId, CancellationToken ct) =>
        Task.FromResult(Items.Where(m => m.DocumentId == documentId).ToList());

    public Task AddAsync(ChatMessage message, CancellationToken ct)
    {
        if (Error is not null) throw Error;
        message.Id = _nextId++;
        foreach (var attachment in message.Attachments) attachment.Id = _nextId++;
        Items.Add(message);
        return Task.CompletedTask;
    }
}
