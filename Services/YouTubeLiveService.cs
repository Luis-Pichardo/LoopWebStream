using System.Text;
using System.Text.Json;

namespace LoopWebStream.Services
{
    /// <summary>
    /// Wraps the YouTube Live Streaming API.
    /// All methods accept the access token directly so they can be used for any user.
    /// </summary>
    public class YouTubeLiveService
    {
        private static readonly JsonSerializerOptions Opts =
            new() { PropertyNameCaseInsensitive = true };

        // ── Create broadcast + live stream + bind ────────────────────

        public async Task<(string rtmpUrl, string streamKey, string broadcastId)> CreateBroadcastAsync(
            string accessToken,
            string title,
            string description,
            IEnumerable<string>? tags       = null,
            string privacy                  = "public",
            string categoryId               = "22",
            string language                 = "es",
            bool madeForKids                = false,
            DateTime? scheduledStartTime    = null)
        {
            using var client = AuthClient(accessToken);

            // 1. Create broadcast ────────────────────────────────────
            var snippetObj = new Dictionary<string, object>
            {
                ["title"]              = title,
                ["description"]        = description,
                ["scheduledStartTime"] = (scheduledStartTime ?? DateTime.UtcNow.AddSeconds(30)).ToString("o"),
                ["defaultLanguage"]    = language
            };
            if (tags != null)
                snippetObj["tags"] = tags.ToArray();

            var broadcastReq = new
            {
                snippet = snippetObj,
                status  = new
                {
                    privacyStatus           = privacy,
                    selfDeclaredMadeForKids = madeForKids
                },
                contentDetails = new
                {
                    enableAutoStart = true,
                    enableAutoStop  = false,
                    enableDvr       = true,
                    recordFromStart = true
                }
            };

            var bResp = await client.PostAsync(
                "https://www.googleapis.com/youtube/v3/liveBroadcasts?part=snippet,status,contentDetails",
                Json(broadcastReq));

            var bJson = await bResp.Content.ReadAsStringAsync();
            if (!bResp.IsSuccessStatusCode)
                throw new Exception($"Error creating broadcast: {bJson}");

            using var bDoc = JsonDocument.Parse(bJson);
            if (!bDoc.RootElement.TryGetProperty("id", out var bIdProp))
                throw new Exception($"No broadcast id returned: {bJson}");

            var broadcastId = bIdProp.GetString()!;

            // 2. Create live stream ───────────────────────────────────
            var streamReq = new
            {
                snippet = new { title = $"Stream-{DateTime.UtcNow:HHmmss}" },
                cdn     = new
                {
                    ingestionType = "rtmp",
                    resolution    = "1080p",
                    frameRate     = "30fps"
                }
            };

            var sResp = await client.PostAsync(
                "https://www.googleapis.com/youtube/v3/liveStreams?part=snippet,cdn",
                Json(streamReq));

            var sJson = await sResp.Content.ReadAsStringAsync();
            if (!sResp.IsSuccessStatusCode)
                throw new Exception($"Error creating live stream: {sJson}");

            using var sDoc = JsonDocument.Parse(sJson);
            if (!sDoc.RootElement.TryGetProperty("id", out var sIdProp))
                throw new Exception($"No stream id returned: {sJson}");

            var streamId  = sIdProp.GetString()!;
            var ingestion = sDoc.RootElement.GetProperty("cdn").GetProperty("ingestionInfo");
            var rtmpUrl   = ingestion.GetProperty("ingestionAddress").GetString()!;
            var streamKey = ingestion.GetProperty("streamName").GetString()!;

            // 3. Bind broadcast to stream ─────────────────────────────
            await client.PostAsync(
                $"https://www.googleapis.com/youtube/v3/liveBroadcasts/bind" +
                $"?id={broadcastId}&part=id,contentDetails&streamId={streamId}",
                null);

            return (rtmpUrl, streamKey, broadcastId);
        }

        // ── Upload thumbnail ─────────────────────────────────────────

        public async Task UploadThumbnailAsync(
            string accessToken,
            string broadcastId,
            byte[] imageBytes,
            string contentType = "image/jpeg")
        {
            if (string.IsNullOrEmpty(broadcastId)) return;

            using var client = AuthClient(accessToken);
            using var content = new ByteArrayContent(imageBytes);
            content.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);

            var resp = await client.PostAsync(
                $"https://www.googleapis.com/upload/youtube/v3/thumbnails/set?videoId={broadcastId}",
                content);

            if (!resp.IsSuccessStatusCode)
                throw new Exception($"Thumbnail upload failed: {await resp.Content.ReadAsStringAsync()}");
        }

        // ── Live stats ───────────────────────────────────────────────

        public async Task<(int? concurrentViewers, DateTime? actualStart)> GetLiveStatsAsync(
            string accessToken, string videoId)
        {
            using var client = AuthClient(accessToken);
            var resp = await client.GetAsync(
                $"https://www.googleapis.com/youtube/v3/videos" +
                $"?part=liveStreamingDetails,statistics&id={Uri.EscapeDataString(videoId)}");

            if (!resp.IsSuccessStatusCode) return (null, null);

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;

            if (!root.TryGetProperty("items", out var items) || items.GetArrayLength() == 0)
                return (null, null);

            var item = items[0];
            int? viewers     = null;
            DateTime? start  = null;

            if (item.TryGetProperty("liveStreamingDetails", out var live))
            {
                if (live.TryGetProperty("concurrentViewers", out var vp) &&
                    vp.ValueKind == JsonValueKind.String &&
                    int.TryParse(vp.GetString(), out var v))
                    viewers = v;

                if (live.TryGetProperty("actualStartTime", out var ap) &&
                    ap.ValueKind == JsonValueKind.String &&
                    DateTime.TryParse(ap.GetString(), out var dt))
                    start = dt;
            }

            return (viewers, start);
        }

        // ── Helpers ──────────────────────────────────────────────────

        private static HttpClient AuthClient(string accessToken)
        {
            var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            return client;
        }

        private static StringContent Json(object obj) =>
            new(JsonSerializer.Serialize(obj), Encoding.UTF8, "application/json");
    }
}
