using System;
using System.ComponentModel.Design;
using System.IO;
using EnvDTE;
using EnvDTE80;
using LazyAssist.Core.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace LazyAssist.VsExtension.Commands
{
    internal sealed class GoToDefinitionCommand
    {
        public const int CommandId = 0x0200;
        public const int ContextCommandId = 0x0201;
        public static readonly Guid CommandSet = new Guid("c9d4b912-7e8f-4a3a-9e1b-857f12345678");

        private readonly AsyncPackage _package;
        private readonly Func<SymbolIndexerService?> _indexerProvider;

        private GoToDefinitionCommand(AsyncPackage package, OleMenuCommandService commandService, Func<SymbolIndexerService?> indexerProvider)
        {
            _package = package ?? throw new ArgumentNullException(nameof(package));
            _indexerProvider = indexerProvider ?? throw new ArgumentNullException(nameof(indexerProvider));

            var menuCommandID = new CommandID(CommandSet, CommandId);
            var menuItem = new MenuCommand(Execute, menuCommandID);
            commandService.AddCommand(menuItem);

            var contextMenuCommandID = new CommandID(CommandSet, ContextCommandId);
            var contextMenuItem = new MenuCommand(Execute, contextMenuCommandID);
            commandService.AddCommand(contextMenuItem);
        }

        public static GoToDefinitionCommand? Instance { get; private set; }

        public static async Task InitializeAsync(AsyncPackage package, Func<SymbolIndexerService?> indexerProvider)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            var commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commandService != null)
            {
                Instance = new GoToDefinitionCommand(package, commandService, indexerProvider);
            }
        }

        private void Execute(object? sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var indexer = _indexerProvider();
            if (indexer == null)
                return;

            var dte = Package.GetGlobalService(typeof(SDTE)) as DTE2;
            if (dte?.ActiveDocument == null)
                return;

            var textDoc = dte.ActiveDocument.Selection as TextSelection;
            if (textDoc == null)
                return;

            string currentPath = dte.ActiveDocument.FullName;
            int currentLine = 1;

            string selectedWord = textDoc.Text;
            if (string.IsNullOrWhiteSpace(selectedWord))
            {
                var point = textDoc.ActivePoint;
                currentLine = point.Line;
                var lineText = point.CreateEditPoint().GetLines(point.Line, point.Line + 1);
                selectedWord = GetScopedWordAtColumn(lineText, point.LineCharOffset);
            }

            if (string.IsNullOrWhiteSpace(selectedWord))
                return;

            // 1. Immediately index current active file
            indexer.IndexFile(currentPath, force: false);

            // 2. Immediately index paired header/source file if exists
            var switcher = new LazyAssist.Core.Services.HeaderCppSwitcher();
            string? pairPath = switcher.GetCounterpartFilePath(currentPath);
            if (!string.IsNullOrEmpty(pairPath) && File.Exists(pairPath))
            {
                indexer.IndexFile(pairPath, force: false);
            }

            // 3. Immediately index directly included headers from current file
            var includes = indexer.ExtractIncludes(currentPath);
            foreach (var inc in includes)
            {
                string? resolved = indexer.ResolveIncludeFilePath(currentPath, inc);
                if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                {
                    indexer.IndexFile(resolved, force: false);
                }
            }

            var targetSymbol = indexer.FindDefinition(selectedWord, currentPath, currentLine);
            if (targetSymbol != null && File.Exists(targetSymbol.FilePath))
            {
                var window = dte.ItemOperations.OpenFile(targetSymbol.FilePath);
                if (window?.Document?.Selection is TextSelection sel)
                {
                    int line = Math.Max(1, targetSymbol.LineNumber);
                    int col = Math.Max(1, targetSymbol.ColumnNumber);
                    sel.MoveToLineAndOffset(line, col, Extend: false);
                }
            }
            else
            {
                // Notify user via Status Bar
                var statusBar = Package.GetGlobalService(typeof(SVsStatusbar)) as IVsStatusbar;
                statusBar?.SetText($"LazyAssist: Symbol '{selectedWord}' not found in database (Indexing in background...)");
            }
        }

        private static string GetScopedWordAtColumn(string line, int column)
        {
            if (string.IsNullOrEmpty(line) || column <= 0 || column > line.Length + 1)
                return string.Empty;

            int index = Math.Min(column - 1, line.Length - 1);
            if (!char.IsLetterOrDigit(line[index]) && line[index] != '_')
                return string.Empty;

            // 1. First extract the exact word directly under the cursor
            int wordStart = index;
            while (wordStart > 0 && (char.IsLetterOrDigit(line[wordStart - 1]) || line[wordStart - 1] == '_'))
            {
                wordStart--;
            }

            int wordEnd = index;
            while (wordEnd < line.Length - 1 && (char.IsLetterOrDigit(line[wordEnd + 1]) || line[wordEnd + 1] == '_'))
            {
                wordEnd++;
            }

            string currentWord = line.Substring(wordStart, wordEnd - wordStart + 1);

            // 2. Check if the cursor is at the prefix before '::' (e.g. Cursor is on "CameraManager" in "CameraManager::Inst")
            if (wordEnd + 2 < line.Length && line[wordEnd + 1] == ':' && line[wordEnd + 2] == ':')
            {
                // The user explicitly clicked on the Class/Namespace prefix! Target "CameraManager" directly.
                return currentWord;
            }

            // 3. Check if the cursor is after '::' (e.g. Cursor is on "Inst" in "CameraManager::Inst")
            if (wordStart >= 2 && line[wordStart - 1] == ':' && line[wordStart - 2] == ':')
            {
                int scopeStart = wordStart - 2;
                while (scopeStart > 0 && (char.IsLetterOrDigit(line[scopeStart - 1]) || line[scopeStart - 1] == '_' || line[scopeStart - 1] == ':'))
                {
                    scopeStart--;
                }
                string fullScopedWord = line.Substring(scopeStart, wordEnd - scopeStart + 1).Trim(':');
                return fullScopedWord;
            }

            return currentWord;
        }
    }
}
