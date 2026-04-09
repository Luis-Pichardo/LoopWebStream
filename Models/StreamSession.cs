namespace LoopWebStream.Models
{
    public class StreamSession
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
        public string UserId { get; set; } = "";

        // ── Source video ────────────────────────────────────────────
        public string VideoName { get; set; } = "";
        /// <summary>Web-relative path, e.g. /videos/{userId}/file.mp4</summary>
        public string VideoPath { get; set; } = "";

        // ── Target platform ─────────────────────────────────────────
        public string Platform { get; set; } = "YouTube";

        // ── Stream metadata ─────────────────────────────────────────
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public List<string> Tags { get; set; } = new();
        public string Privacy { get; set; } = "public";   // public | private | unlisted
        public string CategoryId { get; set; } = "22";    // People & Blogs
        public string Language { get; set; } = "es";
        public bool MadeForKids { get; set; } = false;

        // ── Video quality ───────────────────────────────────────────
        public string Resolution { get; set; } = "1080p"; // 720p | 1080p
        public int Bitrate { get; set; } = 3000;          // kbps

        // ── Platform broadcast info ─────────────────────────────────
        public string BroadcastId { get; set; } = "";
        public string RtmpUrl { get; set; } = "";
        public string StreamKey { get; set; } = "";

        // ── State machine ───────────────────────────────────────────
        public bool IsStreaming { get; set; }
        public bool IsPending { get; set; }   // scheduled, not yet started
        public bool HasEnded { get; set; }

        public DateTime? ScheduledStartTime { get; set; }
        public DateTime? ActualStartTime { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
