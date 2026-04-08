using LoopWebStream.Models;

namespace LoopWebStream.Services
{
    public class PlatformStatusService
    {
        private readonly List<PlatformStatus> _platforms;

        public PlatformStatusService()
        {
            _platforms = new List<PlatformStatus>
            {
                new PlatformStatus { Name = "YouTube" },
                new PlatformStatus { Name = "Facebook" },
                new PlatformStatus { Name = "TikTok" }
            };
        }

        public List<PlatformStatus> GetAll() => _platforms;

        public PlatformStatus? Get(string name) =>
            _platforms.FirstOrDefault(p => p.Name == name);

        public void SetConnected(string name, bool connected)
        {
            var platform = Get(name);
            if (platform != null) platform.IsConnected = connected;
        }

        public void SetStreaming(string name, bool streaming, int viewers = 0)
        {
            var platform = Get(name);
            if (platform != null)
            {
                platform.IsStreaming = streaming;
                platform.Viewers = viewers;
                if (streaming)
                {
                    platform.StreamingSince = DateTime.UtcNow;
                    platform.StreamingTime = TimeSpan.Zero;
                }
                else
                {
                    platform.StreamingSince = null;
                    platform.StreamingTime = TimeSpan.Zero;
                }
            }
        }
    }
}
