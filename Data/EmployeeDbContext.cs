using EmployeeDemo.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace EmployeeDemo.Api.Data;

/// <summary>
/// Entity Framework Core database context for EmployeeDemo.Api.
/// </summary>
public class EmployeeDbContext : DbContext
{
    public EmployeeDbContext(DbContextOptions<EmployeeDbContext> options)
        : base(options)
    {
    }

    public DbSet<Employee> Employees => Set<Employee>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(EmployeeDbContext).Assembly);
    }
}
