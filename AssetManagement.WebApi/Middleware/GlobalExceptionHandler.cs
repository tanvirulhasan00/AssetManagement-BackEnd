using System.Net;
using AssetManagement.Models.Response.Api;
using Microsoft.AspNetCore.Diagnostics;

namespace AssetManagement.WebApi.Middleware;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException)
        {
            logger.LogWarning(
                exception,
                "Request {Method} {Path} was canceled.",
                httpContext.Request.Method,
                httpContext.Request.Path);

            httpContext.Response.StatusCode = (int)HttpStatusCode.RequestTimeout;
            await httpContext.Response.WriteAsJsonAsync(new ApiResponse
            {
                Success = false,
                StatusCode = HttpStatusCode.RequestTimeout,
                Message = "The request was canceled or timed out."
            }, cancellationToken);

            return true;
        }

        logger.LogError(
            exception,
            "Unhandled exception for request {Method} {Path}.",
            httpContext.Request.Method,
            httpContext.Request.Path);

        httpContext.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
        await httpContext.Response.WriteAsJsonAsync(new ApiResponse
        {
            Success = false,
            StatusCode = HttpStatusCode.InternalServerError,
            Message = "An unexpected error occurred."
        }, cancellationToken);

        return true;
    }
}

