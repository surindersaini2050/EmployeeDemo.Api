using System.ComponentModel.DataAnnotations;

namespace EmployeeDemo.Api.Models;

/// <summary>
/// Represents an employee record persisted in the database.
/// </summary>
public class Employee
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(254)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string Department { get; set; } = string.Empty;
}
