using System.Diagnostics;
using System.Text;

namespace LoopWebStream.Services
{
    public class FfmpegService
    {
        private Process? _process;
        private readonly object _lock = new object();
        private readonly StringBuilder _stderr = new();

        public bool IsRunning
        {
            get
            {
                lock (_lock)
                {
                    return _process != null && !_process.HasExited;
                }
            }
        }

        public string LastError
        {
            get
            {
                lock (_lock)
                {
                    return _stderr.ToString();
                }
            }
        }

        public void Start(string ffmpegPath, string arguments)
        {
            lock (_lock)
            {
                if (IsRunning)
                    throw new InvalidOperationException("FFmpeg already running");

                _stderr.Clear();

                var psi = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = arguments,
                    RedirectStandardError = true,
                    RedirectStandardOutput = false,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _process.ErrorDataReceived += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        lock (_lock)
                        {
                            _stderr.AppendLine(e.Data);
                        }
                    }
                };

                _process.Start();
                _process.BeginErrorReadLine();
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                try
                {
                    if (_process != null && !_process.HasExited)
                    {
                        _process.Kill(true);
                        _process.WaitForExit(2000);
                    }
                }
                catch
                {
                    // swallow
                }
                finally
                {
                    try { _process?.Dispose(); } catch { }
                    _process = null;
                }
            }
        }

        public string GetLastLines(int maxLines = 200)
        {
            lock (_lock)
            {
                var all = _stderr.ToString();
                if (string.IsNullOrEmpty(all)) return string.Empty;
                var lines = all.Replace("\r\n", "\n").Split('\n');
                var take = Math.Min(maxLines, lines.Length);
                return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - take)));
            }
        }
    }
}
