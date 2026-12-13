using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Justice.Web.Infrastructure.Authentication;

public sealed class ApiAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    ApiSessions sessions) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ApiSessions.ReadToken(Request);
        if (token == null)
        {
            return AuthenticateResult.NoResult();
        }

        var pair = await sessions.FindSessionAsync(token, Context.RequestAborted);
        if (pair == null || pair.Value.Session.Client != "DESKTOP")
        {
            return AuthenticateResult.Fail("Invalid session");
        }

        var principal = WebSession.Principal(pair.Value.Account, Scheme.Name, ApiSessions.Hash(token));
        var ticket = new AuthenticationTicket(principal, Scheme.Name);
        return AuthenticateResult.Success(ticket);
    }
}
