using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.Diagnostics;
using System.Linq;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class VideosController : Controller
    {
        private readonly string _videoFolder = "wwwroot/videos";
        private readonly string _configFile = "videos.json";
        private readonly YouTubeAuthService _youTubeAuth;
        private readonly YouTubeLiveService _ytLive;
        private readonly FfmpegService _ffmpeg;
        private readonly PlatformStatusService _status;
        private readonly StreamStateService _streamState;

        public VideosController(YouTubeAuthService youTubeAuth, YouTubeLiveService ytLive, FfmpegService ffmpeg, PlatformStatusService status, StreamStateService streamState)
        {
            _youTubeAuth = youTubeAuth;
            _ytLive = ytLive;
            _ffmpeg = ffmpeg;
            _status = status;
            _streamState = streamState;
        }

        private VideoConfig LoadConfig()
        {
            if (!System.IO.File.Exists(_configFile))
                return new VideoConfig();

            var json = System.IO.File.ReadAllText(_configFile);
            return JsonSerializer.Deserialize<VideoConfig>(json) ?? new VideoConfig();
        }

        private void SaveConfig(VideoConfig config)
        {
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(_configFile, json);
        }

        public IActionResult Index()
        {
            var config = LoadConfig();
            return View(config);
        }

        [HttpGet]
        public IActionResult StreamSetup()
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Active))
            {
                // No active video — redirect back to list
                return RedirectToAction("Index");
            }
            return View(config);
        }

        [RequestSizeLimit(2L * 1024 * 1024 * 1024)] // 2 GB
        [HttpPost]
        public IActionResult Upload(IFormFile file)
        {
            if (file != null && file.Length > 0)
            {
                Directory.CreateDirectory(_videoFolder);

                var filePath = Path.Combine(_videoFolder, file.FileName);
                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    file.CopyTo(stream);
                }

                var config = LoadConfig();
                config.Videos.Add(new VideoItem { Name = file.FileName, Path = $"/videos/{file.FileName}" });
                SaveConfig(config);
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult SetActive(string videoName)
        {
            var config = LoadConfig();
            config.Active = videoName;
            SaveConfig(config);
            return RedirectToAction("Index");
        }

        // 👇 Aquí empieza la integración con YouTube
        [HttpGet]
        public async Task<IActionResult> ConnectYouTube()
        {
            var token = await _youTubeAuth.GetValidAccessTokenAsync();

            if (token == null)
                return RedirectToAction("YouTubeLogin", "Auth"); // 👈 Redirige a login si no hay token

            return Content("✅ Conectado a YouTube. Access Token válido.");
        }

        private (int width, int height)? ProbeVideoDimensions(string filePath, string ffprobePath)
        {
            try
            {
                if (!System.IO.File.Exists(filePath))
                    return null;

                if (!System.IO.File.Exists(ffprobePath))
                    return null;

                var psi = new ProcessStartInfo
                {
                    FileName = ffprobePath,
                    Arguments = $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x \"{filePath}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var p = Process.Start(psi);
                if (p == null)
                    return null;

                var output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);

                if (string.IsNullOrWhiteSpace(output))
                    return null;

                // expected like: 720x1280
                var parts = output.Trim().Split('x');
                if (parts.Length != 2)
                    return null;

                if (int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h))
                    return (w, h);

                return null;
            }
            catch
            {
                return null;
            }
        }

        private static int MakeEven(int v) => (v % 2 == 0) ? v : v - 1;

        [HttpPost]
        public async Task<IActionResult> StartStreaming(
            string title,
            string description,
            string tags,
            IFormFile thumbnail)
        {
            var config = LoadConfig();

            if (string.IsNullOrEmpty(config.Active))
                return Content("❌ No hay un video activo.");

            var tagsList = (tags ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => !string.IsNullOrEmpty(t))
                .ToList();

            byte[]? thumbBytes = null;
            if (thumbnail != null)
            {
                using var ms = new MemoryStream();
                thumbnail.CopyTo(ms);
                thumbBytes = ms.ToArray();
            }

            try
            {
                // crear broadcast/stream en YouTube y obtener rtmp & key
                var (rtmpUrl, streamKey, broadcastId) = await _ytLive.CreateBroadcastAsync(title, description, tagsList);

                // Subir miniatura si se envió
                if (thumbBytes != null && !string.IsNullOrEmpty(broadcastId))
                {
                    await _ytLive.UploadThumbnailAsync(broadcastId, thumbBytes);
                }

                var videoPath = Path.Combine("wwwroot/videos", config.Active);
                var ffmpegPath = Path.Combine(Directory.GetCurrentDirectory(), "ffmpeg", "ffmpeg.exe");
                var ffprobePath = Path.Combine(Directory.GetCurrentDirectory(), "ffmpeg", "ffprobe.exe");

                // Intentar obtener dimensiones del video para escalar y rellenar
                var dims = ProbeVideoDimensions(videoPath, ffprobePath);

                // Elegir resolución objetivo según orientación del video
                int targetW, targetH;
                if (dims != null && dims.Value.height > dims.Value.width)
                {
                    // vertical (portrait) -> 9:16 for mobile (short-like)
                    targetW = 1080; targetH = 1920;
                }
                else
                {
                    // horizontal (landscape) -> 16:9
                    targetW = 1920; targetH = 1080;
                }
                int scaledW = targetW, scaledH = targetH;
                int padX = 0, padY = 0;

                if (dims != null)
                {
                    var (w, h) = dims.Value;

                    // calcular factor de escala que encaje en target
                    var scaleFactor = Math.Min((double)targetW / w, (double)targetH / h);
                    scaledW = MakeEven((int)Math.Round(w * scaleFactor));
                    scaledH = MakeEven((int)Math.Round(h * scaleFactor));

                    // asegurar al menos 2
                    if (scaledW <= 0) scaledW = 2;
                    if (scaledH <= 0) scaledH = 2;

                    padX = (targetW - scaledW) / 2;
                    padY = (targetH - scaledH) / 2;
                }
                else
                {
                    // si no se pudo probear, usar un filtro genérico que escala manteniendo aspect
                    // fallback: usar landscape por defecto
                    scaledW = 1280; // fallback
                    scaledH = 720;
                    padX = (targetW - scaledW) / 2;
                    padY = (targetH - scaledH) / 2;
                }

                // construir filtro de video: scale -> pad -> setsar
                var vfFilter = $"-vf \"scale={scaledW}:{scaledH},pad={targetW}:{targetH}:{padX}:{padY},setsar=1\"";

                var args = $"-re -stream_loop -1 -i \"{videoPath}\" {vfFilter} " +
                           "-c:v libx264 -preset veryfast -b:v 3000k -pix_fmt yuv420p " +
                           "-c:a aac -ar 44100 -b:a 128k " +
                           $"-f flv \"{rtmpUrl}/{streamKey}\"";

                // Start ffmpeg via service so Stop can control it from other controllers
                _ffmpeg.Start(ffmpegPath, args);

                // Mark platform streaming and save current stream state
                _status.SetStreaming("YouTube", true);

                var current = new CurrentStream
                {
                    IsStreaming = true,
                    Platform = "YouTube",
                    Title = title,
                    Description = description,
                    Tags = tagsList,
                    VideoPath = $"/videos/{config.Active}",
                    BroadcastId = broadcastId,
                    StartTime = DateTime.UtcNow,
                    RtmpUrl = $"{rtmpUrl}/{streamKey}"
                };
                _streamState.Save(current);
            }
            catch (Exception ex)
            {
                // log and show message
                return Content("Error iniciando streaming: " + ex.Message);
            }

            return RedirectToAction("Index", "Home"); // ir al panel monitoreo
        }

    }
}
