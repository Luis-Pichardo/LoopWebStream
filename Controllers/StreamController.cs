using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using System.Text.Json;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class StreamController : Controller
    {
        private readonly PlatformStatusService _status;
        private readonly YouTubeAuthService _youTubeAuth;
        private readonly FfmpegService _ffmpeg;
        private readonly StreamStateService _streamState;
        private readonly YouTubeLiveService _ytLive;
        private readonly YouTubeAnalyticsService _analytics;
        private readonly StreamingService _streaming;
        private readonly string _videoFolder = "wwwroot/videos";
        private readonly string _configFile = "videos.json";

        public StreamController(PlatformStatusService status, YouTubeAuthService youTubeAuth, FfmpegService ffmpeg, StreamStateService streamState, YouTubeLiveService ytLive, YouTubeAnalyticsService analytics, StreamingService streaming)
        {
            _status = status;
            _youTubeAuth = youTubeAuth;
            _ffmpeg = ffmpeg;
            _streamState = streamState;
            _ytLive = ytLive;
            _analytics = analytics;
            _streaming = streaming;
        }

        private VideoConfig LoadConfig()
        {
            if (!System.IO.File.Exists(_configFile))
                return new VideoConfig();

            var json = System.IO.File.ReadAllText(_configFile);
            return JsonSerializer.Deserialize<VideoConfig>(json) ?? new VideoConfig();
        }

        public IActionResult Index()
        {
            var platforms = _status.GetAll();
            var config = LoadConfig();
            ViewBag.ActiveVideo = config.Active;
            return View(platforms);
        }

        [HttpPost]
        public async Task<IActionResult> Start(string name)
        {
            var config = LoadConfig();
            if (string.IsNullOrEmpty(config.Active))
                return Content("❌ No hay un video activo.");

            if (name == "YouTube")
            {
                var token = await _youTubeAuth.GetValidAccessTokenAsync();
                if (token == null)
                    return RedirectToAction("YouTubeLogin", "Auth");

                var videoRelative = Path.Combine(_videoFolder, config.Active);
                try
                {
                    await _streaming.StartYouTubeAsync(videoRelative, Path.GetFileNameWithoutExtension(config.Active), string.Empty, null, null);
                }
                catch (Exception ex)
                {
                    return Content("Error iniciando streaming: " + ex.Message);
                }
            }

            return RedirectToAction("Monitor");
        }

        [HttpPost]
        public IActionResult Stop(string name)
        {
            // stop via streaming service
            try
            {
                _streaming.StopYouTube();
            }
            catch
            {
                // ignore
            }

            _status.SetStreaming(name, false);

            _streamState.Clear();

            return RedirectToAction("Index");
        }

        public IActionResult Monitor()
        {
            var platforms = _status.GetAll();
            return View(platforms);
        }

        [HttpGet]
        public async Task<IActionResult> State()
        {
            var state = _streamState.Load();
            var platformStatuses = _status.GetAll();

            int? viewers = null;
            DateTime? actualStart = null;

            if (state != null && !string.IsNullOrEmpty(state.BroadcastId))
            {
                try
                {
                    var stats = await _ytLive.GetLiveStatsAsync(state.BroadcastId);
                    // stats is a tuple (int? concurrentViewers, DateTime? actualStart)
                    viewers = stats.concurrentViewers;
                    actualStart = stats.actualStart;
                }
                catch
                {
                    // ignore
                }
            }

            // fallback to platform status viewers if available
            if (!viewers.HasValue)
            {
                var p = platformStatuses.FirstOrDefault(p => p.Name == "YouTube");
                if (p != null) viewers = p.Viewers;
            }

            var startTime = state?.StartTime ?? (actualStart ?? (DateTime?)null);
            var elapsed = startTime.HasValue ? (DateTime.UtcNow - startTime.Value).TotalSeconds : 0;

            // fetch analytics metrics
            VideoMetrics? metrics = null;
            if (!string.IsNullOrEmpty(state?.BroadcastId))
            {
                try { metrics = await _analytics.GetVideoMetricsAsync(state.BroadcastId); } catch { }
            }

            return Json(new
            {
                isStreaming = state?.IsStreaming ?? false,
                platform = state?.Platform,
                title = state?.Title,
                description = state?.Description,
                tags = state?.Tags,
                videoPath = state?.VideoPath,
                broadcastId = state?.BroadcastId,
                viewers,
                startTime = startTime?.ToString("o"),
                elapsedSeconds = (int)elapsed,
                ffmpegRunning = _ffmpeg.IsRunning,
                ffmpegError = _ffmpeg.GetLastLines(200),
                metrics
            });
        }
    }
}
