using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using SimulationPlatform.Application.Abstractions;
using SimulationPlatform.Application.Actions;
using SimulationPlatform.Application.Runtime;
using SimulationPlatform.Application.Rules;
using SimulationPlatform.Application.Classrooms;
using SimulationPlatform.Api;
using SimulationPlatform.Domain.Common;
using SimulationPlatform.Domain.Definitions;
using SimulationPlatform.Domain.Runtime;
using SimulationPlatform.Infrastructure.Persistence;
using SimulationPlatform.Infrastructure;
using SimulationPlatform.Infrastructure.Outbox;
using SimulationPlatform.Identity;
using SimulationPlatform.Identity.Authorization;
using SimulationPlatform.Simulations.Core.Contracts;
using SimulationPlatform.Simulations.Core.Authoring;
using SimulationPlatform.Simulations.Economics.SupplyDemand;
using SimulationPlatform.Simulations.Economics.Macroeconomics;
using SimulationPlatform.Simulations.Economics.Authoring;
using SimulationPlatform.Application.Ai;
using SimulationPlatform.Infrastructure.Ai;
using System.Threading.RateLimiting;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();
builder.Logging.AddDebug();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddHealthChecks().AddCheck<DatabaseReadinessHealthCheck>("database", timeout: TimeSpan.FromSeconds(5));
builder.Services.AddSignalR();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Simulation Platform API",
        Version = "v1",
        Description = "Backend API for the multiplayer educational simulation platform."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter the JWT access token returned by /api/v1/auth/login."
    });
});
var connectionString = builder.Configuration.GetConnectionString("Platform")
    ?? throw new InvalidOperationException("ConnectionStrings:Platform is required.");
var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>()
    ?? throw new InvalidOperationException($"{JwtOptions.Section} configuration is required.");
if (Encoding.UTF8.GetByteCount(jwt.SigningKey) < 32) throw new InvalidOperationException("JWT signing key must be at least 256 bits.");
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPooledDbContextFactory<PlatformDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<PlatformDbContext>>().CreateDbContext());
builder.Services.AddDbContext<IdentityDataContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
    .AddRoles<ApplicationRole>().AddEntityFrameworkStores<IdentityDataContext>().AddDefaultTokenProviders();
builder.Services.AddAuthentication().AddJwtBearer(options =>
{
    options.TokenValidationParameters = new() { ValidateIssuer = true, ValidIssuer = jwt.Issuer,
        ValidateAudience = true, ValidAudience = jwt.Audience, ValidateLifetime = true,
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ClockSkew = TimeSpan.FromSeconds(30), NameClaimType = ClaimTypes.NameIdentifier, RoleClaimType = ClaimTypes.Role };
    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var token = context.Request.Query["access_token"];
            if (!string.IsNullOrWhiteSpace(token) && (context.HttpContext.Request.Path.StartsWithSegments("/hubs/sessions") ||
                context.HttpContext.Request.Path.StartsWithSegments("/hubs/world")))
                context.Token = token;
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.Principal?.FindFirstValue("sub");
            var stamp = context.Principal?.FindFirstValue("security_stamp");
            var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
            if (!Guid.TryParse(subject, out var userId)) { context.Fail("Missing subject."); return; }
            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || !user.IsActive || !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(stamp ?? ""), Encoding.UTF8.GetBytes(user.SecurityStamp ?? "")))
                { context.Fail("Account security state changed."); return; }
            // Platform grants are authoritative Identity roles, never simulation assignments.
            var identity = (ClaimsIdentity)context.Principal!.Identity!;
            foreach (var claim in identity.FindAll(ClaimTypes.Role).ToArray()) identity.RemoveClaim(claim);
            foreach (var platformRole in await users.GetRolesAsync(user)) identity.AddClaim(new Claim(ClaimTypes.Role, platformRole));
        },
        OnAuthenticationFailed = context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("JwtBearer");
            logger.LogWarning(context.Exception, "JWT authentication failed for {Path}; trace {TraceId}", context.Request.Path, context.HttpContext.TraceIdentifier);
            return Task.CompletedTask;
        },
        OnChallenge = context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("JwtBearer");
            logger.LogDebug("JWT challenge {Error} for {Path}; trace {TraceId}", context.Error, context.Request.Path, context.HttpContext.TraceIdentifier);
            return Task.CompletedTask;
        },
        OnForbidden = context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("JwtBearer");
            logger.LogInformation("JWT authorization forbidden for {Path}; trace {TraceId}", context.Request.Path, context.HttpContext.TraceIdentifier);
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(PlatformPolicies.Instructor, policy => policy.RequireRole(PlatformRoles.Instructor, PlatformRoles.Administrator));
    options.AddPolicy(PlatformPolicies.Student, policy => policy.RequireRole(PlatformRoles.Student));
    options.AddPolicy(PlatformPolicies.Administrator, policy => policy.RequireRole(PlatformRoles.Administrator));
});
builder.Services.AddSingleton<IAuthorizationHandler, ManageOwnedResourceHandler>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddHostedService<DatabaseInitializer>();
builder.Services.AddSingleton<IIntegrationEventPublisher, SignalRIntegrationEventPublisher>();
builder.Services.AddSingleton<SessionConnectionRegistry>();
builder.Services.AddSingleton<SimulationPlatform.Infrastructure.World.WorldPresenceBroadcastQueue>(sp =>
    new(sp.GetRequiredService<TimeProvider>(), (change, ct) => sp.GetRequiredService<WorldPresenceDelivery>().Broadcast(change, ct)));
