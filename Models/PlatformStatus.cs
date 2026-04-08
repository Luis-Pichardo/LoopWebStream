namespace LoopWebStream.Models
{
    public class PlatformStatus
    {
        public string Name { get; set; } = "";
        public bool IsConnected { get; set; }
        public bool IsStreaming { get; set; }
        public int Viewers { get; set; } // Ejemplo: número de espectadores
        public TimeSpan StreamingTime { get; set; }
        public DateTime? StreamingSince { get; set; }
    }
}
