namespace LoopWebStream.Services
{
    /// <summary>
    /// Centralises per-user file paths and guarantees the directories exist.
    /// All paths are derived from IWebHostEnvironment so they work in any deployment.
    /// </summary>
    public class UserDataService
    {
        public string UsersRoot { get; }
        private readonly string _videoRoot;

        public UserDataService(IWebHostEnvironment env)
        {
            UsersRoot  = Path.Combine(env.WebRootPath, "data", "users");
            _videoRoot = Path.Combine(env.WebRootPath, "videos");
        }

        // ── Directories ─────────────────────────────────────────────

        public string GetUserDataDir(string userId)
        {
            var dir = Path.Combine(UsersRoot, Sanitize(userId));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public string GetUserVideoDir(string userId)
        {
            var dir = Path.Combine(_videoRoot, Sanitize(userId));
            Directory.CreateDirectory(dir);
            return dir;
        }

        // ── File paths ───────────────────────────────────────────────

        public string GetYouTubeTokenPath(string userId) =>
            Path.Combine(GetUserDataDir(userId), "youtube_token.json");

        public string GetVideosConfigPath(string userId) =>
            Path.Combine(GetUserDataDir(userId), "videos.json");

        public string GetSessionsPath(string userId) =>
            Path.Combine(GetUserDataDir(userId), "sessions.json");

        // ── Web-relative URL helper ──────────────────────────────────

        /// <summary>Returns a web-accessible URL like /videos/{userId}/file.mp4</summary>
        public string GetVideoWebPath(string userId, string fileName) =>
            $"/videos/{Sanitize(userId)}/{fileName}";

        // ── Safety ───────────────────────────────────────────────────

        /// <summary>Prevents path traversal by stripping dangerous characters.</summary>
        private static string Sanitize(string userId) =>
            string.Concat(userId.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'));
    }
}
