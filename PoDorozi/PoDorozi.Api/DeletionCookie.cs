using PoDorozi.Application;
namespace PoDorozi.Api;

internal static class DeletionCookie
{
    public static string Name(IWebHostEnvironment env, bool https) => https || !env.IsDevelopment() ? "__Host-PoDoroziDeletion" : "PoDoroziDeletion";
    public static void Write(HttpContext ctx, IWebHostEnvironment env, DeletionReceipt receipt)
    {
        var options = SessionCookie.Options(env, ctx.Request.IsHttps); options.Expires = receipt.ExpiresAt;
        ctx.Response.Cookies.Append(Name(env, ctx.Request.IsHttps), receipt.Token, options);
    }
}
