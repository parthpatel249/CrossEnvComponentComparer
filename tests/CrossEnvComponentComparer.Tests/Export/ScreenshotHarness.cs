using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using CrossEnvComponentComparer.Core.Compare;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Core.Model;
using CrossEnvComponentComparer.Plugin;
using CrossEnvComponentComparer.Tests.Fakes;
using CrossEnvComponentComparer.UI;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CrossEnvComponentComparer.Tests.Export
{
    /// <summary>
    /// Renders the real tool UI with a sample comparison to PNG files (for visual checks and README screenshots).
    /// Runs only when the CECC_SCREENSHOT_DIR environment variable is set.
    /// </summary>
    [TestClass]
    public class ScreenshotHarness
    {
        private const string ExtraRow =
            "<row><cell id=\"{e1f2a3b4-0000-4000-8000-000000000099}\"><labels><label description=\"Customer tier\" languagecode=\"1033\" /></labels>" +
            "<control id=\"new_tier\" classid=\"{3EF39988-22BB-4f0b-BBBE-64B5A3748AEE}\" datafieldname=\"new_tier\" /></cell></row>";

        [TestMethod]
        [TestCategory("Screenshot")]
        public void RenderScreens()
        {
            var output = Environment.GetEnvironmentVariable("CECC_SCREENSHOT_DIR");
            if (string.IsNullOrEmpty(output))
            {
                Assert.Inconclusive("Set CECC_SCREENSHOT_DIR to render screenshots.");
            }

            Directory.CreateDirectory(output);
            var result = SampleFormComparison();
            ExceptionDispatchInfo error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Render(result, output);
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }

        private static void Render(ComparisonResult result, string output)
        {
            Application.EnableVisualStyles();
            using (var form = new Form { Width = 1440, Height = 860, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ShowInTaskbar = false })
            {
                ComparerControl control;
                try
                {
                    control = new ComparerControl { Dock = DockStyle.Fill };
                }
                catch (Exception ex)
                {
                    Assert.Inconclusive("ComparerControl needs the XrmToolBox host: " + ex.Message);
                    return;
                }

                form.Controls.Add(control);
                form.Show();
                Application.DoEvents();

                var selector = (ComponentSelector)Field(control, "componentSelector");
                selector.SetQuery(new ComponentQuery { Type = ComponentType.Form, Table = "account", Name = "Account", SubType = 2 });

                var connections = result.Results
                    .Select(r => new CrossEnvComponentComparer.Connections.SavedConnection(r.Environment.Id, r.Environment.Name, "Default", r.Environment.Url, null))
                    .ToList();
                var groups = connections
                    .GroupBy(c => result.Results.First(r => r.Environment.Id == c.Id).Environment.Groups.First())
                    .Where(g => g.Key != "Other")
                    .Select(g => new CrossEnvComponentComparer.Settings.EnvironmentGroup
                    {
                        Name = g.Key,
                        Members = g.Select(CrossEnvComponentComparer.Settings.ConnectionRef.From).ToList(),
                    })
                    .ToList();
                var environments = (EnvironmentSelector)Field(control, "environmentSelector");
                environments.SetData(connections, groups, connections.Select(c => c.Id));
                var results = (ResultsView)Field(control, "resultsView");
                results.Show(result);
                Application.DoEvents();
                Save(form, Path.Combine(output, "1-version-groups.png"));

                var tabs = results.Controls.OfType<TabControl>().Single();
                tabs.SelectedIndex = 1;
                Application.DoEvents();
                Save(form, Path.Combine(output, "2-environments.png"));

                tabs.SelectedIndex = 2;
                Application.DoEvents();
                Save(form, Path.Combine(output, "3-deployment-impact.png"));

                // Several components (batch) mode
                var lab = new Batch.BatchTests.Lab(rich: true);
                var registry = ProviderRegistry.CreateDefault();
                var tokens = Core.Batch.BatchParser.Parse(Batch.BatchTests.Input, registry.All);
                var detections = new Core.Batch.ComponentDetector(registry).Detect(tokens, lab.Environments, lab.Connect);
                var batch = lab.Run(Batch.BatchTests.Input);
                ((RadioButton)Field(control, "batchMode")).Checked = true;
                ((BatchInputPanel)Field(control, "batchInput")).InputText = Batch.BatchTests.Input.Replace(";\n", ";\r\n");
                var batchConnections = lab.Environments
                    .Select(e => new CrossEnvComponentComparer.Connections.SavedConnection(e.Id, "Contoso " + e.Name, "Default", e.Url, null))
                    .ToList();
                environments.SetData(batchConnections, new List<CrossEnvComponentComparer.Settings.EnvironmentGroup>(), batchConnections.Select(c => c.Id));
                var batchView = (BatchView)Field(control, "batchView");
                batchView.ShowDetection(detections);
                Application.DoEvents();
                Save(form, Path.Combine(output, "5-batch-detection.png"));

                batchView.ShowRunning(Core.Batch.BatchItem.FromDetection(detections), lab.Environments);
                batchView.ShowResult(batch);
                Application.DoEvents();
                Save(form, Path.Combine(output, "6-batch-results.png"));

                batchView.Controls.OfType<TabControl>().Single().SelectedIndex = 2;
                Application.DoEvents();
                Save(form, Path.Combine(output, "7-batch-matrix.png"));
                form.Hide();
            }

            using (var diff = new DiffViewerForm(result, result.Baseline, result.Groups.First(g => !g.IsBaseline))
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-3000, -3000),
                ShowInTaskbar = false,
            })
            {
                diff.Show();
                Application.DoEvents();
                Save(diff, Path.Combine(output, "4-side-by-side.png"));
            }
        }

        private static object Field(object target, string name)
        {
            return target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static void Save(Control control, string path)
        {
            using (var bitmap = new Bitmap(control.Width, control.Height))
            {
                control.DrawToBitmap(bitmap, new Rectangle(0, 0, control.Width, control.Height));
                bitmap.Save(path, ImageFormat.Png);
            }
        }

        internal static ComparisonResult SampleFormComparison()
        {
            var xml = TestData.Fixture("form_account_main.xml");
            var hotfix = xml.Replace("<!--EXTRA_ROW-->", "<row><cell><labels><label description=\"Hotfix flag\" languagecode=\"1033\" /></labels><control id=\"new_hotfix\" datafieldname=\"new_hotfix\" /></cell></row>");
            var specs = new (string name, string group, string formXml, string user)[]
            {
                ("Contoso Dev", "Dev", xml.Replace("<!--EXTRA_ROW-->", ExtraRow), "Priya Developer"),
                ("Contoso Test", "Test", TestData.RegenerateLayoutIds(xml), "Release Pipeline"),
                ("Contoso UAT", "Test", xml, "Release Pipeline"),
                ("Contoso Prod EMEA", "Prod", xml, "Release Pipeline"),
                ("Contoso Prod US", "Prod", hotfix, "Support Hotfix"),
                ("Contoso Training", "Other", null, null),
                ("Contoso Sandbox", "Other", "NOACCESS", null),
            };

            var services = new Dictionary<Guid, FakeOrganizationService>();
            var envs = new List<EnvironmentRef>();
            foreach (var spec in specs)
            {
                var env = new EnvironmentRef(Guid.NewGuid(), spec.name, $"https://{spec.name.ToLowerInvariant().Replace(' ', '-')}.crm.dynamics.com", new[] { spec.group });
                var fake = new FakeOrganizationService(spec.name);
                if (spec.formXml == "NOACCESS")
                {
                    fake.FailWith = () => new System.ServiceModel.FaultException<Microsoft.Xrm.Sdk.OrganizationServiceFault>(
                        new Microsoft.Xrm.Sdk.OrganizationServiceFault { ErrorCode = unchecked((int)0x80040220), Message = "Principal user is missing prvReadSystemForm privilege." });
                }
                else if (spec.formXml != null)
                {
                    fake.Add(TestData.Form(spec.formXml, modifiedBy: spec.user));
                }

                services[env.Id] = fake;
                envs.Add(env);
            }

            return new ComparisonEngine(ProviderRegistry.CreateDefault()).Run(
                new ComparisonRequest { Query = new ComponentQuery { Type = ComponentType.Form, Table = "account", Name = "Account", SubType = 2 }, Environments = envs },
                e => ServiceAttempt.Connected(new ReadOnlyOrganizationService(services[e.Id])));
        }
    }
}
