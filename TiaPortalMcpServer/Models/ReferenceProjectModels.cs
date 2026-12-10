using System.Collections.Generic;
using Newtonsoft.Json;

namespace TiaPortalMcpServer.Models
{
    /// <summary>
    /// A project open in the attached TIA Portal, as projects_get_session_info lists it.
    /// </summary>
    public class OpenProjectInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// "primary", "secondary" (a reference project) or "unknown" when TIA Portal does not say.
        /// </summary>
        [JsonProperty("role")]
        public string Role { get; set; } = string.Empty;

        /// <summary>
        /// True for the project every tool works on.
        /// </summary>
        [JsonProperty("usedByTools")]
        public bool UsedByTools { get; set; }
    }

    /// <summary>
    /// A reference (secondary) project open in the attached TIA Portal, with its devices.
    /// </summary>
    public class ReferenceProjectInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// "secondary", or "unknown" when TIA Portal does not say whether the project is primary.
        /// </summary>
        [JsonProperty("role")]
        public string Role { get; set; } = string.Empty;

        [JsonProperty("devices")]
        public List<ReferenceDeviceInfo> Devices { get; set; } = new List<ReferenceDeviceInfo>();

        /// <summary>
        /// Problems while reading the project, such as devices that could not be read.
        /// </summary>
        [JsonProperty("messages", NullValueHandling = NullValueHandling.Ignore)]
        public List<string>? Messages { get; set; }
    }

    /// <summary>
    /// A device of a reference project.
    /// </summary>
    public class ReferenceDeviceInfo
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Device group path; empty for ungrouped devices.
        /// </summary>
        [JsonProperty("groupPath")]
        public string GroupPath { get; set; } = string.Empty;

        /// <summary>
        /// Name of the device's PLC software, or null when the device has none.
        /// </summary>
        [JsonProperty("plcSoftware")]
        public string? PlcSoftware { get; set; }

        /// <summary>
        /// Software Units of the PLC software; empty when the CPU has none.
        /// </summary>
        [JsonProperty("softwareUnits")]
        public List<string> SoftwareUnits { get; set; } = new List<string>();
    }
}
