// Legacy service — functionality now handled by MultiStreamService + SessionStoreService.
// Kept to avoid removing the DI registration abruptly.
namespace LoopWebStream.Services
{
    public class StreamingService
    {
        // No-op shell so the DI registration doesn't break.
    }
}
