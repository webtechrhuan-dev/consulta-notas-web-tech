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

`POST /api/nfe/consultar-chave` exige Bearer JWT e rate limiting. A integração SEFAZ continua sem validação com certificado autorizado e produção permanece bloqueada.
