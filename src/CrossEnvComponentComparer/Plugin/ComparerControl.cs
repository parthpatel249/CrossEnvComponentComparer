using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using CrossEnvComponentComparer.Connections;
using CrossEnvComponentComparer.Core.Batch;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Export;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Settings;
using CrossEnvComponentComparer.UI;
using McTools.Xrm.Connection;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using XrmToolBox.Extensibility;
using Label = System.Windows.Forms.Label;

namespace CrossEnvComponentComparer.Plugin
{
    /// <summary>Main tool control: wires the selectors, the comparison engine, the results and the exports together.</summary>
    public class ComparerControl : MultipleConnectionsPluginControlBase
    {
        private const int SearchLimit = 250;

        private readonly ProviderRegistry registry = ProviderRegistry.CreateDefault();
        private readonly ConnectionPool pool = new ConnectionPool();
        private readonly ComparisonEngine engine;
        private ComponentSelector componentSelector;
        private EnvironmentSelector environmentSelector;
        private ResultsView resultsView;
        private ToolStripButton compareButton;
        private ToolStripButton cancelButton;
        private ToolStripDropDownButton exportButton;
        private Button bigCompareButton;
        private SplitContainer split;
        private PluginSettings settings = new PluginSettings();
        private CancellationTokenSource runCancellation;
        private bool running;
        private readonly ComponentDetector detector;
        private RadioButton singleMode;
        private RadioButton batchMode;
        private BatchInputPanel batchInput;
        private BatchView batchView;
        private string detectedText;

        public ComparerControl()
        {
            engine = new ComparisonEngine(registry);
            detector = new ComponentDetector(registry);
            BuildUi();
            Load += OnLoad;
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            if (detail?.ConnectionId == null)
            {
                return;
            }

            pool.Register(detail.ConnectionId.Value, newService);
            if (IsHandleCreated)
            {
                ReloadConnections();
                environmentSelector.Select(detail.ConnectionId.Value);
            }
        }

        public override void ClosingPlugin(PluginCloseInfo info)
        {
            SaveSettings();
            base.ClosingPlugin(info);
        }

        protected override void ConnectionDetailsUpdated(NotifyCollectionChangedEventArgs e)
        {
            foreach (var detail in e.NewItems?.OfType<ConnectionDetail>() ?? Enumerable.Empty<ConnectionDetail>())
            {
                if (detail.ConnectionId != null && detail.ServiceClient != null && detail.ServiceClient.IsReady)
                {
                    pool.Register(detail.ConnectionId.Value, detail.ServiceClient);
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F5)
            {
                RunComparison();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------------------------------------------------------------- UI

        private void BuildUi()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Font;

            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top, Padding = new Padding(4, 2, 4, 2) };
            var close = new ToolStripButton("Close") { ToolTipText = "Close this tool" };
            close.Click += (s, e) => CloseTool();
            compareButton = new ToolStripButton("▶ Compare (F5)") { Font = new Font(Font, FontStyle.Bold), ToolTipText = "Compare the component across the ticked environments" };
            compareButton.Click += (s, e) => RunComparison();
            cancelButton = new ToolStripButton("■ Cancel") { Enabled = false };
            cancelButton.Click += (s, e) => CancelRun();
            exportButton = new ToolStripDropDownButton("Export") { Enabled = false, ToolTipText = "Export the results for release reviews and change boards" };
            exportButton.DropDownItems.Add("Excel workbook (.xlsx)…", null, (s, e) => Export("xlsx"));
            exportButton.DropDownItems.Add("CSV (.csv)…", null, (s, e) => Export("csv"));
            exportButton.DropDownItems.Add("HTML report (.html)…", null, (s, e) => Export("html"));
            var groups = new ToolStripButton("Groups…") { ToolTipText = "Create and share environment groups" };
            groups.Click += (s, e) => ManageGroups();
            var options = new ToolStripButton("Options…") { ToolTipText = "What counts as a difference" };
            options.Click += (s, e) => EditOptions();
            var help = new ToolStripDropDownButton("Help");
            help.DropDownItems.Add("How to use this tool", null, (s, e) => ShowHowTo());
            help.DropDownItems.Add("Project page and issues", null, (s, e) => OpenUrl(ToolInfo.ProjectUrl));
            help.DropDownItems.Add("Open the XrmToolBox log", null, (s, e) => OpenLogFile());
            help.DropDownItems.Add("About", null, (s, e) => ShowAbout());
            toolbar.Items.AddRange(new ToolStripItem[]
            {
                close, new ToolStripSeparator(), compareButton, cancelButton, new ToolStripSeparator(), exportButton,
                new ToolStripSeparator(), groups, options, new ToolStripSeparator(), help,
            });

            componentSelector = new ComponentSelector(registry.All);
            componentSelector.SearchRequested += (s, e) => Search();

            environmentSelector = new EnvironmentSelector();
            environmentSelector.ManageGroupsRequested += (s, e) => ManageGroups();
            environmentSelector.AddConnectionRequested += (s, e) => AddAdditionalOrganization();
            environmentSelector.TestRequested += (s, e) => TestSelected();

            bigCompareButton = new Button
            {
                Text = "▶  Compare",
                Dock = DockStyle.Fill,
                Height = 36,
                Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold),
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 8, 0, 0),
            };
            bigCompareButton.Click += (s, e) => RunComparison();

