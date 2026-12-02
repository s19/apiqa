using APIQA.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace APIQA.API.Auth;

public class ScanLockFilter : IAsyncActionFilter
{
    private readonly IAssessmentRunRepository _runs;
    private readonly IApiEndpointRepository _endpoints;

    public ScanLockFilter(IAssessmentRunRepository runs, IApiEndpointRepository endpoints)
    {
        _runs = runs;
        _endpoints = endpoints;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            await next();
            return;
        }

        var path = context.HttpContext.Request.Path.Value ?? "";
        if (path.EndsWith("/runs", StringComparison.OrdinalIgnoreCase))
        {
            await next();
            return;
        }

        var projectId = await ResolveProjectId(context, path);
        if (projectId is Guid id && await _runs.HasActiveAsync(id, context.HttpContext.RequestAborted))
        {
            context.Result = new ConflictObjectResult(new { error = "проект сканируется" });
            return;
        }

        await next();
    }

    private async Task<Guid?> ResolveProjectId(ActionExecutingContext context, string path)
    {
        if (context.ActionArguments.TryGetValue("projectId", out var project) && project is Guid projectId
            && path.Contains("/projects/", StringComparison.OrdinalIgnoreCase))
            return projectId;

        if (context.ActionArguments.TryGetValue("id", out var raw) && raw is Guid id)
        {
            if (path.Contains("/endpoints/", StringComparison.OrdinalIgnoreCase))
            {
                var endpoint = await _endpoints.GetByIdAsync(id, context.HttpContext.RequestAborted);
                return endpoint?.ProjectId;
            }
            if (path.Contains("/projects/", StringComparison.OrdinalIgnoreCase))
                return id;
        }

        return null;
    }
}
