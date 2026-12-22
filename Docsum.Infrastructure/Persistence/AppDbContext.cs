using Docsum.Domain;
using Microsoft.EntityFrameworkCore;

namespace Docsum.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<ExternalLogin> ExternalLogins => Set<ExternalLogin>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatAttachment> ChatAttachments => Set<ChatAttachment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.Property(u => u.Email).HasMaxLength(255);
        });

        modelBuilder.Entity<ExternalLogin>(e =>
        {
            e.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(l => new { l.Provider, l.ProviderKey }).IsUnique();
            e.HasIndex(l => l.UserId);
            e.Property(l => l.Provider).HasMaxLength(32);
            e.Property(l => l.ProviderKey).HasMaxLength(255);
        });

        modelBuilder.Entity<Folder>(e =>
        {
            e.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(f => f.ParentFolder).WithMany(f => f.Children)
                .HasForeignKey(f => f.ParentFolderId)
                .OnDelete(DeleteBehavior.Restrict);

            e.Property(f => f.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(f => new { f.UserId, f.ParentFolderId });
        });

        modelBuilder.Entity<Document>(e =>
        {
            e.HasOne(d => d.User).WithMany().HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(d => d.Folder).WithMany(f => f.Documents)
                .HasForeignKey(d => d.FolderId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(d => d.UserId);
            e.HasIndex(d => d.FolderId);
            e.Property(d => d.FileName).HasMaxLength(255);
            e.Property(d => d.StoredFileName).HasMaxLength(100);
        });

        modelBuilder.Entity<ChatMessage>(e =>
        {
            e.HasOne(m => m.Document).WithMany().HasForeignKey(m => m.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(m => m.Content).IsRequired();
            e.HasIndex(m => new { m.DocumentId, m.CreatedAt });
        });

        modelBuilder.Entity<ChatAttachment>(e =>
        {
            e.HasOne(a => a.ChatMessage).WithMany(m => m.Attachments).HasForeignKey(a => a.ChatMessageId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(a => a.FileName).HasMaxLength(255);
            e.Property(a => a.StoredFileName).HasMaxLength(100);
            e.Property(a => a.MediaType).HasMaxLength(50);
        });
    }
}
