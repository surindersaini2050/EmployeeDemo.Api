using Microsoft.AspNetCore.Http;

namespace EmployeeDemo.Api.Exceptions;

/// <summary>
/// Base domain exception mapped to an RFC 9457 ProblemDetails HTTP response.
/// </summary>
public abstract class AppException : Exception
{
    protected AppException(string message, int statusCode, string title)
        : base(message)
    {
        StatusCode = statusCode;
        Title = title;
    }

    public int StatusCode { get; }

    public string Title { get; }
}

/// <summary>
/// Exception thrown when a requested resource does not exist.
/// </summary>
public sealed class NotFoundException : AppException
{
    public NotFoundException(string message)
        : base(message, StatusCodes.Status404NotFound, "Resource Not Found")
    {
    }
}

/// <summary>
/// Exception thrown when an operation violates a uniqueness or state conflict rule.
/// </summary>
public sealed class ConflictException : AppException
{
    public ConflictException(string message)
        : base(message, StatusCodes.Status409Conflict, "Resource Conflict")
    {
    }
}

/// <summary>
/// Exception thrown when client input violates business validation rules.
/// </summary>
public sealed class BadRequestException : AppException
{
    public BadRequestException(string message)
        : base(message, StatusCodes.Status400BadRequest, "Bad Request")
    {
    }
}
