using System.IO;
using Newtonsoft.Json.Linq;
using TiaPortalMcpServer.Models;
using TiaPortalMcpServer.Services;
using Xunit;

namespace TiaPortalMcpServer.Tests
{
    [Trait("Category", "Unit")]
    public class CompareReportTests
    {
        private static readonly CompareSide Left = new CompareSide { Project = "Consolidated", Device = "PLC_1" };
        private static readonly CompareSide Right = new CompareSide { Project = "Line_1104", Device = "PLC_1" };

        private static CompareNode Tree(bool reversed)
        {
            var root = new CompareNode("PLC_1", "PLC_1", "FolderContentsDifferent", string.Empty);
            var blocks = new CompareNode("Program blocks", "Program blocks", "FolderContentsDifferent", string.Empty);
            var children = new[]
            {
                new CompareNode("10_UdpCommCyclicInterrupt", "10_UdpCommCyclicInterrupt", "ObjectsIdentical", string.Empty),
                new CompareNode("11_LogServer", string.Empty, "RightMissing", string.Empty),
                new CompareNode(string.Empty, "33_HmiBotPacked", "LeftMissing", string.Empty),
                new CompareNode("Main", "Main", "ObjectsDifferent", "Interface\r\nchanged ")
            };
            if (reversed)
            {
                System.Array.Reverse(children);
            }

            blocks.Children.AddRange(children);

            var types = new CompareNode("PLC data types", "PLC data types", "FolderContentsIdentical", string.Empty);
            types.Children.Add(new CompareNode("NotWritten", "NotWritten", "ObjectsIdentical", string.Empty));

            if (reversed)
            {
                root.Children.Add(types);
                root.Children.Add(blocks);
            }
            else
            {
                root.Children.Add(blocks);
                root.Children.Add(types);
            }

            return root;
        }

        [Fact]
        public void Build_is_independent_of_child_order()
        {
            var a = CompareReport.Build("software", Left, Right, Tree(false), string.Empty, 200).Content;
            var b = CompareReport.Build("software", Left, Right, Tree(true), string.Empty, 200).Content;

            Assert.Equal(a, b);
        }

        [Fact]
        public void Build_writes_one_line_per_element_and_collapses_identical_folders()
        {
            var content = CompareReport.Build("software", Left, Right, Tree(false), string.Empty, 200).Content;

            Assert.DoesNotContain("\r", content);
            Assert.EndsWith("}\n", content);
            Assert.DoesNotContain("NotWritten", content);
            Assert.Contains("{\"path\":\"PLC_1/PLC data types\",\"state\":\"FolderContentsIdentical\",\"left\":\"PLC data types\",\"right\":\"PLC data types\",\"detail\":\"\"}", content);
            Assert.Contains("{\"path\":\"PLC_1/Program blocks/33_HmiBotPacked\",\"state\":\"LeftMissing\",\"left\":\"\",\"right\":\"33_HmiBotPacked\",\"detail\":\"\"}", content);
            Assert.Contains("\"detail\":\"Interface\\nchanged\"", content);

            var json = JObject.Parse(content);
            Assert.Equal(CompareReport.Format, (string)json["@format"]);
            Assert.Equal(7, ((JArray)json["elements"]).Count);
            Assert.Equal("PLC_1/Program blocks/10_UdpCommCyclicInterrupt", (string)json["elements"][3]["path"]);
        }

        [Fact]
        public void Build_summarizes_counts_and_differences()
        {
            var summary = CompareReport.Build("software", Left, Right, Tree(false), string.Empty, 200).Summary;

            Assert.Equal(2, summary.Counts["FolderContentsDifferent"]);
            Assert.Equal(1, summary.Counts["FolderContentsIdentical"]);
            Assert.Equal(new[] { "PLC_1/Program blocks/Main" }, summary.Different);
            Assert.Equal(new[] { "PLC_1/Program blocks/33_HmiBotPacked" }, summary.LeftMissing);
            Assert.Equal(new[] { "PLC_1/Program blocks/11_LogServer" }, summary.RightMissing);
            Assert.False(summary.Truncated);
        }

        [Fact]
        public void Build_caps_path_lists()
        {
            var root = new CompareNode("PLC_1", "PLC_1", "FolderContentsDifferent", string.Empty);
            root.Children.Add(new CompareNode("A", string.Empty, "RightMissing", string.Empty));
            root.Children.Add(new CompareNode("B", string.Empty, "RightMissing", string.Empty));

            var summary = CompareReport.Build("software", Left, Right, root, string.Empty, 1).Summary;

            Assert.Equal(new[] { "PLC_1/A" }, summary.RightMissing);
            Assert.Equal(2, summary.Counts["RightMissing"]);
            Assert.True(summary.Truncated);
        }

        [Fact]
        public void Build_prefixes_parent_path_for_a_subtree()
        {
            var unit = new CompareNode("SWS_Main", "SWS_Main", "FolderContentsDifferent", string.Empty);
            unit.Children.Add(new CompareNode("CommandSelect_EM", "CommandSelect_EM", "ObjectsDifferent", string.Empty));
            var left = new CompareSide { Project = "Consolidated", Device = "PLC_1", Unit = "SWS_Main" };

            var (content, summary) = CompareReport.Build("software", left, Right, unit, "PLC_1/Software units", 200);

            Assert.Equal(new[] { "PLC_1/Software units/SWS_Main/CommandSelect_EM" }, summary.Different);
            Assert.Contains("\"left\": {\"project\":\"Consolidated\",\"device\":\"PLC_1\",\"unit\":\"SWS_Main\"}", content);
        }

        [Fact]
        public void Build_without_children_writes_root_only()
        {
            var root = new CompareNode("RIO_PHOENIX", string.Empty, "RightMissing", "Device 'RIO_PHOENIX' does not exist in reference project 'Line_1104'.");

            var (content, summary) = CompareReport.Build("hardware", Left, Right, root, string.Empty, 200);

            Assert.Equal(new[] { "RIO_PHOENIX" }, summary.RightMissing);
            Assert.Single((JArray)JObject.Parse(content)["elements"]);
        }

        [Theory]
        [InlineData("", "default.json", "default.json")]
        [InlineData("result", "default.json", "result.json")]
        [InlineData("result.yaml", "default.json", "result.yaml")]
        public void TryResolveFile_uses_name_in_export_directory(string fileName, string defaultName, string expected)
        {
            var directory = Path.GetTempPath();

            Assert.True(CompareTools.TryResolveFile(directory, fileName, defaultName, out var path, out _));
            Assert.Equal(Path.Combine(Path.GetFullPath(directory), expected), path);
        }

        [Theory]
        [InlineData(@"..\escape.json")]
        [InlineData(@"sub\result.json")]
        [InlineData("..")]
        public void TryResolveFile_rejects_directories(string fileName)
        {
            Assert.False(CompareTools.TryResolveFile(Path.GetTempPath(), fileName, "default.json", out _, out var error));
            Assert.Contains("without directory", error);
        }
    }
}
