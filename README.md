# Consulta de Notas — Web Tech

Aplicação web para consultar NF-e com autorização do cliente, obter XML quando permitido pela SEFAZ e gerar DANFE em PDF.

## Estrutura inicial
- `apps/web`: interface Next.js (App Router).
- `apps/api`: API ASP.NET Core a ser adicionada.
- PostgreSQL no Neon; credenciais somente por variáveis de ambiente.

## Desenvolvimento web
```bash
cd apps/web
npm install
npm run dev
```

## Segurança
- Não versionar certificados digitais, senhas ou segredos.
- Não armazenar arquivos de certificado nem senhas no banco.
- Consultas devem respeitar autorização do titular e regras/limites da SEFAZ.
