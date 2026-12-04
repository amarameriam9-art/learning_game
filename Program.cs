
using MazeMindKids.Repositories;
using MazeMindKids.Services;
using Serilog;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;

// ── Logging ────────────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/mazekids-.log", rollingInterval: RollingInterval.Day,
                  retainedFileCountLimit: 7)
    .Enrich.FromLogContext()
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

// ── Services ─────────────────────────────────────────────────────────────
builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Parent";
        options.Cookie.Name = "MazeMind.Parent";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
        options.AccessDeniedPath = "/Parent";
    });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<ParentAccountStore>();
builder.Services.AddSingleton<IContentRepository, JsonContentRepository>();
builder.Services.AddSingleton<QuestionUsageStore>();
builder.Services.AddScoped<IGameService, GameService>();
builder.Services.AddSingleton<IQuestionGenerator, QuestionGenerator>();   // génération de questions par IA (brouillons à valider)
// builder.Services.AddHostedService<QuestionPreloaderService>();  // DÉSACTIVÉ : la banque de 300 questions est fixe (Data/missions.json) // prépare les stocks IA en arrière-plan, hors lancement des parties
builder.Services.AddSingleton<ISubscriptionService, SubscriptionService>();   // Pack scolaire Premium (essai + codes)

// Rate limiting basique par IP
builder.Services.AddRateLimiter(opt =>
{
    opt.AddFixedWindowLimiter("api", o =>
    {
        o.PermitLimit = 60;
        o.Window = TimeSpan.FromMinutes(1);
        o.QueueLimit = 0;
    });

    opt.RejectionStatusCode = 429;
});

// Cache mémoire
builder.Services.AddMemoryCache();

var app = builder.Build();

// ── Pipeline HTTP ─────────────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// En-têtes de sécurité
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data:; " +
        "script-src 'self' 'unsafe-inline';";

    await next();
});

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

Log.Information("عبقرينو (Abqarino) démarré ✓");
app.Run();
