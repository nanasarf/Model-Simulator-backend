using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Application.World;

public sealed record WorldTemplateDescriptor(string Name, string ModelIdentifier, string ModelVersion, WorldBinding Binding);
public interface IWorldTemplateCatalog
{
    IReadOnlyList<WorldTemplateDescriptor> Compatible(string modelIdentifier, string modelVersion);
}
