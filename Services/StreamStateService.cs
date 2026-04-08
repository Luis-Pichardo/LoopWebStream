using LoopWebStream.Models;
using System.Text.Json;

namespace LoopWebStream.Services
{
    public class StreamStateService
    {
        private readonly string _stateFile = "wwwroot/data/current_stream.json";

        public CurrentStream? Load()
        {
            try
            {
                if (!File.Exists(_stateFile))
                    return null;

                var json = File.ReadAllText(_stateFile);
                var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                return JsonSerializer.Deserialize<CurrentStream>(json, opts);
            }
            catch
            {
                return null;
            }
        }

        public void Save(CurrentStream state)
        {
            try
            {
                var dir = Path.GetDirectoryName(_stateFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var opts = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(state, opts);
                File.WriteAllText(_stateFile, json);
            }
            catch
            {
                // ignore errors saving state to avoid breaking flow
            }
        }

        public void Clear()
        {
            try
            {
                if (File.Exists(_stateFile))
                    File.Delete(_stateFile);
            }
            catch
            {
                // ignore
            }
        }
    }
}
