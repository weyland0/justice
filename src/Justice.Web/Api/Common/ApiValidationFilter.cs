using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.Antiforgery;

namespace Justice.Web.Api;

internal sealed class ApiValidationFilter(bool requireCsrf) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        RequestValidation.Check(context);
        var httpContext = context.HttpContext;
        if (requireCsrf && httpContext.User.Identity?.AuthenticationType == WebSession.Scheme && !HttpMethods.IsGet(httpContext.Request.Method))
        {
            await httpContext.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(httpContext);
        }

        return await next(context);
    }
}
