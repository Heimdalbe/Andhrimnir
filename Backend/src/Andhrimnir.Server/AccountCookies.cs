using System.Security.Claims;
using Andhrimnir.Domain;
using Andhrimnir.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Andhrimnir.Server;

internal static class AccountCookies
{
    private const string Session = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string PasswordSetup = "PasswordSetup";
    private const string StampClaim = "security_stamp";

    public static void AddAccountCookies(this WebApplicationBuilder builder)
    {
        var sessionHours = builder.Configuration.GetValue("Authentication:SessionHours", 24);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sessionHours);
        var securePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        builder.Services.AddAuthentication(Session)
            .AddCookie(Session, options => Configure(options, "Andhrimnir.Session", TimeSpan.FromHours(sessionHours), securePolicy))
            .AddCookie(PasswordSetup, options => Configure(options, "Andhrimnir.PasswordSetup", TimeSpan.FromMinutes(10), securePolicy));
        builder.Services.AddAuthorization();
    }

    public static async Task<AuthenticateResult> AuthenticateAccountAsync(HttpContext context)
    {
        var session = await context.AuthenticateAsync(Session);
        return session.Succeeded ? session : await context.AuthenticateAsync(PasswordSetup);
    }

    public static async Task SignInAccountAsync(HttpContext context, User user, DateTimeOffset? expiresUtc = null)
    {
        var scheme = user.RequiresPasswordChange ? PasswordSetup : Session;
        await context.SignOutAsync(user.RequiresPasswordChange ? Session : PasswordSetup);
        await context.SignInAsync(scheme, CreatePrincipal(user, scheme), new AuthenticationProperties
        {
            ExpiresUtc = expiresUtc,
            IsPersistent = !user.RequiresPasswordChange
        });
    }

    public static async Task SignOutAccountAsync(HttpContext context)
    {
        await context.SignOutAsync(Session);
        await context.SignOutAsync(PasswordSetup);
    }

    public static bool Matches(ClaimsPrincipal? principal, User user) =>
        user.IsActive && principal?.FindFirstValue(StampClaim) == user.SecurityStamp.ToString("N");

    public static bool RequiresPasswordChange(AuthenticateResult session) =>
        session.Ticket?.AuthenticationScheme == PasswordSetup;

    private static void Configure(CookieAuthenticationOptions options, string name, TimeSpan duration, CookieSecurePolicy securePolicy)
    {
        options.Cookie.Name = name;
        options.Cookie.SecurePolicy = securePolicy;
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = duration;
        options.Events.OnValidatePrincipal = ValidatePrincipalAsync;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    }

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AndhrimnirDbContext>();
        var user = int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? await db.Users.AsNoTracking().Include(user => user.Roles)
                .SingleOrDefaultAsync(user => user.Id == id, context.HttpContext.RequestAborted)
            : null;

        if (user is null || !Matches(context.Principal, user) ||
            user.RequiresPasswordChange != (context.Scheme.Name == PasswordSetup))
        {
            context.RejectPrincipal();
            return;
        }

        context.ReplacePrincipal(CreatePrincipal(user, context.Scheme.Name));
    }

    private static ClaimsPrincipal CreatePrincipal(User user, string scheme)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            new(StampClaim, user.SecurityStamp.ToString("N"))
        ];
        if (scheme == Session)
            claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role.Role.ToString())));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, scheme));
    }
}