            singleMode = new RadioButton { Text = "One component", AutoSize = true, Checked = true, Margin = new Padding(0, 2, 12, 2) };
            batchMode = new RadioButton { Text = "Several components", AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            batchMode.CheckedChanged += (s, e) => SetMode(batchMode.Checked);
            var modeRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = false };
            modeRow.Controls.Add(singleMode);
            modeRow.Controls.Add(batchMode);

            batchInput = new BatchInputPanel(registry.All) { Dock = DockStyle.Fill, Visible = false };
            batchInput.DetectRequested += (s, e) => DetectOnly();

            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(8, 4, 8, 8) };
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            left.Controls.Add(Heading("1. Component"), 0, 0);
            left.Controls.Add(modeRow, 0, 1);
            left.Controls.Add(componentSelector, 0, 2);
            left.Controls.Add(batchInput, 0, 3);
            left.Controls.Add(Heading("2. Environments"), 0, 4);
            left.Controls.Add(environmentSelector, 0, 5);
            left.Controls.Add(bigCompareButton, 0, 6);
            componentSelector.Dock = DockStyle.Fill;

            resultsView = new ResultsView();
            resultsView.ConnectRequested += (s, env) => AddAdditionalOrganization();
            batchView = new BatchView { Visible = false };

            split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Controls.Add(left);
            split.Panel2.Controls.Add(resultsView);
            split.Panel2.Controls.Add(batchView);

