using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using LazyAssist.Core.Models;
using LazyAssist.Core.Services;

namespace LazyAssist.Core.Parser
{
    public class CppParser
    {
        // Class member method definition (e.g. void ClassName::MethodName(args) or ClassName::ClassName(args))
        private static readonly Regex MethodHeaderRegex = new Regex(
            @"^\s*(?:(?:virtual|static|inline|explicit|constexpr|friend)\s+)*(?:[\w:\*&<>\s]+?\s+)?(?<scope>[\w:]+)::(?<name>~?[\w]+)\s*\((?<args>[^)]*)\)\s*(?:const|override|final|noexcept)?\s*(?:const|override|final|noexcept\([^)]*\))*\s*(?:->\s*[\w:\*&<>]+)?\s*(?::\s*.*)?(?<hasBrace>\{.*)?(?<hasSemi>;)?$",
            RegexOptions.Compiled);

        // Global / Namespace function signature
        private static readonly Regex FunctionHeaderRegex = new Regex(
            @"^\s*(?:(?:virtual|static|inline|explicit|constexpr|friend)\s+)*(?:[\w:\*&<>]+\s+)+(?<name>~?[\w]+)\s*\((?<args>[^)]*)\)\s*(?:const|override|final|noexcept)?\s*(?:const|override|final|noexcept\([^)]*\))*\s*(?:->\s*[\w:\*&<>]+)?\s*(?<hasBrace>\{.*)?(?<hasSemi>;)?$",
            RegexOptions.Compiled);

        private static readonly Regex ClassStructRegex = new Regex(
            @"^\s*(?:template\s*<[^>]*>\s*)?(?<type>class|struct)\s+(?:[A-Z0-9_]+_API\s+)?(?<name>[\w]+)\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex NamespaceRegex = new Regex(
            @"^\s*namespace\s+(?<name>[\w:]+)\b",
            RegexOptions.Compiled);

        private static readonly Regex MacroRegex = new Regex(
            @"^\s*#\s*define\s+(?<name>[\w]+)\b(?:\((?<args>[^)]*)\))?",
            RegexOptions.Compiled);

        private static readonly Regex VariableDeclarationRegex = new Regex(
            @"^\s*(?:const\s+|static\s+|constexpr\s+|volatile\s+|extern\s+|mutable\s+)*(?:[\w:\*&<>]+\s+)+(?<name>[a-zA-Z_]\w*)\s*(?:=\s*[^;]+)?;",
            RegexOptions.Compiled);

        private static readonly Regex IncludeRegex = new Regex(
            @"^\s*#\s*include\s*[<""](?<file>[^>""]+)[>""]",
            RegexOptions.Compiled);

        public List<string> ExtractIncludes(string content)
        {
            var includes = new List<string>();
            if (string.IsNullOrWhiteSpace(content))
                return includes;

            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            bool inMultiLineComment = false;

            foreach (var rawLine in lines)
            {
                string line = CleanLine(rawLine, ref inMultiLineComment).Trim();
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var match = IncludeRegex.Match(line);
                if (match.Success)
                {
                    includes.Add(match.Groups["file"].Value.Trim());
                }
            }

            return includes;
        }

