# API — Consulta de Notas

ASP.NET Core Web API em .NET 10. A consulta recebe certificado A1 somente em memória, valida chave/CNPJ e interpreta `cStat`, `xMotivo` e `docZip` Base64/GZip.

## Configuração

Use `apps/api/.env.example` como referência. Variáveis obrigatórias para operação:

- `ConnectionStrings__Postgres`: conexão do Neon, somente por secret manager/ambiente.
- `Auth__JwtSecret`: segredo aleatório com pelo menos 32 bytes.
- `Web__Origin`: origem exata do frontend; não use `*`.
- `Security__RateLimitPerMinute`: limite configurável por usuário/IP.
- `Sefaz__Ambiente=homologacao` e `Sefaz__PermitirProducao=false`.

## Banco e migration

A migration `Migrations/001_initial.sql` cria apenas tabelas ausentes de usuários, clientes e metadados de consultas, sem certificado, senha ou XML. Revise o schema existente e aplique-a manualmente; não há execução automática nem operação destrutiva.

## Autenticação

`POST /api/auth/login` recebe email e senha e devolve JWT somente para usuário ativo já cadastrado. Senhas são armazenadas como PBKDF2-HMAC-SHA512 com salt aleatório. Não há credencial padrão ou endpoint público de cadastro.

`POST /api/nfe/consultar-chave` exige Bearer JWT, `clienteId`, concessão em `user_clients` e rate limiting. `GET /api/clients` e `GET /api/consultas/{id}` filtram pelo usuário autenticado.

## Provisionamento inicial

Defina `Auth__BootstrapToken`, `Auth__JwtSecret`, `Auth__InitialAdminEmail` e `Auth__InitialAdminPassword` fora do código; o repositório não contém credenciais padrão. O bootstrap deve ser executado uma única vez por procedimento operacional controlado e removido/rotacionado depois. Os endpoints `/api/admin/*` exigem a função `Admin`.

A migration adiciona `users.is_admin` e `user_clients` em relação ao schema inicial desta branch. Como o schema Neon real não foi inspecionado nesta execução, revise nomes, tipos e constraints antes de aplicar. Comando futuro, somente após autorização:

    psql "$ConnectionStrings__Postgres" -v ON_ERROR_STOP=1 -f apps/api/Migrations/001_initial.sql

Nenhuma migration foi executada nesta tarefa. A integração SEFAZ continua sem validação com certificado autorizado e produção permanece bloqueada.
