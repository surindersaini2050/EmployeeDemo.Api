using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EmployeeDemo.Api.DTOs;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace EmployeeDemo.Api.Tests;

public sealed class EmployeesApiIntegrationTests
{
    [Fact]
    public async Task FullCrudLifecycle_WorksWithExpectedStatusCodesAndHeaders()
    {
        using var factory = new TestWebApplicationFactory();
        using var client = factory.CreateClient();

        // Create
        var createResponse = await client.PostAsJsonAsync("/api/employees", new
        {
            name = "Jane Doe",
            email = "jane.doe@example.com",
            department = "Engineering"
        });

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.NotNull(createResponse.Headers.Location);
        var created = await createResponse.Content.ReadFromJsonAsync<EmployeeResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);

        // Get All (preserves array contract + adds pagination headers)
        var listResponse = await client.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Equal("1", listResponse.Headers.GetValues("X-Total-Count").Single());
        var list = await listResponse.Content.ReadFromJsonAsync<List<EmployeeResponse>>();
        Assert.NotNull(list);
        Assert.Single(list);

        // Get Paged
        var pagedResponse = await client.GetFromJsonAsync<PagedResponse<EmployeeResponse>>("/api/employees/paged?page=1&pageSize=10");
        Assert.NotNull(pagedResponse);
        Assert.Equal(1, pagedResponse.TotalCount);
        Assert.Single(pagedResponse.Items);

        // Get by ID
        var getOne = await client.GetFromJsonAsync<EmployeeResponse>($"/api/employees/{created.Id}");
        Assert.NotNull(getOne);
        Assert.Equal("Jane Doe", getOne.Name);

        // Update
        var updateResponse = await client.PutAsJsonAsync($"/api/employees/{created.Id}", new
        {
            name = "Jane Smith",
            email = "jane.doe@example.com",
            department = "Architecture"
        });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<EmployeeResponse>();
        Assert.NotNull(updated);
        Assert.Equal("Jane Smith", updated.Name);
        Assert.Equal("Architecture", updated.Department);

