using ConsultaNotas.Api.Data;
using ConsultaNotas.Api.Security;
using System;
using Xunit;

namespace ConsultaNotas.Api.Tests;

public sealed class AuthorizationTests
{
    [Fact]
    public void User_can_access_only_granted_client()
    {
        var user = Guid.NewGuid();
        var allowed = Guid.NewGuid();
        var other = Guid.NewGuid();
        var grants = new[] { new UserClient { UserId = user, ClientId = allowed } };

        Assert.True(ClientAccessPolicy.CanAccess(user, allowed, grants));
        Assert.False(ClientAccessPolicy.CanAccess(user, other, grants));
        Assert.False(ClientAccessPolicy.CanAccess(Guid.NewGuid(), allowed, grants));
    }
}
