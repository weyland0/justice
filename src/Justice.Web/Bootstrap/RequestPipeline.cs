using Justice.Web.Api;
using Justice.Web.Infrastructure.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Bootstrap;

internal static class RequestPipeline
{
    public static WebApplication UseJusticePipeline(this WebApplication app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            AllowStatusCode404Response = true,
            ExceptionHandler = ErrorResponses.HandleExceptionAsync
        });
        app.UseStatusCodePages(ErrorResponses.HandleStatusAsync);
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<InitialPasswordMiddleware>();
        app.MapRazorPages();
        app.MapV1Api();
        return app;
    }
}
