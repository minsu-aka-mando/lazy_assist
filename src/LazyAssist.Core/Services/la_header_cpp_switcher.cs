using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LazyAssist.Core.Services
{
    public class HeaderCppSwitcher
    {
        private static readonly string[] HeaderExtensions = { ".h", ".hpp", ".hxx", ".hh", ".inl" };
        private static readonly string[] SourceExtensions = { ".cpp", ".c", ".cc", ".cxx" };

        public static bool IsHeaderFile(string filePath)
        {
            var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            return !string.IsNullOrEmpty(ext) && HeaderExtensions.Contains(ext);
        }

        public static bool IsSourceFile(string filePath)
        {
            var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            return !string.IsNullOrEmpty(ext) && SourceExtensions.Contains(ext);
        }

        public string? GetCounterpartFilePath(string currentFilePath, Func<string, bool>? fileExists = null)
        {
            if (string.IsNullOrWhiteSpace(currentFilePath))
                return null;

            fileExists ??= File.Exists;

            var dir = Path.GetDirectoryName(currentFilePath);
            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(currentFilePath);
            var ext = Path.GetExtension(currentFilePath)?.ToLowerInvariant();

            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(fileNameWithoutExt) || string.IsNullOrEmpty(ext))
                return null;

            var targetExtensions = HeaderExtensions.Contains(ext) ? SourceExtensions : HeaderExtensions;

            foreach (var targetExt in targetExtensions)
            {
                var candidate = Path.Combine(dir, fileNameWithoutExt + targetExt);
                if (fileExists(candidate))
                {
                    return candidate;
                }
            }

            var siblingDirs = GetSiblingDirectoriesToSearch(dir, HeaderExtensions.Contains(ext));
            foreach (var siblingDir in siblingDirs)
            {
                if (!Directory.Exists(siblingDir) && fileExists == File.Exists)
                    continue;

                foreach (var targetExt in targetExtensions)
                {
                    var candidate = Path.Combine(siblingDir, fileNameWithoutExt + targetExt);
                    if (fileExists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private static List<string> GetSiblingDirectoriesToSearch(string currentDir, bool isHeader)
        {
            var results = new List<string>();
            var parent = Directory.GetParent(currentDir)?.FullName;

            if (string.IsNullOrEmpty(parent))
                return results;

            string[] targetDirNames = isHeader
                ? new[] { "src", "source", "sources", "Source Files" }
                : new[] { "include", "inc", "includes", "Header Files" };

            foreach (var dirName in targetDirNames)
            {
                var directSibling = Path.Combine(parent, dirName);
                results.Add(directSibling);
            }

            return results;
        }
    }
}