builder.Services.AddSingleton<SimulationPlatform.Infrastructure.World.WorldPresenceStore>(sp =>
    new(sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<SimulationPlatform.Infrastructure.World.WorldPresenceBroadcastQueue>()));
builder.Services.AddScoped<WorldPresenceAccess>();
builder.Services.AddSingleton(new WorldNavigationRegistration(
    SimulationPlatform.Simulations.Economics.CompetitiveMarket.World.CompetitiveMarketWorldProjector.DefaultBinding));
builder.Services.AddSingleton<WorldPresenceDelivery>();
builder.Services.AddSingleton<WorldPresenceLimiter>();
builder.Services.AddHostedService<WorldPresenceCleanup>();
builder.Services.AddSignalR().AddHubOptions<WorldPresenceHub>(options =>
{
    options.MaximumReceiveMessageSize = 2048;
    options.MaximumParallelInvocationsPerClient = 1;
    options.StreamBufferCapacity = 1;
});
builder.Services.AddHostedService<OutboxDispatcher>();
builder.Services.AddSingleton<SupplyDemandModel>();
builder.Services.AddSingleton<ISimulationModel>(sp => sp.GetRequiredService<SupplyDemandModel>());
builder.Services.AddSingleton<ShortRunMacroModel>();
builder.Services.AddSingleton<ISimulationModel>(sp => sp.GetRequiredService<ShortRunMacroModel>());
builder.Services.AddSingleton<SimulationPlatform.Simulations.Economics.CompetitiveMarket.CompetitiveMarketModel>();
builder.Services.AddSingleton<ISimulationModel>(sp => sp.GetRequiredService<SimulationPlatform.Simulations.Economics.CompetitiveMarket.CompetitiveMarketModel>());
builder.Services.AddSingleton<ISimulationModelRegistry, SimulationModelRegistry>();
builder.Services.AddSingleton<SimulationPlatform.Simulations.Core.World.IWorldProjector,
    SimulationPlatform.Simulations.Economics.CompetitiveMarket.World.CompetitiveMarketWorldProjector>();
builder.Services.AddSingleton<SimulationPlatform.Simulations.Core.World.IWorldProjectorRegistry,
    SimulationPlatform.Infrastructure.World.WorldProjectorRegistry>();
