using GrainRoute.Application.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GrainRoute.Api.Infrastructure;

/// <summary>Turns exceptions into RFC 7807 ProblemDetails. Unexpected errors never leak internal details.</summary>
public sealed class AppExceptionHandler(ILogger<AppExceptionHandler> log, IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        ProblemDetails pd;
        switch (ex)
        {
            case RequestValidationException v:
                pd = new ValidationProblemDetails(v.Errors) { Status = 400, Title = v.Message };
                break;
            case AppException a:
                pd = new ProblemDetails { Status = a.StatusCode, Title = a.Message };
                break;
            default:
                log.LogError(ex, "Unhandled error on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                pd = new ProblemDetails { Status = 500, Title = "An unexpected error occurred. It has been logged." };
                break;
        }
        ctx.Response.StatusCode = pd.Status ?? 500;
        return await problems.TryWriteAsync(new ProblemDetailsContext { HttpContext = ctx, ProblemDetails = pd, Exception = ex });
    }
}