            Controls.Add(split);
            Controls.Add(toolbar);
            Size = new Size(1200, 760);
            ResumeLayout();
        }

        private static Label Heading(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 11f, FontStyle.Bold),
                ForeColor = Theme.Accent,
                Margin = new Padding(0, 8, 0, 2),
            };
        }

        private void OnLoad(object sender, EventArgs e)
        {
            split.SplitterDistance = Math.Min(400, Math.Max(320, Width / 3));
            if (!SettingsManager.Instance.TryLoad(GetType(), out settings) || settings == null)
            {
                settings = new PluginSettings();
            }

            componentSelector.SetQuery(new ComponentQuery
            {
                Type = settings.LastType,
                Table = settings.LastTable,
                Name = settings.LastName,
                SubType = settings.LastSubType,
            });
            batchInput.InputText = settings.LastBatchText;
            ReloadConnections(settings.SelectedConnections);
            resultsView.ShowIdle();
            batchMode.Checked = settings.BatchMode;
            SetMode(settings.BatchMode);
        }

        private bool IsBatch => batchMode.Checked;

        private void SetMode(bool batch)
        {
            componentSelector.Visible = !batch;
            batchInput.Visible = batch;
            resultsView.Visible = !batch;
            batchView.Visible = batch;
            compareButton.ToolTipText = batch ? "Compare all the components you entered across the ticked environments" : "Compare the component across the ticked environments";
            bigCompareButton.Text = batch ? "▶  Compare all" : "▶  Compare";
            exportButton.Enabled = !running && (batch ? batchView.Result != null : resultsView.Result != null);
            if (batch)
            {
                batchView.ShowIdle();
            }
        }

        private void ReloadConnections(System.Collections.Generic.IEnumerable<Guid> selection = null)
        {
            var current = selection?.ToList() ?? environmentSelector.SelectedIds.ToList();
            var connections = ConnectionCatalog.Load(ConnectionDetail, AdditionalConnectionDetails, m => LogWarning(m));
            if (ConnectionDetail?.ConnectionId != null)
            {
                pool.Register(ConnectionDetail.ConnectionId.Value, Service);
                if (!current.Contains(ConnectionDetail.ConnectionId.Value))
                {
                    current.Add(ConnectionDetail.ConnectionId.Value);
                }
            }

            environmentSelector.SetData(connections, settings.Groups, current);
        }

        private void SetRunning(bool value)
        {
            running = value;
            compareButton.Enabled = !value;
            bigCompareButton.Enabled = !value;
            cancelButton.Enabled = value;
            singleMode.Enabled = !value;
            batchMode.Enabled = !value;
            exportButton.Enabled = !value && (IsBatch ? batchView.Result != null : resultsView.Result != null);
        }

        // ---------------------------------------------------------------- Compare

        private void RunComparison()
        {
            if (running)
            {
                return;
            }

            if (IsBatch)
            {
                RunBatch();
                return;
            }

            var query = componentSelector.GetQuery(out var problem);
            if (query == null)
            {
                Inform(problem);
                return;
            }

            if (environmentSelector.Connections.Count == 0)
            {
                Inform("You have no saved connections yet. The XrmToolBox connection dialog opens now: add your environments there, then run the comparison.");
                AddAdditionalOrganization();
                return;
            }

            var selected = environmentSelector.Selected;
            if (selected.Count < 2)
            {
                Inform("Tick at least two environments (or a group) in '2. Environments' to compare.");
                return;
            }

            var info = componentSelector.SelectedInfo;
            if (!string.IsNullOrEmpty(info.SlowWarning)
                && MessageBox.Show(this, info.SlowWarning + "\n\nContinue?", ToolInfo.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            {
                return;
            }

            SaveSettings();
            var environments = selected.Select(c => new EnvironmentRef(c.Id, c.Name, c.Url, environmentSelector.GroupsOf(c))).ToList();
            var request = new ComparisonRequest
            {
                Query = query,
                Environments = environments,
                Options = settings.ToOptions(),
                MaxParallel = settings.MaxParallel,
            };

            resultsView.ShowRunning(environments);
            runCancellation = new CancellationTokenSource();
            var token = runCancellation.Token;
            var finished = 0;
            SetRunning(true);
            LogInfo($"Comparing {ReportTextFor(query)} across {environments.Count} environment(s).");

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Comparing {environments.Count} environment(s)…",
                IsCancelable = true,
                Work = (worker, args) =>
                {
                    var task = Task.Run(() => engine.Run(request, Connect, p => worker.ReportProgress(0, p), token));
                    while (!task.Wait(250))
                    {
                        if (worker.CancellationPending)
                        {
                            runCancellation.Cancel();
                        }
                    }

                    args.Result = task.Result;
                },
                ProgressChanged = e =>
                {
                    if (e.UserState is EnvironmentProgress p)
                    {
                        resultsView.ShowProgress(p);
                        if (p.Result != null)
                        {
                            finished++;
                            SetWorkingMessage($"Comparing… {finished} of {environments.Count} environment(s) done", 340, 150);
                        }
                    }
                },
                PostWorkCallBack = e =>
                {
                    SetRunning(false);
                    if (e.Error != null)
                    {
                        LogError("Comparison failed: " + e.Error);
                        resultsView.ShowIdle();
                        ShowErrorDialog(e.Error, "The comparison could not be completed");
                        return;
                    }

                    var result = (ComparisonResult)e.Result;
                    resultsView.Show(result);
                    exportButton.Enabled = true;
                    LogInfo($"{result.Assessment.Headline} ({result.Duration.TotalSeconds:0.0}s). " +
                            string.Join("; ", result.Results.Select(r => $"{r.Environment.Name}={r.State}/{r.VersionId}")));
                },
            });
        }

        private void CancelRun()
        {
            runCancellation?.Cancel();
            CancelWorker();
        }

        // ---------------------------------------------------------------- Several components (batch)

        /// <summary>Signals sent from the background batch run to the UI thread.</summary>
        private sealed class BatchStarted
        {
            public BatchStarted(List<BatchItem> items)
            {
                Items = items;
            }

            public List<BatchItem> Items { get; }
        }

        private List<BatchToken> ReadBatchTokens()
        {
            var tokens = BatchParser.Parse(batchInput.InputText, registry.All);
            if (tokens.Count == 0)
            {
                Inform("Type the components to compare in the box on the left, separated by ';' or one per line.\n\n" +
                       "For example:\nAccount; Active Accounts; new_/scripts/account.js; Salesperson; Account - Credit check");
            }

            return tokens;
        }

        private bool EnsureEnvironments(int minimum)
        {
            if (environmentSelector.Connections.Count == 0)
            {
                Inform("You have no saved connections yet. The XrmToolBox connection dialog opens now: add your environments there, then try again.");
                AddAdditionalOrganization();
                return false;
            }

            if (environmentSelector.Selected.Count < minimum)
            {
                Inform(minimum == 1
                    ? "Tick at least one environment. Names are looked up in the ticked environments, first one first."
                    : "Tick at least two environments (or a group) in '2. Environments' to compare.");
                return false;
            }

            return true;
        }

        private List<EnvironmentRef> SelectedEnvironmentRefs()
        {
            return environmentSelector.Selected.Select(c => new EnvironmentRef(c.Id, c.Name, c.Url, environmentSelector.GroupsOf(c))).ToList();
        }

        private bool ConfirmSlow(IEnumerable<BatchToken> tokens)
        {
            var ribbon = registry.Get(ComponentType.RibbonCommand).Info;
            return !tokens.Any(t => t.ExplicitType == ComponentType.RibbonCommand)
                   || MessageBox.Show(this, ribbon.SlowWarning + "\n\nContinue?", ToolInfo.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK;
        }

        /// <summary>"Detect types": look the names up and show what will be compared, without comparing yet.</summary>
        private void DetectOnly()
        {
            if (running)
            {
                return;
            }

            var tokens = ReadBatchTokens();
            if (tokens.Count == 0 || !EnsureEnvironments(1))
            {
                return;
            }

            var environments = SelectedEnvironmentRefs();
            var text = batchInput.Normalized;
            runCancellation = new CancellationTokenSource();
            var token = runCancellation.Token;
            SetRunning(true);
            batchView.ShowDetecting();
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Detecting the type of {tokens.Count} component(s)…",
                IsCancelable = true,
                Work = (worker, args) =>
                {
                    var task = Task.Run(() => detector.Detect(tokens, environments, Connect, m => worker.ReportProgress(0, m), token));
                    while (!task.Wait(250))
                    {
                        if (worker.CancellationPending)
                        {
                            runCancellation.Cancel();
                        }
                    }

                    args.Result = task.Result;
                },
                ProgressChanged = e =>
                {
                    if (e.UserState is string message)
                    {
                        SetWorkingMessage(message, 340, 150);
                    }
                },
                PostWorkCallBack = e =>
                {
                    SetRunning(false);
                    if (e.Error != null)
                    {
                        ShowErrorDialog(e.Error, "Detection failed");
                        return;
                    }

                    detectedText = text;
                    batchView.ShowDetection((IReadOnlyList<TokenDetection>)e.Result);
                },
            });
        }

        /// <summary>Compare all: detect types (unless already detected for this exact text), then compare every ticked component.</summary>
        private void RunBatch()
        {
            var tokens = ReadBatchTokens();
            if (tokens.Count == 0 || !EnsureEnvironments(2) || !ConfirmSlow(tokens))
            {
                return;
            }

            var environments = SelectedEnvironmentRefs();
            var text = batchInput.Normalized;
            var reuse = batchView.Detections != null && detectedText == text;
            var chosen = reuse ? batchView.SelectedItems() : null;
            if (reuse && chosen.Count == 0)
            {
                Inform("No component is ticked in 'Components to compare'. Tick at least one, or change the list on the left.");
                return;
            }

            SaveSettings();
            var options = settings.ToOptions();
            var maxParallel = settings.MaxParallel;
            var known = batchView.Detections;
            runCancellation = new CancellationTokenSource();
            var token = runCancellation.Token;
            SetRunning(true);
            if (!reuse)
            {
                batchView.ShowDetecting();
            }

            LogInfo($"Batch: {tokens.Count} entr(ies) across {environments.Count} environment(s): {string.Join("; ", tokens.Select(t => t.Raw))}");
            WorkAsync(new WorkAsyncInfo
            {
                Message = reuse ? $"Comparing {chosen.Count} component(s)…" : "Detecting component types…",
                IsCancelable = true,
                Work = (worker, args) =>
                {
                    var task = Task.Run(() =>
                    {
                        var detections = reuse ? known : detector.Detect(tokens, environments, Connect, m => worker.ReportProgress(0, m), token);
                        if (!reuse)
                        {
                            worker.ReportProgress(0, detections);
                        }

                        var items = reuse ? chosen : BatchItem.FromDetection(detections);
                        worker.ReportProgress(0, new BatchStarted(items));
                        return BatchRunner.Run(engine, items, environments, options, maxParallel, Connect, p => worker.ReportProgress(0, p), token, detections);
                    });
                    while (!task.Wait(250))
                    {
                        if (worker.CancellationPending)
                        {
                            runCancellation.Cancel();
                        }
                    }

                    args.Result = task.Result;
                },
                ProgressChanged = e =>
                {
                    switch (e.UserState)
                    {
                        case string message:
                            SetWorkingMessage(message, 340, 150);
                            break;
                        case IReadOnlyList<TokenDetection> detections:
                            detectedText = text;
                            batchView.ShowDetection(detections);
                            break;
                        case BatchStarted started:
                            batchView.ShowRunning(started.Items, environments);
                            break;
                        case BatchProgress p:
                            batchView.ShowProgress(p);
                            if (p.Environment == null && p.Finished == null)
                            {
                                SetWorkingMessage($"Component {p.Index + 1} of {p.Count}: {p.Item.Label}…", 340, 150);
                            }

                            break;
                    }
                },
                PostWorkCallBack = e =>
                {
                    SetRunning(false);
                    if (e.Error != null)
                    {
                        LogError("Batch comparison failed: " + e.Error);
                        ShowErrorDialog(e.Error, "The comparison could not be completed");
                        return;
                    }

                    var result = (BatchResult)e.Result;
                    batchView.ShowResult(result);
                    exportButton.Enabled = true;
                    LogInfo($"Batch: {result.Headline} ({result.Duration.TotalSeconds:0.0}s). " +
                            string.Join("; ", result.Items.Select(i => $"{i.Item.Label} [{i.Item.Description}]={i.StatusText}")));
                },
            });
        }

        private void ExportBatch(string extension, string path)
        {
            var batch = batchView.Result;
            switch (extension)
            {
                case "xlsx":
                    BatchExcelExporter.Export(batch, path);
                    break;
                case "csv":
                    BatchCsvExporter.Export(batch, path);
                    break;
                default:
                    BatchHtmlExporter.Export(batch, path);
                    break;
            }
        }

        private ServiceAttempt Connect(EnvironmentRef environment)
        {
            var saved = environmentSelector.Connections.FirstOrDefault(c => c.Id == environment.Id);
            if (saved == null)
            {
                return new ServiceAttempt { FailureState = ResultState.Error, Error = "This connection no longer exists in XrmToolBox." };
            }

            var outcome = pool.Connect(saved);
            switch (outcome.State)
            {
                case ConnectState.Connected:
                    return ServiceAttempt.Connected(outcome.Service);
                case ConnectState.SignInRequired:
                    return new ServiceAttempt { FailureState = ResultState.SignInRequired, Error = outcome.Error };
                default:
                    return new ServiceAttempt { FailureState = ResultState.Unreachable, Error = outcome.Error };
            }
        }

        // ---------------------------------------------------------------- Search

        private void Search()
        {
            var scope = componentSelector.GetSearchScope(out var text);
            var provider = registry.Get(scope.Type);
            var environment = environmentSelector.Selected.FirstOrDefault();
            if (environment == null)
            {
                if (environmentSelector.Connections.Count == 0)
                {
                    AddAdditionalOrganization();
                    return;
                }

                Inform("Tick at least one environment first. Search looks in the first ticked environment.");
                return;
            }

            if (!string.IsNullOrEmpty(provider.Info.SlowWarning)
                && MessageBox.Show(this, provider.Info.SlowWarning + "\n\nSearch now?", ToolInfo.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK)
            {
                return;
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Searching in {environment.Name}…",
                Work = (worker, args) =>
                {
                    var outcome = pool.Connect(environment);
                    if (outcome.State != ConnectState.Connected)
                    {
                        throw new InvalidOperationException($"Could not connect to {environment.Name}: {outcome.Error}");
                    }

                    args.Result = provider.Search(outcome.Service, scope, text, SearchLimit);
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        var error = ErrorClassifier.Classify(e.Error, provider.Info.RequiredTables);
                        Inform($"Search failed in {environment.Name}: {error.Message}\n\n{error.Guidance}");
                        return;
                    }

                    var candidates = (System.Collections.Generic.IReadOnlyList<ComponentCandidate>)e.Result;
                    if (candidates.Count == 0)
                    {
                        Inform($"Nothing matching '{text}' was found in {environment.Name}. Try part of the name, or check the table and type.");
                        return;
                    }

                    using (var form = new SearchResultsForm($"Search: {provider.Info.DisplayName}", environment.Name, candidates, SearchLimit))
                    {
                        if (form.ShowDialog(this) == DialogResult.OK && form.Selected != null)
                        {
                            var picked = form.Selected.ToQuery(scope.Type);
                            picked.SubType = picked.SubType ?? scope.SubType;
                            picked.Table = picked.Table ?? scope.Table;
                            componentSelector.SetQuery(picked, picked.PreferredId.HasValue);
                        }
                    }
                },
            });
        }

        // ---------------------------------------------------------------- Environments

        private void TestSelected()
        {
            var selected = environmentSelector.Selected;
            if (selected.Count == 0)
            {
                Inform("Tick the environments to test.");
                return;
            }

            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Testing {selected.Count} connection(s)…",
                Work = (worker, args) =>
                {
                    var lines = new ConcurrentDictionary<string, string>();
                    Parallel.ForEach(selected, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, settings.MaxParallel) }, c =>
                    {
                        var outcome = pool.Connect(c);
                        if (outcome.State != ConnectState.Connected)
                        {
                            lines[c.Name] = (outcome.State == ConnectState.SignInRequired ? "✖ Sign-in required: " : "✖ Failed: ") + outcome.Error;
                            return;
                        }

                        try
                        {
                            var version = ((RetrieveVersionResponse)outcome.Service.Execute(new RetrieveVersionRequest())).Version;
                            outcome.Service.Execute(new WhoAmIRequest());
                            lines[c.Name] = "✔ OK, version " + version;
                        }
                        catch (Exception ex)
                        {
                            var error = ErrorClassifier.Classify(ex);
                            lines[c.Name] = "✖ " + EnvironmentResult.Describe(error.State) + ": " + error.Message;
                        }
                    });
                    args.Result = string.Join("\n", lines.OrderBy(l => l.Key).Select(l => $"{l.Key}: {l.Value}"));
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowErrorDialog(e.Error, "Connection test failed");
                        return;
                    }

                    LogInfo("Connection test:\n" + e.Result);
                    MessageBox.Show(this, (string)e.Result, "Connection test", MessageBoxButtons.OK, MessageBoxIcon.Information);
                },
            });
        }

        private void ManageGroups()
        {
            using (var form = new GroupManagerForm(environmentSelector.Connections, settings.Groups))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    settings.Groups = form.Groups;
                    SaveSettings();
                    ReloadConnections();
                }
            }
        }

        private void EditOptions()
        {
            using (var form = new OptionsForm(settings))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    form.ApplyTo(settings);
                    SaveSettings();
                    if (resultsView.Result != null)
                    {
                        Inform("Options saved. Run the comparison again to apply them.");
                    }
                }
            }
        }

        // ---------------------------------------------------------------- Export

        private void Export(string extension)
        {
            var result = resultsView.Result;
            var batch = batchView.Result;
            if (IsBatch ? batch == null : result == null)
            {
                Inform("Run a comparison first.");
                return;
            }

            var filters = new Dictionary<string, string>
            {
                ["xlsx"] = "Excel workbook (*.xlsx)|*.xlsx",
                ["csv"] = "CSV file (*.csv)|*.csv",
                ["html"] = "HTML report (*.html)|*.html",
            };

            var fileName = IsBatch ? BatchMatrix.DefaultFileName(batch, extension) : ReportText.DefaultFileName(result, extension);
            using (var dialog = new SaveFileDialog { Filter = filters[extension], FileName = fileName, Title = "Export comparison" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    var impactSource = resultsView.ImpactSourceId;
                    switch (extension)
                    {
                        case var _ when IsBatch:
                            ExportBatch(extension, dialog.FileName);
                            break;
                        case "xlsx":
                            ExcelExporter.Export(result, dialog.FileName, impactSource);
                            break;
                        case "csv":
                            CsvExporter.Export(result, dialog.FileName);
                            break;
                        default:
                            HtmlReportExporter.Export(result, dialog.FileName, impactSource);
                            break;
                    }

                    LogInfo("Exported " + dialog.FileName);
                    if (MessageBox.Show(this, "Export saved. Open it now?", ToolInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                    }
                }
                catch (Exception ex)
                {
                    LogError("Export failed: " + ex);
                    ShowErrorDialog(ex, "Export failed");
                }
            }
        }

        // ---------------------------------------------------------------- Settings & help

        private void SaveSettings()
        {
            try
            {
                var query = componentSelector.GetSearchScope(out var name);
                settings.LastType = query.Type;
                settings.LastTable = query.Table;
                settings.LastSubType = query.SubType;
                settings.LastName = name;
                settings.SelectedConnections = environmentSelector.SelectedIds.ToList();
                settings.BatchMode = IsBatch;
                settings.LastBatchText = batchInput.InputText;
                SettingsManager.Instance.Save(GetType(), settings);
            }
            catch (Exception ex)
            {
                LogWarning("Could not save settings: " + ex.Message);
            }
        }

        private void Inform(string message)
        {
            MessageBox.Show(this, message, ToolInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static string ReportTextFor(ComponentQuery query)
        {
            return $"{query.Type} '{query.Describe()}'";
        }

        private void ShowHowTo()
        {
            Inform(
                "1. Component: pick the type, then type the table and name, or click Search to find it in the first ticked environment.\n" +
                "   Several components: choose 'Several components' and type the names separated by ';' (or one per line). " +
                "The type of each one is detected automatically; 'Detect types' shows what will be compared before you run.\n\n" +
                "2. Environments: tick two or more saved connections. Use Groups… to organise them (Dev, Test, Prod, clients, regions…). " +
                "Use Add connection… to add a new environment through XrmToolBox.\n\n" +
                "3. Compare (F5): every environment is read in the background. Environment noise (ids, timestamps, formatting) is ignored.\n\n" +
                "Results:\n" +
                "• Aligned: every environment has the same version.\n" +
                "• Diverged: there are several versions. Version groups show which environments share each one and what differs.\n" +
                "• Environments: state, version, last modified date and user for each environment.\n" +
                "• Deployment impact: pick a source environment to see what deploying it would change, create or overwrite.\n" +
                "• Side-by-side: double-click a version or environment to see exact line differences.\n\n" +
                "Export the results to Excel, CSV or HTML for release reviews. The tool never changes any environment.");
        }

        private void ShowAbout()
        {
            Inform($"{ToolInfo.Name}\nVersion {typeof(ComparerControl).Assembly.GetName().Version}\n\n" +
                   "Read-only: the tool only reads component metadata with your own XrmToolBox connections and permissions. " +
                   "It never changes an environment, stores no credentials and sends no data to any external service.\n\n" +
                   "Open source under the MIT license.\n" + ToolInfo.ProjectUrl);
        }

        private void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Inform("Could not open " + url + ": " + ex.Message);
            }
        }
    }
}
