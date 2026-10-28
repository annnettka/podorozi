using System.Net;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Api;
using PoDorozi.Application;
using PoDorozi.Infrastructure;
using PoDorozi.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
// A read-only, one-shot operator check: no web listener, workers or migrations start.
if (builder.Configuration.GetValue<bool>("DeploymentCheck"))
{
    Environment.ExitCode = await DeploymentPreflight.Run(builder.Configuration);
    return;
}
builder.Services.AddPersistentDataProtection(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
builder.Services.AddAuthentication("Session").AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>("Session", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("routing",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)??"anonymous",_=>new FixedWindowRateLimiterOptions {PermitLimit=6,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("mobility", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    if (builder.Environment.IsDevelopment())
    {
        // cloudflared -> loopback Vite -> loopback Kestrel. Never trust all proxies.
        if (!o.KnownProxies.Contains(IPAddress.Loopback)) o.KnownProxies.Add(IPAddress.Loopback);
        if (!o.KnownProxies.Contains(IPAddress.IPv6Loopback)) o.KnownProxies.Add(IPAddress.IPv6Loopback);
    }
    foreach (var value in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
        o.KnownProxies.Add(IPAddress.Parse(value));
});
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 32768);
var app = builder.Build();
app.Use(AuthenticationDiagnostics.Correlate);
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    await Results.Problem(statusCode: response.StatusCode, title: response.StatusCode switch
    {
        401 => "Увійдіть через Telegram, щоб продовжити.", 403 => "Доступ заборонено.",
        404 => "Не знайдено.", 429 => "Забагато спроб. Спробуйте за хвилину.", _ => "Не вдалося виконати запит."
    }).ExecuteAsync(context.HttpContext);
});
if (!app.Environment.IsDevelopment()) { app.UseHsts(); app.UseHttpsRedirection(); }
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    if (HttpMethods.IsPost(ctx.Request.Method) || HttpMethods.IsPut(ctx.Request.Method) || HttpMethods.IsDelete(ctx.Request.Method) || HttpMethods.IsPatch(ctx.Request.Method))
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        var allowed = app.Configuration.GetSection("Security:AllowedOrigins").Get<string[]>() ?? [];
        var ownOrigin = new Uri($"{ctx.Request.Scheme}://{ctx.Request.Host}");
        var sameOrigin = Uri.TryCreate(origin, UriKind.Absolute, out var originUri) && originUri.AbsolutePath == "/" &&
            originUri.Query.Length == 0 && originUri.Fragment.Length == 0 && originUri.UserInfo.Length == 0 &&
            Uri.Compare(originUri, ownOrigin, UriComponents.SchemeAndServer, UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0;
        if (ctx.Request.Headers["X-PoDorozi"] != "1" || (origin.Length > 0 && !sameOrigin && !allowed.Contains(origin, StringComparer.OrdinalIgnoreCase)))
        { await Results.Problem(statusCode: 403, title: "Не вдалося перевірити адресу застосунку. Відкрийте його з актуального меню бота.", extensions: new Dictionary<string, object?> { ["code"] = "origin_not_allowed" }).ExecuteAsync(ctx); return; }
    }
    await next(ctx);
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "ПоДорозі API v1"));
}
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapHealthChecks("/health/routing",new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions { Predicate=r=>r.Name=="routing" });
var api = app.MapGroup("/api/v1");
api.MapPost("/auth/telegram", async (TelegramAuthRequest input, IIdentityService identity, ISessionService sessions, HttpContext ctx, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(input.InitData)) throw new IdentityRejectedException(stage: "init_data");
    if (input.InitData.Length > 16384) throw new IdentityRejectedException(stage: "format");
    var profile = await identity.SignIn(input.InitData, ct);
    if (ctx.Request.Cookies[SessionCookie.Name(app.Environment, ctx.Request.IsHttps)] is { } previous) await sessions.Revoke(previous, ct);
    var ticket = await sessions.Create(profile.Id, ct);
    SessionCookie.Write(ctx, app.Environment, ticket);
    AuthenticationDiagnostics.Write(ctx, "AUTH_SESSION_ISSUED", "session", false);
    return Results.Ok(profile);
}).RequireRateLimiting("auth");
api.MapPost("/auth/refresh", async (ISessionService sessions, HttpContext ctx, CancellationToken ct) =>
{
    var token = ctx.Request.Cookies[SessionCookie.Name(app.Environment, ctx.Request.IsHttps)];
    var ticket = token is null ? null : await sessions.Refresh(token, ct);
    if (ticket is null) return Results.Unauthorized();
    SessionCookie.Write(ctx, app.Environment, ticket);
    return Results.NoContent();
}).RequireAuthorization();
api.MapPost("/auth/logout", async (ISessionService sessions, HttpContext ctx, CancellationToken ct) =>
{
    if (ctx.Request.Cookies[SessionCookie.Name(app.Environment, ctx.Request.IsHttps)] is { } token) await sessions.Revoke(token, ct);
    ctx.Response.Cookies.Delete(SessionCookie.Name(app.Environment, ctx.Request.IsHttps), SessionCookie.Options(app.Environment, ctx.Request.IsHttps));
    return Results.NoContent();
});
api.MapGet("/users/me", async (IIdentityService identity, ClaimsPrincipal user, CancellationToken ct) =>
    await identity.Profile(CurrentUser.Id(user), ct) is { } profile ? Results.Ok(profile) : Results.Unauthorized()).RequireAuthorization();
