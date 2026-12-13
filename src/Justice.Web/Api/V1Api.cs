using Justice.Web.Api.Audit;
using Justice.Web.Api.Authentication;
using Justice.Web.Api.Intervals;
using Justice.Web.Api.Payments;
using Justice.Web.Api.Reports;
using Justice.Web.Api.Scales;
using Justice.Web.Api.Statistics;
using Justice.Web.Api.Tasks;
using Justice.Web.Api.Users;

namespace Justice.Web.Api;

internal static class V1Api
{
    public static void MapV1Api(this WebApplication app)
    {
        var anonymous = app.MapGroup("/api/v1/auth");
        anonymous.AddEndpointFilter(new ApiValidationFilter(requireCsrf: false));
        AuthenticationEndpoints.MapAnonymous(anonymous);
        var authenticated = app.MapGroup("/api/v1").RequireAuthorization("v1");
        authenticated.AddEndpointFilter(new ApiValidationFilter(requireCsrf: true));
        AuthenticationEndpoints.MapAuthenticated(authenticated);
        TasksEndpoints.Map(authenticated);
        ReportsEndpoints.Map(authenticated);
        IntervalsEndpoints.Map(authenticated);
        StatisticsEndpoints.Map(authenticated);
        PaymentsEndpoints.Map(authenticated);
        UsersEndpoints.Map(authenticated);
        ScalesEndpoints.Map(authenticated);
        AuditEndpoints.Map(authenticated);
        // Repeating logout after session expiry must remain safe.
        AuthenticationEndpoints.MapLogout(app);
    }
}