        public List<SymbolItem> Parse(string filePath, string content)
        {
            var symbols = new List<SymbolItem>();
            if (string.IsNullOrWhiteSpace(content))
                return symbols;

            bool isSourceFile = HeaderCppSwitcher.IsSourceFile(filePath);
            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            bool inMultiLineComment = false;
            var scopeStack = new Stack<string>();

            // Pre-clean lines to enable multi-line lookahead for '{'
            var cleanedLines = new string[lines.Length];
            bool tempComment = false;
            for (int k = 0; k < lines.Length; k++)
            {
                cleanedLines[k] = CleanLine(lines[k], ref tempComment).Trim();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                string line = cleanedLines[i];
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var nsMatch = NamespaceRegex.Match(line);
                if (nsMatch.Success)
                {
                    var nsName = nsMatch.Groups["name"].Value;
                    symbols.Add(new SymbolItem
                    {
                        Name = nsName,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = nsMatch.Index + 1,
                        Kind = SymbolKind.Namespace,
                        Signature = line,
                        Scope = GetCurrentScope(scopeStack)
                    });
                    continue;
                }

                var classMatch = ClassStructRegex.Match(line);
                if (classMatch.Success)
                {
                    var className = classMatch.Groups["name"].Value;
                    var typeStr = classMatch.Groups["type"].Value.ToLowerInvariant();
                    symbols.Add(new SymbolItem
                    {
                        Name = className,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = classMatch.Index + 1,
                        Kind = typeStr == "struct" ? SymbolKind.Struct : SymbolKind.Class,
                        Signature = line,
                        Scope = GetCurrentScope(scopeStack)
                    });
                    continue;
                }

                var macroMatch = MacroRegex.Match(line);
                if (macroMatch.Success)
                {
                    var macroName = macroMatch.Groups["name"].Value;
                    symbols.Add(new SymbolItem
                    {
                        Name = macroName,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = macroMatch.Index + 1,
                        Kind = SymbolKind.Macro,
                        Signature = line,
                        Scope = string.Empty
                    });
                    continue;
                }

                // 1. Check Class::Method pattern
                var methodMatch = MethodHeaderRegex.Match(line);
                if (methodMatch.Success)
                {
                    var scopeName = methodMatch.Groups["scope"].Value;
                    var funcName = methodMatch.Groups["name"].Value;
                    var args = methodMatch.Groups["args"].Value;
                    bool hasBrace = methodMatch.Groups["hasBrace"].Success;
                    bool hasSemi = methodMatch.Groups["hasSemi"].Success || line.EndsWith(";");

                    // In C++, ClassName::MethodName in .cpp or with { or followed by { is always a FunctionDefinition (Implementation)
                    bool isDefinition = hasBrace || isSourceFile || (!hasSemi && HasOpeningBraceNext(cleanedLines, i + 1));

                    symbols.Add(new SymbolItem
                    {
                        Name = funcName,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = methodMatch.Index + 1,
                        Kind = isDefinition ? SymbolKind.FunctionDefinition : SymbolKind.FunctionDeclaration,
                        Signature = $"({args})",
                        Scope = CombineScope(GetCurrentScope(scopeStack), scopeName)
                    });
                    continue;
                }

                // 2. Check general function signature
                var funcMatch = FunctionHeaderRegex.Match(line);
                if (funcMatch.Success)
                {
                    var funcName = funcMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(funcName))
                    {
                        var args = funcMatch.Groups["args"].Value;
                        bool hasBrace = funcMatch.Groups["hasBrace"].Success;
                        bool hasSemi = funcMatch.Groups["hasSemi"].Success || line.EndsWith(";") || line.Contains("= 0");

                        bool isDefinition = hasBrace || (!hasSemi && HasOpeningBraceNext(cleanedLines, i + 1));

                        symbols.Add(new SymbolItem
                        {
                            Name = funcName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = funcMatch.Index + 1,
                            Kind = isDefinition ? SymbolKind.FunctionDefinition : SymbolKind.FunctionDeclaration,
                            Signature = $"({args})",
                            Scope = GetCurrentScope(scopeStack)
                        });
                        continue;
                    }
                }

                var varMatch = VariableDeclarationRegex.Match(line);
                if (varMatch.Success)
                {
                    var varName = varMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(varName) && !line.StartsWith("return ") && !line.StartsWith("typedef "))
                    {
                        string currentScope = GetCurrentScope(scopeStack);
                        symbols.Add(new SymbolItem
                        {
                            Name = varName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = varMatch.Index + 1,
                            Kind = string.IsNullOrEmpty(currentScope) ? SymbolKind.Variable : SymbolKind.Field,
                            Signature = line,
                            Scope = currentScope
                        });
                        continue;
                    }
                }
            }

            return symbols;
        }

        private static bool HasOpeningBraceNext(string[] cleanedLines, int startIndex)
        {
            for (int i = startIndex; i < Math.Min(cleanedLines.Length, startIndex + 15); i++)
            {
                string next = cleanedLines[i];
                if (string.IsNullOrWhiteSpace(next)) continue;

                if (next.StartsWith("{") || next.Contains("{"))
                    return true;

                if (next.EndsWith(";") || next.Contains(";"))
                    return false;
            }
            return false;
        }

        private static string CleanLine(string line, ref bool inMultiLineComment)
        {
            var sb = new StringBuilder();
            int i = 0;

            while (i < line.Length)
            {
                if (inMultiLineComment)
                {
                    if (i + 1 < line.Length && line[i] == '*' && line[i + 1] == '/')
                    {
                        inMultiLineComment = false;
                        i += 2;
                    }
                    else
                    {
                        i++;
                    }
                    continue;
                }

                if (i + 1 < line.Length && line[i] == '/' && line[i + 1] == '*')
                {
                    inMultiLineComment = true;
                    i += 2;
                    continue;
                }

                if (i + 1 < line.Length && line[i] == '/' && line[i + 1] == '/')
                {
                    break;
                }

                sb.Append(line[i]);
                i++;
            }

            return sb.ToString();
        }

        private static string GetCurrentScope(Stack<string> scopeStack)
        {
            if (scopeStack.Count == 0) return string.Empty;
            return string.Join("::", scopeStack.ToArray());
        }

        private static string CombineScope(string baseScope, string subScope)
        {
            if (string.IsNullOrEmpty(baseScope)) return subScope;
            if (string.IsNullOrEmpty(subScope)) return baseScope;
            return $"{baseScope}::{subScope}";
        }

        private static bool IsReservedKeyword(string name)
        {
            switch (name)
            {
                case "if":
                case "while":
                case "for":
                case "switch":
                case "catch":
                case "sizeof":
                case "return":
                case "decltype":
                case "typeid":
                case "alignas":
                    return true;
                default:
                    return false;
            }
        }
    }
}
