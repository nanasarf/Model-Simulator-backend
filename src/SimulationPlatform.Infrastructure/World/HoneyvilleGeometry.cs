using System.Security.Cryptography;
using System.Text.Json;

namespace SimulationPlatform.Infrastructure.World;

// Separate navigation digest; the economic template hash does not cover collision geometry.
public static class HoneyvilleGeometry
{
    private static readonly Rectangle[] Solids = JsonSerializer.Deserialize<Rectangle[]>(Read())!;
    public static string Version { get; } = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Solids)));
    public sealed record Rectangle(double X, double Y, double Width, double Height);
    private static byte[] Read()
    {
        using var stream = typeof(HoneyvilleGeometry).Assembly.GetManifestResourceStream(
            "SimulationPlatform.Infrastructure.World.honeyville-navigation-v1.json")!;
        using var buffer = new MemoryStream(); stream.CopyTo(buffer); return buffer.ToArray();
    }
    public static bool CanTravel(double x, double y, double nx, double ny)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(nx) || !double.IsFinite(ny)) return false;
        const double r = WorldPresenceStore.Radius;
        if (nx < 32 + r || ny < 32 + r || nx > 2016 - r || ny > 1504 - r) return false;
        foreach (var box in Solids)
        {
            double lo = 0, hi = 1;
            bool Axis(double origin, double delta, double min, double max)
            {
                if (delta == 0) return origin >= min && origin <= max;
                var a = (min - origin) / delta; var b = (max - origin) / delta;
                lo = Math.Max(lo, Math.Min(a, b)); hi = Math.Min(hi, Math.Max(a, b)); return lo <= hi;
            }
            if (Axis(x, nx - x, box.X - r, box.X + box.Width + r) &&
                Axis(y, ny - y, box.Y - r, box.Y + box.Height + r)) return false;
        }
        return true;
    }
}
