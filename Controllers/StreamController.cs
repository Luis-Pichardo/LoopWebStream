using LoopWebStream.Models;
using LoopWebStream.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LoopWebStream.Controllers
{
    [Authorize]
    public class StreamController : Controller
    {
        private readonly SessionStoreService _sessionStore;
        private readonly MultiStreamService _multiStream;
        private readonly YouTubeAuthService _ytAuth;
        private readonly YouTubeLiveService _ytLive;
        private readonly YouTubeAnalyticsService _analytics;

        public StreamController(
            SessionStoreService sessionStore,
            MultiStreamService multiStream,
            YouTubeAuthService ytAuth,
            YouTubeLiveService ytLive,
            YouTubeAnalyticsService analytics)
        {
            _sessionStore = sessionStore;
            _multiStream  = multiStream;
            _ytAuth       = ytAuth;
            _ytLive       = ytLive;
            _analytics    = analytics;
        }

        private string UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.Identity?.Name ?? "default";

        // ── Monitor ───────────────────────────────────────────────────

        public IActionResult Monitor()
        {
            var sessions = _sessionStore.GetUserSessions(UserId)
                .OrderByDescending(s => s.CreatedAt)
                .ToList();

            ViewBag.IsYouTubeConnected = _ytAuth.IsConnected(UserId);
            return View(sessions);
        }

        // ── Stop a specific stream ────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Stop(string sessionId)
        {
            _multiStream.Stop(sessionId);

            var session = _sessionStore.GetSession(UserId, sessionId);
            if (session != null)
            {
                session.IsStreaming = false;
                session.HasEnded    = true;
                _sessionStore.UpsertSession(session);
            }

            return RedirectToAction("Monitor");
        }

        // ── AJAX: real-time state of one session ──────────────────────

        [HttpGet]
        public async Task<IActionResult> State(string? sessionId = null)
        {
            // If no sessionId → return summary list of active/pending sessions
            if (string.IsNullOrEmpty(sessionId))
            {
                var all = _sessionStore.GetUserSessions(UserId)
                    .Where(s => s.IsStreaming || s.IsPending)
                    .OrderByDescending(s => s.ActualStartTime ?? s.ScheduledStartTime)
                    .Select(s => new
                    {
                        sessionId  = s.Id,
                        title      = s.Title,
                        platform   = s.Platform,
                        videoName  = s.VideoName,
                        isStreaming = s.IsStreaming,
                        isPending  = s.IsPending,
                        ffmpegRunning     = _multiStream.IsRunning(s.Id),
                        scheduledStartTime = s.ScheduledStartTime?.ToString("o"),
                        actualStartTime    = s.ActualStartTime?.ToString("o")
                    });

                return Json(all);
            }

            // Specific session
            var session = _sessionStore.GetSession(UserId, sessionId);
            if (session == null) return NotFound();

            // Enrich with live stats
            int? viewers = null;
            DateTime? liveStart = null;
            VideoMetrics? metrics = null;

            if (!string.IsNullOrEmpty(session.BroadcastId))
            {
                try
                {
                    var token = await _ytAuth.GetValidAccessTokenAsync(UserId);
                    if (token != null)
                    {
                        var stats = await _ytLive.GetLiveStatsAsync(token, session.BroadcastId);
                        viewers   = stats.concurrentViewers;
                        liveStart = stats.actualStart;
                    }
                }
                catch { /* ignore — polling should keep trying */ }

                try
                {
                    var token = await _ytAuth.GetValidAccessTokenAsync(UserId);
                    if (token != null)
                        metrics = await _analytics.GetVideoMetricsAsync(session.BroadcastId, token);
                }
                catch { }
            }

            var startTime    = session.ActualStartTime ?? liveStart;
            var elapsedSecs  = startTime.HasValue
                ? (int)(DateTime.UtcNow - startTime.Value).TotalSeconds
                : 0;

            return Json(new
            {
                sessionId      = session.Id,
                isStreaming    = session.IsStreaming,
                isPending      = session.IsPending,
                platform       = session.Platform,
                title          = session.Title,
                description    = session.Description,
                tags           = session.Tags,
                videoPath      = session.VideoPath,
                broadcastId    = session.BroadcastId,
                privacy        = session.Privacy,
                viewers,
                scheduledStartTime = session.ScheduledStartTime?.ToString("o"),
                actualStartTime    = (startTime)?.ToString("o"),
                elapsedSeconds = elapsedSecs,
                ffmpegRunning  = _multiStream.IsRunning(session.Id),
                ffmpegError    = _multiStream.GetLastError(session.Id, 200),
                metrics
            });
        }
    }
}
