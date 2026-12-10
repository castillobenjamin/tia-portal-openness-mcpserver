using System.Collections.Generic;
using Newtonsoft.Json;

namespace TiaPortalMcpServer.Models
{
    /// <summary>
    /// One side of an offline/offline compare: the open (left) or the reference (right) project.
    /// </summary>
    public class CompareSide
    {
        [JsonProperty("project")]
        public string Project { get; set; } = string.Empty;

        [JsonProperty("device")]
        public string Device { get; set; } = string.Empty;

        /// <summary>
        /// Software Unit, or null for the whole PLC software or a hardware compare.
        /// </summary>
        [JsonProperty("unit", NullValueHandling = NullValueHandling.Ignore)]
        public string? Unit { get; set; }
    }

    /// <summary>
    /// Result of compare_software and compare_hardware. The file holds every element; this summary holds the counts
    /// and the paths of the differences.
    /// </summary>
    public class CompareSummary
    {
        /// <summary>
        /// "software" or "hardware".
        /// </summary>
        [JsonProperty("kind")]
        public string Kind { get; set; } = string.Empty;

        [JsonProperty("file")]
        public string File { get; set; } = string.Empty;

        /// <summary>
        /// False when the file already held exactly this result and was left untouched.
        /// </summary>
        [JsonProperty("written")]
        public bool Written { get; set; }

        [JsonProperty("left")]
        public CompareSide Left { get; set; } = new CompareSide();

        [JsonProperty("right")]
        public CompareSide Right { get; set; } = new CompareSide();

        /// <summary>
        /// Number of elements per compare state, as written to the file (the contents of identical folders are not counted).
        /// </summary>
        [JsonProperty("counts")]
        public SortedDictionary<string, int> Counts { get; set; } = new SortedDictionary<string, int>(System.StringComparer.Ordinal);

        /// <summary>
        /// Paths whose state is ObjectsDifferent, FolderContainsDifferencesOwnStateDifferent or FolderContentEqualOwnStateDifferent.
        /// </summary>
        [JsonProperty("different")]
        public List<string> Different { get; set; } = new List<string>();

        /// <summary>
        /// Paths that exist only in the reference project (missing on the left, in the open project).
        /// </summary>
        [JsonProperty("leftMissing")]
        public List<string> LeftMissing { get; set; } = new List<string>();

        /// <summary>
        /// Paths that exist only in the open project (missing on the right, in the reference project).
        /// </summary>
        [JsonProperty("rightMissing")]
        public List<string> RightMissing { get; set; } = new List<string>();

        /// <summary>
        /// True when one of the path lists was cut short; the file holds them all.
        /// </summary>
        [JsonProperty("truncated")]
        public bool Truncated { get; set; }

        [JsonProperty("messages", NullValueHandling = NullValueHandling.Ignore)]
        public List<string>? Messages { get; set; }
    }
}
