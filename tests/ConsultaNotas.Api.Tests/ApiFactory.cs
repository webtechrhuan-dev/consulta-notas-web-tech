using ConsultaNotas.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using Microsoft.Extensions.Options;

namespace ConsultaNotas.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string JwtSecret { get; } = "test-only-jwt-secret-with-at-least-32-bytes";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth:JwtSecret", JwtSecret);
        builder.UseSetting("Auth:BootstrapToken", "test-bootstrap-token");
        builder.UseSetting("Database:Provider", "InMemory");
        builder.UseSetting("Web:Origin", "http://localhost:3000");
        builder.ConfigureServices(services =>
        {
        });
    }
}
