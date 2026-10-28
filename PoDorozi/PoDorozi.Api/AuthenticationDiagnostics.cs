using System.Text.RegularExpressions;
using PoDorozi.Application;

namespace PoDorozi.Api;

public static partial class AuthenticationDiagnostics
{
    [GeneratedRegex("^[a-fA-F0-9]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex CorrelationPattern();

    public static async Task Correlate(HttpContext context, RequestDelegate next)
    {
        var supplied = context.Request.Headers["X-Correlation-ID"].ToString();
        // Accept only bounded opaque IDs; never log arbitrary client header content.
        context.TraceIdentifier = CorrelationPattern().IsMatch(supplied) ? supplied.ToLowerInvariant() : Guid.NewGuid().ToString("N");
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
            return Task.CompletedTask;
        });
        await next(context);
        var path = context.Request.Path;
        var confirmingSession = context.Request.Headers["X-PoDorozi-Auth-Attempt"] == "1";
        var hasSessionCookie = context.Request.Cookies.ContainsKey(SessionCookie.Name(context.RequestServices.GetRequiredService<IHostEnvironment>(), context.Request.IsHttps));
        var code = context.Response.StatusCode >= 400 ? path.Value switch
        {
            "/api/v1/auth/telegram" => "AUTH_REQUEST_FAILED",
            "/api/v1/users/me" when context.Response.StatusCode == 401 && !confirmingSession && !hasSessionCookie => null,
            "/api/v1/users/me" when context.Response.StatusCode == 401 => "SESSION_COOKIE_REJECTED",
            "/api/v1/users/me" => "PROFILE_LOAD_FAILED",
            "/api/v1/auth/refresh" => "SESSION_COOKIE_REJECTED",
            _ => null
        } : null;
        // Exception handler supplies the more precise private validation diagnostic.
        if (code is not null && !context.Items.ContainsKey("authDiagnosticLogged")) Write(context, code, "http_response");
    }

    public static void Write(HttpContext context, string code, string stage, bool failure = true)
    {
        context.Items["authDiagnosticLogged"] = true;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("PoDoroziAuth");
        logger.Log(failure ? LogLevel.Warning : LogLevel.Information,
            "Authentication code={Code} stage={Stage} correlationId={CorrelationId} status={Status}",
            code, stage, context.TraceIdentifier, context.Response.StatusCode);
    }
}
