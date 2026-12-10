using System.Collections.Generic;
using TiaPortalMcpServer.Services;
using Xunit;

namespace TiaPortalMcpServer.Tests
{
    [Trait("Category", "Unit")]
    public class ProjectSelectionTests
    {
        private const string PrimaryPath = @"C:\Projects\Consolidated\Consolidated.ap21";
        private const string ReferencePath = @"C:\Projects\Line_1104\Line_1104.ap21";

        [Fact]
        public void SelectPrimary_secondary_listed_first_takes_the_primary()
        {
            var projects = new List<ProjectCandidate>
            {
                new ProjectCandidate("Line_1104", ReferencePath, false),
                new ProjectCandidate("Consolidated", PrimaryPath, true)
            };

            Assert.Equal(1, ProjectSelection.SelectPrimary(projects, null));
        }

        [Fact]
        public void SelectPrimary_open_mode_unreadable_uses_process_project_path()
        {
            var projects = new List<ProjectCandidate>
            {
                new ProjectCandidate("Line_1104", ReferencePath, null),
                new ProjectCandidate("Consolidated", PrimaryPath, null)
            };

            Assert.Equal(1, ProjectSelection.SelectPrimary(projects, PrimaryPath.ToUpperInvariant()));
        }

        [Fact]
        public void SelectPrimary_never_takes_a_secondary_project_at_the_process_path()
        {
            var projects = new List<ProjectCandidate>
            {
                new ProjectCandidate("Line_1104", ReferencePath, false)
            };

            Assert.Equal(-1, ProjectSelection.SelectPrimary(projects, ReferencePath));
        }

        [Fact]
        public void SelectPrimary_several_projects_without_open_mode_or_path_takes_none()
        {
            var projects = new List<ProjectCandidate>
            {
                new ProjectCandidate("Line_1104", ReferencePath, null),
                new ProjectCandidate("Consolidated", PrimaryPath, null)
            };

            Assert.Equal(-1, ProjectSelection.SelectPrimary(projects, null));
        }

        [Fact]
        public void SelectPrimary_single_project_without_open_mode_is_taken()
        {
            var projects = new List<ProjectCandidate> { new ProjectCandidate("Consolidated", PrimaryPath, null) };

            Assert.Equal(0, ProjectSelection.SelectPrimary(projects, null));
        }

        [Fact]
        public void SelectPrimary_no_projects_takes_none()
        {
            Assert.Equal(-1, ProjectSelection.SelectPrimary(new List<ProjectCandidate>(), PrimaryPath));
        }

        [Theory]
        [InlineData(ReferencePath)]
        [InlineData(@"c:\projects\line_1104\LINE_1104.AP21")]
        [InlineData(@"C:\Projects\Line_1104")]
        [InlineData(@"C:\Projects\Line_1104\")]
        [InlineData("Line_1104")]
        [InlineData(" line_1104 ")]
        public void Matches_file_directory_or_name(string reference)
        {
            var project = new ProjectCandidate("Line_1104", ReferencePath, false);

            Assert.True(ProjectSelection.Matches(project, reference));
        }

        [Theory]
        [InlineData("")]
        [InlineData("Line")]
        [InlineData(@"C:\Projects")]
        [InlineData(@"C:\Projects\Consolidated\Consolidated.ap21")]
        public void Matches_rejects_other_projects(string reference)
        {
            var project = new ProjectCandidate("Line_1104", ReferencePath, false);

            Assert.False(ProjectSelection.Matches(project, reference));
        }
    }
}
