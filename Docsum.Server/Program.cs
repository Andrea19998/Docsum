using Docsum.Infrastructure;
using Docsum.Application.Auth;
using Docsum.Application.Chat;
using Docsum.Application.Documents;
using Docsum.Application.Folders;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Docsum.Server.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

var storagePath = builder.Configuration["Storage:Path"]
                  ?? Path.Combine(builder.Environment.ContentRootPath, "storage");

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

builder.Services.AddInfrastructure(
    builder.Configuration.GetConnectionString("Default")!, storagePath, builder.Configuration);

builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton(new AuthOptions(
    builder.Configuration["Auth:PublicBaseUrl"] ?? "http://localhost:5173"));
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<DocumentProcessor>();
builder.Services.AddScoped<FolderService>();
builder.Services.AddScoped<ChatAttachmentReader>();
builder.Services.AddScoped<ChatService>();

var authentication = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "auth_token";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
        options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });

authentication.AddGoogleIfConfigured(builder.Configuration, builder.Environment);

// Slows down password guessing and email spamming. Partitioned per client IP.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (ctx, ct) => new ValueTask(ctx.HttpContext.Response.WriteAsJsonAsync(
        new { error = "Too many attempts. Please wait a minute and try again." }, ct));

    options.AddPolicy(AuthRateLimits.Policy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();

app.UseRateLimiter();

app.UseAuthorization();

app.MapControllers();

app.Run();
