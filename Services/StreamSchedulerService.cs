using LoopWebStream.Models;
using System.Diagnostics;

namespace LoopWebStream.Services
{
    /// <summary>
    /// Background service that checks for scheduled streams every 30 seconds
    /// and starts their FFmpeg process when the scheduled time arrives.
    /// </summary>
    public class StreamSchedulerService : BackgroundService
    {
        private readonly SessionStoreService _sessions;
        private readonly MultiStreamService _multi;
        private readonly UserDataService _userData;
        private readonly ILogger<StreamSchedulerService> _logger;

        public StreamSchedulerService(
            SessionStoreService sessions,
            MultiStreamService multi,
            UserDataService userData,
            ILogger<StreamSchedulerService> logger)
        {
            _sessions = sessions;
            _multi    = multi;
            _userData = userData;
            _logger   = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            // Give the web app time to fully start before the first check
            await Task.Delay(TimeSpan.FromSeconds(15), ct);

            while (!ct.IsCancellationRequested)
            {
                try { ProcessDueStreams(); }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "StreamSchedulerService: unhandled error");
                }

                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        }

        private void ProcessDueStreams()
        {
            var now = DateTime.UtcNow;

            foreach (var (userId, session) in _sessions.GetAllPendingSessions().ToList())
            {
                if (session.ScheduledStartTime is null || session.ScheduledStartTime > now)
                    continue;

                _logger.LogInformation(
                    "Starting scheduled stream {Id} (user={User}, title={Title})",
                    session.Id, userId, session.Title);

                try
                {
                    var videoFilePath = Path.Combine(
                        "wwwroot",
                        session.VideoPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

                    if (!File.Exists(videoFilePath))
                    {
                        _logger.LogWarning("Video not found for scheduled stream {Id}: {Path}",
                            session.Id, videoFilePath);
                        continue;
                    }

                    var ffmpegPath = Path.Combine(
                        Directory.GetCurrentDirectory(), "ffmpeg", "ffmpeg.exe");

                    var args = BuildFfmpegArgs(session, videoFilePath);
                    _multi.Start(session.Id, ffmpegPath, args);

                    session.IsStreaming     = true;
                    session.IsPending       = false;
                    session.ActualStartTime = now;
                    _sessions.UpsertSession(session);

                    _logger.LogInformation("Scheduled stream {Id} started successfully", session.Id);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to start scheduled stream {Id}", session.Id);
                }
            }
        }

        // ── FFmpeg args builder (shared with VideosController) ────────

        internal static string BuildFfmpegArgs(StreamSession session, string videoFilePath)
        {
            var (targetW, targetH) = session.Resolution == "720p"
                ? (1280, 720) : (1920, 1080);

            // Use force_original_aspect_ratio to keep proportions,
            // then pad to exact target size
            var vf = $"scale={targetW}:{targetH}:force_original_aspect_ratio=decrease," +
                     $"pad={targetW}:{targetH}:(ow-iw)/2:(oh-ih)/2,setsar=1";

            var rtmpDest = session.RtmpUrl.TrimEnd('/') + "/" + session.StreamKey;

            return $"-re -stream_loop -1 -i \"{videoFilePath}\" " +
                   $"-vf \"{vf}\" " +
                   $"-c:v libx264 -preset veryfast -b:v {session.Bitrate}k -pix_fmt yuv420p " +
                   $"-c:a aac -ar 44100 -b:a 128k " +
                   $"-f flv \"{rtmpDest}\"";
        }
    }
}
