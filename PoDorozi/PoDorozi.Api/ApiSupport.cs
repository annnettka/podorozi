using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Npgsql;
using Microsoft.EntityFrameworkCore;
using PoDorozi.Application;
using PoDorozi.Domain;

namespace PoDorozi.Api;

public sealed class TripQuery
{
    public Guid? FromLocationId { get; set; }
    public Guid? ToLocationId { get; set; }
    public DateTimeOffset? DepartureFrom { get; set; }
    public DateTimeOffset? DepartureTo { get; set; }
    public int? MinSeats { get; set; }
    public bool? FreeOnly { get; set; }
    public int? Page { get; set; }
    public int? PageSize { get; set; }
    public string? Period { get; set; }
    public string? OriginDistrict { get; set; }
    public string? Search { get; set; }
    public string? Scope { get; set; }
    public bool? IncludeFull { get; set; }
    public TripFilter Filter()
    {
        District? district = null;
        if (OriginDistrict is not null) {
            if (!Enum.TryParse<District>(OriginDistrict, out var parsed) || !Enum.IsDefined(parsed) || parsed.ToString() != OriginDistrict) throw new OperationException(400, "Некоректний район.");
            district = parsed;
        }
        if (Scope is not (null or "all" or "mine" or "nearby")) throw new OperationException(400, "Некоректна область пошуку.");
        return new(FromLocationId, ToLocationId, DepartureFrom, DepartureTo, MinSeats ?? 1, FreeOnly ?? false, Page ?? 1, PageSize ?? 12, Period ?? "active", district, Search, Scope is "all" or "mine", Scope == "nearby", IncludeFull ?? false);
    }
}
public static class CurrentUser
{
    public static Guid Id(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
public static class SessionCookie
{
    public static string Name(IHostEnvironment env, bool isHttps = false) =>
        env.IsDevelopment() && !isHttps ? "podorozi_session" : "__Host-podorozi_session";
    public static CookieOptions Options(IHostEnvironment env, bool isHttps = false)
    {
        var secure = !env.IsDevelopment() || isHttps;
        var options = new CookieOptions
        {
            HttpOnly = true, Secure = secure,
            SameSite = secure ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/", IsEssential = true
        };
        // Secure partitioned cookies also work inside Telegram Web's embedded Mini App.
        if (secure) options.Extensions.Add("Partitioned");
        return options;
    }
    public static void Write(HttpContext ctx, IHostEnvironment env, SessionTicket ticket)
    {
        var options = Options(env, ctx.Request.IsHttps); options.Expires = ticket.ExpiresAt;
        ctx.Response.Cookies.Append(Name(env, ctx.Request.IsHttps), ticket.Token, options);
    }
}
public sealed class SessionAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, ISessionService sessions, IHostEnvironment env)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Cookies.TryGetValue(SessionCookie.Name(env, Request.IsHttps), out var token)) return AuthenticateResult.NoResult();
        var userId = await sessions.Authenticate(token, Context.RequestAborted);
        if (userId is null) return AuthenticateResult.Fail("Сесія завершилася.");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.Value.ToString())], Scheme.Name));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }
}
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger, IProblemDetailsService problems, IHostEnvironment environment) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, title) = ex switch
        {
            OperationException operation => (operation.Status, operation.Message),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => (409, "Такий запит уже існує. Оновіть дані."),
            RuleViolationException => (400, "Перевірте введені дані."),
            IdentityRejectedException => (401, ex.Message),
            TelegramConfigurationException => (503, "Вхід через Telegram тимчасово недоступний. Спробуйте пізніше."),
            BadHttpRequestException => (400, "Некоректний запит."),
            NpgsqlException => (503, "Сервіс тимчасово недоступний. Спробуйте пізніше."),
            _ => (500, "Не вдалося виконати запит. Спробуйте пізніше.")
        };
        ctx.Response.StatusCode = status;
        var authentication = ctx.Request.Path == "/api/v1/auth/telegram" || ctx.Request.Path == "/api/v1/users/me" || ctx.Request.Path == "/api/v1/auth/refresh";
        if (authentication)
        {
            var diagnostic = ex is IdentityRejectedException rejected ? rejected.DiagnosticCode : ex is TelegramConfigurationException ? "TELEGRAM_BOT_CONFIGURATION_INVALID" : ctx.Request.Path == "/api/v1/users/me" ? "PROFILE_LOAD_FAILED" : "AUTH_REQUEST_FAILED";
            AuthenticationDiagnostics.Write(ctx, diagnostic, ex is IdentityRejectedException validation ? validation.Stage : "server");
        }
        // Auth failures log only fixed diagnostic fields, never exception payloads/SQL/headers.
        else if (status >= 500) logger.LogError(ex, "Request failed: {TraceId}", ctx.TraceIdentifier);
        ProblemDetails detail = ex is RuleViolationException rules ? new HttpValidationProblemDetails(rules.Errors) : new ProblemDetails();
        detail.Status = status; detail.Title = title; detail.Extensions["traceId"] = ctx.TraceIdentifier;
        if (ex is IdentityRejectedException identity) detail.Extensions["code"] = identity.Code;
        if (ex is TelegramConfigurationException) detail.Extensions["code"] = "telegram_unavailable";
        if (environment.IsDevelopment() && ex is IdentityRejectedException validationFailure) detail.Extensions["diagnosticCode"] = validationFailure.DiagnosticCode;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = ctx, ProblemDetails = detail });
    }
}
