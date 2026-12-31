using System.Collections.Generic;

namespace KillerShell.Tools
{
    internal sealed class StorageReportNode
    {
        internal StorageReportNode(string name, string path, long size, bool isDirectory)
        {
            Name = name; Path = path; Size = size; IsDirectory = isDirectory;
        }

        internal string Name { get; }
        internal string Path { get; }
        internal long Size { get; }
        internal bool IsDirectory { get; }
        internal List<StorageReportNode> Children { get; } = [];
    }

    internal sealed class StorageReport
    {
        internal StorageReport(string scanRoot, string viewRoot, long totalSize, int depthLimit,
                               long minimumSize, bool colorByFolder, StorageReportNode root,
                               bool truncated = false, int skippedDirectories = 0,
                               int branch = -1, long[]? kindBytes = null)
        {
            Branch = branch; KindBytes = kindBytes;
            ScanRoot = scanRoot; ViewRoot = viewRoot; TotalSize = totalSize;
            DepthLimit = depthLimit; MinimumSize = minimumSize;
            ColorByFolder = colorByFolder; Root = root;
            Truncated = truncated; SkippedDirectories = skippedDirectories;
        }

        /// <summary>The scan stopped early (a time limit, the entry cap or a cancel), so the figures are partial.</summary>
        internal bool Truncated { get; }
        /// <summary>Folders the scan could not read and left out.</summary>
        internal int SkippedDirectories { get; }

        internal string ScanRoot { get; }
        internal string ViewRoot { get; }
        internal long TotalSize { get; }
        internal int DepthLimit { get; }
        internal long MinimumSize { get; }
        internal bool ColorByFolder { get; }
        internal StorageReportNode Root { get; }
        /// <summary>The top folder the view lies in, as its place under the scan root, so it keeps its color. Below 0 the view is the scan root.</summary>
        internal int Branch { get; }
        /// <summary>The view's bytes by kind, with those the smallest size hides. Without it they are counted from the tree.</summary>
        internal long[]? KindBytes { get; }
    }
}
