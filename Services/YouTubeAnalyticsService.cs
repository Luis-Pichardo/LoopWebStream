using System.Text.Json;

namespace LoopWebStream.Services
{
    public class VideoMetrics
    {
        public int? ViewCount { get; set; }
        public int? LikeCount { get; set; }
        public int? CommentCount { get; set; }
        public int? ConcurrentViewers { get; set; }
        public DateTime? ActualStartTime { get; set; }
        public string? Title { get; set; }
    }

    public class YouTubeAnalyticsService
    {
        private readonly YouTubeAuthService _auth;

        public YouTubeAnalyticsService(YouTubeAuthService auth)
        {
            _auth = auth;
        }

        public async Task<VideoMetrics?> GetVideoMetricsAsync(string videoId)
        {
            if (string.IsNullOrEmpty(videoId))
                return null;

            var accessToken = await _auth.GetValidAccessTokenAsync();
            if (accessToken == null)
                return null;

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var url = $"https://www.googleapis.com/youtube/v3/videos?part=statistics,liveStreamingDetails,snippet&id={Uri.EscapeDataString(videoId)}";
            var resp = await client.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
                return null;

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("items", out var items) || items.GetArrayLength() == 0)
                return null;

            var item = items[0];
            var metrics = new VideoMetrics();

            if (item.TryGetProperty("statistics", out var stats))
            {
                if (stats.TryGetProperty("viewCount", out var v) && v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var vi)) metrics.ViewCount = vi;
                if (stats.TryGetProperty("likeCount", out var l) && l.ValueKind == JsonValueKind.String && int.TryParse(l.GetString(), out var li)) metrics.LikeCount = li;
                if (stats.TryGetProperty("commentCount", out var c) && c.ValueKind == JsonValueKind.String && int.TryParse(c.GetString(), out var ci)) metrics.CommentCount = ci;
            }

            if (item.TryGetProperty("liveStreamingDetails", out var live))
            {
                if (live.TryGetProperty("concurrentViewers", out var cv) && cv.ValueKind == JsonValueKind.String && int.TryParse(cv.GetString(), out var cvv)) metrics.ConcurrentViewers = cvv;
                if (live.TryGetProperty("actualStartTime", out var ast) && ast.ValueKind == JsonValueKind.String && DateTime.TryParse(ast.GetString(), out var at)) metrics.ActualStartTime = at;
            }

            if (item.TryGetProperty("snippet", out var snip) && snip.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
                metrics.Title = t.GetString();

            return metrics;
        }
    }
}
