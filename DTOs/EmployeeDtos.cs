using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace EmployeeDemo.Api.DTOs;

/// <summary>
/// Shared validated payload contract for creating or updating an employee.
/// </summary>
public abstract class EmployeeMutationRequest : IValidatableObject
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 100 characters.")]
    [Description("Full name of the employee.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "A valid email address is required.")]
    [StringLength(254, ErrorMessage = "Email must not exceed 254 characters.")]
    [Description("Unique work email address of the employee.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Department is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Department must be between 2 and 100 characters.")]
    [Description("Department to which the employee belongs.")]
    public string Department { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length < 2)
        {
            yield return new ValidationResult(
                "Name must contain at least 2 non-whitespace characters.",
                [nameof(Name)]);
        }

        if (string.IsNullOrWhiteSpace(Email))
        {
            yield return new ValidationResult(
                "Email must not be empty or whitespace.",
                [nameof(Email)]);
        }

        if (string.IsNullOrWhiteSpace(Department) || Department.Trim().Length < 2)
        {
            yield return new ValidationResult(
                "Department must contain at least 2 non-whitespace characters.",
                [nameof(Department)]);
        }
    }
}

/// <summary>
/// Request payload for creating a new employee.
/// </summary>
public sealed class CreateEmployeeRequest : EmployeeMutationRequest
{
}

/// <summary>
/// Request payload for updating an existing employee.
/// </summary>
public sealed class UpdateEmployeeRequest : EmployeeMutationRequest
{
}

/// <summary>
/// Public API representation of an employee.
/// </summary>
public sealed record EmployeeResponse(
    int Id,
    string Name,
    string Email,
    string Department);

/// <summary>
/// Query parameters for filtering, sorting, and paginating employees.
/// </summary>
public sealed class EmployeeQueryParameters : IValidatableObject
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 100;

    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "id",
        "name",
        "email",
        "department"
    };

    [StringLength(100, ErrorMessage = "Search query must not exceed 100 characters.")]
    [Description("Optional case-insensitive search term matched against name, email, or department.")]
    public string? Search { get; set; }

    [StringLength(100, ErrorMessage = "Department filter must not exceed 100 characters.")]
    [Description("Optional exact department filter (case-insensitive).")]
    public string? Department { get; set; }

    [Description("Sort field: id, name, email, or department. Defaults to id.")]
    public string? SortBy { get; set; }

    [Description("Sort direction: asc or desc. Defaults to asc.")]
    public string? SortDirection { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be greater than or equal to 1.")]
    [Description("1-based page index.")]
    public int? Page { get; set; }

    [Range(1, MaxPageSize, ErrorMessage = "PageSize must be between 1 and 100.")]
    [Description("Number of items per page (1-100).")]
    public int? PageSize { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(SortBy) && !AllowedSortFields.Contains(SortBy.Trim()))
        {
            yield return new ValidationResult(
                "SortBy must be one of: id, name, email, department.",
                [nameof(SortBy)]);
        }

        if (!string.IsNullOrWhiteSpace(SortDirection) &&
            !string.Equals(SortDirection.Trim(), "asc", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(SortDirection.Trim(), "desc", StringComparison.OrdinalIgnoreCase))
        {
            yield return new ValidationResult(
                "SortDirection must be either 'asc' or 'desc'.",
                [nameof(SortDirection)]);
        }
    }
}

/// <summary>
/// Paginated response envelope containing items and pagination metadata.
/// </summary>
public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPreviousPage,
    bool HasNextPage);
