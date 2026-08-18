using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LazyAssist.Core.Database;
using LazyAssist.Core.Models;
using LazyAssist.Core.Parser;

namespace LazyAssist.Core.Services
{
    public class SymbolIndexerService
    {
        private readonly SymbolDatabase _database;
        private readonly CppParser _cppParser;
        private readonly CsParser _csParser;
        private readonly HeaderCppSwitcher _switcher;
        private readonly ProfilerService _profiler;

        private readonly HashSet<string> _additionalIncludeDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public SymbolIndexerService(SymbolDatabase database, ProfilerService? profiler = null)
        {
            _database = database ?? throw new ArgumentNullException(nameof(database));
            _profiler = profiler ?? new ProfilerService();
            _cppParser = new CppParser();
            _csParser = new CsParser();
            _switcher = new HeaderCppSwitcher();

            // Register standard system/SDK fallback paths if available
            RegisterDefaultSdkPaths();
        }

        public SymbolDatabase Database => _database;
        public ProfilerService Profiler => _profiler;

        public void AddIncludeDirectories(IEnumerable<string> directories)
        {
            if (directories == null) return;
            lock (_additionalIncludeDirectories)
            {
                foreach (var dir in directories)
                {
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                    {
                        _additionalIncludeDirectories.Add(dir);
                    }
                }
            }
        }

        private void RegisterDefaultSdkPaths()
        {
            try
            {
                // Typical MSVC / ATL / MFC / Windows SDK search locations
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

                var searchRoots = new[] { programFiles, programFilesX86, @"C:\Program Files\Microsoft Visual Studio", @"C:\Program Files (x86)\Microsoft Visual Studio", @"C:\Program Files (x86)\Windows Kits\10\Include" };

                foreach (var root in searchRoots)
                {
                    if (Directory.Exists(root))
                    {
                        _additionalIncludeDirectories.Add(root);
                    }
                }
            }
            catch
            {
            }
        }

        public List<string> ExtractIncludes(string filePath, string? content = null)
        {
            if (IsCsFile(filePath)) return new List<string>();
            content ??= File.Exists(filePath) ? File.ReadAllText(filePath) : null;
            if (string.IsNullOrEmpty(content)) return new List<string>();
            return _cppParser.ExtractIncludes(content!);
        }

