using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class VideosController : Controller
    {
        private readonly UserDataService _userData;
        private readonly YouTubeAuthService _ytAuth;
        private readonly YouTubeLiveService _ytLive;
        private readonly MultiStreamService _multiStream;
        private readonly SessionStoreService _sessionStore;

        private static readonly JsonSerializerOptions JsonOpts =
            new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

        public VideosController(
            UserDataService userData,
            YouTubeAuthService ytAuth,
            YouTubeLiveService ytLive,
            MultiStreamService multiStream,
            SessionStoreService sessionStore)
        {
            _userData     = userData;
            _ytAuth       = ytAuth;
            _ytLive       = ytLive;
            _multiStream  = multiStream;
            _sessionStore = sessionStore;
        }

        private string UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.Identity?.Name ?? "default";

        // ── Video list ────────────────────────────────────────────────

        public IActionResult Index()
        {
            var config = LoadConfig();
            ViewBag.IsYouTubeConnected = _ytAuth.IsConnected(UserId);
            return View(config);
        }

        // ── Upload ────────────────────────────────────────────────────

        [RequestSizeLimit(4L * 1024 * 1024 * 1024)] // 4 GB
        [HttpPost]
        public IActionResult Upload(IFormFile file)
        {
            if (file != null && file.Length > 0)
            {
                var dir = _userData.GetUserVideoDir(UserId);
                var filePath = Path.Combine(dir, file.FileName);
                using var stream = new FileStream(filePath, FileMode.Create);
                file.CopyTo(stream);

                var config = LoadConfig();
                if (config.Videos.All(v => v.Name != file.FileName))
                {
                    config.Videos.Add(new VideoItem
                    {
                        Name = file.FileName,
                        Path = _userData.GetVideoWebPath(UserId, file.FileName)
                    });
                    SaveConfig(config);
                }
            }
            return RedirectToAction("Index");
        }

        // ── Delete video ──────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Delete(string videoName)
        {
            var config = LoadConfig();
            var video  = config.Videos.FirstOrDefault(v => v.Name == videoName);
            if (video != null)
            {
                config.Videos.Remove(video);
                if (config.Active == videoName) config.Active = string.Empty;
                SaveConfig(config);

                var filePath = Path.Combine(_userData.GetUserVideoDir(UserId), videoName);
                if (System.IO.File.Exists(filePath))
                    System.IO.File.Delete(filePath);
            }
            return RedirectToAction("Index");
        }

        // ── Stream form ───────────────────────────────────────────────

        [HttpGet]
        public IActionResult StreamForm(string videoName, bool schedule = false)
        {
            var config = LoadConfig();
            if (config.Videos.All(v => v.Name != videoName))
                return RedirectToAction("Index");

            ViewBag.IsYouTubeConnected = _ytAuth.IsConnected(UserId);

            var model = new StreamFormModel
            {
                VideoName   = videoName,
                IsScheduled = schedule
            };
            return View(model);
        }

        // ── Save stream (handles both immediate & scheduled) ──────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveStream(StreamFormModel model)
        {
            ViewBag.IsYouTubeConnected = _ytAuth.IsConnected(UserId);

            if (!ModelState.IsValid)
                return View("StreamForm", model);

            // Verify video exists on disk
            var videoDir      = _userData.GetUserVideoDir(UserId);
            var videoFilePath = Path.Combine(videoDir, model.VideoName);
            if (!System.IO.File.Exists(videoFilePath))
            {
                ModelState.AddModelError("", "❌ El archivo de video no fue encontrado.");
                return View("StreamForm", model);
            }

            // Require YouTube connection
            var accessToken = await _ytAuth.GetValidAccessTokenAsync(UserId);
            if (accessToken == null)
                return RedirectToAction("YouTubeLogin", "Auth");

            var tags          = model.GetTagsList();
            var scheduledTime = model.GetScheduledStartTimeUtc();

            // Validate scheduled time is in the future
            if (model.IsScheduled && (scheduledTime is null || scheduledTime <= DateTime.UtcNow.AddMinutes(1)))
            {
                ModelState.AddModelError("ScheduledStartTimeRaw",
                    "La hora programada debe ser al menos 1 minuto en el futuro.");
                return View("StreamForm", model);
            }

            try
            {
                // Read thumbnail bytes
                byte[]? thumbBytes = null;
                if (model.Thumbnail is { Length: > 0 })
                {
                    using var ms = new MemoryStream();
                    await model.Thumbnail.CopyToAsync(ms);
                    thumbBytes = ms.ToArray();
                }

                // YouTube requires a scheduledStartTime even for immediate streams
                var broadcastTime = model.IsScheduled
                    ? scheduledTime!.Value
                    : DateTime.UtcNow.AddSeconds(30);

                // Create YouTube broadcast
                var (rtmpUrl, streamKey, broadcastId) = await _ytLive.CreateBroadcastAsync(
                    accessToken,
                    model.Title,
                    model.Description,
                    tags,
                    model.Privacy,
                    model.CategoryId,
                    model.Language,
                    model.MadeForKids,
                    broadcastTime);

                // Upload thumbnail
                if (thumbBytes != null)
                {
                    try { await _ytLive.UploadThumbnailAsync(accessToken, broadcastId, thumbBytes); }
                    catch { /* thumbnail errors are non-fatal */ }
                }

                // Build session record
                var session = new StreamSession
                {
                    UserId        = UserId,
                    VideoName     = model.VideoName,
                    VideoPath     = _userData.GetVideoWebPath(UserId, model.VideoName),
                    Platform      = model.Platform,
                    Title         = model.Title,
                    Description   = model.Description,
                    Tags          = tags,
                    Privacy       = model.Privacy,
                    CategoryId    = model.CategoryId,
                    Language      = model.Language,
                    MadeForKids   = model.MadeForKids,
                    Resolution    = model.Resolution,
                    Bitrate       = model.Bitrate,
                    BroadcastId   = broadcastId,
                    RtmpUrl       = rtmpUrl,
                    StreamKey     = streamKey,
                    ScheduledStartTime = scheduledTime
                };

                if (!model.IsScheduled)
                {
                    // Start FFmpeg immediately
                    var ffmpegPath = GetFfmpegPath();
                    var args       = StreamSchedulerService.BuildFfmpegArgs(session, videoFilePath);
                    _multiStream.Start(session.Id, ffmpegPath, args);
                    session.IsStreaming    = true;
                    session.ActualStartTime = DateTime.UtcNow;
                }
                else
                {
                    // Mark as pending — the scheduler will start it
                    session.IsPending = true;
                }

                _sessionStore.UpsertSession(session);

                return RedirectToAction("Index", "Home");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", "❌ " + ex.Message);
                return View("StreamForm", model);
            }
        }

        // ── Stop a stream from the Videos page ───────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult StopStream(string sessionId)
        {
            _multiStream.Stop(sessionId);

            var session = _sessionStore.GetSession(UserId, sessionId);
            if (session != null)
            {
                session.IsStreaming = false;
                session.HasEnded    = true;
                _sessionStore.UpsertSession(session);
            }

            return RedirectToAction("Index", "Home");
        }

        // ── Cancel a scheduled stream ─────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelScheduled(string sessionId)
        {
            _sessionStore.RemoveSession(UserId, sessionId);
            return RedirectToAction("Index", "Home");
        }

        // ── Helpers ──────────────────────────────────────────────────

        private VideoConfig LoadConfig()
        {
            var path = _userData.GetVideosConfigPath(UserId);
            if (!System.IO.File.Exists(path)) return new VideoConfig();
            try
            {
                return JsonSerializer.Deserialize<VideoConfig>(
                    System.IO.File.ReadAllText(path), JsonOpts) ?? new VideoConfig();
            }
            catch { return new VideoConfig(); }
        }

        private void SaveConfig(VideoConfig config) =>
            System.IO.File.WriteAllText(
                _userData.GetVideosConfigPath(UserId),
                JsonSerializer.Serialize(config, JsonOpts));

        private static string GetFfmpegPath() =>
            Path.Combine(Directory.GetCurrentDirectory(), "ffmpeg", "ffmpeg.exe");
    }
}
