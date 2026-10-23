namespace CrossEnvComponentComparer.Core.Model
{
    /// <summary>User-visible choices for what counts as "the same" component.</summary>
    public sealed class NormalizationOptions
    {
        /// <summary>Ignore generated layout ids (form tab/section/cell ids, handler ids, designer ids).</summary>
        public bool MaskLayoutIds { get; set; } = true;

        /// <summary>Ignore every GUID, including references to records such as views or users.</summary>
        public bool MaskAllGuids { get; set; }

        /// <summary>Ignore changes that only add, remove or move whitespace in scripts.</summary>
        public bool IgnoreScriptWhitespace { get; set; } = true;

        /// <summary>Classic ribbon only: include standard Microsoft (Mscrm.*) buttons, commands and rules.</summary>
        public bool IncludeStandardRibbonElements { get; set; }

        public NormalizationOptions Clone()
        {
            return (NormalizationOptions)MemberwiseClone();
        }

        public string Describe()
        {
            return $"Mask layout ids: {(MaskLayoutIds ? "on" : "off")}; mask all GUIDs: {(MaskAllGuids ? "on" : "off")}; " +
                   $"ignore script whitespace: {(IgnoreScriptWhitespace ? "on" : "off")}; standard ribbon elements: {(IncludeStandardRibbonElements ? "included" : "excluded")}";
        }
    }
}
