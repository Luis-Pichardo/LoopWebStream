using LoopWebStream.Models;
using System.Text.Json;

namespace LoopWebStream.Services
{
    public class YouTubeAuthService
    {
        private readonly IConfiguration _config;
        private readonly string _tokenFile = "wwwroot/data/youtube_token.json";

        public YouTubeAuthService(IConfiguration config)
        {
            _config = config;
        }

        public async Task<string?> GetValidAccessTokenAsync()
        {
            if (!File.Exists(_tokenFile))
                return null;

            var json = await File.ReadAllTextAsync(_tokenFile);
            var tokenData = JsonSerializer.Deserialize<YoutubeToken>(json);

            if (tokenData == null)
                return null;

            // si aún no expira
            if (tokenData.ObtainedAt.AddSeconds(tokenData.ExpiresIn - 60) > DateTime.UtcNow)
                return tokenData.AccessToken;

            // ⚡ si expiró, usar refresh_token
            if (string.IsNullOrEmpty(tokenData.RefreshToken))
                return null;

            using var client = new HttpClient();
            var refreshRequest = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("client_id", _config["GoogleAuth:ClientId"]),
                new KeyValuePair<string, string>("client_secret", _config["GoogleAuth:ClientSecret"]),
                new KeyValuePair<string, string>("refresh_token", tokenData.RefreshToken),
                new KeyValuePair<string, string>("grant_type", "refresh_token")
            });

            var response = await client.PostAsync(_config["GoogleAuth:TokenUri"], refreshRequest);
            var refreshJson = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception("Error refrescando token: " + refreshJson);

            var newToken = JsonSerializer.Deserialize<YoutubeToken>(refreshJson);
            if (newToken == null)
                return null;

            newToken.RefreshToken = tokenData.RefreshToken; // mantener el refresh
            newToken.ObtainedAt = DateTime.UtcNow;

            await File.WriteAllTextAsync(_tokenFile,
                JsonSerializer.Serialize(newToken, new JsonSerializerOptions { WriteIndented = true }));

            return newToken.AccessToken;
        }
    }
}
