using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class AuthController : Controller
    {
        private readonly IConfiguration _config;
        private readonly YouTubeAuthService _ytAuth;
        private readonly PlatformStatusService _status;

        public AuthController(IConfiguration config, YouTubeAuthService ytAuth, PlatformStatusService status)
        {
            _config  = config;
            _ytAuth  = ytAuth;
            _status  = status;
        }

        private string UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.Identity?.Name ?? "unknown";

        // ── YouTube OAuth flow ────────────────────────────────────────

        public IActionResult YouTubeLogin()
        {
            var authUrl =
                $"{_config["GoogleAuth:AuthUri"]}" +
                $"?client_id={_config["GoogleAuth:ClientId"]}" +
                $"&redirect_uri={Uri.EscapeDataString(_config["GoogleAuth:RedirectUri"]!)}" +
                $"&response_type=code" +
                $"&scope={Uri.EscapeDataString("https://www.googleapis.com/auth/youtube")}" +
                $"&access_type=offline" +
                $"&prompt=consent" +
                $"&state={Uri.EscapeDataString(UserId)}"; // carry userId through OAuth round-trip

            return Redirect(authUrl);
        }

        [AllowAnonymous] // Google redirects here — cookie may not be sent yet on some proxies
        public async Task<IActionResult> YouTubeCallback(string code, string? state = null)
        {
            // Prefer the userId from state param; fallback to current identity
            var userId = (!string.IsNullOrEmpty(state) ? state : null)
                ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.Identity?.Name
                ?? "unknown";

            using var client = new HttpClient();
            var tokenReq = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("code",          code),
                new KeyValuePair<string, string>("client_id",     _config["GoogleAuth:ClientId"]!),
                new KeyValuePair<string, string>("client_secret", _config["GoogleAuth:ClientSecret"]!),
                new KeyValuePair<string, string>("redirect_uri",  _config["GoogleAuth:RedirectUri"]!),
                new KeyValuePair<string, string>("grant_type",    "authorization_code")
            });

            var resp = await client.PostAsync(_config["GoogleAuth:TokenUri"], tokenReq);
            var json = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
                return Content("❌ Error al obtener token de YouTube: " + json);

            var token = JsonSerializer.Deserialize<YoutubeToken>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (token == null)
                return Content("❌ Token de YouTube inválido.");

            token.ObtainedAt = DateTime.UtcNow;
            _ytAuth.SaveToken(userId, token);
            _status.SetConnected("YouTube", true);

            return RedirectToAction("Index", "Home");
        }

        // ── Disconnect ────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DisconnectYouTube()
        {
            var path = HttpContext.RequestServices
                .GetRequiredService<UserDataService>()
                .GetYouTubeTokenPath(UserId);

            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);

            _status.SetConnected("YouTube", false);
            return RedirectToAction("Monitor", "Stream");
        }
    }
}
