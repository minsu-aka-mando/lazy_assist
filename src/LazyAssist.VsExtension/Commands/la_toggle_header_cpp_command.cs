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
    internal sealed class ToggleHeaderCppCommand
    {
        public const int CommandId = 0x0100;
        public const int ContextCommandId = 0x0101;
        public static readonly Guid CommandSet = new Guid("c9d4b912-7e8f-4a3a-9e1b-857f12345678");

        private readonly AsyncPackage _package;
        private readonly HeaderCppSwitcher _switcher;

        private ToggleHeaderCppCommand(AsyncPackage package, OleMenuCommandService commandService)
        {
            _package = package ?? throw new ArgumentNullException(nameof(package));
            _switcher = new HeaderCppSwitcher();

            var menuCommandID = new CommandID(CommandSet, CommandId);
            var menuItem = new MenuCommand(Execute, menuCommandID);
            commandService.AddCommand(menuItem);

            var contextMenuCommandID = new CommandID(CommandSet, ContextCommandId);
            var contextMenuItem = new MenuCommand(Execute, contextMenuCommandID);
            commandService.AddCommand(contextMenuItem);
        }

        public static ToggleHeaderCppCommand? Instance { get; private set; }

        public static async Task InitializeAsync(AsyncPackage package)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            var commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commandService != null)
            {
                Instance = new ToggleHeaderCppCommand(package, commandService);
            }
        }

        private void Execute(object? sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dte = Package.GetGlobalService(typeof(SDTE)) as DTE2;
            if (dte?.ActiveDocument == null)
                return;

            string currentPath = dte.ActiveDocument.FullName;
            string? counterpart = _switcher.GetCounterpartFilePath(currentPath);

            if (!string.IsNullOrEmpty(counterpart) && File.Exists(counterpart))
            {
                dte.ItemOperations.OpenFile(counterpart);
            }
        }
    }
}
