using SimulationPlatform.Simulations.Core.World;

namespace SimulationPlatform.Infrastructure.World;

public sealed class WorldProjectorRegistry : IWorldProjectorRegistry
{
    private readonly Dictionary<(string, string, string, string), IWorldProjector> projectors;

    public WorldProjectorRegistry(IEnumerable<IWorldProjector> registered) => projectors = registered.ToDictionary(
        p => (p.Descriptor.ModelIdentifier, p.Descriptor.ModelVersion, p.Descriptor.Identifier, p.Descriptor.Version));

    public IWorldProjector? Resolve(string modelIdentifier, string modelVersion, WorldBinding binding) =>
        WorldContractRules.IsValid(binding) && projectors.TryGetValue(
            (modelIdentifier, modelVersion, binding.ProjectorId, binding.ProjectorVersion), out var projector) &&
            projector.Supports(binding) ? projector : null;
}
