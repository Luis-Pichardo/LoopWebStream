using LoopWebStream.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);

// ── Upload size limit ────────────────────────────────────────────
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = long.MaxValue;
});

// ── Cookie authentication ────────────────────────────────────────
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath         = "/Account/Login";
        options.LogoutPath        = "/Account/Logout";
        options.AccessDeniedPath  = "/Account/Login";
        options.Cookie.Name       = "LoopWebStream.Auth";
        options.ExpireTimeSpan    = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    });

// ── MVC ──────────────────────────────────────────────────────────
builder.Services.AddControllersWithViews();

// ── Application services ─────────────────────────────────────────

// Foundational (no dependencies on other app services)
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<UserDataService>();
builder.Services.AddSingleton<MultiStreamService>();

// Auth & platform
builder.Services.AddSingleton<YouTubeAuthService>();
builder.Services.AddSingleton<YouTubeLiveService>();
builder.Services.AddSingleton<YouTubeAnalyticsService>();
builder.Services.AddSingleton<PlatformStatusService>();

// Session / state management
builder.Services.AddSingleton<SessionStoreService>();

// Legacy services (no longer used by controllers but kept for DI compatibility)
builder.Services.AddSingleton<FfmpegService>();
builder.Services.AddSingleton<StreamStateService>();
builder.Services.AddSingleton<StreamingService>();

// ── Background services ───────────────────────────────────────────
builder.Services.AddHostedService<StreamSchedulerService>();

var app = builder.Build();

// ── HTTP pipeline ────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// Authentication MUST come before Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name:    "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
