using LoopWebStream.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);

// ⚡ Subida de archivos grandes
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = long.MaxValue;
});

// ── Autenticación por cookies ────────────────────────────────────
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath        = "/Account/Login";
        options.LogoutPath       = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";
        options.Cookie.Name      = "LoopWebStream.Auth";
        options.ExpireTimeSpan   = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    });

// ── Servicios de la aplicación ───────────────────────────────────
builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<YouTubeAuthService>();
builder.Services.AddSingleton<PlatformStatusService>();
builder.Services.AddSingleton<YouTubeLiveService>();
builder.Services.AddSingleton<StreamStateService>();
builder.Services.AddSingleton<FfmpegService>();
builder.Services.AddSingleton<YouTubeAnalyticsService>();
builder.Services.AddSingleton<StreamingService>();

var app = builder.Build();

// ── Pipeline HTTP ────────────────────────────────────────────────
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// IMPORTANTE: Authentication debe ir ANTES de Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
