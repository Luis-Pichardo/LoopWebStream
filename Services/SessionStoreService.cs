using LoopWebStream.Models;
using System.Text.Json;

namespace LoopWebStream.Services
{
    /// <summary>
    /// Persists and retrieves StreamSession records per user.
    /// All writes are protected by a lock to avoid concurrent file corruption.
    /// </summary>
    public class SessionStoreService
    {
        private readonly UserDataService _userData;
        private readonly object _lock = new();

        private static readonly JsonSerializerOptions Opts = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        public SessionStoreService(UserDataService userData) => _userData = userData;

        // ── Reads ────────────────────────────────────────────────────

        public List<StreamSession> GetUserSessions(string userId)
        {
            var path = _userData.GetSessionsPath(userId);
            if (!File.Exists(path)) return new();
            try
            {
                return JsonSerializer.Deserialize<List<StreamSession>>(
                    File.ReadAllText(path), Opts) ?? new();
            }
            catch { return new(); }
        }

        public StreamSession? GetSession(string userId, string sessionId) =>
            GetUserSessions(userId).FirstOrDefault(s => s.Id == sessionId);

        /// <summary>Yields all pending sessions across every user (for the scheduler).</summary>
        public IEnumerable<(string userId, StreamSession session)> GetAllPendingSessions()
        {
            if (!Directory.Exists(_userData.UsersRoot)) yield break;

            foreach (var userDir in Directory.GetDirectories(_userData.UsersRoot))
            {
                var uid = Path.GetFileName(userDir);
                foreach (var s in GetUserSessions(uid).Where(s => s.IsPending && !s.IsStreaming))
                    yield return (uid, s);
            }
        }

        // ── Writes ───────────────────────────────────────────────────

        public void UpsertSession(StreamSession session)
        {
            lock (_lock)
            {
                var sessions = GetUserSessions(session.UserId);
                var idx = sessions.FindIndex(s => s.Id == session.Id);
                if (idx >= 0) sessions[idx] = session;
                else sessions.Add(session);
                Persist(session.UserId, sessions);
            }
        }

        public void RemoveSession(string userId, string sessionId)
        {
            lock (_lock)
            {
                var sessions = GetUserSessions(userId);
                sessions.RemoveAll(s => s.Id == sessionId);
                Persist(userId, sessions);
            }
        }

        // ── Private ──────────────────────────────────────────────────

        private void Persist(string userId, List<StreamSession> sessions) =>
            File.WriteAllText(_userData.GetSessionsPath(userId),
                JsonSerializer.Serialize(sessions, Opts));
    }
}
