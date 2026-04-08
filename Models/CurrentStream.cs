using System.Text.Json.Serialization;

namespace LoopWebStream.Models
{
    public class CurrentStream
    {
        public bool IsStreaming { get; set; }
        public string Platform { get; set; } = "";
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public List<string> Tags { get; set; } = new List<string>();
        public string VideoPath { get; set; } = ""; // e.g. /videos/file.mp4
        public string BroadcastId { get; set; } = "";
        public DateTime StartTime { get; set; }
        public string RtmpUrl { get; set; } = "";
        [JsonIgnore]
        public string? StreamKeyMasked => string.IsNullOrEmpty(RtmpUrl) ? null : "(redacted)";
    }
}
