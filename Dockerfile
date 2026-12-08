# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 1: Restore & Publish (.NET 10 SDK)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

# Copy project file first to maximize Docker layer caching for NuGet restore
COPY ["EmployeeDemo.Api.csproj", "./"]
RUN dotnet restore "EmployeeDemo.Api.csproj"

# Copy application source and publish Release output (framework-dependent)
COPY . .
RUN dotnet publish "EmployeeDemo.Api.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# ==============================================================================
# Stage 2: Production Runtime (ASP.NET Core 10)
# ==============================================================================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Default to Production and bind 0.0.0.0:$PORT (default 10000).
# Clear ASPNETCORE_HTTP_PORTS (8080 in base image) so Kestrel binds cleanly without override warnings.
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS="" \
    PORT=10000 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

COPY --from=build /app/publish .

# Run as the built-in non-root user provided by Microsoft .NET container images
USER $APP_UID

EXPOSE 10000

ENTRYPOINT ["dotnet", "EmployeeDemo.Api.dll"]
