using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using LazyAssist.Core.Models;

namespace LazyAssist.Core.Parser
{
    public class CsParser
    {
        private static readonly Regex TypeDeclarationRegex = new Regex(
            @"^\s*(?:\[[^\]]+\]\s*)*(?:public|protected|internal|private|static|abstract|sealed|partial|\s)*\b(?<type>class|interface|struct|enum|record)\s+(?<name>[\w]+)(?:<[^>]+>)?",
            RegexOptions.Compiled);

        private static readonly Regex NamespaceRegex = new Regex(
            @"^\s*namespace\s+(?<name>[\w\.]+)",
            RegexOptions.Compiled);

        // Method signature: supports optional modifiers (e.g. interface methods without public)
        private static readonly Regex MethodSignatureRegex = new Regex(
            @"^\s*(?:\[[^\]]+\]\s*)*(?:(?:public|protected|internal|private|static|async|virtual|abstract|override|new|sealed|partial)\s+)*(?:[\w\.<>\?\*\[\]]+?\s+)+(?<name>[\w]+)(?:<[^>]+>)?\s*\((?<args>[^)]*)\)\s*(?:where\s+[\w\s:<>,]+)*\s*(?<ender>\{|;|$)",
            RegexOptions.Compiled);

        private static readonly Regex PropertyRegex = new Regex(
            @"^\s*(?:\[[^\]]+\]\s*)*(?:public|protected|internal|private|static|virtual|override|\s)*(?:[\w\.<>\?\*\[\]]+?\s+)+(?<name>[\w]+)\s*\{\s*(?:get|set|init)",
            RegexOptions.Compiled);

        private static readonly Regex FieldRegex = new Regex(
            @"^\s*(?:\[[^\]]+\]\s*)*(?:public|protected|internal|private|static|readonly|volatile|const|\s)*(?:[\w\.<>\?\*\[\]]+?\s+)+(?<name>[a-zA-Z_]\w*)\s*(?:=\s*[^;]+)?;",
            RegexOptions.Compiled);

        public List<SymbolItem> Parse(string filePath, string content)
        {
            var symbols = new List<SymbolItem>();
            if (string.IsNullOrWhiteSpace(content))
                return symbols;

            var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            bool inMultiLineComment = false;
            var scopeStack = new Stack<string>();
            bool isInsideInterface = false;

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

                var typeMatch = TypeDeclarationRegex.Match(line);
                if (typeMatch.Success)
                {
                    var typeKindStr = typeMatch.Groups["type"].Value.ToLowerInvariant();
                    var typeName = typeMatch.Groups["name"].Value;

                    isInsideInterface = (typeKindStr == "interface");

                    SymbolKind kind = typeKindStr switch
                    {
                        "interface" => SymbolKind.Interface,
                        "struct" => SymbolKind.Struct,
                        "enum" => SymbolKind.Enum,
                        "record" => SymbolKind.Record,
                        _ => SymbolKind.Class
                    };

                    symbols.Add(new SymbolItem
                    {
                        Name = typeName,
                        FilePath = filePath,
                        LineNumber = lineNumber,
                        ColumnNumber = typeMatch.Index + 1,
                        Kind = kind,
                        Signature = line,
                        Scope = GetCurrentScope(scopeStack)
                    });
                    continue;
                }

                var propMatch = PropertyRegex.Match(line);
                if (propMatch.Success)
                {
                    var propName = propMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(propName))
                    {
                        symbols.Add(new SymbolItem
                        {
                            Name = propName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = propMatch.Index + 1,
                            Kind = SymbolKind.Property,
                            Signature = line,
                            Scope = GetCurrentScope(scopeStack)
                        });
                        continue;
                    }
                }

                var methodMatch = MethodSignatureRegex.Match(line);
                if (methodMatch.Success)
                {
                    var funcName = methodMatch.Groups["name"].Value;
                    var ender = methodMatch.Groups["ender"].Value;

                    if (!IsReservedKeyword(funcName))
                    {
                        var args = methodMatch.Groups["args"].Value;
                        bool isDeclaration = isInsideInterface || ender == ";" || line.Contains("abstract ");

                        symbols.Add(new SymbolItem
                        {
                            Name = funcName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = methodMatch.Index + 1,
                            Kind = isDeclaration ? SymbolKind.FunctionDeclaration : SymbolKind.FunctionDefinition,
                            Signature = $"({args})",
                            Scope = GetCurrentScope(scopeStack)
                        });
                        continue;
                    }
                }

                var fieldMatch = FieldRegex.Match(line);
                if (fieldMatch.Success)
                {
                    var fieldName = fieldMatch.Groups["name"].Value;
                    if (!IsReservedKeyword(fieldName) && !line.StartsWith("return ") && !line.StartsWith("using "))
                    {
                        symbols.Add(new SymbolItem
                        {
                            Name = fieldName,
                            FilePath = filePath,
                            LineNumber = lineNumber,
                            ColumnNumber = fieldMatch.Index + 1,
                            Kind = SymbolKind.Field,
                            Signature = line,
                            Scope = GetCurrentScope(scopeStack)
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
            return string.Join(".", scopeStack.ToArray());
        }

        private static bool IsReservedKeyword(string name)
        {
            switch (name)
            {
                case "if":
                case "while":
                case "for":
                case "foreach":
                case "switch":
                case "catch":
                case "typeof":
                case "sizeof":
                case "nameof":
                case "return":
                case "using":
                case "namespace":
                case "get":
                case "set":
                case "Task":
                case "void":
                case "int":
                case "string":
                case "bool":
                    return true;
                default:
                    return false;
            }
        }
    }
}
