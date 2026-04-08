using System.Diagnostics;
using System.Text;
using LoopWebStream.Models;

namespace LoopWebStream.Services
{
    public class StreamingService
    {
        private readonly FfmpegService _ffmpeg;
        private readonly YouTubeLiveService _ytLive;
        private readonly StreamStateService _streamState;
        private readonly PlatformStatusService _status;

        public StreamingService(FfmpegService ffmpeg, YouTubeLiveService ytLive, StreamStateService streamState, PlatformStatusService status)
        {
            _ffmpeg = ffmpeg;
            _ytLive = ytLive;
            _streamState = streamState;
            _status = status;
        }

        public async Task<CurrentStream> StartYouTubeAsync(string videoPathInput, string title, string description, IEnumerable<string>? tags = null, byte[]? thumbnail = null)
        {
            // resolve full path
            var videoPath = videoPathInput ?? string.Empty;
            if (!Path.IsPathRooted(videoPath))
                videoPath = Path.Combine(Directory.GetCurrentDirectory(), videoPath);

            if (!File.Exists(videoPath))
                throw new FileNotFoundException("Video not found", videoPath);

            // create broadcast+stream via API
            var (rtmpUrl, streamKey, broadcastId) = await _ytLive.CreateBroadcastAsync(title, description, tags);

            // upload thumbnail if provided
            if (thumbnail != null && thumbnail.Length > 0)
            {
                try { await _ytLive.UploadThumbnailAsync(broadcastId, thumbnail); } catch { /* ignore upload errors */ }
            }

            // locate ffmpeg/ffprobe
            var ffmpegLocalWin = Path.Combine(Directory.GetCurrentDirectory(), "ffmpeg", "ffmpeg.exe");
            var ffprobeLocalWin = Path.Combine(Directory.GetCurrentDirectory(), "ffmpeg", "ffprobe.exe");

            var ffmpegExec = File.Exists(ffmpegLocalWin) ? ffmpegLocalWin : "ffmpeg";
            var ffprobeExec = File.Exists(ffprobeLocalWin) ? ffprobeLocalWin : "ffprobe";

            // build ffmpeg args with scaling/padding
            var args = BuildFfmpegArgs(videoPath, ffprobeExec, rtmpUrl, streamKey);

            _ffmpeg.Start(ffmpegExec, args);

            // update platform status
            _status.SetStreaming("YouTube", true);

            var current = new CurrentStream
            {
                IsStreaming = true,
                Platform = "YouTube",
                Title = string.IsNullOrEmpty(title) ? Path.GetFileNameWithoutExtension(videoPath) : title,
                Description = description ?? string.Empty,
                Tags = tags?.ToList() ?? new List<string>(),
                VideoPath = "/videos/" + Path.GetFileName(videoPath),
                BroadcastId = broadcastId,
                StartTime = DateTime.UtcNow,
                RtmpUrl = (rtmpUrl ?? string.Empty).TrimEnd('/') + "/" + (streamKey ?? string.Empty)
            };

            _streamState.Save(current);

            return current;
        }

        public void StopYouTube()
        {
            _ffmpeg.Stop();
            _status.SetStreaming("YouTube", false);
            _streamState.Clear();
        }

        private string BuildFfmpegArgs(string videoPath, string ffprobePath, string rtmpUrl, string streamKey)
        {
            // probe dimensions
            var dims = ProbeVideoDimensions(videoPath, ffprobePath);

            int targetW = 1920, targetH = 1080;
            int scaledW = targetW, scaledH = targetH;
            int padX = 0, padY = 0;

            if (dims != null)
            {
                var (w, h) = dims.Value;
                var scaleFactor = Math.Min((double)targetW / w, (double)targetH / h);
                scaledW = MakeEven((int)Math.Round(w * scaleFactor));
                scaledH = MakeEven((int)Math.Round(h * scaleFactor));
                if (scaledW <= 0) scaledW = 2;
                if (scaledH <= 0) scaledH = 2;
                padX = (targetW - scaledW) / 2;
                padY = (targetH - scaledH) / 2;
            }
            else
            {
                scaledW = 1280; scaledH = 720;
                padX = (targetW - scaledW) / 2;
                padY = (targetH - scaledH) / 2;
            }

            var vfFilter = $"scale={scaledW}:{scaledH},pad={targetW}:{targetH}:{padX}:{padY},setsar=1";
            var outUrl = (rtmpUrl ?? string.Empty).TrimEnd('/') + "/" + (streamKey ?? string.Empty);

            var args = $"-re -stream_loop -1 -i \"{videoPath}\" -vf \"{vfFilter}\" -c:v libx264 -preset veryfast -b:v 3000k -c:a aac -ar 44100 -b:a 128k -f flv \"{outUrl}\"";
            return args;
        }

        private (int width, int height)? ProbeVideoDimensions(string filePath, string ffprobePath)
        {
            try
            {
                if (!File.Exists(filePath)) return null;
                // ffprobe may be in PATH; if ffprobePath is not a file, try 'ffprobe'
                var probe = ffprobePath;
                if (!File.Exists(probe)) probe = "ffprobe";

                var psi = new ProcessStartInfo
                {
                    FileName = probe,
                    Arguments = $"-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x \"{filePath}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var p = Process.Start(psi);
                if (p == null) return null;
                var output = p.StandardOutput.ReadToEnd();
                p.WaitForExit(3000);
                if (string.IsNullOrWhiteSpace(output)) return null;
                var parts = output.Trim().Split('x');
                if (parts.Length != 2) return null;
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
    }
}
