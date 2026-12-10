using System.Collections.Generic;
using Newtonsoft.Json;

namespace TiaPortalMcpServer.Models
{
    /// <summary>
    /// Result of blocks_delete: the block and, for a function block, its instance DBs.
    /// </summary>
    public class BlockDeleteResult
    {
        [JsonProperty("dryRun")]
        public bool DryRun { get; set; }

        [JsonProperty("block")]
        public BlockDeleteItem Block { get; set; } = new BlockDeleteItem();

        /// <summary>
        /// Every single-instance DB of the block (function blocks only); <see cref="BlockDeleteItem.Deleted"/> says whether it was removed.
        /// </summary>
        [JsonProperty("instanceDbs")]
        public List<BlockDeleteItem> InstanceDbs { get; set; } = new List<BlockDeleteItem>();

        [JsonProperty("messages")]
        public List<string> Messages { get; set; } = new List<string>();
    }

    /// <summary>
    /// One block that blocks_delete deleted, or would delete in a dry run.
    /// </summary>
    public class BlockDeleteItem
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Openness block class, such as "FB", "FC", "OB", "GlobalDB", "InstanceDB" or "ArrayDB".
        /// </summary>
        [JsonProperty("type")]
        public string Type { get; set; } = string.Empty;

        [JsonProperty("number")]
        public int Number { get; set; }

        /// <summary>
        /// Block group path below "Program blocks"; empty for blocks directly in it.
        /// </summary>
        [JsonProperty("groupPath")]
        public string GroupPath { get; set; } = string.Empty;

        [JsonProperty("deleted")]
        public bool Deleted { get; set; }
    }
}