        private readonly ConcurrentDictionary<string, string?> _includePathCache = new ConcurrentDictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        public string? ResolveIncludeFilePath(string currentFilePath, string includeName)
        {
            if (string.IsNullOrWhiteSpace(includeName)) return null;

            string cacheKey = $"{Path.GetDirectoryName(currentFilePath)}|{includeName}";
            if (_includePathCache.TryGetValue(cacheKey, out var cachedPath))
            {
                return cachedPath;
            }

            // 1. Check relative to current file directory
            string currentDir = Path.GetDirectoryName(currentFilePath) ?? string.Empty;
            if (!string.IsNullOrEmpty(currentDir))
            {
                string localPath = Path.Combine(currentDir, includeName);
                if (File.Exists(localPath))
                {
                    string full = Path.GetFullPath(localPath);
                    _includePathCache[cacheKey] = full;
                    return full;
                }
            }

            // 2. Direct path check against candidate directories (registered additional include directories & SDKs)
            List<string> candidateDirs;
            lock (_additionalIncludeDirectories)
            {
                candidateDirs = _additionalIncludeDirectories.ToList();
            }

            foreach (var dir in candidateDirs)
            {
                try
                {
                    string target = Path.Combine(dir, includeName);
                    if (File.Exists(target))
                    {
                        string full = Path.GetFullPath(target);
                        _includePathCache[cacheKey] = full;
                        return full;
                    }
                }
                catch
                {
                }
            }

            // 3. Check common sibling/parent include directories (include, inc, Common, Shared, Public)
            if (!string.IsNullOrEmpty(currentDir))
            {
                var dirInfo = new DirectoryInfo(currentDir);
                for (int depth = 0; depth < 4 && dirInfo != null; depth++, dirInfo = dirInfo.Parent)
                {
                    foreach (var incFolder in new[] { "include", "inc", "includes", "Common", "Shared", "Public", "Header Files" })
                    {
                        try
                        {
                            string candidateDir = Path.Combine(dirInfo.FullName, incFolder);
                            if (Directory.Exists(candidateDir))
                            {
                                string target = Path.Combine(candidateDir, includeName);
                                if (File.Exists(target))
                                {
                                    string full = Path.GetFullPath(target);
                                    _includePathCache[cacheKey] = full;
                                    AddIncludeDirectories(new[] { candidateDir });
                                    return full;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }

            _includePathCache[cacheKey] = null;
            return null;
        }

        public static List<string> ExtractIncludeDirectoriesFromVcxproj(string vcxprojPath, string solutionDir = "")
        {
            var dirs = new List<string>();
            if (string.IsNullOrWhiteSpace(vcxprojPath) || !File.Exists(vcxprojPath))
                return dirs;

            try
            {
                string projectDir = Path.GetDirectoryName(vcxprojPath) ?? string.Empty;
                string content = File.ReadAllText(vcxprojPath);

                var regex = new Regex(@"<(?:AdditionalIncludeDirectories|IncludePath)>(?<paths>[^<]+)</(?:AdditionalIncludeDirectories|IncludePath)>", RegexOptions.IgnoreCase);
                var matches = regex.Matches(content);

                foreach (Match match in matches)
                {
                    string pathsRaw = match.Groups["paths"].Value;
                    var splitPaths = pathsRaw.Split(';');
                    foreach (var rawPart in splitPaths)
                    {
                        string part = rawPart.Trim();
                        if (string.IsNullOrEmpty(part) || part.StartsWith("%(") || part.Contains("$("))
                        {
                            part = part.Replace("$(ProjectDir)", projectDir + Path.DirectorySeparatorChar)
                                       .Replace("$(SolutionDir)", solutionDir + Path.DirectorySeparatorChar)
                                       .Replace("$(MSBuildProjectDirectory)", projectDir + Path.DirectorySeparatorChar);
                        }

                        if (string.IsNullOrWhiteSpace(part) || part.Contains("$("))
                            continue;

                        try
                        {
                            string fullPath = Path.IsPathRooted(part) ? Path.GetFullPath(part) : Path.GetFullPath(Path.Combine(projectDir, part));
                            if (Directory.Exists(fullPath))
                            {
                                dirs.Add(fullPath);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return dirs.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool IsCsFile(string filePath)
        {
            var ext = Path.GetExtension(filePath)?.ToLowerInvariant();
            return ext == ".cs";
        }

        public static bool IsSupportedFile(string filePath)
        {
            return IsCsFile(filePath) || HeaderCppSwitcher.IsHeaderFile(filePath) || HeaderCppSwitcher.IsSourceFile(filePath);
        }

        public bool IndexFile(string filePath, string? content = null, bool force = false)
        {
            return IndexFile(filePath, content, force, out _);
        }

        public bool IndexFile(string filePath, string? content, bool force, out int symbolCount)
        {
            symbolCount = 0;
            if (string.IsNullOrWhiteSpace(filePath))
                return false;

            if (!IsSupportedFile(filePath))
                return false;

            content ??= File.Exists(filePath) ? File.ReadAllText(filePath) : null;
            if (content == null)
                return false;

            string contentHash = ComputeContentHash(content);

            if (!force)
            {
                var existingInfo = _database.GetFileIndexInfo(filePath);
                if (existingInfo != null && string.Equals(existingInfo.ContentHash, contentHash, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            var sw = Stopwatch.StartNew();
            List<SymbolItem> symbols = IsCsFile(filePath)
                ? _csParser.Parse(filePath, content)
                : _cppParser.Parse(filePath, content);
            sw.Stop();

            _database.UpsertFileSymbols(filePath, contentHash, symbols);
            symbolCount = symbols.Count;
            return true;
        }

        public int IndexDirectory(string directoryPath, Action<string>? onFileIndexed = null)
        {
            if (!Directory.Exists(directoryPath))
                return 0;

            int indexedCount = 0;
            var files = Directory.EnumerateFiles(directoryPath, "*.*", SearchOption.AllDirectories)
                .Where(IsSupportedFile);

            foreach (var file in files)
            {
                if (IndexFile(file))
                {
                    indexedCount++;
                    onFileIndexed?.Invoke(file);
                }
            }

            return indexedCount;
        }

        public SymbolItem? FindDefinition(string symbolName, string? currentFilePath = null, int currentLineNumber = -1)
        {
            if (string.IsNullOrWhiteSpace(symbolName))
                return null;

            var sw = Stopwatch.StartNew();

            string targetName = symbolName;
            string? targetScope = null;
            if (symbolName.Contains("::"))
            {
                int lastIdx = symbolName.LastIndexOf("::", StringComparison.Ordinal);
                targetScope = symbolName.Substring(0, lastIdx);
                targetName = symbolName.Substring(lastIdx + 2);
            }

            var candidates = _database.GetSymbolsByName(targetName);
            if (candidates.Count == 0 && targetName != symbolName)
            {
                candidates = _database.GetSymbolsByName(symbolName);
            }

            if (candidates.Count == 0)
            {
                sw.Stop();
                _profiler.RecordQuery(sw.Elapsed.TotalMilliseconds);
                return null;
            }

            // If scope is explicitly given (e.g. CFormView::Dump), filter by matching Scope
            if (!string.IsNullOrEmpty(targetScope))
            {
                var scopedMatches = candidates
                    .Where(s => !string.IsNullOrEmpty(s.Scope) &&
                               (s.Scope.Equals(targetScope, StringComparison.OrdinalIgnoreCase) ||
                                s.Scope.EndsWith("::" + targetScope, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (scopedMatches.Count > 0)
                {
                    candidates = scopedMatches;
                }
            }

            // Exclude current cursor line if multiple candidates exist (prevent jumping to self)
            var otherCandidates = candidates
                .Where(s => !(string.Equals(s.FilePath, currentFilePath, StringComparison.OrdinalIgnoreCase) &&
                              s.LineNumber == currentLineNumber))
                .ToList();

            if (otherCandidates.Count > 0)
            {
                candidates = otherCandidates;
            }

            // Prefer Declarations for Go To Definition (e.g. In header file), then Definitions/Classes
            var preferredList = candidates
                .OrderBy(s => GetDefinitionPriority(s.Kind, s.FilePath))
                .ToList();

            SymbolItem? result = null;

            if (!string.IsNullOrEmpty(currentFilePath))
            {
                var counterpart = _switcher.GetCounterpartFilePath(currentFilePath!);

                var localMatch = preferredList.FirstOrDefault(s =>
                    string.Equals(s.FilePath, counterpart, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.FilePath, currentFilePath, StringComparison.OrdinalIgnoreCase));

                if (localMatch != null)
                {
                    result = localMatch;
                }
            }

            result ??= preferredList.First();

            sw.Stop();
            _profiler.RecordQuery(sw.Elapsed.TotalMilliseconds);
            return result;
        }

        public SymbolItem? FindImplementation(string symbolName, string? currentFilePath = null, int currentLineNumber = -1)
        {
            if (string.IsNullOrWhiteSpace(symbolName))
                return null;

            var sw = Stopwatch.StartNew();

            string targetName = symbolName;
            string? targetScope = null;
            if (symbolName.Contains("::"))
            {
                int lastIdx = symbolName.LastIndexOf("::", StringComparison.Ordinal);
                targetScope = symbolName.Substring(0, lastIdx);
                targetName = symbolName.Substring(lastIdx + 2);
            }

            var candidates = _database.GetSymbolsByName(targetName);
            if (candidates.Count == 0 && targetName != symbolName)
            {
                candidates = _database.GetSymbolsByName(symbolName);
            }

            if (candidates.Count == 0)
            {
                sw.Stop();
                _profiler.RecordQuery(sw.Elapsed.TotalMilliseconds);
                return null;
            }

            if (!string.IsNullOrEmpty(targetScope))
            {
                var scopedMatches = candidates
                    .Where(s => !string.IsNullOrEmpty(s.Scope) &&
                               (s.Scope.Equals(targetScope, StringComparison.OrdinalIgnoreCase) ||
                                s.Scope.EndsWith("::" + targetScope, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (scopedMatches.Count > 0)
                {
                    candidates = scopedMatches;
                }
            }

            var otherCandidates = candidates
                .Where(s => !(string.Equals(s.FilePath, currentFilePath, StringComparison.OrdinalIgnoreCase) &&
                              s.LineNumber == currentLineNumber))
                .ToList();

            if (otherCandidates.Count > 0)
            {
                candidates = otherCandidates;
            }

            // 1. Give highest priority to actual FunctionDefinition in source files (.cpp/.c)
            var funcDefs = candidates
                .Where(s => s.Kind == SymbolKind.FunctionDefinition)
                .OrderBy(s => GetImplementationPriority(s.Kind, s.FilePath))
                .ToList();

            SymbolItem? result = null;

            if (!string.IsNullOrEmpty(currentFilePath))
            {
                var counterpart = _switcher.GetCounterpartFilePath(currentFilePath!);

                // Priority 1: FunctionDefinition in the counterpart (.cpp) file
                if (funcDefs.Count > 0 && !string.IsNullOrEmpty(counterpart))
                {
                    result = funcDefs.FirstOrDefault(s => string.Equals(s.FilePath, counterpart, StringComparison.OrdinalIgnoreCase));
                }

                // Priority 2: Any FunctionDefinition in a source file (.cpp)
                result ??= funcDefs.FirstOrDefault(s => HeaderCppSwitcher.IsSourceFile(s.FilePath));

                // Priority 3: Any FunctionDefinition anywhere
                result ??= funcDefs.FirstOrDefault();

                // Priority 4: Non-definition symbol in counterpart file
                if (result == null && !string.IsNullOrEmpty(counterpart))
                {
                    result = candidates.FirstOrDefault(s => string.Equals(s.FilePath, counterpart, StringComparison.OrdinalIgnoreCase));
                }
            }

            // Priority 5: Fallback to best candidate by implementation priority
            result ??= candidates.OrderBy(s => GetImplementationPriority(s.Kind, s.FilePath)).FirstOrDefault();

            sw.Stop();
            _profiler.RecordQuery(sw.Elapsed.TotalMilliseconds);
            return result;
        }

        private static int GetDefinitionPriority(SymbolKind kind, string filePath)
        {
            bool isHeader = HeaderCppSwitcher.IsHeaderFile(filePath);
            return kind switch
            {
                SymbolKind.Variable when isHeader => 1,
                SymbolKind.Field when isHeader => 1,
                SymbolKind.FunctionDeclaration when isHeader => 1,
                SymbolKind.Variable => 2,
                SymbolKind.Field => 2,
                SymbolKind.Class => 3,
                SymbolKind.Struct => 4,
                SymbolKind.Interface => 5,
                SymbolKind.FunctionDeclaration => 6,
                SymbolKind.FunctionDefinition => 7,
                _ => 10
            };
        }

        private static int GetImplementationPriority(SymbolKind kind, string filePath)
        {
            bool isSource = HeaderCppSwitcher.IsSourceFile(filePath);
            return kind switch
            {
                SymbolKind.FunctionDefinition when isSource => 1,
                SymbolKind.Variable when isSource => 1,
                SymbolKind.Field when isSource => 1,
                SymbolKind.FunctionDefinition => 2,
                SymbolKind.Variable => 3,
                SymbolKind.Field => 3,
                SymbolKind.Class => 4,
                SymbolKind.Struct => 5,
                SymbolKind.FunctionDeclaration => 6,
                _ => 10
            };
        }

        private static string ComputeContentHash(string text)
        {
            using var md5 = MD5.Create();
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            byte[] hash = md5.ComputeHash(bytes);
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }
}