builder.Services.AddScoped<SessionReadAccess>();
builder.Services.AddScoped<SimulationPlatform.Application.World.IWorldBootstrapReader, EfWorldBootstrapReader>();
builder.Services.AddScoped<SimulationPlatform.Application.Assessment.IDecisionAttributionReader, EfDecisionAttributionReader>();
builder.Services.AddSingleton<IAuthoringCapabilityCatalog, DefaultAuthoringCapabilityCatalog>();
builder.Services.AddSingleton<IScenarioBlueprintAdapter, ShortRunMacroBlueprintAdapter>();
builder.Services.AddSingleton<IScenarioBlueprintAdapter, CompetitiveMarketBlueprintAdapter>();
builder.Services.AddSingleton<IScenarioBlueprintAdapterRegistry, ScenarioBlueprintAdapterRegistry>();
builder.Services.AddScoped<ScenarioBlueprintValidator>();
builder.Services.AddScoped<IScenarioBlueprintValidationPipeline, ScenarioBlueprintValidationPipeline>();
builder.Services.AddScoped<HostedScenarioAuthoringService>();
builder.Services.AddSingleton<IScenarioRuleCompiler, ScenarioRuleCompiler>();
builder.Services.AddScoped<EfRuntimeStore>();
builder.Services.AddScoped<IRuntimeStore>(sp => sp.GetRequiredService<EfRuntimeStore>());
builder.Services.AddScoped<IScenarioCatalog>(sp => sp.GetRequiredService<EfRuntimeStore>());
builder.Services.AddScoped<ITransactionRunner, EfTransactionRunner>();
builder.Services.AddScoped<IRoundExecutionStore>(sp => sp.GetRequiredService<EfRuntimeStore>());
builder.Services.AddScoped<IActionRuleEvaluator, EfActionRuleEvaluator>();
builder.Services.AddSingleton<RuleEngine>();
builder.Services.AddScoped<IAuditWriter, EfAuditWriter>();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<IIdempotencyRequestHasher, IdempotencyRequestHasher>();
builder.Services.AddSingleton<IProposalCommandFaultInjector, NoOpProposalCommandFaultInjector>();
builder.Services.AddScoped<IScenarioProposalApprovalService, ScenarioProposalApprovalService>();
builder.Services.AddScoped<IScenarioProposalRejectionService, ScenarioProposalRejectionService>();
builder.Services.AddScoped<SubmitActionHandler>();
builder.Services.AddScoped<IRuntimeCommandGuard, EfRuntimeCommandGuard>();
builder.Services.AddScoped<SimulationPlatform.Application.Classrooms.IDecisionSlotService, EfDecisionSlotService>();
builder.Services.AddSingleton<DecisionConflictRecovery>();
builder.Services.AddSingleton<SimulationPlatform.Application.Classrooms.IScenarioGameplayPolicy,
    SimulationPlatform.Simulations.Economics.CompetitiveMarket.PairedQuotationLabPolicyV2>();
builder.Services.AddScoped<SimulationPlatform.Application.Classrooms.IGameplaySessionReader, EfGameplaySessionReader>();
builder.Services.AddScoped<SimulationPlatform.Simulations.Economics.CompetitiveMarket.MarketWorkspaceReader>();
builder.Services.AddSingleton<SimulationPlatform.Application.Classrooms.IScenarioGameplayPolicy,
    SimulationPlatform.Simulations.Economics.CompetitiveMarket.PairedQuotationLabPolicy>();
builder.Services.AddSingleton<SimulationPlatform.Application.World.IWorldTemplateCatalog, SimulationPlatform.Infrastructure.World.WorldTemplateCatalog>();
builder.Services.AddSingleton(new SimulationPlatform.Application.World.WorldTemplateDescriptor("Honeyville", "Economics.CompetitiveMarket", "1.0.0",
    SimulationPlatform.Simulations.Economics.CompetitiveMarket.World.CompetitiveMarketWorldProjector.DefaultBinding));
builder.Services.AddScoped<ExecuteRoundHandler>();
builder.Services.AddScoped<IClassroomWorkflow, EfClassroomWorkflow>();
builder.Services.AddScoped<IScenarioDraftStore, EfScenarioDraftStore>();
builder.Services.AddScoped<IMacroClassroomGameplay, MacroClassroomGameplay>();
builder.Services.AddScoped<IMacroScenarioAuthoring, MacroScenarioAuthoring>();
builder.Services.AddScoped<SimulationPlatform.Application.Assessment.IAssessmentCommentStore, EfAssessmentCommentStore>();
builder.Services.AddScoped<IMacroLearningAnalytics, MacroLearningAnalytics>();
builder.Services.AddScoped<SimulationPlatform.Simulations.Economics.CompetitiveMarket.ICompetitiveMarketAuthoring, SimulationPlatform.Simulations.Economics.CompetitiveMarket.CompetitiveMarketAuthoring>();
builder.Services.AddScoped<SimulationPlatform.Simulations.Economics.CompetitiveMarket.ICompetitiveMarketGameplay, SimulationPlatform.Simulations.Economics.CompetitiveMarket.CompetitiveMarketGameplay>();

