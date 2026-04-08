using System.Text;
using System.Text.Json;

namespace LoopWebStream.Services
{
    public class YouTubeLiveService
    {
        private readonly YouTubeAuthService _auth;

        public YouTubeLiveService(YouTubeAuthService auth)
        {
            _auth = auth;
        }

        public async Task<(string rtmpUrl, string streamKey, string broadcastId)> CreateBroadcastAsync(string title, string description, IEnumerable<string>? tags = null)
        {
            var accessToken = await _auth.GetValidAccessTokenAsync();
            if (accessToken == null)
                throw new Exception("❌ No hay token válido (haz login en YouTube primero)");

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            // 1. Crear broadcast
            var snippetObj = new Dictionary<string, object>
            {
                ["title"] = title,
                ["description"] = description,
                ["scheduledStartTime"] = DateTime.UtcNow.ToString("o")
            };

            if (tags != null)
                snippetObj["tags"] = tags.ToArray();

            var broadcastReq = new
            {
                snippet = snippetObj,
                status = new { privacyStatus = "public" },
                contentDetails = new { enableAutoStart = true }
            };

            var bResp = await client.PostAsync(
                "https://www.googleapis.com/youtube/v3/liveBroadcasts?part=snippet,status,contentDetails",
                new StringContent(JsonSerializer.Serialize(broadcastReq), Encoding.UTF8, "application/json"));

            var bJson = await bResp.Content.ReadAsStringAsync();
            Console.WriteLine("📡 Broadcast response: " + bJson);

            using var bDoc = JsonDocument.Parse(bJson);
            if (!bDoc.RootElement.TryGetProperty("id", out var bIdProp))
                throw new Exception("❌ Error al crear broadcast: " + bJson);

            var broadcastId = bIdProp.GetString();

            // 2. Crear stream
            var streamReq = new
            {
                snippet = new { title = $"Stream {DateTime.UtcNow:HHmmss}" },
                cdn = new
                {
                    ingestionType = "rtmp",
                    resolution = "1080p",
                    frameRate = "30fps"
                }
            };

            var sResp = await client.PostAsync(
                "https://www.googleapis.com/youtube/v3/liveStreams?part=snippet,cdn",
                new StringContent(JsonSerializer.Serialize(streamReq), Encoding.UTF8, "application/json"));

            var sJson = await sResp.Content.ReadAsStringAsync();
            Console.WriteLine("📡 Stream response: " + sJson);

            using var sDoc = JsonDocument.Parse(sJson);
            if (!sDoc.RootElement.TryGetProperty("id", out var sIdProp))
                throw new Exception("❌ Error al crear stream: " + sJson);

            var streamId = sIdProp.GetString();

            var ingestion = sDoc.RootElement.GetProperty("cdn").GetProperty("ingestionInfo");
            var rtmpUrl = ingestion.GetProperty("ingestionAddress").GetString();
            var streamKey = ingestion.GetProperty("streamName").GetString();

            // 3. Vincular broadcast con stream
            var bindResp = await client.PostAsync(
                $"https://www.googleapis.com/youtube/v3/liveBroadcasts/bind?id={broadcastId}&part=id,contentDetails&streamId={streamId}",
                null);

            var bindJson = await bindResp.Content.ReadAsStringAsync();
            Console.WriteLine("📡 Bind response: " + bindJson);

            return (rtmpUrl!, streamKey!, broadcastId!);
        }

        public async Task UploadThumbnailAsync(string broadcastId, byte[] imageBytes, string contentType = "image/jpeg")
        {
            if (string.IsNullOrEmpty(broadcastId))
                throw new ArgumentException("broadcastId required", nameof(broadcastId));

            var accessToken = await _auth.GetValidAccessTokenAsync();
            if (accessToken == null)
                throw new Exception("❌ No hay token válido (haz login en YouTube primero)");

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var url = $"https://www.googleapis.com/upload/youtube/v3/thumbnails/set?videoId={broadcastId}";
            using var content = new ByteArrayContent(imageBytes);
            content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);

            var resp = await client.PostAsync(url, content);
            var respText = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new Exception("Error subiendo miniatura: " + respText);

            Console.WriteLine("📡 Thumbnail upload response: " + respText);
        }

        public async Task<(int? concurrentViewers, DateTime? actualStart)> GetLiveStatsAsync(string videoId)
        {
            var accessToken = await _auth.GetValidAccessTokenAsync();
            if (accessToken == null)
                return (null, null);

            using var client = new HttpClient();
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);

            var url = $"https://www.googleapis.com/youtube/v3/videos?part=liveStreamingDetails,statistics&id={Uri.EscapeDataString(videoId)}";
            var resp = await client.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
                return (null, null);

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("items", out var items) || items.GetArrayLength() == 0)
                return (null, null);

            var item = items[0];
            int? viewers = null;
            DateTime? actualStart = null;

            if (item.TryGetProperty("liveStreamingDetails", out var liveDetails))
            {
                if (liveDetails.TryGetProperty("concurrentViewers", out var vprop) && vprop.ValueKind == JsonValueKind.String)
                {
                    if (int.TryParse(vprop.GetString(), out var v)) viewers = v;
                }

                if (liveDetails.TryGetProperty("actualStartTime", out var asp) && asp.ValueKind == JsonValueKind.String)
                {
                    if (DateTime.TryParse(asp.GetString(), out var dt)) actualStart = dt;
                }
            }

            return (viewers, actualStart);
        }
    }
}
