using System;
using System.Collections.Generic;
using System.Linq;
using CrossEnvComponentComparer.Core.Data.Providers;
using CrossEnvComponentComparer.Core.Model;

namespace CrossEnvComponentComparer.Core.Data
{
    public sealed class ProviderRegistry
    {
        public ProviderRegistry(IEnumerable<IComponentProvider> providers)
        {
            All = providers.ToList();
        }

        public IReadOnlyList<IComponentProvider> All { get; }

        public static ProviderRegistry CreateDefault()
        {
            return new ProviderRegistry(new IComponentProvider[]
            {
                new FormProvider(),
                new ViewProvider(),
                new WebResourceProvider(),
                new SecurityRoleProvider(),
                new RibbonCommandProvider(),
                new ModernCommandProvider(),
                new PluginStepProvider(),
                new ProcessProvider(),
            });
        }

        public IComponentProvider Get(ComponentType type)
        {
            return All.FirstOrDefault(p => p.Info.Type == type)
                   ?? throw new ArgumentOutOfRangeException(nameof(type), type, "No provider registered for this component type.");
        }
    }
}
