using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using CrossEnvComponentComparer.Connections;
using McTools.Xrm.Connection;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using XrmToolBox.Extensibility;

namespace CrossEnvComponentComparer.Plugin
{
    /// <summary>
    /// Main tool control. Phase 0: connection diagnostics (lists saved connections and tests them in the background).
    /// </summary>
    public class ComparerControl : MultipleConnectionsPluginControlBase
    {
        private readonly ConnectionPool pool = new ConnectionPool();
        private ListView connectionList;
        private TextBox logBox;
        private ToolStripButton testButton;

        public ComparerControl()
        {
            BuildUi();
            Load += (s, e) => ReloadConnections();
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            if (detail?.ConnectionId != null)
            {
                pool.Register(detail.ConnectionId.Value, newService);
            }

            if (IsHandleCreated)
            {
                ReloadConnections();
            }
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

            ReloadConnections();
        }

        private void BuildUi()
        {
            SuspendLayout();

            var toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
            var closeButton = new ToolStripButton("Close") { ToolTipText = "Close this tool" };
            closeButton.Click += (s, e) => CloseTool();
            var reloadButton = new ToolStripButton("Reload saved connections");
            reloadButton.Click += (s, e) => ReloadConnections();
            testButton = new ToolStripButton("Test selected connections") { Font = new Font(Font, FontStyle.Bold) };
            testButton.Click += (s, e) => TestSelected();
            var addButton = new ToolStripButton("Add connection…") { ToolTipText = "Open the XrmToolBox connection dialog" };
            addButton.Click += (s, e) => AddAdditionalOrganization();
            var copyLogButton = new ToolStripButton("Copy log");
            copyLogButton.Click += (s, e) =>
            {
                if (logBox.TextLength > 0)
                {
                    Clipboard.SetText(logBox.Text);
                }
            };
            toolbar.Items.AddRange(new ToolStripItem[]
            {
                closeButton, new ToolStripSeparator(), reloadButton, testButton, addButton, new ToolStripSeparator(), copyLogButton,
            });

            connectionList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                HideSelection = false,
            };
            connectionList.Columns.Add("Connection", 220);
            connectionList.Columns.Add("Connection file", 130);
            connectionList.Columns.Add("URL", 260);
            connectionList.Columns.Add("Status", 130);
            connectionList.Columns.Add("Signed in as", 170);
            connectionList.Columns.Add("Version", 110);
            connectionList.Columns.Add("Details", 420);

            logBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9f),
            };

            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            split.Panel1.Controls.Add(connectionList);
            split.Panel2.Controls.Add(logBox);

            Controls.Add(split);
            Controls.Add(toolbar);
            Size = new Size(1000, 600);
            Resize += (s, e) => split.SplitterDistance = Math.Max(120, (int)(split.Height * 0.62));
            ResumeLayout();
        }

        private void Log(string message)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
            LogInfo(message);
            if (logBox.InvokeRequired)
            {
                logBox.BeginInvoke(new Action(() => logBox.AppendText(line + Environment.NewLine)));
            }
            else
            {
                logBox.AppendText(line + Environment.NewLine);
            }
        }

        private void ReloadConnections()
        {
            var checkedIds = new HashSet<Guid>(connectionList.CheckedItems.Cast<ListViewItem>().Select(i => ((SavedConnection)i.Tag).Id));
            var connections = ConnectionCatalog.Load(ConnectionDetail, AdditionalConnectionDetails, Log);

            if (ConnectionDetail?.ConnectionId != null)
            {
                pool.Register(ConnectionDetail.ConnectionId.Value, Service);
                checkedIds.Add(ConnectionDetail.ConnectionId.Value);
            }

            connectionList.BeginUpdate();
            connectionList.Items.Clear();
            foreach (var c in connections)
            {
                var item = new ListViewItem(new[] { c.Name, c.FileName ?? string.Empty, c.Url, "Not tested", string.Empty, string.Empty, string.Empty })
                {
                    Tag = c,
                    Checked = checkedIds.Contains(c.Id),
                };
                connectionList.Items.Add(item);
            }

            connectionList.EndUpdate();
            Log($"Found {connections.Count} saved connection(s) in {connections.Select(c => c.FileName).Distinct().Count()} connection file(s).");
        }

        private ListViewItem RowFor(Guid id)
        {
            return connectionList.Items.Cast<ListViewItem>().FirstOrDefault(i => ((SavedConnection)i.Tag).Id == id);
        }

        private void TestSelected()
        {
            var selected = connectionList.CheckedItems.Cast<ListViewItem>().Select(i => (SavedConnection)i.Tag).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "Tick one or more connections in the list, then click 'Test selected connections'.",
                    ToolInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            foreach (var c in selected)
            {
                SetRow(new TestResult(c.Id, "Waiting…"));
            }

            Log($"Testing {selected.Count} connection(s), up to 4 at a time…");
            WorkAsync(new WorkAsyncInfo
            {
                Message = $"Testing {selected.Count} connection(s)…",
                IsCancelable = true,
                Work = (worker, args) =>
                {
                    Parallel.ForEach(selected, new ParallelOptions { MaxDegreeOfParallelism = 4 }, c =>
                    {
                        if (worker.CancellationPending)
                        {
                            return;
                        }

                        worker.ReportProgress(0, new TestResult(c.Id, "Connecting…"));
                        worker.ReportProgress(0, TestOne(c));
                    });
                },
                ProgressChanged = e =>
                {
                    if (e.UserState is TestResult r)
                    {
                        SetRow(r);
                    }
                },
                PostWorkCallBack = e =>
                {
                    if (e.Error != null)
                    {
                        ShowErrorDialog(e.Error, "Connection test failed");
                        return;
                    }

                    Log("Connection test finished. Click 'Copy log' and paste the result back to the developer.");
                },
            });
        }

        private void SetRow(TestResult r)
        {
            var row = RowFor(r.ConnectionId);
            if (row == null)
            {
                return;
            }

            row.SubItems[3].Text = r.Status;
            if (r.User != null)
            {
                row.SubItems[4].Text = r.User;
            }

            if (r.Version != null)
            {
                row.SubItems[5].Text = r.Version;
            }

            if (r.Details != null)
            {
                row.SubItems[6].Text = r.Details;
            }

            row.ForeColor = r.Status.StartsWith("OK", StringComparison.Ordinal) ? Color.DarkGreen
                : r.Status.StartsWith("Sign-in", StringComparison.Ordinal) ? Color.DarkOrange
                : r.Status.StartsWith("Failed", StringComparison.Ordinal) ? Color.Firebrick
                : SystemColors.WindowText;
        }

        private TestResult TestOne(SavedConnection c)
        {
            var started = DateTime.UtcNow;
            var outcome = pool.Connect(c);
            if (outcome.State != ConnectState.Connected)
            {
                var status = outcome.State == ConnectState.SignInRequired ? "Sign-in required" : "Failed";
                Log($"{c.Name}: {status} – {outcome.Error}");
                return new TestResult(c.Id, status) { Details = outcome.Error };
            }

            var svc = outcome.Service;
            var details = new StringBuilder();
            try
            {
                var userId = ((WhoAmIResponse)svc.Execute(new WhoAmIRequest())).UserId;
                var version = ((RetrieveVersionResponse)svc.Execute(new RetrieveVersionRequest())).Version;
                var user = svc.Retrieve("systemuser", userId, new ColumnSet("fullname")).GetAttributeValue<string>("fullname");
                details.Append($"connected in {(DateTime.UtcNow - started).TotalSeconds:0.0}s");

                // Spike: classic ribbon payload size and format.
                try
                {
                    var t = DateTime.UtcNow;
                    var ribbon = (RetrieveEntityRibbonResponse)svc.Execute(new RetrieveEntityRibbonRequest
                    {
                        EntityName = "account",
                        RibbonLocationFilter = RibbonLocationFilters.All,
                    });
                    var xml = Unzip(ribbon.CompressedEntityXml);
                    details.Append($"; account ribbon {ribbon.CompressedEntityXml.Length / 1024} KB zipped, {xml.Length / 1024} KB xml, {(DateTime.UtcNow - t).TotalSeconds:0.0}s");
                }
                catch (Exception ex)
                {
                    details.Append("; ribbon: " + ex.GetBaseException().Message);
                }

                // Spike: modern commands table available and readable.
                try
                {
                    var q = new QueryExpression("appaction") { ColumnSet = new ColumnSet("uniquename"), TopCount = 1 };
                    svc.RetrieveMultiple(q);
                    details.Append("; appaction readable");
                }
                catch (Exception ex)
                {
                    details.Append("; appaction: " + ex.GetBaseException().Message);
                }

                Log($"{c.Name}: OK as {user}, version {version}, {details}");
                return new TestResult(c.Id, "OK") { User = user, Version = version, Details = details.ToString() };
            }
            catch (Exception ex)
            {
                Log($"{c.Name}: connected but a read failed – {ex.GetBaseException().Message}");
                return new TestResult(c.Id, "Failed") { Details = ex.GetBaseException().Message };
            }
        }

        private static string Unzip(byte[] compressed)
        {
            using (var zip = new ZipArchive(new MemoryStream(compressed), ZipArchiveMode.Read))
            using (var reader = new StreamReader(zip.Entries[0].Open(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private sealed class TestResult
        {
            public TestResult(Guid connectionId, string status)
            {
                ConnectionId = connectionId;
                Status = status;
            }

            public Guid ConnectionId { get; }

            public string Status { get; }

            public string User { get; set; }

            public string Version { get; set; }

            public string Details { get; set; }
        }
    }
}
