using System;

namespace LazyAssist.Core.Models
{
    public enum SymbolKind
    {
        FunctionDefinition = 1,
        FunctionDeclaration = 2,
        Class = 3,
        Struct = 4,
        Namespace = 5,
        Macro = 6,
        Interface = 7,
        Enum = 8,
        Record = 9,
        Property = 10,
        Variable = 11,
        Field = 12
    }

    public class SymbolItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public int LineNumber { get; set; }
        public int ColumnNumber { get; set; }
        public SymbolKind Kind { get; set; }
        public string Signature { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;

        public override string ToString()
        {
            return $"[{Kind}] {Scope}::{Name} ({FilePath}:{LineNumber})";
        }
    }

    public class FileIndexInfo
    {
        public string FilePath { get; set; } = string.Empty;
        public DateTime LastAnalyzed { get; set; }
        public string ContentHash { get; set; } = string.Empty;
    }
}
