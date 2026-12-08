using EmployeeDemo.Api.Data;
using EmployeeDemo.Api.DTOs;
using EmployeeDemo.Api.Exceptions;
using EmployeeDemo.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EmployeeDemo.Api.Services;

/// <summary>
/// Implements employee CRUD, filtering, sorting, pagination, and conflict validation against EF Core.
/// </summary>
public sealed class EmployeeService : IEmployeeService
{
    private readonly EmployeeDbContext _context;
    private readonly ILogger<EmployeeService> _logger;

    public EmployeeService(EmployeeDbContext context, ILogger<EmployeeService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<PagedResponse<EmployeeResponse>> GetEmployeesAsync(
        EmployeeQueryParameters query,
        CancellationToken cancellationToken = default)
    {
        var page = query.Page ?? 1;
        var pageSize = Math.Clamp(
            query.PageSize ?? EmployeeQueryParameters.DefaultPageSize,
            1,
            EmployeeQueryParameters.MaxPageSize);

        var employeesQuery = _context.Employees.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Department))
        {
            var departmentLower = query.Department.Trim().ToLowerInvariant();
            employeesQuery = employeesQuery.Where(e => e.Department.ToLower() == departmentLower);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var searchLower = query.Search.Trim().ToLowerInvariant();
            employeesQuery = employeesQuery.Where(e =>
                e.Name.ToLower().Contains(searchLower) ||
                e.Email.ToLower().Contains(searchLower) ||
                e.Department.ToLower().Contains(searchLower));
        }

        employeesQuery = ApplySorting(employeesQuery, query.SortBy, query.SortDirection);

        var totalCount = await employeesQuery.CountAsync(cancellationToken);
        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)pageSize);

        if (totalCount == 0 || page > totalPages)
        {
            return new PagedResponse<EmployeeResponse>(
                Items: [],
                Page: page,
                PageSize: pageSize,
                TotalCount: totalCount,
                TotalPages: totalPages,
                HasPreviousPage: page > 1 && totalPages > 0,
                HasNextPage: false);
        }

        var items = await employeesQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EmployeeResponse(e.Id, e.Name, e.Email, e.Department))
            .ToListAsync(cancellationToken);

        return new PagedResponse<EmployeeResponse>(
            Items: items,
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages,
            HasPreviousPage: page > 1,
            HasNextPage: page < totalPages);
    }

    public async Task<EmployeeResponse?> GetEmployeeByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Employees
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new EmployeeResponse(e.Id, e.Name, e.Email, e.Department))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<EmployeeResponse> CreateEmployeeAsync(
        CreateEmployeeRequest request,
        CancellationToken cancellationToken = default)
    {
        var (name, email, department) = NormalizeFields(request);
        await EnsureEmailIsUniqueAsync(email, excludeEmployeeId: null, cancellationToken);

        var employee = new Employee
        {
            Name = name,
            Email = email,
            Department = department
        };

        _context.Employees.Add(employee);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException($"An employee with email '{email}' already exists.");
        }

        _logger.LogInformation(
            "Created employee {EmployeeId} in department {Department}",
            employee.Id,
            employee.Department);

        return MapToResponse(employee);
    }

    public async Task<EmployeeResponse?> UpdateEmployeeAsync(
        int id,
        UpdateEmployeeRequest request,
        CancellationToken cancellationToken = default)
    {
        var existingEmployee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (existingEmployee is null)
        {
            return null;
        }

        var (name, email, department) = NormalizeFields(request);
        await EnsureEmailIsUniqueAsync(email, excludeEmployeeId: id, cancellationToken);

        existingEmployee.Name = name;
        existingEmployee.Email = email;
        existingEmployee.Department = department;

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new ConflictException($"An employee with email '{email}' already exists.");
        }

        _logger.LogInformation(
            "Updated employee {EmployeeId} in department {Department}",
            existingEmployee.Id,
            existingEmployee.Department);

        return MapToResponse(existingEmployee);
    }

    public async Task<EmployeeResponse?> DeleteEmployeeAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

        if (employee is null)
        {
            return null;
        }

        var response = MapToResponse(employee);
        _context.Employees.Remove(employee);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }

        _logger.LogInformation("Deleted employee {EmployeeId}", id);
        return response;
    }

    private async Task EnsureEmailIsUniqueAsync(
        string normalizedEmail,
        int? excludeEmployeeId,
        CancellationToken cancellationToken)
    {
        var emailLower = normalizedEmail.ToLowerInvariant();

        var exists = await _context.Employees
            .AsNoTracking()
            .AnyAsync(
                e => e.Email.ToLower() == emailLower &&
                     (!excludeEmployeeId.HasValue || e.Id != excludeEmployeeId.Value),
                cancellationToken);

        if (exists)
        {
            throw new ConflictException($"An employee with email '{normalizedEmail}' already exists.");
        }
    }

    private static IQueryable<Employee> ApplySorting(
        IQueryable<Employee> query,
        string? sortBy,
        string? sortDirection)
    {
        var descending = string.Equals(sortDirection?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);
        var field = sortBy?.Trim().ToLowerInvariant();

        return (field, descending) switch
        {
            ("name", false) => query.OrderBy(e => e.Name).ThenBy(e => e.Id),
            ("name", true) => query.OrderByDescending(e => e.Name).ThenByDescending(e => e.Id),
            ("email", false) => query.OrderBy(e => e.Email).ThenBy(e => e.Id),
            ("email", true) => query.OrderByDescending(e => e.Email).ThenByDescending(e => e.Id),
            ("department", false) => query.OrderBy(e => e.Department).ThenBy(e => e.Id),
            ("department", true) => query.OrderByDescending(e => e.Department).ThenByDescending(e => e.Id),
            (_, true) => query.OrderByDescending(e => e.Id),
            _ => query.OrderBy(e => e.Id)
        };
    }

    private static (string Name, string Email, string Department) NormalizeFields(EmployeeMutationRequest request) =>
        (request.Name.Trim(), request.Email.Trim(), request.Department.Trim());

    private static EmployeeResponse MapToResponse(Employee employee) =>
        new(employee.Id, employee.Name, employee.Email, employee.Department);

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is PostgresException pgEx &&
        pgEx.SqlState == PostgresErrorCodes.UniqueViolation;
}
