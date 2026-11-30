using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Sentinela.Server.Identity;

internal sealed class IdentityAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IdentityStore store, IHostEnvironment environment)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "SentinelaSession";
    public const string PermissionClaim = "sentinela_permission";
    private const string SessionClaim = "sentinela_session_id";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AcceptTransport(Request, environment) ||
            !Request.Cookies.TryGetValue(CookieName(Request), out var token) || !IdentityPolicy.ValidToken(token))
        {
            return AuthenticateResult.NoResult();
        }

        var current = await store.CurrentAsync(token, Context.RequestAborted);
        if (current is null)
        {
            return AuthenticateResult.NoResult();
        }

        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, current.Account.Id.ToString()),
            new(ClaimTypes.Name, current.Account.Login),
            new(ClaimTypes.Role, current.Account.Role),
            new(SessionClaim, current.Session.Id.ToString())
        ];
        claims.AddRange(IdentityPolicy.Permissions(current.Account).Select(permission => new Claim(PermissionClaim, permission)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    public static Guid SessionId(HttpContext context) => Guid.Parse(context.User.FindFirstValue(SessionClaim)!);

    public static bool AcceptTransport(HttpRequest request, IHostEnvironment environment) =>
        request.IsHttps || ((environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            && request.Host.Host is "localhost" or "127.0.0.1"
            && request.HttpContext.Connection.RemoteIpAddress is { } address
            && System.Net.IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address));

    public static void SetCookie(HttpContext context, string token, DateTimeOffset expires) =>
        context.Response.Cookies.Append(CookieName(context.Request), token, CookieSettings(context, expires));

    public static void ClearCookie(HttpContext context) =>
        context.Response.Cookies.Delete(CookieName(context.Request), CookieSettings(context, null));

    private static string CookieName(HttpRequest request) =>
        request.IsHttps ? "__Host-sentinela" : "sentinela-local";

    private static CookieOptions CookieSettings(HttpContext context, DateTimeOffset? expires) => new()
    {
        Path = "/", HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict,
        Expires = expires, IsEssential = true
    };
}

internal sealed class IdentityRequestFilter(IHostEnvironment environment) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var context = invocation.HttpContext;
        var request = context.Request;
        context.Response.Headers.CacheControl = "no-store";
        if (!IdentityAuthentication.AcceptTransport(request, environment))
        {
            return ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));
        }

        if (!HttpMethods.IsGet(request.Method))
        {
            var origin = request.Headers.Origin;
            var expected = new Uri($"{request.Scheme}://{request.Host}");
            if (request.Headers["X-Sentinela-Request"] != "1" ||
                (origin.Count != 0 && (origin.Count != 1 || !Uri.TryCreate(origin[0], UriKind.Absolute, out var source)
                    || Uri.Compare(expected, source, UriComponents.SchemeAndServer, UriFormat.UriEscaped,
                        StringComparison.OrdinalIgnoreCase) != 0)))
            {
                return ValueTask.FromResult<object?>(Results.StatusCode(StatusCodes.Status403Forbidden));
            }
        }
        return next(invocation);
    }
}
