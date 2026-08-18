using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using LazyAssist.Core.Models;

namespace LazyAssist.Core.Parser
{
    public class CppParser
    {
        private static readonly Regex MethodDefinitionRegex = new Regex(
            @"^\s*(?:[\w:\*&<>\s]+?\s+)?(?<scope>[\w:]+)::(?<name>~?[\w]+)\s*\((?<args>[^)]*)\)\s*(?:const|override|final|noexcept)?\s*(?:const|override|final|noexcept\([^)]*\))*\s*(?:->\s*[\w:\*&<>]+)?\s*\{",
            RegexOptions.Compiled);

        private static readonly Regex FunctionDefinitionRegex = new Regex(
            @"^\s*(?:inline\s+|static\s+|constexpr\s+)?(?:[\w:\*&<>]+\s+)+(?<name>~?[\w]+)\s*\((?<args>[^)]*)\)\s*(?:const|override|final|noexcept)?\s*(?:const|override|final|noexcept\([^)]*\))*\s*(?:->\s*[\w:\*&<>]+)?\s*\{",
            RegexOptions.Compiled);

        private static readonly Regex FunctionDeclarationRegex = new Regex(
            @"^\s*(?:virtual\s+|static\s+|inline\s+|explicit\s+)*(?:[\w:\*&<>]+\s+)+(?<name>~?[\w]+)\s*\((?<args>[^)]*)\)\s*(?:const|override|final|noexcept)?\s*(?:=\s*0|;)",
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

            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            bool inMultiLineComment = false;
            var scopeStack = new Stack<string>();

            for (int i = 0; i < lines.Length; i++)
            {
                int lineNumber = i + 1;
                string rawLine = lines[i];

                string line = CleanLine(rawLine, ref inMultiLineComment).Trim();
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

                var methodDefMatch = MethodDefinitionRegex.Match(line);
                if (methodDefMatch.Success)
                {
                    var scopeName = methodDefMatch.Groups["scope"].Value;
                    var funcName = methodDefMatch.Groups["name"].Value;
                    var args = methodDefMatch.Groups["args"].Value;

                    symbols.Add(new SymbolItem
                    {
                        Name = funcName,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = methodDefMatch.Index + 1,
                        Kind = SymbolKind.FunctionDefinition,
                        Signature = $"({args})",
                        Scope = CombineScope(GetCurrentScope(scopeStack), scopeName)
                    });
                    continue;
                }

                var funcDefMatch = FunctionDefinitionRegex.Match(line);
                if (funcDefMatch.Success)
                {
                    var funcName = funcDefMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(funcName))
                    {
                        var args = funcDefMatch.Groups["args"].Value;
                        symbols.Add(new SymbolItem
                        {
                            Name = funcName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = funcDefMatch.Index + 1,
                            Kind = SymbolKind.FunctionDefinition,
                            Signature = $"({args})",
                            Scope = GetCurrentScope(scopeStack)
                        });
                        continue;
                    }
                }

                var funcDeclMatch = FunctionDeclarationRegex.Match(line);
                if (funcDeclMatch.Success)
                {
                    var funcName = funcDeclMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(funcName))
                    {
                        var args = funcDeclMatch.Groups["args"].Value;
                        symbols.Add(new SymbolItem
                        {
                            Name = funcName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = funcDeclMatch.Index + 1,
                            Kind = SymbolKind.FunctionDeclaration,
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
