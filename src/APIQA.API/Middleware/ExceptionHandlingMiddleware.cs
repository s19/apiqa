using System.Net;
using APIQA.Domain.Exceptions;

namespace APIQA.API.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _log;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> log)
    {
        _next = next;
        _log = log;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await _next(ctx);
        }
        catch (PipelineException ex)
        {
            ctx.Response.StatusCode = ex.StatusCode is >= 400 and < 600 ? ex.StatusCode : 400;
            await ctx.Response.WriteAsJsonAsync(new { error = ex.Message, log = ex.Log, buildResult = ex.BuildResult });
        }
        catch (ValidationException ex)
        {
            ctx.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            await ctx.Response.WriteAsJsonAsync(new { error = ex.Message, details = ex.Errors });
        }
        catch (DomainException ex)
        {
            var status = ex.Message.Contains("не найден", StringComparison.OrdinalIgnoreCase)
                ? HttpStatusCode.NotFound
                : ex.Message.StartsWith("ZAP", StringComparison.OrdinalIgnoreCase)
                    ? HttpStatusCode.BadGateway
                    : HttpStatusCode.BadRequest;
            ctx.Response.StatusCode = (int)status;
            await ctx.Response.WriteAsJsonAsync(new { error = ex.Message, log = ex.Log });
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "unhandled");
            ctx.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            await ctx.Response.WriteAsJsonAsync(new { error = "internal_error" });
        }
    }
}
