using System.ComponentModel.Composition;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;

namespace CrossEnvComponentComparer.Plugin
{
    /// <summary>
    /// MEF entry point discovered by XrmToolBox.
    /// </summary>
    [Export(typeof(IXrmToolBoxPlugin)),
     ExportMetadata("Name", ToolInfo.Name),
     ExportMetadata("Description", ToolInfo.Description),
     ExportMetadata("SmallImageBase64", PluginIcons.Small32),
     ExportMetadata("BigImageBase64", PluginIcons.Big80),
     ExportMetadata("BackgroundColor", "AliceBlue"),
     ExportMetadata("PrimaryFontColor", "Black"),
     ExportMetadata("SecondaryFontColor", "DimGray")]
    public class ComparerPlugin : PluginBase
    {
        public override IXrmToolBoxPluginControl GetControl()
        {
            return new ComparerControl();
        }
    }

    internal static class ToolInfo
    {
        public const string Name = "Cross-Environment Component Comparer";

        // Public repository (keep in sync with RepositoryUrl in Directory.Build.props).
        public const string ProjectUrl = "https://github.com/parthpatel249/CrossEnvComponentComparer";

        public const string Description =
            "Compare a form, view, script, security role, command, plugin step or process across many environments. " +
            "See drift, version groups, exact differences and deployment risk before you deploy. Read-only.";
    }
}
