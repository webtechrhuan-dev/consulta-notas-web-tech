# API — Consulta de Notas

ASP.NET Core Web API em .NET 10. A consulta recebe um certificado A1 somente em memória, valida a chave de acesso e interpreta o retorno cStat/xMotivo e docZip (Base64 + GZip). O XML fiscal não é gravado nem incluído em logs.

## Configuração

Use variáveis de ambiente. Exemplo:

    Web__Origin=https://localhost:3000
    Sefaz__Ambiente=homologacao
    Sefaz__PermitirProducao=false
    Sefaz__TimeoutSeconds=45
    Sefaz__Endpoints__Homologation__91=https://endpoint-oficial-configurado-pelo-operador
    Sefaz__Endpoints__Production__91=https://endpoint-oficial-configurado-pelo-operador

Os endpoints devem ser preenchidos pelo operador conforme a documentação oficial vigente da NF-e e da UF/ambiente. A API permanece em homologação por padrão e bloqueia produção sem habilitação explícita.

## Executar

    dotnet run --project apps/api/ConsultaNotas.Api.csproj

A integração real exige certificado autorizado, rede, cadeia de confiança e configuração oficial do ambiente. Não há fixture real nem consulta SEFAZ automática nos testes deste repositório.
