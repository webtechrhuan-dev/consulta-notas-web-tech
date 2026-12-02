# Consulta de Notas — Web Tech

Aplicação web para consultar NF-e com autorização do cliente, obter documentos quando permitidos pela SEFAZ e disponibilizar XML/DANFE somente após validação. A branch atual não habilita produção nem gera DANFE.

## Stack
- `apps/web`: Next.js, React e TypeScript.
- `apps/api`: ASP.NET Core Web API em .NET 10.
- PostgreSQL/Neon via Npgsql e EF Core.
- Integração SEFAZ por SOAP/mTLS, sempre em homologação por padrão.

## API local
1. Copie `apps/api/.env.example` para o ambiente local e substitua os valores fictícios.
2. Configure `ConnectionStrings__Postgres` para o Neon. Nunca versione a connection string real.
3. Revise e aplique manualmente `apps/api/Migrations/001_initial.sql`; a migration é não destrutiva e não é executada automaticamente.
4. Execute:

```bash
dotnet build apps/api/ConsultaNotas.Api.csproj
dotnet run --project apps/api/ConsultaNotas.Api.csproj
```

O login usa JWT e PBKDF2-HMAC-SHA512. Não existe usuário/senha padrão. A criação de usuários deve ser feita por procedimento administrativo seguro, ainda não exposto por endpoint público.

## Testes

```bash
dotnet test tests/ConsultaNotas.Api.Tests/ConsultaNotas.Api.Tests.csproj
```

Os testes usam somente fixtures locais e não chamam a SEFAZ.

## Segurança e limitações
- O endpoint de consulta exige JWT e rate limiting por usuário/IP.
- CORS depende de `Web__Origin`; não use curingas em produção.
- Certificados A1 e senhas ficam somente em memória; XML fiscal não é persistido por padrão.
- Produção permanece bloqueada por `Sefaz__PermitirProducao=false`.
- Ainda pendentes: autorização detalhada por cliente/consulta, criação administrativa de usuários, testes completos de integração HTTP/persistência, validação com certificado autorizado e geração de DANFE.