// --- AI scenario authoring orchestration ---
builder.Services.AddOptions<AiGenerationOptions>().Bind(builder.Configuration.GetSection(AiGenerationOptions.Section))
    .Validate(o => o.TimeoutSeconds is >= 1 and <= 120 && o.MaxOutputTokens is >= 128 and <= 8192 &&
        o.MaxRequestsPerUserPerHour is >= 1 and <= 1000 && o.MaxConcurrentRequests is >= 1 and <= 32 &&
        o.MaxRetries is >= 0 and <= 2 && o.InputCostPerMillionTokensUsd is not < 0 && o.OutputCostPerMillionTokensUsd is not < 0,
        "AI timeout/token/rate/concurrency/retry/cost settings must remain within supported bounds.").ValidateOnStart();
builder.Services.Configure<GroqOptions>(builder.Configuration.GetSection(GroqOptions.Section));
builder.Services.AddHttpClient<GroqScenarioProvider>((sp, client) =>
{
    var groq = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GroqOptions>>().Value;
    if (!Uri.TryCreate(groq.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("Groq:BaseUrl must be an absolute HTTPS endpoint.");
    client.BaseAddress = endpoint;
    client.Timeout = Timeout.InfiniteTimeSpan;
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddTransient<IAiScenarioProvider>(sp => sp.GetRequiredService<GroqScenarioProvider>());
builder.Services.AddScoped<IAiScenarioProviderRegistry, AiScenarioProviderRegistry>();
builder.Services.AddSingleton<AiProviderExecutionGate>();
builder.Services.AddSingleton<IModelRecommendationService, ModelRecommendationService>();
builder.Services.AddSingleton<IScenarioPlanToBlueprintBuilder, ScenarioPlanToBlueprintBuilder>();
builder.Services.AddSingleton<IScenarioSemanticValidator, ScenarioSemanticValidator>();
builder.Services.AddRateLimiter(options =>
{
    options.OnRejected = async (context, _) =>
    {
        await Results.Problem(
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "ai.rate_limited",
            detail: "Too many AI authoring requests were sent. Wait briefly and try again.")
            .ExecuteAsync(context.HttpContext);
    };
    options.AddPolicy("ai-scenario-generation", httpContext =>
    {
        var subject = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirstValue("sub") ?? "anonymous";
        return RateLimitPartition.GetSlidingWindowLimiter(subject, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = Math.Clamp(httpContext.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<AiGenerationOptions>>().Value.MaxRequestsPerUserPerHour, 1, 1000),
            Window = TimeSpan.FromHours(1),
            SegmentsPerWindow = 4,
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        });
    });
});

var app = builder.Build();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1/ai") || context.Request.Path.Value?.EndsWith("/ai-revisions", StringComparison.Ordinal) == true)
    {
        if (context.Request.ContentLength > 65536)
        { await Results.Problem(statusCode: 413, title: "ai.request_too_large", detail: "AI authoring requests are limited to 64 KiB.").ExecuteAsync(context); return; }
        var feature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false }) feature.MaxRequestBodySize = 65536;
    }
    await next(context);
});
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Simulation Platform API v1");
        options.RoutePrefix = "swagger";
        options.DisplayRequestDuration();
    });
}
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
static bool HasPostgresState(Exception? error, string state)
{
    for (var current = error; current is not null; current = current.InnerException)
        if (current is Npgsql.PostgresException postgres && postgres.SqlState == state) return true;
    return false;
}
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    if (error is not null)
        context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ApiExceptionHandler")
            .LogError(error, "Unhandled API request failure. TraceId={TraceId} Path={Path}", context.TraceIdentifier, context.Request.Path);
    var (status, code, detail) = error switch
    {
        DomainException domain when domain.Code == "authorization.forbidden" =>
            (StatusCodes.Status403Forbidden, domain.Code, domain.Message),
        DomainException domain when domain.Code.EndsWith(".not_found", StringComparison.Ordinal) || domain.Code == "decision.slot_not_found" =>
            (StatusCodes.Status404NotFound, domain.Code, domain.Message),
        DomainException domain when domain.Code.EndsWith(".version_conflict", StringComparison.Ordinal) =>
            (StatusCodes.Status409Conflict, domain.Code, domain.Message),
        DomainException domain when domain.Code == "ai.request_invalid" =>
            (StatusCodes.Status400BadRequest, domain.Code, domain.Message),
        DomainException domain when domain.Code is "idempotency.conflict" or "round.already_executed" or
            "decision.stale" or
            "market.quotation_already_confirmed" or "decision.slot_stale" or "decision.confirmation_superseded" or
            "decision.slot_not_confirmed" or "decision.correction_closed" or "decision.correction_pending" or
            "decision.designation_invalid" or
            "session.status_conflict" or "session.frozen" or "session.participation_change_not_allowed" or
            "session.admission_closed" or "role.capacity_reached" or "classroom.active_session" or "classroom.impact_changed" or "classroom.closed" or "classroom.closure_confirmation_required" =>
            (StatusCodes.Status409Conflict, domain.Code, domain.Message),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "concurrency.conflict", "The resource changed; reload and retry."),
        DbUpdateException dbUpdate when dbUpdate.InnerException is Npgsql.PostgresException { SqlState: "40001" } =>
            (StatusCodes.Status409Conflict, "concurrency.conflict", "The resource changed concurrently; reload and retry."),
        Npgsql.PostgresException { SqlState: "40001" } =>
            (StatusCodes.Status409Conflict, "concurrency.conflict", "The resource changed concurrently; reload and retry."),
        Exception exception when HasPostgresState(exception, "40001") =>
            (StatusCodes.Status409Conflict, "concurrency.conflict", "The resource changed concurrently; reload and retry."),
        DbUpdateException dbUpdate when dbUpdate.InnerException is Npgsql.PostgresException { SqlState: "23505" } =>
            (StatusCodes.Status409Conflict, "persistence.duplicate", "The operation conflicts with an existing resource."),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "authentication.required", "Authentication is required."),
        SecurityTokenException => (StatusCodes.Status401Unauthorized, "authentication.invalid_token", "The supplied token is invalid."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.QuotaExceeded => (StatusCodes.Status429TooManyRequests, "ai.quota_exceeded", "The AI provider's request quota was exceeded. Try again later."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.Timeout => (StatusCodes.Status504GatewayTimeout, "ai.generation_timeout", "The AI generation request timed out."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.Unavailable => (StatusCodes.Status502BadGateway, "ai.provider_unavailable", "The AI provider is currently unavailable."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.InvalidOutput => (StatusCodes.Status422UnprocessableEntity, "ai.invalid_output", "The AI provider returned output that failed validation."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.UnsupportedModel => (StatusCodes.Status422UnprocessableEntity, "ai.unsupported_model", "The requested simulation model/version is not supported for AI generation."),
        AiProviderException ai when ai.Kind == AiProviderErrorKind.Unconfigured => (StatusCodes.Status503ServiceUnavailable, "ai.unconfigured", "AI scenario generation is not configured on this deployment."),
        DomainException domain => (StatusCodes.Status422UnprocessableEntity, domain.Code, domain.Message),
        _ => (StatusCodes.Status500InternalServerError, "server.error", "An unexpected error occurred.")
    };
    context.Response.StatusCode = status;
    await Results.Problem(statusCode: status, title: code, detail: detail,
        extensions: new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier,
            ["validationIssues"] = error is AiProviderException invalid ? invalid.Diagnostics : null }).ExecuteAsync(context);
}));

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready");
app.MapPost("/api/v1/auth/register", async (RegisterRequest request, UserManager<ApplicationUser> users, IClock clock, PlatformDbContext auditDb, HttpContext http) =>
{
    var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = request.Email.Trim(), Email = request.Email.Trim(), CreatedAt = clock.UtcNow };
    var created = await users.CreateAsync(user, request.Password);
    if (!created.Succeeded) return Results.ValidationProblem(created.Errors.GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));
    var roleAdded = await users.AddToRoleAsync(user, PlatformRoles.Student);
    if (!roleAdded.Succeeded) return Results.Problem(statusCode: 500, title: "identity.role_assignment_failed");
    auditDb.AuditRecords.Add(AuditFactory.Create(user.Id, "Identity.Registered", "User", user.Id.ToString(), http.TraceIdentifier, clock.UtcNow));
    await auditDb.SaveChangesAsync();
    return Results.Created($"/api/v1/users/{user.Id}", new { user.Id, user.Email });
});
app.MapPost("/api/v1/auth/login", async (LoginRequest request, UserManager<ApplicationUser> users, ITokenService tokens,
    PlatformDbContext auditDb, IClock clock, HttpContext http, CancellationToken ct) =>
{
    var user = await users.FindByEmailAsync(request.Email.Trim());
    if (user is null || !user.IsActive || !await users.CheckPasswordAsync(user, request.Password))
    {
        auditDb.AuditRecords.Add(AuditFactory.Create(user?.Id, "Identity.LoginFailed", "User", user?.Id.ToString() ?? "unknown", http.TraceIdentifier, clock.UtcNow));
        await auditDb.SaveChangesAsync(ct);
        return Results.Problem(statusCode: 401, title: "authentication.invalid_credentials");
    }
    var roles = await users.GetRolesAsync(user);
    auditDb.AuditRecords.Add(AuditFactory.Create(user.Id, "Identity.LoginSucceeded", "User", user.Id.ToString(), http.TraceIdentifier, clock.UtcNow));
    await auditDb.SaveChangesAsync(ct);
    return Results.Ok(await tokens.IssueAsync(user, roles.ToArray(), ct));
});
app.MapPost("/api/v1/auth/refresh", async (RefreshRequest request, ITokenService tokens, CancellationToken ct) =>
    Results.Ok(await tokens.RotateAsync(request.RefreshToken, ct)));
