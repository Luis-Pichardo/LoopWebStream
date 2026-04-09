using System.ComponentModel.DataAnnotations;

namespace LoopWebStream.Models
{
    public class StreamFormModel
    {
        [Required]
        public string VideoName { get; set; } = "";

        public string Platform { get; set; } = "YouTube";

        [Required, StringLength(100, MinimumLength = 3,
            ErrorMessage = "El título debe tener entre 3 y 100 caracteres.")]
        public string Title { get; set; } = "";

        [StringLength(5000, ErrorMessage = "La descripción no puede superar 5000 caracteres.")]
        public string Description { get; set; } = "";

        /// <summary>Comma-separated tags (max 15).</summary>
        public string TagsRaw { get; set; } = "";

        /// <summary>public | private | unlisted</summary>
        public string Privacy { get; set; } = "public";

        /// <summary>YouTube category ID.</summary>
        public string CategoryId { get; set; } = "22";

        public string Language { get; set; } = "es";

        public bool MadeForKids { get; set; } = false;

        /// <summary>720p | 1080p</summary>
        public string Resolution { get; set; } = "1080p";

        /// <summary>Target video bitrate in kbps.</summary>
        [Range(500, 9000)]
        public int Bitrate { get; set; } = 3000;

        public IFormFile? Thumbnail { get; set; }

        // ── Scheduling ──────────────────────────────────────────────
        public bool IsScheduled { get; set; } = false;

        /// <summary>Value from datetime-local input: "2024-06-15T14:30"</summary>
        public string? ScheduledStartTimeRaw { get; set; }

        // ── Helpers ─────────────────────────────────────────────────
        public List<string> GetTagsList() =>
            (TagsRaw ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => t.Length > 0)
                .Take(15)
                .ToList();

        public DateTime? GetScheduledStartTimeUtc()
        {
            if (!IsScheduled || string.IsNullOrWhiteSpace(ScheduledStartTimeRaw))
                return null;

            return DateTime.TryParse(
                ScheduledStartTimeRaw,
                null,
                System.Globalization.DateTimeStyles.AssumeLocal,
                out var dt)
                ? dt.ToUniversalTime()
                : null;
        }
    }
}
