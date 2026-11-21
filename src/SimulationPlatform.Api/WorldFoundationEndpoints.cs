using System.Security.Claims;
using SimulationPlatform.Application.Assessment;
using SimulationPlatform.Application.World;
using SimulationPlatform.Identity;
using SimulationPlatform.Identity.Authorization;

namespace SimulationPlatform.Api;

public static class WorldFoundationEndpoints
{
    public static IEndpointRouteBuilder MapWorldFoundation(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/world/templates", (string modelIdentifier, string modelVersion, IWorldTemplateCatalog catalog) =>
            Results.Ok(catalog.Compatible(modelIdentifier, modelVersion))).RequireAuthorization(PlatformPolicies.Instructor)
            .Produces<IReadOnlyList<WorldTemplateDescriptor>>();
        endpoints.MapGet("/api/v1/sessions/{sessionId:guid}/world/bootstrap", async (Guid sessionId, Guid? teamId,
            ClaimsPrincipal user, HttpContext http, IWorldBootstrapReader reader, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            var instructor = user.IsInRole(PlatformRoles.Instructor) || user.IsInRole(PlatformRoles.Administrator);
            if (!instructor && !user.IsInRole(PlatformRoles.Student)) return Results.Forbid();
            var result = await reader.ReadAsync(UserId(user), instructor, sessionId, teamId, ct);
            return Results.Json(result, statusCode: result.Status == "projection-unavailable" ? 503 : 200);
        }).RequireAuthorization().Produces<WorldBootstrap>().Produces<WorldBootstrap>(503);

        endpoints.MapGet("/api/v1/sessions/{sessionId:guid}/decisions/me", async (Guid sessionId, int? page, int? pageSize,
            ClaimsPrincipal user, HttpContext http, IDecisionAttributionReader reader, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(await reader.ReadAsync(UserId(user), false, sessionId, null, page ?? 1, pageSize ?? 25, ct));
        }).RequireAuthorization(PlatformPolicies.Student).Produces<DecisionAttributionPage>();

        endpoints.MapGet("/api/v1/sessions/{sessionId:guid}/decisions", async (Guid sessionId, Guid? subjectId, int? page, int? pageSize,
            ClaimsPrincipal user, HttpContext http, IDecisionAttributionReader reader, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(await reader.ReadAsync(UserId(user), true, sessionId, subjectId, page ?? 1, pageSize ?? 25, ct));
        }).RequireAuthorization(PlatformPolicies.Instructor).Produces<DecisionAttributionPage>();
        return endpoints;
    }

    private static Guid UserId(ClaimsPrincipal user) => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? user.FindFirstValue("sub"), out var id) ? id : throw new UnauthorizedAccessException("Authentication is required.");
}
