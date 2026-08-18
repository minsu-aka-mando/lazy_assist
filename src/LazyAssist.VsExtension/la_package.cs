using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using EnvDTE;
using EnvDTE80;
using LazyAssist.Core.Database;
using LazyAssist.Core.Services;
using LazyAssist.VsExtension.Commands;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Task = System.Threading.Tasks.Task;

namespace LazyAssist.VsExtension
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid("7e91456a-1234-4567-89ab-cdef01234567")]
    [ProvideBindingPath]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.NoSolution_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionExists_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionHasMultipleProjects_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionHasSingleProject_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.CodeWindow_string, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.SolutionOpening_string, PackageAutoLoadFlags.BackgroundLoad)]
    public sealed class LazyAssistPackage : AsyncPackage, IVsRunningDocTableEvents, IVsSolutionEvents
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        static LazyAssistPackage()
        {
            try
            {
                string folderPath = Path.GetDirectoryName(typeof(LazyAssistPackage).Assembly.Location) ?? string.Empty;
                if (!string.IsNullOrEmpty(folderPath))
                {
                    string arch = IntPtr.Size == 8 ? "win-x64" : "win-x86";
                    string nativeDir = Path.Combine(folderPath, "runtimes", arch, "native");
                    if (Directory.Exists(nativeDir))
                    {
                        SetDllDirectory(nativeDir);
                    }
                }
            }
            catch
            {
            }

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                try
                {
                    string assemblyName = new System.Reflection.AssemblyName(args.Name).Name + ".dll";
                    string folderPath = Path.GetDirectoryName(typeof(LazyAssistPackage).Assembly.Location);
                    if (!string.IsNullOrEmpty(folderPath))
                    {
                        string assemblyPath = Path.Combine(folderPath, assemblyName);
                        if (File.Exists(assemblyPath))
                        {
                            return System.Reflection.Assembly.LoadFrom(assemblyPath);
                        }
                    }
                }
                catch
                {
                }
                return null;
            };
        }
        private SymbolDatabase? _database;
        private SymbolIndexerService? _indexerService;
        private ProfilerService? _profiler;
        private BackgroundIndexerQueue? _backgroundQueue;
        private RunningDocumentTable? _rdt;
        private uint _rdtCookie;
        private IVsSolution? _solutionService;
        private uint _solutionCookie;
        private IVsOutputWindowPane? _outputPane;

        public SymbolIndexerService? IndexerService => _indexerService;
        public ProfilerService? Profiler => _profiler;
        public BackgroundIndexerQueue? BackgroundQueue => _backgroundQueue;

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await this.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            try
            {
                _solutionService = await GetServiceAsync(typeof(SVsSolution)) as IVsSolution;
                if (_solutionService != null)
                {
                    _solutionService.AdviseSolutionEvents(this, out _solutionCookie);
                }
            }
            catch (Exception ex)
            {
                OutputLog($"[Error] SolutionService subscription failed: {ex.Message}");
            }

            try
            {
                InitializeSymbolService();
            }
            catch (Exception ex)
            {
                OutputLog($"[Error] SymbolService initialization failed: {ex.Message}");
            }

            try
            {
                await ToggleHeaderCppCommand.InitializeAsync(this);
                await GoToDefinitionCommand.InitializeAsync(this, () => _indexerService);
                await GoToImplementationCommand.InitializeAsync(this, () => _indexerService);
            }
            catch (Exception ex)
            {
                OutputLog($"[Error] Command initialization failed: {ex.Message}");
            }

            try
            {
                EnsureKeyBindings();
            }
            catch (Exception ex)
            {
                OutputLog($"[Warning] KeyBindings auto-configuration failed: {ex.Message}");
            }

            _rdt = new RunningDocumentTable(this);
            _rdtCookie = _rdt.Advise(this);

            OutputLog("LazyAssist Package initialized with Background Indexing & Profiling.");
        }

        private void EnsureKeyBindings()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var dte = Package.GetGlobalService(typeof(SDTE)) as DTE2;
                if (dte == null) return;

                BindShortcut(dte, "LazyAssist.ToggleHeaderCpp", "Text Editor::Alt+O", "Global::Alt+O");
                BindShortcut(dte, "LazyAssist.GoToDefinition", "Text Editor::Alt+G");
                BindShortcut(dte, "LazyAssist.GoToImplementation", "Text Editor::Alt+I");
            }
            catch
            {
            }
        }

        private void BindShortcut(DTE2 dte, string commandCanonicalName, params string[] shortcutBindings)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                Command cmd = null;
                try
                {
                    cmd = dte.Commands.Item(commandCanonicalName);
                }
                catch { }

                if (cmd == null)
                {
                    foreach (Command c in dte.Commands)
                    {
                        if (string.Equals(c.Name, commandCanonicalName, StringComparison.OrdinalIgnoreCase))
                        {
                            cmd = c;
                            break;
                        }
                    }
                }

                if (cmd != null)
                {
                    if (cmd.Bindings is object[] currentBindings && currentBindings.Length > 0)
                    {
                        // Already bound
                        return;
                    }

                    cmd.Bindings = shortcutBindings;
                    OutputLog($"Applied default keybindings for {commandCanonicalName}: {string.Join(", ", shortcutBindings)}");
                }
            }
            catch (Exception ex)
            {
                OutputLog($"[Debug] Could not set keybinding for {commandCanonicalName}: {ex.Message}");
            }
        }

        private void InitializeSymbolService()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dte = Package.GetGlobalService(typeof(SDTE)) as DTE2;
            string solutionDir = string.Empty;

            if (dte?.Solution != null && !string.IsNullOrEmpty(dte.Solution.FullName))
            {
                solutionDir = Path.GetDirectoryName(dte.Solution.FullName) ?? string.Empty;
            }

            if (string.IsNullOrEmpty(solutionDir))
            {
                // No solution loaded yet, symbol database will be initialized when a solution is opened
                OutputLog("No solution is currently open. Waiting for solution open event...");
                return;
            }

            // Dispose existing session if switching solutions
            _backgroundQueue?.Dispose();
            _backgroundQueue = null;
            _database?.Dispose();
            _database = null;

            string dbPath = Path.Combine(solutionDir, "lazyassist.db");
            _database = new SymbolDatabase(dbPath);
            _profiler = new ProfilerService();
            _indexerService = new SymbolIndexerService(_database, _profiler);
            _backgroundQueue = new BackgroundIndexerQueue(_indexerService, _profiler);

            _backgroundQueue.OnFileProcessed += (file, parsed, elapsedMs, symbolCount) =>
            {
                string fileName = Path.GetFileName(file);
                if (parsed)
                {
                    OutputLog($"[Profiling] Indexed '{fileName}' in {elapsedMs:F2} ms (Extracted {symbolCount} symbols).");
                }
                else
                {
                    OutputLog($"[Profiling] Skipped '{fileName}' (Unchanged hash).");
                }
            };

            _backgroundQueue.OnProgressChanged += (processed, total, currentFile) =>
            {
                UpdateStatusBarProgress(processed, total, currentFile);
            };

            OutputLog($"Symbol Database initialized for Solution: '{dbPath}'");

            // 1. Immediately prioritize and index all currently open documents and active document in the IDE
            try
            {
                if (dte?.Documents != null)
                {
                    foreach (Document doc in dte.Documents)
                    {
                        try
                        {
                            string path = doc.FullName;
                            if (!string.IsNullOrEmpty(path) && File.Exists(path) && SymbolIndexerService.IsSupportedFile(path))
                            {
                                _backgroundQueue.EnqueueHighPriorityFile(path, force: false, resolveIncludes: true);
                            }
                        }
                        catch { }
                    }
                }

                if (dte?.ActiveDocument != null)
                {
                    try
                    {
                        string path = dte.ActiveDocument.FullName;
                        if (!string.IsNullOrEmpty(path) && File.Exists(path) && SymbolIndexerService.IsSupportedFile(path))
                        {
                            _backgroundQueue.EnqueueHighPriorityFile(path, force: false, resolveIncludes: true);
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                OutputLog($"[Warning] Failed to enqueue active/open documents: {ex.Message}");
            }

            // 2. Collect all project files across all projects in the solution (including 2-depth parent/external files)
            var projectDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (dte?.Solution?.Projects != null)
                {
                    var projectFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Project project in dte.Solution.Projects)
                    {
                        CollectProjectItems(project, projectFiles, projectDirs, _indexerService, solutionDir);
                    }

                    OutputLog($"Collected {projectFiles.Count} files directly from Solution Projects.");
                    _backgroundQueue.EnqueueFiles(projectFiles);
                }
            }
            catch (Exception ex)
            {
                OutputLog($"[Warning] Failed to collect project items via DTE: {ex.Message}");
            }

            // 3. Trigger background indexing for solution directory and all project directories
            if (!string.IsNullOrEmpty(solutionDir) && Directory.Exists(solutionDir))
            {
                projectDirs.Add(solutionDir);
            }

            foreach (var dir in projectDirs)
            {
                if (Directory.Exists(dir))
                {
                    _backgroundQueue.EnqueueDirectory(dir);
                }
            }
        }

        private static void CollectProjectItems(Project project, HashSet<string> files, HashSet<string> projectDirs, SymbolIndexerService? indexerService, string solutionDir)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (project == null) return;

            // Handle Solution Folders
            if (project.Kind == ProjectKinds.vsProjectKindSolutionFolder)
            {
                if (project.ProjectItems != null)
                {
                    foreach (ProjectItem item in project.ProjectItems)
                    {
                        if (item.SubProject != null)
                        {
                            CollectProjectItems(item.SubProject, files, projectDirs, indexerService, solutionDir);
                        }
                    }
                }
                return;
            }

            try
            {
                if (!string.IsNullOrEmpty(project.FullName) && File.Exists(project.FullName))
                {
                    string? projDir = Path.GetDirectoryName(project.FullName);
                    if (!string.IsNullOrEmpty(projDir))
                    {
                        projectDirs.Add(projDir);
                    }

                    // Extract C++ AdditionalIncludeDirectories from .vcxproj
                    if (project.FullName.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase))
                    {
                        var incDirs = SymbolIndexerService.ExtractIncludeDirectoriesFromVcxproj(project.FullName, solutionDir);
                        if (incDirs.Count > 0 && indexerService != null)
                        {
                            indexerService.AddIncludeDirectories(incDirs);
                            foreach (var incDir in incDirs)
                            {
                                projectDirs.Add(incDir);
                            }
                        }
                    }
                }
            }
            catch { }

            if (project.ProjectItems != null)
            {
                CollectItemsRecursive(project.ProjectItems, files, projectDirs, indexerService, solutionDir);
            }
        }

        private static void CollectItemsRecursive(ProjectItems items, HashSet<string> files, HashSet<string> projectDirs, SymbolIndexerService? indexerService, string solutionDir)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (items == null) return;

            foreach (ProjectItem item in items)
            {
                try
                {
                    for (short i = 1; i <= item.FileCount; i++)
                    {
                        string filePath = item.FileNames[i];
                        if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath) && SymbolIndexerService.IsSupportedFile(filePath))
                        {
                            files.Add(filePath);
                        }
                    }

                    if (item.SubProject != null)
                    {
                        CollectProjectItems(item.SubProject, files, projectDirs, indexerService, solutionDir);
                    }

                    if (item.ProjectItems != null && item.ProjectItems.Count > 0)
                    {
                        CollectItemsRecursive(item.ProjectItems, files, projectDirs, indexerService, solutionDir);
                    }
                }
                catch
                {
                }
            }
        }

        private void UpdateStatusBarProgress(int processed, int total, string currentFile)
        {
            _ = JoinableTaskFactory.RunAsync(async () =>
            {
                await JoinableTaskFactory.SwitchToMainThreadAsync();
                try
                {
                    var statusBar = await GetServiceAsync(typeof(SVsStatusbar)) as IVsStatusbar;
                    if (statusBar != null)
                    {
                        if (_backgroundQueue != null && _backgroundQueue.QueueCount > 0)
                        {
                            string text = $"LazyAssist: Indexing symbols ({processed}/{total}) - {currentFile}...";
                            statusBar.SetText(text);
                        }
                        else
                        {
                            statusBar.SetText($"LazyAssist: Ready ({processed} files indexed)");
                        }
                    }
                }
                catch
                {
                }
            });
        }

        private void OutputLog(string message)
        {
            try
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (_outputPane == null)
                {
                    var outputWindow = GetService(typeof(SVsOutputWindow)) as IVsOutputWindow;
                    Guid customGuid = new Guid("a7c12345-6789-4321-abcd-1234567890ab");
                    outputWindow?.CreatePane(ref customGuid, "LazyAssist Diagnostics", 1, 1);
                    outputWindow?.GetPane(ref customGuid, out _outputPane);
                }
                _outputPane?.OutputStringThreadSafe($"[LazyAssist] {message}\n");
            }
            catch
            {
                // Non-critical logging fallback
            }
        }

        #region IVsSolutionEvents

        public int OnAfterOpenSolution(object pUnkReserved, int fNewSolution)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            OutputLog("Solution opened event received. Re-initializing Symbol Database in solution directory...");
            InitializeSymbolService();
            return VSConstants.S_OK;
        }

        public int OnBeforeCloseSolution(object pUnkReserved)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            OutputLog("Solution closing. Disposing Symbol Database...");
            _backgroundQueue?.Dispose();
            _backgroundQueue = null;
            _database?.Dispose();
            _database = null;
            _indexerService = null;
            return VSConstants.S_OK;
        }

        public int OnAfterCloseSolution(object pUnkReserved) => VSConstants.S_OK;
        public int OnAfterOpenProject(IVsHierarchy pHierarchy, int fAdded) => VSConstants.S_OK;
        public int OnQueryCloseProject(IVsHierarchy pHierarchy, int fRemoving, ref int pfCancel) => VSConstants.S_OK;
        public int OnBeforeCloseProject(IVsHierarchy pHierarchy, int fRemoved) => VSConstants.S_OK;
        public int OnQueryCloseSolution(object pUnkReserved, ref int pfCancel) => VSConstants.S_OK;
        public int OnAfterLoadProject(IVsHierarchy pStubHierarchy, IVsHierarchy pRealHierarchy) => VSConstants.S_OK;
        public int OnQueryUnloadProject(IVsHierarchy pRealHierarchy, ref int pfCancel) => VSConstants.S_OK;
        public int OnBeforeUnloadProject(IVsHierarchy pRealHierarchy, IVsHierarchy pStubHierarchy) => VSConstants.S_OK;

        #endregion

        private readonly ConcurrentDictionary<string, System.Threading.Timer> _debounceTimers = new ConcurrentDictionary<string, System.Threading.Timer>(StringComparer.OrdinalIgnoreCase);

        #region IVsRunningDocTableEvents (Live Edit & Save Background Re-analysis)

        public int OnBeforeDocumentWindowShow(uint docCookie, int fFirstShow, IVsWindowFrame pFrame)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_backgroundQueue == null)
            {
                InitializeSymbolService();
            }

            if (_rdt != null && _backgroundQueue != null)
            {
                var docInfo = _rdt.GetDocumentInfo(docCookie);
                string filePath = docInfo.Moniker;

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath) && SymbolIndexerService.IsSupportedFile(filePath))
                {
                    // Prioritize active opened file and its included external headers!
                    _backgroundQueue.EnqueueHighPriorityFile(filePath, force: false, resolveIncludes: true);
                }
            }
            return VSConstants.S_OK;
        }

        public int OnAfterSave(uint docCookie)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_backgroundQueue == null)
            {
                InitializeSymbolService();
            }

            if (_rdt != null && _backgroundQueue != null)
            {
                var docInfo = _rdt.GetDocumentInfo(docCookie);
                string filePath = docInfo.Moniker;

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath) && SymbolIndexerService.IsSupportedFile(filePath))
                {
                    // High-priority immediate re-index on save
                    _backgroundQueue.EnqueueHighPriorityFile(filePath, force: true, resolveIncludes: true);
                }
            }
            return VSConstants.S_OK;
        }

        public int OnAfterAttributeChange(uint docCookie, uint grfAttribs)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            // Any document attribute change / content dirty change event
            if (_rdt != null && _backgroundQueue != null)
            {
                var docInfo = _rdt.GetDocumentInfo(docCookie);
                string filePath = docInfo.Moniker;

                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath) && SymbolIndexerService.IsSupportedFile(filePath))
                {
                    // Debounce typing modifications (1.5 seconds after last keystroke)
                    _debounceTimers.AddOrUpdate(
                        filePath,
                        path => new System.Threading.Timer(_ =>
                        {
                            _backgroundQueue.EnqueueHighPriorityFile(path, force: false, resolveIncludes: false);
                        }, null, 1500, Timeout.Infinite),
                        (path, existingTimer) =>
                        {
                            existingTimer.Change(1500, Timeout.Infinite);
                            return existingTimer;
                        });
                }
            }
            return VSConstants.S_OK;
        }

        public int OnAfterDocumentWindowHide(uint docCookie, IVsWindowFrame pFrame) => VSConstants.S_OK;
        public int OnAfterFirstDocumentLock(uint docCookie, uint dwRDTLockType, uint dwReadLocksRemaining, uint dwEditLocksRemaining) => VSConstants.S_OK;
        public int OnBeforeLastDocumentUnlock(uint docCookie, uint dwRDTLockType, uint dwReadLocksRemaining, uint dwEditLocksRemaining) => VSConstants.S_OK;

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (_rdt != null && _rdtCookie != 0)
                {
                    _rdt.Unadvise(_rdtCookie);
                }
                if (_solutionService != null && _solutionCookie != 0)
                {
                    _solutionService.UnadviseSolutionEvents(_solutionCookie);
                }
                foreach (var timer in _debounceTimers.Values)
                {
                    timer.Dispose();
                }
                _debounceTimers.Clear();

                _backgroundQueue?.Dispose();
                _database?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
