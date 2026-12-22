using Docsum.Application.Abstractions;
using Docsum.Domain;
using Microsoft.EntityFrameworkCore;

namespace Docsum.Infrastructure.Persistence;

public class ChatMessageRepository(AppDbContext db) : IChatMessageRepository
{
    public Task<List<ChatMessage>> ListAsync(int documentId, CancellationToken ct) =>
        db.ChatMessages
            .AsNoTracking()
            .Include(m => m.Attachments.OrderBy(a => a.Id))
            .Where(m => m.DocumentId == documentId)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .ToListAsync(ct);

    public async Task AddAsync(ChatMessage message, CancellationToken ct)
    {
        db.ChatMessages.Add(message);
        await db.SaveChangesAsync(ct);
    }

    public Task<ChatAttachment?> GetAttachmentAsync(int documentId, int attachmentId, CancellationToken ct) =>
        db.ChatAttachments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == attachmentId && a.ChatMessage.DocumentId == documentId, ct);

    public Task<List<string>> ListAttachmentFilesAsync(int documentId, CancellationToken ct) =>
        db.ChatAttachments
            .Where(a => a.ChatMessage.DocumentId == documentId)
            .Select(a => a.StoredFileName)
            .ToListAsync(ct);
}