app.MapPost("/api/v1/auth/logout", async (RefreshRequest request, ITokenService tokens, CancellationToken ct) =>
{
    await tokens.RevokeAsync(request.RefreshToken, "logout", ct);
    return Results.NoContent();
});
app.MapGet("/api/v1/auth/me", async (ClaimsPrincipal principal, UserManager<ApplicationUser> users) =>
{
    var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
    var user = subject is null ? null : await users.FindByIdAsync(subject);
    if (user is null || !user.IsActive) return Results.Unauthorized();
    var platformRoles = (await users.GetRolesAsync(user)).Where(x => x is PlatformRoles.Student or PlatformRoles.Instructor or PlatformRoles.Administrator).Order().ToArray();
    return Results.Ok(new CurrentPlatformSession(user.Id, user.Email, platformRoles));
}).RequireAuthorization();
app.MapGet("/api/v1/models", (IEnumerable<ISimulationModel> models) => models.Select(x => x.Descriptor));
app.MapPost("/api/v1/sessions/{sessionId:guid}/actions", async (Guid sessionId, SubmitActionRequest request,
    ClaimsPrincipal principal, HttpRequest httpRequest, PlatformDbContext db, SubmitActionHandler handler,
    DecisionConflictRecovery recovery, CancellationToken cancellationToken) =>
{
    var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
    if (!Guid.TryParse(subject, out var userId)) return Results.Unauthorized();
    if (request.ActionCode == MacroActions.TriggerShock) throw new DomainException("authorization.forbidden", "Instructor shocks cannot be submitted as Student decisions.");
    var participant = await db.Participants.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId && x.UserId == userId && x.Status == ParticipationStatuses.Active && db.Sessions.Any(s => s.Id == x.SessionId), cancellationToken);
    if (participant is null || participant.TeamId != request.TeamId) return Results.NotFound();
    if (!await db.Sessions.AnyAsync(x => x.Id == sessionId && x.Status == "Running", cancellationToken))
        throw new DomainException("session.not_running", "Decisions can only be submitted while the session is running.");
    var command = new SubmitActionCommand(sessionId, request.TeamId, userId, request.RoleAssignmentId,
        request.ActionCode, request.Payload, httpRequest.Headers["Idempotency-Key"].ToString(), request.ExpectedRound, request.ExpectedPhase, request.ExpectedSlotGeneration);
    var result = await recovery.Run(sessionId, () => handler.HandleAsync(command, cancellationToken).AsTask(),
        fresh => fresh.GetRequiredService<SubmitActionHandler>().HandleAsync(command, cancellationToken).AsTask());
    return Results.Accepted($"/api/v1/sessions/{sessionId}/actions/{result.Id}", result);
}).RequireAuthorization(PlatformPolicies.Student);
app.MapPost("/api/v1/sessions/{sessionId:guid}/rounds/current/execute", async (Guid sessionId,
    ExecuteRoundRequest request, ClaimsPrincipal principal, HttpContext http, PlatformDbContext db, IAuthorizationService authorization,
    ExecuteRoundHandler handler, CancellationToken ct) =>
{
    var ownership = await db.Sessions.Where(x => x.Id == sessionId)
        .Join(db.Classrooms, session => session.ClassroomId, classroom => classroom.Id, (session, classroom) => classroom)
        .Join(db.Courses, classroom => classroom.CourseId, course => course.Id,
            (_, course) => new OwnedSessionResource(course.OwnerUserId)).SingleOrDefaultAsync(ct);
    if (ownership is null) return Results.NotFound();
    var allowed = await authorization.AuthorizeAsync(principal, ownership, new ManageOwnedResourceRequirement());
    if (!allowed.Succeeded) return Results.NotFound();
    var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
    if (!Guid.TryParse(subject, out var actorId)) return Results.Unauthorized();
    return Results.Ok(await handler.HandleAsync(new(sessionId, request.TeamId, actorId, request.ExecutionId, http.TraceIdentifier), ct));
}).RequireAuthorization(PlatformPolicies.Instructor);
app.MapHub<SessionHub>("/hubs/sessions");
app.MapHub<WorldPresenceHub>("/hubs/world", options => options.CloseOnAuthenticationExpiration = true);
app.MapWorldFoundation();
app.MapClassroomWorkflow();
app.MapMacroGameplay();
app.MapCompetitiveMarket();
app.MapScenarioDiscovery();
app.MapAuthoring();
app.MapScenarioProposals();
app.MapAiScenarios();
app.Run();