        // Delete
        var deleteResponse = await client.DeleteAsync($"/api/employees/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        // Confirm deleted
        var missingResponse = await client.GetAsync($"/api/employees/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task ValidationAndConflict_ReturnConsistentProblemDetails()
    {
        using var factory = new TestWebApplicationFactory();
        using var client = factory.CreateClient();

        // Whitespace and invalid email
        var invalidResponse = await client.PostAsJsonAsync("/api/employees", new
        {
            name = "   ",
            email = "not-an-email",
            department = "A"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        var validationProblem = await invalidResponse.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(validationProblem);
        Assert.NotEmpty(validationProblem.Errors);

        // Invalid route ID
        var invalidIdResponse = await client.GetAsync("/api/employees/0");
        Assert.Equal(HttpStatusCode.BadRequest, invalidIdResponse.StatusCode);

        // Duplicate email -> 409 Conflict
        var first = await client.PostAsJsonAsync("/api/employees", new
        {
            name = "User One",
            email = "unique@example.com",
            department = "HR"
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await client.PostAsJsonAsync("/api/employees", new
        {
            name = "User Two",
            email = "UNIQUE@example.com",
            department = "Finance"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task SecurityHeadersAndCors_AreConfiguredCorrectly()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["Cors:AllowedOriginsCsv"] = "https://employee-app.vercel.app"
        };

        using var factory = new TestWebApplicationFactory("Production", overrides);
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("Origin", "https://employee-app.vercel.app");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("https://employee-app.vercel.app", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(response.Headers.Contains("Server"));

        // Disallowed origin
        var evilRequest = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        evilRequest.Headers.Add("Origin", "https://malicious.example.com");
        var evilResponse = await client.SendAsync(evilRequest);
        Assert.False(evilResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task RateLimiting_EnforcesLimitsOnApiAndExemptsHealthChecks()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true",
            ["RateLimiting:PermitLimit"] = "2",
            ["RateLimiting:WindowSeconds"] = "60",
            ["RateLimiting:QueueLimit"] = "0"
        };

        using var factory = new TestWebApplicationFactory("Production", overrides);
        using var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/employees")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/employees")).StatusCode);

        var limitedResponse = await client.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
        Assert.True(limitedResponse.Headers.Contains("Retry-After"));

        // Health checks remain exempt from rate limiting
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
    }

    [Fact]
    public async Task HealthChecks_ReturnHealthyWhenConnected_AndSanitizedUnhealthyWhenUnconfigured()
    {
        using var healthyFactory = new TestWebApplicationFactory();
        using var healthyClient = healthyFactory.CreateClient();

        var healthyResponse = await healthyClient.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, healthyResponse.StatusCode);

        var json = await healthyResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Healthy", json.GetProperty("status").GetString());

        using var unhealthyFactory = new TestWebApplicationFactory("Production", useUnconfiguredPostgres: true);
        using var unhealthyClient = unhealthyFactory.CreateClient();

        var liveResponse = await unhealthyClient.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, liveResponse.StatusCode);

        var readyResponse = await unhealthyClient.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readyResponse.StatusCode);

        var readyBody = await readyResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Password", readyBody, StringComparison.OrdinalIgnoreCase);

        // Production error response on DB endpoint must not leak connection details or stack trace
        var apiError = await unhealthyClient.GetAsync("/api/employees");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, apiError.StatusCode);
        var errorBody = await apiError.Content.ReadAsStringAsync();
        Assert.DoesNotContain("StackTrace", errorBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", errorBody, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpenApiAndScalar_AreAvailableInDevelopment_AndRestrictedInProduction()
    {
        using var devFactory = new TestWebApplicationFactory("Development");
        using var devClient = devFactory.CreateClient();

        var openApiResponse = await devClient.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResponse.StatusCode);
        var openApiJson = await openApiResponse.Content.ReadAsStringAsync();
        Assert.Contains("EmployeeDemo API", openApiJson);

        using var doc = JsonDocument.Parse(openApiJson);
        var paths = doc.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/employees", out var collectionPath));
        Assert.True(collectionPath.TryGetProperty("get", out var getCollection));
        Assert.True(collectionPath.TryGetProperty("post", out var postEmployee));
        Assert.True(getCollection.GetProperty("responses").TryGetProperty("200", out _));
        Assert.True(postEmployee.GetProperty("responses").TryGetProperty("201", out _));
        Assert.True(postEmployee.GetProperty("responses").TryGetProperty("409", out _));

        Assert.True(paths.TryGetProperty("/api/employees/paged", out _));
        Assert.True(paths.TryGetProperty("/api/employees/{id}", out var itemPath));
        Assert.True(itemPath.TryGetProperty("get", out _));
        Assert.True(itemPath.TryGetProperty("put", out _));
        Assert.True(itemPath.TryGetProperty("delete", out _));

        var scalarResponse = await devClient.GetAsync("/scalar");
        Assert.Equal(HttpStatusCode.OK, scalarResponse.StatusCode);

        // Disabled by default in Production
        using var prodDefaultFactory = new TestWebApplicationFactory("Production");
        using var prodDefaultClient = prodDefaultFactory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await prodDefaultClient.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await prodDefaultClient.GetAsync("/scalar")).StatusCode);

        // Protected by AccessKey when explicitly enabled in Production
        using var prodKeyFactory = new TestWebApplicationFactory("Production", new Dictionary<string, string?>
        {
            ["OpenApi:Enabled"] = "true",
            ["OpenApi:AccessKey"] = "prod-docs-secret-key"
        });
        using var prodKeyClient = prodKeyFactory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await prodKeyClient.GetAsync("/openapi/v1.json")).StatusCode);

        var authRequest = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        authRequest.Headers.Add("X-Docs-Key", "prod-docs-secret-key");
        Assert.Equal(HttpStatusCode.OK, (await prodKeyClient.SendAsync(authRequest)).StatusCode);
    }
}
