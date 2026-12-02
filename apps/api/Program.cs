using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(builder.Configuration["Web:Origin"] ?? "http://localhost:3000").AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddHealthChecks();
var app = builder.Build();
app.UseCors();
app.MapHealthChecks("/health");

app.MapPost("/api/nfe/consultar-chave", async (HttpRequest request, IConfiguration config, CancellationToken ct) =>
{
    if (!request.HasFormContentType) return Results.BadRequest(new { erro = "Envie multipart/form-data com chave, certificado e senha." });
    var form = await request.ReadFormAsync(ct);
    var key = new string((form["chave"].ToString()).Where(char.IsDigit).ToArray());
    if (key.Length != 44) return Results.BadRequest(new { erro = "A chave de acesso deve conter 44 dígitos." });
    var certFile = form.Files.GetFile("certificado");
    var password = form["senha"].ToString();
    if (certFile is null || certFile.Length == 0 || string.IsNullOrEmpty(password))
        return Results.BadRequest(new { erro = "Certificado A1 e senha são obrigatórios." });
    if (certFile.Length > 2_000_000) return Results.BadRequest(new { erro = "Certificado excede o limite de 2 MB." });

    try
    {
        await using var stream = new MemoryStream();
        await certFile.CopyToAsync(stream, ct);
        using var cert = new X509Certificate2(stream.ToArray(), password, X509KeyStorageFlags.EphemeralKeySet);
        if (!cert.HasPrivateKey) return Results.BadRequest(new { erro = "O certificado não possui chave privada." });

        var env = config["Sefaz:Ambiente"] == "producao" ? "producao" : "homologacao";
        var endpoint = env == "producao"
            ? "https://www1.nfe.fazenda.gov.br/NFeDistribuicaoDFe/NFeDistribuicaoDFe.asmx"
            : "https://hom.nfe.fazenda.gov.br/NFeDistribuicaoDFe/NFeDistribuicaoDFe.asmx";

        var cnpj = new string((form["cnpjInteressado"].ToString()).Where(char.IsDigit).ToArray());
        if (cnpj.Length != 14) return Results.BadRequest(new { erro = "Informe o CNPJ do interessado com 14 dígitos." });
        var soap = $@"<?xml version=""1.0"" encoding=""utf-8""?>
<soap12:Envelope xmlns:xsi=""http://www.w3.org/2001/XMLSchema-instance"" xmlns:xsd=""http://www.w3.org/2001/XMLSchema"" xmlns:soap12=""http://www.w3.org/2003/05/soap-envelope"">
 <soap12:Body><nfeDistDFeInteresse xmlns=""http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe"">
  <nfeDadosMsg><distDFeInt versao=""1.01"" xmlns=""http://www.portalfiscal.inf.br/nfe""><tpAmb>{(env == "producao" ? "1" : "2")}</tpAmb><cUFAutor>91</cUFAutor><CNPJ>{cnpj}</CNPJ><consChNFe><chNFe>{key}</chNFe></consChNFe></distDFeInt></nfeDadosMsg>
 </nfeDistDFeInteresse></soap12:Body>
</soap12:Envelope>";

        using var handler = new HttpClientHandler();
        handler.ClientCertificates.Add(cert);
        handler.ClientCertificateOptions = ClientCertificateOption.Manual;
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(45) };
        using var content = new StringContent(soap, Encoding.UTF8, "application/soap+xml");
        content.Headers.ContentType!.Parameters.Add(new NameValueHeaderValue("action", "\"http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe/nfeDistDFeInteresse\""));
        using var response = await client.PostAsync(endpoint, content, ct);
        var xml = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            return Results.Problem(title: "Falha na comunicação com a SEFAZ", detail: $"HTTP {(int)response.StatusCode}. O conteúdo retornado foi ocultado por segurança.", statusCode: 502);
        // O XML retornado pode conter dados fiscais; não registrar em logs.
        return Results.Content(xml, "application/xml", Encoding.UTF8);
    }
    catch (CryptographicException) { return Results.BadRequest(new { erro = "Não foi possível abrir o certificado. Confira o arquivo e a senha." }); }
    catch (TaskCanceledException) { return Results.Problem(title: "Tempo limite da SEFAZ excedido.", statusCode: 504); }
    catch (HttpRequestException) { return Results.Problem(title: "Não foi possível conectar ao serviço da SEFAZ.", statusCode: 502); }
});

app.Run();