public sealed record SubmitActionRequest(Guid TeamId, Guid RoleAssignmentId, string ActionCode, JsonElement Payload,
    int? ExpectedRound = null, string? ExpectedPhase = null, long? ExpectedSlotGeneration = null);
public sealed record RegisterRequest(string Email, string Password);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ExecuteRoundRequest(Guid TeamId, Guid ExecutionId);
public sealed record OwnedSessionResource(Guid OwnerUserId) : IOwnedResource;
[Authorize]
[method: Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
public sealed class SessionHub(PlatformDbContext db, SessionConnectionRegistry connections) : Microsoft.AspNetCore.SignalR.Hub
{
    public SessionHub(PlatformDbContext db) : this(db, new SessionConnectionRegistry()) { }

    public async Task JoinSession(Guid sessionId)
    {
        var subject = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub");
        if (!Guid.TryParse(subject, out var userId)) throw new HubException("authentication.required");
        await using var fence = await ClassroomCommandLease.ForSessionAsync(db, sessionId, Context.ConnectionAborted);
        var student = Context.User!.IsInRole(PlatformRoles.Student);
        var instructor = Context.User.IsInRole(PlatformRoles.Instructor) || Context.User.IsInRole(PlatformRoles.Administrator);
        var participant = student ? await db.Participants.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId && x.UserId == userId && x.Status == ParticipationStatuses.Active && db.Sessions.Any(s => s.Id == x.SessionId)) : null;
        var owns = instructor && await db.Sessions.Where(x => x.Id == sessionId)
            .Join(db.Classrooms, x => x.ClassroomId, x => x.Id, (_, room) => room)
            .Join(db.Courses, x => x.CourseId, x => x.Id, (_, course) => course.OwnerUserId).AnyAsync(x => x == userId);
        if (participant is null && !owns) throw new HubException("session.not_found");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"session:{sessionId}");
        connections.Add(userId, sessionId, Context.ConnectionId);
        // Private projection data is recovered over authorized HTTP, not broadcast.
    }
    public async Task LeaveSession(Guid sessionId)
    {
        var subject = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Context.User?.FindFirstValue("sub");
        if (Guid.TryParse(subject, out var userId)) connections.Remove(userId, sessionId, Context.ConnectionId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"session:{sessionId}");
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.RemoveConnection(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }
}
public sealed class SessionConnectionRegistry
{
    private readonly ConcurrentDictionary<(Guid UserId, Guid SessionId), ConcurrentDictionary<string, byte>> connections = new();

