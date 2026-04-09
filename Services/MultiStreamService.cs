using System.Diagnostics;
using System.Text;

namespace LoopWebStream.Services
{
    /// <summary>
    /// Manages multiple concurrent FFmpeg processes, one per streaming session.
    /// All operations are thread-safe.
    /// </summary>
    public class MultiStreamService
    {
        private readonly Dictionary<string, ManagedProcess> _processes = new();
        private readonly object _lock = new();

        // ── Public API ───────────────────────────────────────────────

        public void Start(string sessionId, string ffmpegPath, string arguments)
        {
            lock (_lock)
            {
                if (_processes.TryGetValue(sessionId, out var existing) && !existing.HasExited)
                    return; // already running

                var mp = new ManagedProcess(ffmpegPath, arguments);
                mp.Start();
                _processes[sessionId] = mp;
            }
        }

        public void Stop(string sessionId)
        {
            lock (_lock)
            {
                if (_processes.TryGetValue(sessionId, out var mp))
                {
                    mp.Kill();
                    _processes.Remove(sessionId);
                }
            }
        }

        public bool IsRunning(string sessionId)
        {
            lock (_lock)
            {
                return _processes.TryGetValue(sessionId, out var mp) && !mp.HasExited;
            }
        }

        public string GetLastError(string sessionId, int maxLines = 200)
        {
            lock (_lock)
            {
                return _processes.TryGetValue(sessionId, out var mp)
                    ? mp.GetLastLines(maxLines)
                    : string.Empty;
            }
        }

        public void StopAll()
        {
            lock (_lock)
            {
                foreach (var mp in _processes.Values) mp.Kill();
                _processes.Clear();
            }
        }

        // ── Inner helper ─────────────────────────────────────────────

        private sealed class ManagedProcess
        {
            private Process? _process;
            private readonly StringBuilder _stderr = new();
            private readonly object _bufLock = new();

            public bool HasExited => _process == null || _process.HasExited;

            public ManagedProcess(string path, string args)
            {
                var psi = new ProcessStartInfo
                {
                    FileName               = path,
                    Arguments              = args,
                    RedirectStandardError  = true,
                    RedirectStandardOutput = false,
                    UseShellExecute        = false,
                    CreateNoWindow         = true
                };
                _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _process.ErrorDataReceived += (_, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                        lock (_bufLock) { _stderr.AppendLine(e.Data); }
                };
            }

            public void Start()
            {
                _process!.Start();
                _process.BeginErrorReadLine();
            }

            public void Kill()
            {
                try
                {
                    if (_process != null && !_process.HasExited)
                    {
                        _process.Kill(entireProcessTree: true);
                        _process.WaitForExit(2000);
                    }
                }
                catch { /* swallow */ }
                finally
                {
                    try { _process?.Dispose(); } catch { }
                    _process = null;
                }
            }

            public string GetLastLines(int maxLines)
            {
                lock (_bufLock)
                {
                    var all = _stderr.ToString();
                    if (string.IsNullOrEmpty(all)) return string.Empty;
                    var lines = all.Replace("\r\n", "\n").Split('\n');
                    return string.Join("\n",
                        lines.Skip(Math.Max(0, lines.Length - maxLines)));
                }
            }
        }
    }
}