api.MapGet("/locations", async (ITripRepository repo, CancellationToken ct) => Results.Ok(await repo.Locations(ct)));
api.MapGet("/trips", async ([AsParameters] TripQuery query, ITripRepository repo, TimeProvider clock, CancellationToken ct) =>
    Results.Ok(await repo.List(query.Filter(), null, clock.GetUtcNow(), ct)));
api.MapGet("/trips/{id:guid}", async (Guid id, ITripRepository repo, AppDbContext db, ClaimsPrincipal principal, CancellationToken ct) => {
    Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var viewer);
    var visible = await db.Trips.AnyAsync(t => t.Id == id && ((t.Driver.DeletionRequestedAt == null && !t.Driver.IsDeleted) || t.DriverId == viewer ||
        db.Bookings.Any(b => b.TripId == id && b.PassengerId == viewer) || db.Conversations.Any(c => c.TripId == id && c.PassengerId == viewer) || db.TripOffers.Any(o => o.TripId == id && o.RideRequest.PassengerId == viewer)), ct);
    return visible && await repo.Find(id, ct) is {} trip ? Results.Ok(trip) : Results.NotFound();
});
api.MapPost("/trips", async (CreateTripRequest input, TripService service, ClaimsPrincipal user, CancellationToken ct) =>
{
    var trip = await service.Create(CurrentUser.Id(user), input, ct);
    return Results.Created($"/api/v1/trips/{trip.Id}", trip);
}).RequireAuthorization();
api.MapGet("/users/me/trips", async ([AsParameters] TripQuery query, ClaimsPrincipal user, ITripRepository repo, TimeProvider clock, CancellationToken ct) =>
    Results.Ok(await repo.List(query.Filter(), CurrentUser.Id(user), clock.GetUtcNow(), ct))).RequireAuthorization();
api.MapPost("/ride-requests", async (CreateRideRequestRequest input, RideRequestService service, ClaimsPrincipal user, CancellationToken ct) =>
{
    var request = await service.Create(CurrentUser.Id(user), input, ct);
    return Results.Created($"/api/v1/ride-requests/{request.Id}", request);
}).RequireAuthorization();
api.MapGet("/ride-requests", async ([AsParameters] TripQuery query, IRideRequestRepository repo, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
    Results.Ok(await repo.List(query.Filter(), CurrentUser.Id(user), false, clock.GetUtcNow(), ct))).RequireAuthorization();
api.MapGet("/users/me/ride-requests", async ([AsParameters] TripQuery query, IRideRequestRepository repo, ClaimsPrincipal user, TimeProvider clock, CancellationToken ct) =>
    Results.Ok(await repo.List(query.Filter(), CurrentUser.Id(user), true, clock.GetUtcNow(), ct))).RequireAuthorization();
api.MapGet("/ride-requests/{id:guid}", async (Guid id, IRideRequestRepository repo, AppDbContext db, ClaimsPrincipal principal, CancellationToken ct) => {
    var viewer = CurrentUser.Id(principal);
    var visible = await db.RideRequests.AnyAsync(r => r.Id == id && ((r.Passenger.DeletionRequestedAt == null && !r.Passenger.IsDeleted) || r.PassengerId == viewer || db.TripOffers.Any(o => o.RideRequestId == id && o.Trip.DriverId == viewer)), ct);
    return visible && await repo.Find(id, ct) is {} request ? Results.Ok(request) : Results.NotFound();
}).RequireAuthorization();
api.MapPost("/ride-requests/{id:guid}/cancel", async (Guid id, IRideRequestRepository repo, ClaimsPrincipal user, CancellationToken ct) =>
    await repo.Cancel(id, CurrentUser.Id(user), ct) ? Results.NoContent() : Results.NotFound()).RequireAuthorization();
api.MapMobility();
api.MapRoadMobility();
app.Run();

public partial class Program;
public sealed record TelegramAuthRequest(string InitData);