    public void Add(Guid userId, Guid sessionId, string connectionId) =>
        connections.GetOrAdd((userId, sessionId), _ => new ConcurrentDictionary<string, byte>())[connectionId] = 0;

    public void Remove(Guid userId, Guid sessionId, string connectionId)
    {
        if (!connections.TryGetValue((userId, sessionId), out var values)) return;
        values.TryRemove(connectionId, out _);
        if (values.IsEmpty) connections.TryRemove((userId, sessionId), out _);
    }

    public string[] RemoveFromSession(Guid userId, Guid sessionId)
    {
        if (!connections.TryRemove((userId, sessionId), out var values)) return [];
        return values.Keys.ToArray();
    }

    public string[] ForSession(Guid sessionId) => connections.Where(x => x.Key.SessionId == sessionId).SelectMany(x => x.Value.Keys).Distinct().ToArray();
    public void ForgetSession(Guid sessionId)
    {
        foreach (var key in connections.Keys.Where(x => x.SessionId == sessionId)) connections.TryRemove(key, out _);
    }

    public void RemoveConnection(string connectionId)
    {
        foreach (var pair in connections.ToArray())
        {
            pair.Value.TryRemove(connectionId, out _);
            if (pair.Value.IsEmpty) connections.TryRemove(pair.Key, out _);
        }
    }
}

