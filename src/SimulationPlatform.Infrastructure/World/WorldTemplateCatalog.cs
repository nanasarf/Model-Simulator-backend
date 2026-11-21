using SimulationPlatform.Application.World;

namespace SimulationPlatform.Infrastructure.World;

public sealed class WorldTemplateCatalog(IEnumerable<WorldTemplateDescriptor> templates) : IWorldTemplateCatalog
{
    public IReadOnlyList<WorldTemplateDescriptor> Compatible(string modelIdentifier, string modelVersion) =>
        templates.Where(x => x.ModelIdentifier == modelIdentifier && x.ModelVersion == modelVersion)
            .OrderBy(x => x.Binding.TemplateId, StringComparer.Ordinal).ToArray();
}
