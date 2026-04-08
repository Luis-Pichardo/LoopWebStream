using LoopWebStream.Models;
using LoopWebStream.Services; // 👈 para PlatformStatusService
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace LoopWebStream.Controllers
{
    public class AuthController : Controller
    {
        private readonly IConfiguration _config;
        private readonly PlatformStatusService _status; // 👈 inyectamos el servicio
        private readonly string _tokenFile = "wwwroot/data/youtube_token.json";

        public AuthController(IConfiguration config, PlatformStatusService status)
        {
            _config = config;
            _status = status;
        }

        public IActionResult YouTubeLogin()
        {
            string clientId = _config["GoogleAuth:ClientId"];
            string redirectUri = _config["GoogleAuth:RedirectUri"];

            string authorizationUrl =
                $"{_config["GoogleAuth:AuthUri"]}?client_id={clientId}" +
                $"&redirect_uri={redirectUri}" +
                $"&response_type=code" +
                $"&scope=https://www.googleapis.com/auth/youtube" +
                $"&access_type=offline" +
                $"&prompt=consent";

            return Redirect(authorizationUrl);
        }

        public async Task<IActionResult> YouTubeCallback(string code)
        {
            string clientId = _config["GoogleAuth:ClientId"];
            string clientSecret = _config["GoogleAuth:ClientSecret"];
            string redirectUri = _config["GoogleAuth:RedirectUri"];

            using var client = new HttpClient();
            var tokenRequest = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("code", code),
                new KeyValuePair<string, string>("client_id", clientId),
                new KeyValuePair<string, string>("client_secret", clientSecret),
                new KeyValuePair<string, string>("redirect_uri", redirectUri),
                new KeyValuePair<string, string>("grant_type", "authorization_code")
            });

            var response = await client.PostAsync(_config["GoogleAuth:TokenUri"], tokenRequest);
            var json = await response.Content.ReadAsStringAsync();

            // ✅ validación de error
            if (!response.IsSuccessStatusCode)
            {
                return Content("❌ Error al obtener token de YouTube: " + json);
            }

            var tokenData = JsonSerializer.Deserialize<YoutubeToken>(json);
            if (tokenData != null)
            {
                tokenData.ObtainedAt = DateTime.UtcNow;

                // Crear carpeta si no existe
                var dir = Path.GetDirectoryName(_tokenFile);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                // Guardar en JSON
                System.IO.File.WriteAllText(_tokenFile,
                    JsonSerializer.Serialize(tokenData, new JsonSerializerOptions { WriteIndented = true }));

                // ✅ marcar YouTube como conectado
                _status.SetConnected("YouTube", true);
            }

            // ✅ redirigir al Home para ver el botón en verde
            return RedirectToAction("Index", "Home");
        }
    }
}
