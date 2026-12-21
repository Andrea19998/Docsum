using Docsum.Application.Abstractions;
using Docsum.Infrastructure.Ai;
using Docsum.Infrastructure.Email;
using Docsum.Infrastructure.Persistence;
using Docsum.Infrastructure.Processing;
using Docsum.Infrastructure.Security;
using Docsum.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Docsum.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string connectionString,
        string storagePath,
        IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddHttpClient<IBreachedPasswordChecker, PwnedPasswordsChecker>(c =>
        {
            c.BaseAddress = PwnedPasswordsChecker.BaseAddress;
            c.Timeout = PwnedPasswordsChecker.Timeout;
        }).RemoveAllLoggers();
        services.AddSingleton<IEmailVerificationTokens, DataProtectionEmailTokens>();
        services.AddEmail(configuration);
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IFolderRepository, FolderRepository>();
        services.AddScoped<IChatMessageRepository, ChatMessageRepository>();
        services.AddSingleton<IFileStorage>(new LocalFileStorage(storagePath));

        services.Configure<AiOptions>(configuration.GetSection(AiOptions.SectionName));
        var ai = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
        services.AddHttpClient<IChatCompletion, OpenAiChatCompletion>(
            c => c.Timeout = TimeSpan.FromSeconds(ai.TimeoutSeconds > 0 ? ai.TimeoutSeconds : 120));

        services.AddSingleton<IDocumentTextExtractor, PdfPigTextExtractor>();
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.SectionName));
        services.AddSingleton<IOcrEngine, TesseractOcrEngine>();

        services.Configure<VisionOptions>(configuration.GetSection(VisionOptions.SectionName));
        var vision = configuration.GetSection(VisionOptions.SectionName).Get<VisionOptions>() ?? new VisionOptions();
        services.AddHttpClient<IVisionReader, VisionPageReader>(
            c => c.Timeout = TimeSpan.FromSeconds(vision.TimeoutSeconds > 0 ? vision.TimeoutSeconds : 120));
        services.AddTransient<IDocumentSummarizer, AiDocumentSummarizer>();
        services.AddHostedService<DocumentProcessingWorker>();
        services.AddHostedService<VisionUpgradeWorker>();

        return services;
    }

    private static void AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SmtpOptions.SectionName);
        services.Configure<SmtpOptions>(section);

        if (section.Get<SmtpOptions>() is not { IsConfigured: true })
        {
            services.AddSingleton<IEmailSender, LoggingEmailSender>();
            return;
        }

        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<EmailQueue>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<EmailQueue>());
        services.AddHostedService(sp => new EmailDeliveryWorker(
            sp.GetRequiredService<EmailQueue>(),
            sp.GetRequiredService<SmtpEmailSender>(),
            sp.GetRequiredService<ILogger<EmailDeliveryWorker>>()));
    }
}
