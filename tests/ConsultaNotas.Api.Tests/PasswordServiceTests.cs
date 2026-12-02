using ConsultaNotas.Api.Security;
using Xunit;

namespace ConsultaNotas.Api.Tests;

public sealed class PasswordServiceTests
{
    [Fact]
    public void Hash_is_not_plaintext_and_verifies_only_original_password()
    {
        const string password = "fixture-only-password";
        var hash = PasswordService.Hash(password);
        Assert.NotEqual(password, hash);
        Assert.True(PasswordService.Verify(password, hash));
        Assert.False(PasswordService.Verify("wrong-password", hash));
    }
}
