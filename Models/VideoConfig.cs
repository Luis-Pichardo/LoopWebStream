namespace LoopWebStream.Models
{
    public class VideoConfig
    {
        public List<VideoItem> Videos { get; set; } = new();
        public string Active { get; set; }
    }

    public class VideoItem
    {
        public string Name { get; set; }
        public string Path { get; set; }
    }

}