public sealed class SignalRIntegrationEventPublisher(Microsoft.AspNetCore.SignalR.IHubContext<SessionHub> hub, SessionConnectionRegistry connections,
    SimulationPlatform.Infrastructure.World.WorldPresenceStore? presence = null,
    Microsoft.AspNetCore.SignalR.IHubContext<WorldPresenceHub>? worldHub = null, WorldPresenceDelivery? presenceDelivery = null)
    : IIntegrationEventPublisher
{
    public SignalRIntegrationEventPublisher(Microsoft.AspNetCore.SignalR.IHubContext<SessionHub> hub)
        : this(hub, new SessionConnectionRegistry()) { }

    public async ValueTask PublishAsync(Guid messageId, string type, string payloadJson, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(payloadJson);
        var root = document.RootElement;
        var hasId = root.TryGetProperty("sessionId", out var id) || root.TryGetProperty("SessionId", out id);
        var sessionId = hasId && id.ValueKind == JsonValueKind.String && id.TryGetGuid(out var parsed) ? parsed : Guid.Empty;
        if (sessionId == Guid.Empty) return;
        if (type == "SessionAccessClosed")
        {
            var affected = connections.ForSession(sessionId);
            // Retain the registry until every send/removal succeeds so outbox retries remain effective.
            await hub.Clients.Clients(affected).SendAsync("SessionAccessRevoked", new { messageId, sessionId, status = "Closed" }, ct);
            foreach (var connectionId in affected) await hub.Groups.RemoveFromGroupAsync(connectionId, $"session:{sessionId}", ct);
            if (presence is not null && worldHub is not null && presenceDelivery is not null)
            {
                // Cleanup may already have removed presence. Retain the transport targets
                // independently until both hub notifications have succeeded.
                var worldConnections = affected;
                await worldHub.Clients.Clients(worldConnections).SendAsync("WorldAccessRevoked", new { messageId, sessionId, status = "Closed" }, ct);
                foreach (var connectionId in worldConnections)
                    foreach (var change in presence.Remove(connectionId, sessionId)) await presenceDelivery.Send(change);
            }
            connections.ForgetSession(sessionId);
        }
        if (type is "SessionParticipantLeft" or "SessionParticipantRemoved" &&
            (root.TryGetProperty("userId", out var userElement) || root.TryGetProperty("UserId", out userElement)) &&
            userElement.ValueKind == JsonValueKind.String && userElement.TryGetGuid(out var userId))
        {
            foreach (var connectionId in connections.RemoveFromSession(userId, sessionId))
                await hub.Groups.RemoveFromGroupAsync(connectionId, $"session:{sessionId}", ct);
            await hub.Clients.User(userId.ToString()).SendAsync("SessionAccessRevoked", new
            {
                sessionId,
                status = type == "SessionParticipantRemoved" ? ParticipationStatuses.Removed : ParticipationStatuses.Left
            }, ct);
        }
        // A generic invalidation avoids exposing private event types or original payloads.
        await hub.Clients.Group($"session:{sessionId}").SendAsync("SessionStateChanged", new { messageId, payload = new { sessionId } }, ct);
    }
}
public sealed record CurrentPlatformSession(Guid Id, string? Email, IReadOnlyList<string> PlatformRoles);
public partial class Program;
public static class AuditFactory
{
    public static AuditRow Create(Guid? actor, string action, string resourceType, string resourceId, string traceId, DateTimeOffset at) =>
        new() { Id = Guid.NewGuid(), ActorUserId = actor, Action = action, ResourceType = resourceType,
            ResourceId = resourceId, TraceId = traceId, MetadataJson = "{}", OccurredAt = at };
}
