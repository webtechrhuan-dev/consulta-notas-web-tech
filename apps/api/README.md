# API — Consulta de Notas

API inicial em ASP.NET Core (.NET 10). O certificado A1 e sua senha são recebidos em memória para a chamada e não são gravados em disco, banco ou logs.

## Executar
```bash
dotnet run --project apps/api/ConsultaNotas.Api.csproj
```

## Endpoint de integração inicial
`POST /api/nfe/consultar-chave` — multipart/form-data:
- `chave`: chave de acesso com 44 dígitos
- `cnpjInteressado`: CNPJ de 14 dígitos que consta como ator autorizado
- `certificado`: arquivo A1 (.pfx/.p12)
- `senha`: senha do certificado

Por padrão usa homologação. Para produção, configurar `Sefaz:Ambiente=producao` por variável de ambiente `Sefaz__Ambiente`.

**Estado:** primeira chamada SOAP e autenticação mTLS implementadas como base. Ainda falta validar com certificado autorizado em homologação, interpretar cStat/xMotivo, decodificar docZip (gzip/base64), aplicar limites/rate limit, autenticação de usuários, auditoria segura e gerar DANFE PDF. Não habilitar produção antes dos testes e revisão fiscal/segurança.
