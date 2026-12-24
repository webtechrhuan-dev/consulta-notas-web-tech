# ConsultaNotas — Web Tech

Ferramenta interna da Web Tech para consultar NF-e por chave de acesso, usando o certificado digital A1 do participante.

## Escopo

- Sem login, banco de dados, cadastro de empresas, histórico ou painel administrativo.
- Seleção do certificado A1 (.PFX/.P12) em cada consulta.
- Senha informada somente no momento da consulta.
- Comunicação com o serviço nacional NFeDistribuicaoDFe.
- Download do XML quando a SEFAZ disponibilizar o documento integral.
- O sistema não guarda certificados, senhas ou documentos fiscais.

## Fluxo

1. Informar a chave de acesso de 44 dígitos.
2. Selecionar o certificado A1 do participante autorizado.
3. Digitar a senha do certificado.
4. Consultar a SEFAZ.
5. Baixar o XML retornado, quando disponível.

> A consulta por número da NF-e isolado não identifica unicamente o documento na SEFAZ. A primeira versão utiliza a chave de acesso completa.

## Estrutura

- `apps/web`: Next.js 15 / React 19.
- `apps/api`: ASP.NET Core .NET 10.
- Sem persistência de dados.

## Desenvolvimento local

API:
```powershell
cd apps/api
dotnet run
```

Frontend:
```powershell
cd apps/web
npm install
$env:NEXT_PUBLIC_API_URL="http://localhost:5000"
npm run dev
```

Ajuste a URL conforme a porta exibida pelo ASP.NET Core. Para a API aceitar o frontend local, configure `Cors:Origins` em `appsettings.json`.

## Implantação

O frontend pode ser implantado na Vercel. A API ASP.NET Core deve ser hospedada separadamente em um serviço compatível com contêineres .NET, com HTTPS. Configure `NEXT_PUBLIC_API_URL` na Vercel e `Cors__Origins__0` na API com a origem real do frontend.

## Limitações e validação

- A consulta real exige certificado de um ator autorizado para a NF-e. A SEFAZ valida o direito de acesso.
- Para destinatários, a disponibilização do XML completo pode depender de manifestação do destinatário; em certos casos a SEFAZ retorna apenas o resumo.
- O ambiente padrão é homologação. Produção permanece bloqueada por padrão.
- O DANFE PDF ainda não está implementado. Ele será gerado a partir do XML processado/autorizado, depois de validar o fluxo de consulta.
- Nenhuma chamada real à SEFAZ foi executada neste commit. A integração precisa ser testada com certificados e documentos autorizados.

Documentação oficial dos serviços: https://www.nfe.fazenda.gov.br/portal/webServices.aspx
