using EmployeeDemo.Api.Data;
using EmployeeDemo.Api.DTOs;
using EmployeeDemo.Api.Exceptions;
using EmployeeDemo.Api.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EmployeeDemo.Api.Tests;

public sealed class EmployeeServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly EmployeeDbContext _dbContext;
    private readonly EmployeeService _service;

    public EmployeeServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<EmployeeDbContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new EmployeeDbContext(options);
        _dbContext.Database.EnsureCreated();
        _service = new EmployeeService(_dbContext, NullLogger<EmployeeService>.Instance);
    }

    [Fact]
    public void DbContextModel_HasNoPendingMigrationsAgainstSnapshot()
    {
        var npgsqlOptions = new DbContextOptionsBuilder<EmployeeDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=test;Password=test")
            .Options;

        using var npgsqlContext = new EmployeeDbContext(npgsqlOptions);
        Assert.False(npgsqlContext.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task CreateEmployeeAsync_TrimsInputAndPersists()
    {
        var created = await _service.CreateEmployeeAsync(new CreateEmployeeRequest
        {
            Name = "  Alice Johnson  ",
            Email = "  alice@example.com  ",
            Department = "  Engineering  "
        });

        Assert.True(created.Id > 0);
        Assert.Equal("Alice Johnson", created.Name);
        Assert.Equal("alice@example.com", created.Email);
        Assert.Equal("Engineering", created.Department);
    }

    [Fact]
    public async Task CreateEmployeeAsync_ThrowsConflict_WhenEmailExistsCaseInsensitively()
    {
        await _service.CreateEmployeeAsync(new CreateEmployeeRequest
        {
            Name = "Alice",
            Email = "alice@example.com",
            Department = "Engineering"
        });

        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.CreateEmployeeAsync(new CreateEmployeeRequest
            {
                Name = "Alice Duplicate",
                Email = "ALICE@EXAMPLE.COM",
                Department = "Product"
            }));
    }

    [Fact]
    public async Task GetEmployeesAsync_SupportsFilteringSortingAndPagination()
    {
        await _service.CreateEmployeeAsync(new CreateEmployeeRequest { Name = "Charlie", Email = "c@example.com", Department = "Engineering" });
        await _service.CreateEmployeeAsync(new CreateEmployeeRequest { Name = "Alice", Email = "a@example.com", Department = "Engineering" });
        await _service.CreateEmployeeAsync(new CreateEmployeeRequest { Name = "Bob", Email = "b@example.com", Department = "Sales" });

        var page1 = await _service.GetEmployeesAsync(new EmployeeQueryParameters
        {
            Department = "engineering",
            SortBy = "name",
            SortDirection = "asc",
            Page = 1,
            PageSize = 1
        });

        Assert.Equal(2, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.False(page1.HasPreviousPage);
        Assert.True(page1.HasNextPage);
        Assert.Single(page1.Items);
        Assert.Equal("Alice", page1.Items[0].Name);

        var searchResult = await _service.GetEmployeesAsync(new EmployeeQueryParameters
        {
            Search = "bob"
        });
        Assert.Single(searchResult.Items);
        Assert.Equal("Bob", searchResult.Items[0].Name);
    }

    [Fact]
    public async Task UpdateEmployeeAsync_UpdatesExistingAndRejectsDuplicateEmail()
    {
        var first = await _service.CreateEmployeeAsync(new CreateEmployeeRequest
        {
            Name = "Alice",
            Email = "alice@example.com",
            Department = "Engineering"
        });
        await _service.CreateEmployeeAsync(new CreateEmployeeRequest
        {
            Name = "Bob",
            Email = "bob@example.com",
            Department = "Sales"
        });

        var updated = await _service.UpdateEmployeeAsync(first.Id, new UpdateEmployeeRequest
        {
            Name = "Alice Updated",
            Email = "alice@example.com",
            Department = "Platform"
        });

        Assert.NotNull(updated);
        Assert.Equal("Alice Updated", updated.Name);
        Assert.Equal("Platform", updated.Department);

        await Assert.ThrowsAsync<ConflictException>(() =>
            _service.UpdateEmployeeAsync(first.Id, new UpdateEmployeeRequest
            {
                Name = "Alice",
                Email = "BOB@example.com",
                Department = "Platform"
            }));
    }

    [Fact]
    public async Task DeleteEmployeeAsync_RemovesEmployeeAndReturnsNullForMissing()
    {
        var created = await _service.CreateEmployeeAsync(new CreateEmployeeRequest
        {
            Name = "Alice",
            Email = "alice@example.com",
            Department = "Engineering"
        });

        var deleted = await _service.DeleteEmployeeAsync(created.Id);
        Assert.NotNull(deleted);
        Assert.Equal(created.Id, deleted.Id);

        var fetched = await _service.GetEmployeeByIdAsync(created.Id);
        Assert.Null(fetched);

        var missingDelete = await _service.DeleteEmployeeAsync(created.Id);
        Assert.Null(missingDelete);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
    }
}
