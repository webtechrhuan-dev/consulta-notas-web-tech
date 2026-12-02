using ConsultaNotas.Api.Data;

namespace ConsultaNotas.Api.Security;

public static class ClientAccessPolicy
{
    public static bool CanAccess(Guid userId, Guid clientId, IEnumerable<UserClient> grants) =>
        grants.Any(x => x.UserId == userId && x.ClientId == clientId);
}

