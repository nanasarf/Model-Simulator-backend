using System.Security.Cryptography;
using System.Text.Json;

namespace SimulationPlatform.Simulations.Core.World;

public sealed record WorldBinding(string TemplateId, string TemplateVersion, string TemplateHash,
    string ProjectorId, string ProjectorVersion, int SchemaVersion = 1);
public sealed record WorldTransform(decimal X, decimal Y, decimal Rotation = 0);
public sealed record WorldRegion(string Id, decimal X, decimal Y, decimal Width, decimal Height);
public sealed record WorldVisual(string PrefabKey, string VariantKey);
// Quantitative indicators are decimal text, preserving precision across JSON/JavaScript.
public sealed record WorldIndicator(string Key, string Value, string UnitKey);
public sealed record WorldEntity(string Id, string Kind, string RegionId, WorldTransform Transform,
    WorldVisual Visual, IReadOnlyList<WorldIndicator> Indicators);
public sealed record WorldCue(string Id, string Kind, string EntityId, int DurationMs);
public sealed record WorldProjectionContext(WorldBinding Binding, JsonElement VisibleModelState);
public sealed record WorldProjectionResult(IReadOnlyList<WorldRegion> Regions,
    IReadOnlyList<WorldEntity> Entities, IReadOnlyList<WorldCue> Cues);
public sealed record WorldProjectorDescriptor(string Identifier, string Version,
    string ModelIdentifier, string ModelVersion);
public interface IWorldProjector
{
    WorldProjectorDescriptor Descriptor { get; }
    bool Supports(WorldBinding binding);
    WorldProjectionResult Project(WorldProjectionContext context);
}
public interface IWorldProjectorRegistry
{
    IWorldProjector? Resolve(string modelIdentifier, string modelVersion, WorldBinding binding);
}
// Content hashes identify complete snapshots; they are NOT ordered stream revisions.
public sealed record WorldSnapshot(int SchemaVersion, Guid SessionId, Guid TeamId,
    string SourceStamp, string ContentHash, WorldBinding Binding,
    IReadOnlyList<WorldRegion> Regions, IReadOnlyList<WorldEntity> Entities);

public static class WorldContractRules
{
    public static bool IsValid(WorldBinding binding) => binding.SchemaVersion == 1 &&
        Key(binding.TemplateId) && Key(binding.TemplateVersion) && Key(binding.ProjectorId) &&
        Key(binding.ProjectorVersion) && binding.TemplateHash is { Length: 64 } &&
        binding.TemplateHash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal static bool Key(string? value) => value is { Length: > 0 and <= 100 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
}

public static class WorldSnapshotFactory
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static WorldSnapshot Create(Guid sessionId, Guid teamId, string sourceStamp,
        WorldBinding binding, WorldProjectionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!WorldContractRules.IsValid(binding)) throw new ArgumentException("Invalid world binding.", nameof(binding));
        if (result.Regions.Count > 100 || result.Entities.Count > 5000 || result.Cues.Count > 100)
            throw new ArgumentException("Projection exceeds world limits.", nameof(result));
        var regions = result.Regions.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        var entities = result.Entities.OrderBy(x => x.Id, StringComparer.Ordinal).Select(x =>
            x with { Indicators = x.Indicators.OrderBy(i => i.Key, StringComparer.Ordinal).ToArray() }).ToArray();
        if (regions.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != regions.Length ||
            entities.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != entities.Length ||
            regions.Any(x => !WorldContractRules.Key(x.Id) || x.Width <= 0 || x.Height <= 0) ||
            entities.Any(x => !WorldContractRules.Key(x.Id) || !WorldContractRules.Key(x.Kind) ||
                !WorldContractRules.Key(x.Visual.PrefabKey) || !WorldContractRules.Key(x.Visual.VariantKey) ||
                !regions.Any(r => r.Id == x.RegionId) || x.Indicators.Count > 100 ||
                x.Indicators.Any(i => !WorldContractRules.Key(i.Key) || !WorldContractRules.Key(i.UnitKey) || i.Value is not { Length: > 0 and <= 128 }) ||
                x.Indicators.Select(i => i.Key).Distinct(StringComparer.Ordinal).Count() != x.Indicators.Count))
            throw new ArgumentException("Projection contains invalid or duplicate entities/regions/indicators.", nameof(result));
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new { binding, regions, entities }, JsonOptions);
        if (canonical.Length > 1_048_576) throw new ArgumentException("Projection exceeds snapshot byte limit.", nameof(result));
        return new(1, sessionId, teamId, sourceStamp, Convert.ToHexStringLower(SHA256.HashData(canonical)), binding, regions, entities);
    }
}
