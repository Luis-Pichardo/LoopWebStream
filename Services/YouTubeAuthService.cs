using LoopWebStream.Models;
using System.Text.Json;

namespace LoopWebStream.Services
{
    /// <summary>
    /// Handles per-user YouTube OAuth token storage, refresh, and validation.
    /// Tokens are saved under wwwroot/data/users/{userId}/youtube_token.json
    /// </summary>
    public class YouTubeAuthService
    {
        private readonly IConfiguration _config;
        private readonly UserDataService _userData;

        private static readonly JsonSerializerOptions Opts = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        public YouTubeAuthService(IConfiguration config, UserDataService userData)
        {
            _config   = config;
            _userData = userData;
        }

        // ── Connection status ────────────────────────────────────────

        public bool IsConnected(string userId) =>
            File.Exists(_userData.GetYouTubeTokenPath(userId));

        // ── Token retrieval with auto-refresh ────────────────────────

        public async Task<string?> GetValidAccessTokenAsync(string userId)
        {
            var path = _userData.GetYouTubeTokenPath(userId);
            if (!File.Exists(path)) return null;

            YoutubeToken? token;
            try
            {
                token = JsonSerializer.Deserialize<YoutubeToken>(
                    await File.ReadAllTextAsync(path), Opts);
            }
            catch { return null; }

            if (token == null) return null;

            // Still valid (60 second early expiry buffer)
            if (token.ObtainedAt.AddSeconds(token.ExpiresIn - 60) > DateTime.UtcNow)
                return token.AccessToken;

            // Try to refresh
            if (string.IsNullOrEmpty(token.RefreshToken)) return null;

            var refreshed = await RefreshAsync(token.RefreshToken);
            if (refreshed == null) return null;

            refreshed.RefreshToken = token.RefreshToken; // preserve refresh token
            refreshed.ObtainedAt   = DateTime.UtcNow;

            await File.WriteAllTextAsync(path,
                JsonSerializer.Serialize(refreshed, Opts));

            return refreshed.AccessToken;
        }

        // ── Token save (called by AuthController after OAuth callback) ──

        public void SaveToken(string userId, YoutubeToken token)
        {
            var path = _userData.GetYouTubeTokenPath(userId);
            File.WriteAllText(path, JsonSerializer.Serialize(token, Opts));
        }

        // ── Private ──────────────────────────────────────────────────

        private async Task<YoutubeToken?> RefreshAsync(string refreshToken)
        {
            using var client = new HttpClient();
            var req = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("client_id",     _config["GoogleAuth:ClientId"]!),
                new KeyValuePair<string, string>("client_secret", _config["GoogleAuth:ClientSecret"]!),
                new KeyValuePair<string, string>("refresh_token", refreshToken),
                new KeyValuePair<string, string>("grant_type",    "refresh_token")
            });

            var resp = await client.PostAsync(_config["GoogleAuth:TokenUri"], req);
            if (!resp.IsSuccessStatusCode) return null;

            return JsonSerializer.Deserialize<YoutubeToken>(
                await resp.Content.ReadAsStringAsync(), Opts);
        }
    }
}
