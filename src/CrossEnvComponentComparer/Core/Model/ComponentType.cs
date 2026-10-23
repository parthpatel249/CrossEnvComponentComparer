namespace CrossEnvComponentComparer.Core.Model
{
    public enum ComponentType
    {
        Form,
        View,
        WebResource,
        SecurityRole,
        RibbonCommand,
        ModernCommand,
        PluginStep,
        Process,
    }

    /// <summary>A choice for <see cref="ComponentQuery.SubType"/> (form type, view type, process category…).</summary>
    public sealed class SubTypeOption
    {
        public SubTypeOption(int value, string label)
        {
            Value = value;
            Label = label;
        }

        public int Value { get; }

        public string Label { get; }

        public override string ToString()
        {
            return Label;
        }
    }
}
