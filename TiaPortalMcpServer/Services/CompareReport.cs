using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaPortalMcpServer.Models;

namespace TiaPortalMcpServer.Services
{
    /// <summary>
    /// One element of a TIA Portal compare result: Openness' CompareResultElement as plain values.
    /// </summary>
    public sealed class CompareNode
    {
        public CompareNode(string leftName, string rightName, string state, string detail)
        {
            LeftName = leftName ?? string.Empty;
            RightName = rightName ?? string.Empty;
            State = state ?? string.Empty;
            Detail = detail ?? string.Empty;
        }

        /// <summary>
        /// Name in the open project; empty when the element is missing there.
        /// </summary>
        public string LeftName { get; }

        /// <summary>
        /// Name in the reference project; empty when the element is missing there.
        /// </summary>
        public string RightName { get; }

        /// <summary>
        /// Name of the CompareResultState member, such as "ObjectsDifferent".
        /// </summary>
        public string State { get; }

        public string Detail { get; }

        public List<CompareNode> Children { get; } = new List<CompareNode>();

        /// <summary>
        /// The name used in paths: the left name, or the right name when the element is missing on the left.
        /// </summary>
        public string DisplayName => LeftName.Length > 0 ? LeftName : RightName;
    }

    /// <summary>
    /// Writes a compare result as a deterministic JSON file with one line per element, and summarizes it.
    /// References no Siemens types, so it can be tested with plain values.
    /// </summary>
    /// <remarks>
    /// Elements are written depth first; the children of each element are sorted by name, so the file does not depend
    /// on the order TIA Portal returns them in. A folder whose contents are identical is written as one line without its
    /// contents. Each element line holds path, state, left, right and detail, in that order. Output is UTF-8 without
    /// BOM with LF line endings and holds no timestamps, so comparing the same projects again gives the same bytes.
    /// </remarks>
    public static class CompareReport
    {
        /// <summary>
        /// Value of the "@format" key; changes when the layout changes.
        /// </summary>
        public const string Format = "tia-portal-mcp/compare/1";

        public const string FolderContentsIdentical = "FolderContentsIdentical";
        public const string ObjectsDifferent = "ObjectsDifferent";
        public const string LeftMissing = "LeftMissing";
        public const string RightMissing = "RightMissing";
        public const string FolderContainsDifferencesOwnStateDifferent = "FolderContainsDifferencesOwnStateDifferent";
        public const string FolderContentEqualOwnStateDifferent = "FolderContentEqualOwnStateDifferent";

        /// <summary>
        /// Builds the file content and the summary. <paramref name="parentPath"/> is put in front of the root's path,
        /// for a subtree of a larger result (such as one Software Unit); empty for a whole result.
        /// <paramref name="maxListed"/> caps each path list of the summary.
        /// </summary>
        public static (string Content, CompareSummary Summary) Build(string kind, CompareSide left, CompareSide right, CompareNode root, string parentPath, int maxListed)
        {
            var elements = new List<(string Path, CompareNode Node)>();
            Collect(root, parentPath ?? string.Empty, elements);

            var summary = new CompareSummary { Kind = kind, Left = left, Right = right };
            foreach (var element in elements)
            {
                summary.Counts.TryGetValue(element.Node.State, out var count);
                summary.Counts[element.Node.State] = count + 1;

                var list = ListFor(summary, element.Node.State);
                if (list == null)
                {
                    continue;
                }

                if (list.Count < maxListed)
                {
                    list.Add(element.Path);
                }
                else
                {
                    summary.Truncated = true;
                }
            }

            var text = new StringBuilder();
            text.Append("{\n");
            text.Append("  \"@format\": ").Append(JsonConvert.ToString(Format)).Append(",\n");
            text.Append("  \"kind\": ").Append(JsonConvert.ToString(kind)).Append(",\n");
            text.Append("  \"left\": ").Append(JsonConvert.SerializeObject(left, Formatting.None)).Append(",\n");
            text.Append("  \"right\": ").Append(JsonConvert.SerializeObject(right, Formatting.None)).Append(",\n");
            text.Append("  \"counts\": ").Append(JsonConvert.SerializeObject(summary.Counts, Formatting.None)).Append(",\n");
            if (elements.Count == 0)
            {
                text.Append("  \"elements\": []\n");
            }
            else
            {
                text.Append("  \"elements\": [\n");
                for (var i = 0; i < elements.Count; i++)
                {
                    text.Append("    ").Append(ElementLine(elements[i].Path, elements[i].Node));
                    text.Append(i < elements.Count - 1 ? ",\n" : "\n");
                }

                text.Append("  ]\n");
            }

            text.Append("}\n");
            return (text.ToString(), summary);
        }

        /// <summary>
        /// Joins a parent path and a name with '/'.
        /// </summary>
        public static string CombinePath(string parentPath, string name)
        {
            return string.IsNullOrEmpty(parentPath) ? name : parentPath + "/" + name;
        }

        /// <summary>
        /// Sorts siblings by name so the output does not depend on the order TIA Portal returns them in.
        /// </summary>
        public static int CompareSiblings(CompareNode a, CompareNode b)
        {
            var result = string.CompareOrdinal(a.DisplayName, b.DisplayName);
            if (result == 0)
            {
                result = string.CompareOrdinal(a.LeftName, b.LeftName);
            }

            if (result == 0)
            {
                result = string.CompareOrdinal(a.RightName, b.RightName);
            }

            if (result == 0)
            {
                result = string.CompareOrdinal(a.State, b.State);
            }

            return result == 0 ? string.CompareOrdinal(a.Detail, b.Detail) : result;
        }

        private static void Collect(CompareNode node, string parentPath, List<(string Path, CompareNode Node)> elements)
        {
            var path = CombinePath(parentPath, node.DisplayName);
            elements.Add((path, node));
            if (node.State == FolderContentsIdentical)
            {
                return;
            }

            var children = new List<CompareNode>(node.Children);
            children.Sort(CompareSiblings);
            foreach (var child in children)
            {
                Collect(child, path, elements);
            }
        }

        private static List<string>? ListFor(CompareSummary summary, string state)
        {
            switch (state)
            {
                case ObjectsDifferent:
                case FolderContainsDifferencesOwnStateDifferent:
                case FolderContentEqualOwnStateDifferent:
                    return summary.Different;
                case LeftMissing:
                    return summary.LeftMissing;
                case RightMissing:
                    return summary.RightMissing;
                default:
                    return null;
            }
        }

        private static string ElementLine(string path, CompareNode node)
        {
            var line = new JObject
            {
                ["path"] = path,
                ["state"] = node.State,
                ["left"] = node.LeftName,
                ["right"] = node.RightName,
                ["detail"] = node.Detail.Replace("\r\n", "\n").Trim()
            };
            return line.ToString(Formatting.None);
        }
    }
}
