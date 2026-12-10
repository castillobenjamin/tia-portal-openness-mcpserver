using System;
using System.Collections.Generic;

namespace TiaPortalMcpServer.Services
{
    /// <summary>
    /// What <see cref="ProjectSelection"/> needs to know about an open project.
    /// </summary>
    public sealed class ProjectCandidate
    {
        public ProjectCandidate(string name, string path, bool? isPrimary)
        {
            Name = name;
            Path = path;
            IsPrimary = isPrimary;
        }

        public string Name { get; }

        /// <summary>
        /// Full path of the project file.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Openness' IsPrimary, or null when it could not be read.
        /// </summary>
        public bool? IsPrimary { get; }
    }

    /// <summary>
    /// Picks the primary project among the projects open in TIA Portal, and finds reference (secondary) projects.
    /// References no Siemens types, so it can be tested with plain values.
    /// </summary>
    public static class ProjectSelection
    {
        /// <summary>
        /// Where a reference project must come from. Found in a live run with TIA Portal V21: a reference project opened
        /// in the user interface is not in TiaPortal.Projects.
        /// </summary>
        public const string ReferenceProjectSource = "The reference project must be open as a secondary project in the same TIA Portal, opened with projects_reference_open. Reference projects opened in the TIA Portal user interface (Reference projects > Open reference project) are not visible to Openness and cannot be used.";

        /// <summary>
        /// How protected projects can be opened as reference projects. Openness only offers UmacDelegate, a callback
        /// that must fill in user name and password itself and cannot show TIA Portal's logon dialog, so the server shows
        /// its own sign-in window when the caller allows it.
        /// </summary>
        public const string ProtectedProjectNote = "A project protected by user management (UMAC) opens only with promptForCredentials=true on projects_reference_open: the server then shows a sign-in window on this computer, and the user types user name and password there. They go from that window to TIA Portal only and are never stored, logged or sent through MCP; never ask the user for them in chat. Openness cannot show TIA Portal's own logon dialog.";

        /// <summary>
        /// Returns the index of the primary project, or -1 when there is none. Takes the project that reports itself as
        /// primary; when none does, the one at the TIA Portal process's project path unless it reports itself as
        /// secondary; when there is still none, a single project whose open mode cannot be read. Never takes a project
        /// only because it comes first.
        /// </summary>
        public static int SelectPrimary(IReadOnlyList<ProjectCandidate> projects, string? processProjectPath)
        {
            for (var i = 0; i < projects.Count; i++)
            {
                if (projects[i].IsPrimary == true)
                {
                    return i;
                }
            }

            if (!string.IsNullOrWhiteSpace(processProjectPath))
            {
                for (var i = 0; i < projects.Count; i++)
                {
                    if (projects[i].IsPrimary != false && SamePath(projects[i].Path, processProjectPath))
                    {
                        return i;
                    }
                }
            }

            return projects.Count == 1 && projects[0].IsPrimary == null ? 0 : -1;
        }

        /// <summary>
        /// True when <paramref name="reference"/> names the project: its project file, its project directory, or its
        /// name (case-insensitive).
        /// </summary>
        public static bool Matches(ProjectCandidate project, string reference)
        {
            if (string.IsNullOrWhiteSpace(reference))
            {
                return false;
            }

            var trimmed = reference.Trim();
            if (string.Equals(project.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (SamePath(project.Path, trimmed))
            {
                return true;
            }

            var directory = SafeDirectoryName(project.Path);
            return directory != null && SamePath(directory, trimmed);
        }

        /// <summary>
        /// Compares two file system paths after making them absolute, ignoring case and trailing separators.
        /// </summary>
        public static bool SamePath(string? left, string? right)
        {
            var a = Normalize(left);
            var b = Normalize(right);
            return a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static string? Normalize(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            try
            {
                return System.IO.Path.GetFullPath(path!.Trim()).TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string? SafeDirectoryName(string path)
        {
            try
            {
                return System.IO.Path.GetDirectoryName(path);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
