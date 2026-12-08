using System.Diagnostics;
using EmployeeDemo.Api.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace EmployeeDemo.Api.Middleware;

/// <summary>
/// Converts unhandled and domain exceptions into consistent RFC 9457 ProblemDetails responses
/// without leaking sensitive error details in non-development environments.
/// </summary>
public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly IProblemDetailsService _problemDetailsService;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        IProblemDetailsService problemDetailsService,
        IHostEnvironment environment,
        ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _environment = environment;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            _logger.LogDebug(
                "Request aborted by client for {Method} {Path}. TraceId={TraceId}",
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId);

            httpContext.Response.StatusCode = 499;
            return true;
        }

        var (statusCode, title, detail) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "Unhandled exception ({StatusCode}) for {Method} {Path}. TraceId={TraceId}",
                statusCode,
                httpContext.Request.Method,
                httpContext.Request.Path,
                traceId);
        }
        else
        {
            _logger.LogWarning(
                "Handled domain exception ({StatusCode} {Title}) for {Method} {Path}: {Message}. TraceId={TraceId}",
                statusCode,
                title,
                httpContext.Request.Method,
                httpContext.Request.Path,
                exception.Message,
                traceId);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        problemDetails.Extensions["traceId"] = traceId;

        httpContext.Response.StatusCode = statusCode;

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problemDetails
        });
    }

    private (int StatusCode, string Title, string Detail) MapException(Exception exception)
    {
        if (exception is AppException appEx)
        {
            return (appEx.StatusCode, appEx.Title, appEx.Message);
        }

        if (exception is BadHttpRequestException badHttpEx)
        {
            return (
                badHttpEx.StatusCode,
                "Invalid Request",
                _environment.IsDevelopment()
                    ? badHttpEx.Message
                    : "The HTTP request payload or headers are invalid.");
        }

        if (exception is TimeoutException ||
            exception is NpgsqlException ||
            exception.InnerException is NpgsqlException ||
            IsUninitializedConnectionStringException(exception))
        {
            return (
                StatusCodes.Status503ServiceUnavailable,
                "Database Unavailable",
                _environment.IsDevelopment()
                    ? SanitizeDatabaseDetail(exception)
                    : "The database service is temporarily unavailable. Please try again later.");
        }

        return (
            StatusCodes.Status500InternalServerError,
            "Internal Server Error",
            _environment.IsDevelopment()
                ? exception.Message
                : "An unexpected error occurred while processing the request.");
    }

    private static bool IsUninitializedConnectionStringException(Exception exception) =>
        exception is InvalidOperationException &&
        exception.Message.Contains("ConnectionString", StringComparison.OrdinalIgnoreCase);

    private static string SanitizeDatabaseDetail(Exception exception)
    {
        if (IsUninitializedConnectionStringException(exception))
        {
            return "Database connection string is not configured.";
        }

        return $"Database operation failed ({exception.GetType().Name}).";
    }
}
