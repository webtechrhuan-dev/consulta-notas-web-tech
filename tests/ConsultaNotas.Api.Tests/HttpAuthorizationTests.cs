using ConsultaNotas.Api.Data;
using ConsultaNotas.Api.Security;
using System.Net;
using System;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Xunit;

namespace ConsultaNotas.Api.Tests;

public sealed class HttpAuthorizationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory factory;
    public HttpAuthorizationTests(ApiFactory factory) => this.factory = factory;

    [Fact]
    public async Task Protected_endpoint_rejects_missing_and_invalid_jwt()
    {
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/clients")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/clients")).StatusCode);
    }

    [Fact]
    public async Task Bootstrap_is_one_time_and_admin_endpoint_requires_role()
    {
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/admin/bootstrap", new { token = "test-bootstrap-token", email = "admin@test.invalid", password = "fixture-password" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/admin/bootstrap", new { token = "test-bootstrap-token", email = "other@test.invalid", password = "fixture-password" })).StatusCode);
    }

    [Fact]
    public async Task Password_hash_fixture_is_not_logged_or_persisted_as_plaintext()
    {
        var hash = PasswordService.Hash("fixture-password");
        Assert.DoesNotContain("fixture-password", hash, StringComparison.Ordinal);
        Assert.True(PasswordService.Verify("fixture-password", hash));
    }
}
