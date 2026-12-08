using EmployeeDemo.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EmployeeDemo.Api.Data.Configurations;

/// <summary>
/// Configures the <see cref="Employee"/> entity schema, column constraints, and indexes.
/// </summary>
public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id)
            .ValueGeneratedOnAdd();

        builder.Property(e => e.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(e => e.Email)
            .IsRequired()
            .HasMaxLength(254);

        builder.Property(e => e.Department)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(e => e.Email)
            .HasDatabaseName("IX_Employees_Email");

        builder.HasIndex(e => e.Department)
            .HasDatabaseName("IX_Employees_Department");

        builder.HasIndex(e => e.Name)
            .HasDatabaseName("IX_Employees_Name");
    }
}
