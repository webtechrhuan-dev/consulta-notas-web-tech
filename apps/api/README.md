# ConsultaNotas API

API ASP.NET Core .NET 10 para consulta de NF-e pelo serviço nacional NFeDistribuicaoDFe.

## Endpoint

`POST /api/nfe/consultar-chave` — multipart/form-data:
- `chave`: chave de acesso com 44 dígitos.
- `certificado`: certificado A1 .PFX ou .P12.
- `senha`: senha do certificado.

O CNPJ do ator é extraído do certificado e enviado à SEFAZ. A SEFAZ valida se esse ator tem direito de acesso ao documento.

## Segurança operacional

- Certificado carregado com `EphemeralKeySet`, sem persistência no banco.
- Senha não é registrada nem armazenada.
- Limite de 2 MB para o certificado.
- Timeout configurável.
- Produção bloqueada por padrão.
- CORS limitado às origens configuradas.
- Nenhum dado fiscal é gravado.

## Configuração

Use `appsettings.json` e variáveis de ambiente:
- `Sefaz__Environment=homologacao|producao`
- `Sefaz__AllowProduction=true` somente após homologação e aprovação.
- `Cors__Origins__0=https://dominio-do-frontend`
- `Sefaz__TimeoutSeconds=45`

## Executar

```powershell
dotnet restore
dotnet run
```

Health check: `GET /health`.

A geração de DANFE PDF ainda não está incluída. Nenhuma chamada real à SEFAZ foi executada durante a criação desta base.
