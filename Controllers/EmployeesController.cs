using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using EmployeeDemo.Api.DTOs;
using EmployeeDemo.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace EmployeeDemo.Api.Controllers;

/// <summary>
/// Manages employee directory resources.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
[Tags("Employees")]
public sealed class EmployeesController : ControllerBase
{
    private readonly IEmployeeService _employeeService;

    public EmployeesController(IEmployeeService employeeService)
    {
        _employeeService = employeeService;
    }

    /// <summary>
    /// Retrieves employees with optional search, department filtering, sorting, and pagination.
    /// </summary>
    /// <remarks>
    /// Returns an array of employees for backward compatibility with frontend integrations while including
    /// pagination metadata in the <c>X-Total-Count</c>, <c>X-Page</c>, <c>X-Page-Size</c>, and <c>X-Total-Pages</c> headers.
    /// </remarks>
    [HttpGet]
    [EndpointSummary("List employees")]
    [ProducesResponseType(typeof(IReadOnlyList<EmployeeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<IReadOnlyList<EmployeeResponse>>> GetEmployees(
        [FromQuery] EmployeeQueryParameters query,
        CancellationToken cancellationToken)
    {
        var result = await _employeeService.GetEmployeesAsync(query, cancellationToken);

        Response.Headers["X-Total-Count"] = result.TotalCount.ToString();
        Response.Headers["X-Page"] = result.Page.ToString();
        Response.Headers["X-Page-Size"] = result.PageSize.ToString();
        Response.Headers["X-Total-Pages"] = result.TotalPages.ToString();

        return Ok(result.Items);
    }

    /// <summary>
    /// Retrieves a paginated envelope of employees with filtering, sorting, and page navigation metadata.
    /// </summary>
    [HttpGet("paged")]
    [EndpointSummary("List employees (paginated envelope)")]
    [ProducesResponseType(typeof(PagedResponse<EmployeeResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<PagedResponse<EmployeeResponse>>> GetEmployeesPaged(
        [FromQuery] EmployeeQueryParameters query,
        CancellationToken cancellationToken)
    {
        var result = await _employeeService.GetEmployeesAsync(query, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Retrieves a single employee by unique identifier.
    /// </summary>
    [HttpGet("{id:int}")]
    [EndpointSummary("Get employee by ID")]
    [ProducesResponseType(typeof(EmployeeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<EmployeeResponse>> GetEmployee(
        [Range(1, int.MaxValue, ErrorMessage = "Employee id must be greater than 0.")]
        [Description("Unique positive integer identifier of the employee.")]
        int id,
        CancellationToken cancellationToken)
    {
        var employee = await _employeeService.GetEmployeeByIdAsync(id, cancellationToken);
        if (employee is null)
        {
            return EmployeeNotFound(id);
        }

        return Ok(employee);
    }

    /// <summary>
    /// Creates a new employee record.
    /// </summary>
    [HttpPost]
    [EndpointSummary("Create a new employee")]
    [ProducesResponseType(typeof(EmployeeResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<EmployeeResponse>> CreateEmployee(
        [FromBody] CreateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        var createdEmployee = await _employeeService.CreateEmployeeAsync(request, cancellationToken);

        return CreatedAtAction(
            nameof(GetEmployee),
            new { id = createdEmployee.Id },
            createdEmployee);
    }

    /// <summary>
    /// Updates an existing employee record by identifier.
    /// </summary>
    [HttpPut("{id:int}")]
    [EndpointSummary("Update an existing employee")]
    [ProducesResponseType(typeof(EmployeeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<EmployeeResponse>> UpdateEmployee(
        [Range(1, int.MaxValue, ErrorMessage = "Employee id must be greater than 0.")]
        [Description("Unique positive integer identifier of the employee.")]
        int id,
        [FromBody] UpdateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        var updatedEmployee = await _employeeService.UpdateEmployeeAsync(id, request, cancellationToken);
        if (updatedEmployee is null)
        {
            return EmployeeNotFound(id);
        }

        return Ok(updatedEmployee);
    }

    /// <summary>
    /// Deletes an existing employee record by identifier and returns the deleted employee details.
    /// </summary>
    [HttpDelete("{id:int}")]
    [EndpointSummary("Delete an employee")]
    [ProducesResponseType(typeof(EmployeeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<EmployeeResponse>> DeleteEmployee(
        [Range(1, int.MaxValue, ErrorMessage = "Employee id must be greater than 0.")]
        [Description("Unique positive integer identifier of the employee.")]
        int id,
        CancellationToken cancellationToken)
    {
        var deletedEmployee = await _employeeService.DeleteEmployeeAsync(id, cancellationToken);
        if (deletedEmployee is null)
        {
            return EmployeeNotFound(id);
        }

        return Ok(deletedEmployee);
    }

    private ObjectResult EmployeeNotFound(int id) =>
        Problem(
            title: "Resource Not Found",
            detail: $"Employee with id {id} was not found.",
            statusCode: StatusCodes.Status404NotFound);
}
