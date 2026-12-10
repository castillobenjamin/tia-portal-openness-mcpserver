using System;
using System.Collections.Generic;
using Siemens.Engineering.Compare;

namespace TiaPortalMcpServer.Services
{
    /// <summary>
    /// Reads an Openness compare result into <see cref="CompareNode"/>s.
    /// </summary>
    public static class CompareResultReader
    {
        /// <summary>
        /// Reads an element and everything below it, except the contents of folders whose contents are identical
        /// (<see cref="CompareReport"/> writes those as one line).
        /// </summary>
        public static CompareNode Read(CompareResultElement element)
        {
            var node = new CompareNode(Text(() => element.LeftName), Text(() => element.RightName), element.ComparisonResult.ToString(), Text(() => element.DetailedInformation));
            if (node.State == CompareReport.FolderContentsIdentical)
            {
                return node;
            }

            foreach (CompareResultElement child in element.Elements)
            {
                node.Children.Add(Read(child));
            }

            return node;
        }

        /// <summary>
        /// Finds the element named <paramref name="name"/> (on either side) below the root, breadth first and at most
        /// <paramref name="maxDepth"/> levels down, reading only names. Returns it with the path of its parent, or null
        /// and the paths looked at in <paramref name="visited"/>.
        /// </summary>
        public static (CompareResultElement? Element, string ParentPath) FindByName(CompareResultElement root, string name, int maxDepth, List<string> visited)
        {
            var rootPath = DisplayName(root);
            var queue = new Queue<(CompareResultElement Element, string Path, int Depth)>();
            queue.Enqueue((root, rootPath, 0));
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current.Depth >= maxDepth)
                {
                    continue;
                }

                foreach (CompareResultElement child in current.Element.Elements)
                {
                    var left = Text(() => child.LeftName);
                    var right = Text(() => child.RightName);
                    if (string.Equals(left, name, StringComparison.Ordinal) || string.Equals(right, name, StringComparison.Ordinal))
                    {
                        return (child, current.Path);
                    }

                    var path = CompareReport.CombinePath(current.Path, left.Length > 0 ? left : right);
                    visited.Add(path);
                    queue.Enqueue((child, path, current.Depth + 1));
                }
            }

            return (null, string.Empty);
        }

        private static string DisplayName(CompareResultElement element)
        {
            var left = Text(() => element.LeftName);
            return left.Length > 0 ? left : Text(() => element.RightName);
        }

        private static string Text(Func<string> read)
        {
            try
            {
                return read() ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }
}
