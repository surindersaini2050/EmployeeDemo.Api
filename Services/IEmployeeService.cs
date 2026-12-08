using EmployeeDemo.Api.DTOs;

namespace EmployeeDemo.Api.Services;

/// <summary>
/// Application service contract for employee management operations.
/// </summary>
public interface IEmployeeService
{
    Task<PagedResponse<EmployeeResponse>> GetEmployeesAsync(
        EmployeeQueryParameters query,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse?> GetEmployeeByIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse> CreateEmployeeAsync(
        CreateEmployeeRequest request,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse?> UpdateEmployeeAsync(
        int id,
        UpdateEmployeeRequest request,
        CancellationToken cancellationToken = default);

    Task<EmployeeResponse?> DeleteEmployeeAsync(
        int id,
        CancellationToken cancellationToken = default);
}
