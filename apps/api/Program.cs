using NFEDanfe;
using ConsultaNotas.Api;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:3000"];
    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddConcurrencyLimiter("sefaz", limiter =>
    {
        limiter.PermitLimit = 4;
        limiter.QueueLimit = 0;
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });
});
builder.Services.AddHealthChecks();
var app = builder.Build();
app.UseCors();
app.UseRateLimiter();
app.MapHealthChecks("/health");

app.MapPost("/api/nfe/consultar-chave", async (HttpRequest request, IConfiguration config, CancellationToken ct) =>
{
    if (!request.HasFormContentType) return Results.BadRequest(new { erro = "Envie os dados como multipart/form-data." });
    var form = await request.ReadFormAsync(ct);
    var key = Digits(form["chave"]);
    if (!IsValidAccessKey(key)) return Results.BadRequest(new { erro = "A chave de acesso deve conter 44 dígitos válidos." });
    var file = form.Files.GetFile("certificado");
    var password = form["senha"].ToString();
    if (file is null || file.Length == 0 || file.Length > 2_000_000)
        return Results.BadRequest(new { erro = "Selecione um certificado A1 válido de até 2 MB." });
    if (!Path.GetExtension(file.FileName).Equals(".pfx", StringComparison.OrdinalIgnoreCase) &&
        !Path.GetExtension(file.FileName).Equals(".p12", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { erro = "O certificado deve estar no formato .PFX ou .P12." });
    if (string.IsNullOrWhiteSpace(password)) return Results.BadRequest(new { erro = "Informe a senha do certificado." });

    try
    {
        await using var stream = new MemoryStream();
        await file.CopyToAsync(stream, ct);
        using var certificate = X509CertificateLoader.LoadPkcs12(stream.ToArray(), password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey) return Results.BadRequest(new { erro = "O certificado não contém chave privada." });
        if (certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            return Results.BadRequest(new { erro = "O certificado está fora do período de validade." });

        var cnpj = ExtractCnpj(certificate);
        if (cnpj is null) return Results.BadRequest(new { erro = "Não foi possível identificar o CNPJ no certificado. Utilize um certificado e-CNPJ A1." });

        var environment = config["Sefaz:Environment"]?.ToLowerInvariant() ?? "homologacao";
        var production = environment == "producao";
        if (production && !config.GetValue<bool>("Sefaz:AllowProduction"))
            return Results.Problem(title: "Ambiente de produção bloqueado.", detail: "A produção só pode ser habilitada após testes e configuração explícita.", statusCode: 403);
        var endpoint = config[$"Sefaz:Endpoints:{(production ? "Production" : "Homologation")}"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
            return Results.Problem(title: "Endpoint da SEFAZ não configurado corretamente.", statusCode: 503);

        var requestXml = BuildSoapRequest(production ? "1" : "2", cnpj, key);
        using var handler = new HttpClientHandler { ClientCertificateOptions = ClientCertificateOption.Manual };
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(config.GetValue("Sefaz:TimeoutSeconds", 45)) };
        using var content = new StringContent(requestXml, Encoding.UTF8, "text/xml");
        content.Headers.Add("SOAPAction", "\"http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe/nfeDistDFeInteresse\"");
        using var response = await client.PostAsync(endpointUri, content, ct);
        var responseText = await ReadLimitedAsync(response.Content, 20_000_000, ct);
        if (!response.IsSuccessStatusCode)
            return Results.Problem(title: "A SEFAZ recusou a comunicação.", detail: $"HTTP {(int)response.StatusCode}.", statusCode: 502);
        var parsed = ParseResponse(responseText);
        return Results.Ok(new
        {
            ambiente = production ? "producao" : "homologacao",
            chave = key,
            cStat = parsed.Status,
            xMotivo = parsed.Reason,
            documentos = parsed.Documents
        });
    }
    catch (CryptographicException)
    {
        return Results.BadRequest(new { erro = "Não foi possível abrir o certificado. Confira o arquivo e a senha." });
    }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested)
    {
        return Results.Problem(title: "Tempo limite da comunicação com a SEFAZ excedido.", statusCode: 504);
    }
    catch (HttpRequestException)
    {
        return Results.Problem(title: "Não foi possível estabelecer conexão com a SEFAZ.", statusCode: 502);
    }
    catch (XmlException)
    {
        return Results.Problem(title: "A SEFAZ retornou uma resposta XML inválida.", statusCode: 502);
    }
    catch (InvalidDataException)
    {
        return Results.Problem(title: "A SEFAZ retornou um documento compactado inválido ou acima do limite permitido.", statusCode: 502);
    }
    catch (InvalidOperationException)
    {
        return Results.Problem(title: "A resposta da SEFAZ excedeu os limites de processamento.", statusCode: 502);
    }
})
.DisableAntiforgery()
.RequireRateLimiting("sefaz")
.WithMetadata(new RequestSizeLimitAttribute(2_100_000), new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 2_100_000 });




app.MapPost("/api/nfe/danfe", async (HttpRequest request, CancellationToken ct) =>
{
    using var reader = new StreamReader(request.Body, Encoding.UTF8);
    var xml = await reader.ReadToEndAsync(ct);
    if (string.IsNullOrWhiteSpace(xml) || xml.Length > 10_000_000)
        return Results.BadRequest(new { erro = "Envie um XML autorizado de até 10 MB." });
    if (!FiscalRules.IsAuthorizedNfeXml(xml))
        return Results.BadRequest(new { erro = "O XML precisa ser uma NF-e autorizada (nfeProc com protocolo e cStat 100)." });
    try
    {
        await using var output = new MemoryStream();
        DanfeGenerator.GenerateFromXmlContent(xml, output);
        return Results.File(output.ToArray(), "application/pdf", "DANFE.pdf");
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        app.Logger.LogWarning("Falha ao gerar DANFE para XML autorizado: {ErrorType}", ex.GetType().Name);
        return Results.BadRequest(new { erro = "Não foi possível gerar o DANFE. Verifique se o XML autorizado está completo e no leiaute esperado." });
    }
})
.Accepts<string>("application/xml")
.Produces(StatusCodes.Status200OK, contentType: "application/pdf")
.RequireRateLimiting("sefaz")
.WithMetadata(new RequestSizeLimitAttribute(10_500_000));

app.MapPost("/api/nfe/consultar-situacao", async (HttpRequest request, IConfiguration config, CancellationToken ct) =>
{
    if (!request.HasFormContentType) return Results.BadRequest(new { erro = "Envie os dados como multipart/form-data." });
    var form = await request.ReadFormAsync(ct);
    var key = Digits(form["chave"]);
    if (!IsValidAccessKey(key)) return Results.BadRequest(new { erro = "A chave deve conter 44 dígitos válidos." });
    var file = form.Files.GetFile("certificado");
    var password = form["senha"].ToString();
    if (file is null || file.Length == 0 || file.Length > 2_000_000 || string.IsNullOrWhiteSpace(password))
        return Results.BadRequest(new { erro = "Informe o certificado A1 e sua senha." });
    try
    {
        await using var stream = new MemoryStream();
        await file.CopyToAsync(stream, ct);
        using var certificate = X509CertificateLoader.LoadPkcs12(stream.ToArray(), password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            return Results.BadRequest(new { erro = "Certificado inválido, vencido ou sem chave privada." });
        var cnpj = ExtractCnpj(certificate);
        if (cnpj is null) return Results.BadRequest(new { erro = "Não foi possível identificar o CNPJ no certificado." });
        var uf = key[..2];
        var production = (config["Sefaz:Environment"] ?? "homologacao").Equals("producao", StringComparison.OrdinalIgnoreCase);
        if (production && !config.GetValue<bool>("Sefaz:AllowProduction"))
            return Results.Problem(title: "Ambiente de produção bloqueado.", statusCode: 403);
        var endpoint = config[$"Sefaz:ProtocolEndpoints:{uf}:{(production ? "Production" : "Homologation")}"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
            return Results.BadRequest(new { erro = $"O endpoint de consulta de protocolo para a UF {uf} ainda não está configurado." });
        var soap = BuildProtocolSoapRequest(production ? "1" : "2", key);
        using var handler = new HttpClientHandler { ClientCertificateOptions = ClientCertificateOption.Manual };
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(config.GetValue("Sefaz:TimeoutSeconds", 45)) };
        using var content = new StringContent(soap, Encoding.UTF8);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/soap+xml");
        content.Headers.ContentType!.Parameters.Add(new System.Net.Http.Headers.NameValueHeaderValue("action", "\"http://www.portalfiscal.inf.br/nfe/wsdl/NFeConsultaProtocolo4/nfeConsultaNF\""));
        using var response = await client.PostAsync(endpointUri, content, ct);
        var responseText = await ReadLimitedAsync(response.Content, 10_000_000, ct);
        if (!response.IsSuccessStatusCode)
            return Results.Problem(title: "A SEFAZ recusou a consulta de protocolo.", detail: $"HTTP {(int)response.StatusCode}.", statusCode: 502);
        var doc = ParseXmlSafely(responseText);
        var status = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "cStat")?.Value ?? "000";
        var reason = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "xMotivo")?.Value ?? "Retorno sem motivo informado.";
        var protocol = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "nProt")?.Value;
        return Results.Ok(new { ambiente = production ? "producao" : "homologacao", chave = key, cStat = status, xMotivo = reason, protocolo = protocol, cnpjCertificado = cnpj, uf });
    }
    catch (CryptographicException) { return Results.BadRequest(new { erro = "Não foi possível abrir o certificado. Confira o arquivo e a senha." }); }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem(title: "Tempo limite da consulta de protocolo excedido.", statusCode: 504); }
    catch (HttpRequestException) { return Results.Problem(title: "Não foi possível conectar à SEFAZ autorizadora.", statusCode: 502); }
    catch (XmlException) { return Results.Problem(title: "A SEFAZ retornou XML inválido.", statusCode: 502); }
})
.DisableAntiforgery()
.RequireRateLimiting("sefaz")
.WithMetadata(new RequestSizeLimitAttribute(2_100_000), new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 2_100_000 });

app.MapPost("/api/nfe/distribuir", async (HttpRequest request, IConfiguration config, CancellationToken ct) =>
{
    if (!request.HasFormContentType) return Results.BadRequest(new { erro = "Envie os dados como multipart/form-data." });
    var form = await request.ReadFormAsync(ct);
    var ultNSO = Digits(form["ultNSU"].ToString());
    var expectedCnpj = Digits(form["cnpj"].ToString());
    if (ultNSO.Length != 15) return Results.BadRequest(new { erro = "O NSU deve conter 15 dígitos." });
    if (!IsValidCnpj(expectedCnpj)) return Results.BadRequest(new { erro = "Informe um CNPJ válido para recuperar o NSU correspondente." });
    var file = form.Files.GetFile("certificado");
    var password = form["senha"].ToString();
    if (file is null || file.Length == 0 || file.Length > 2_000_000)
        return Results.BadRequest(new { erro = "Selecione um certificado A1 válido de até 2 MB." });
    if (!Path.GetExtension(file.FileName).Equals(".pfx", StringComparison.OrdinalIgnoreCase) &&
        !Path.GetExtension(file.FileName).Equals(".p12", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { erro = "O certificado deve estar no formato .PFX ou .P12." });
    if (string.IsNullOrWhiteSpace(password)) return Results.BadRequest(new { erro = "Informe a senha do certificado." });

    try
    {
        await using var stream = new MemoryStream();
        await file.CopyToAsync(stream, ct);
        using var certificate = X509CertificateLoader.LoadPkcs12(stream.ToArray(), password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey) return Results.BadRequest(new { erro = "O certificado não contém chave privada." });
        if (certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            return Results.BadRequest(new { erro = "O certificado está fora do período de validade." });
        var cnpj = ExtractCnpj(certificate);
        if (cnpj is null) return Results.BadRequest(new { erro = "Não foi possível identificar o CNPJ no certificado e-CNPJ." });
        if (!string.Equals(cnpj, expectedCnpj, StringComparison.Ordinal))
            return Results.BadRequest(new { erro = "O CNPJ informado não corresponde ao certificado selecionado. O NSU não foi consultado." });
        var production = (config["Sefaz:Environment"] ?? "homologacao").Equals("producao", StringComparison.OrdinalIgnoreCase);
        if (production && !config.GetValue<bool>("Sefaz:AllowProduction"))
            return Results.Problem(title: "Ambiente de produção bloqueado.", statusCode: 403);
        var endpoint = config[$"Sefaz:Endpoints:{(production ? "Production" : "Homologation")}"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
            return Results.Problem(title: "Endpoint da distribuição DF-e não configurado.", statusCode: 503);
        var soap = BuildDistributionSoapRequest(production ? "1" : "2", cnpj, ultNSO);
        using var handler = new HttpClientHandler { ClientCertificateOptions = ClientCertificateOption.Manual };
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(config.GetValue("Sefaz:TimeoutSeconds", 45)) };
        using var content = new StringContent(soap, Encoding.UTF8);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/xml");
        content.Headers.Add("SOAPAction", "\"http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe/nfeDistDFeInteresse\"");
        using var response = await client.PostAsync(endpointUri, content, ct);
        var responseText = await ReadLimitedAsync(response.Content, 20_000_000, ct);
        if (!response.IsSuccessStatusCode)
            return Results.Problem(title: "A SEFAZ recusou a comunicação de distribuição.", detail: $"HTTP {(int)response.StatusCode}.", statusCode: 502);
        var parsed = ParseDistributionResponse(responseText);
        return Results.Ok(new { ambiente = production ? "producao" : "homologacao", cnpj, cStat = parsed.Status, xMotivo = parsed.Reason, ultNSU = parsed.UltNSU, maxNSU = parsed.MaxNSU, documentos = parsed.Documents });
    }
    catch (CryptographicException) { return Results.BadRequest(new { erro = "Não foi possível abrir o certificado. Confira o arquivo e a senha." }); }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem(title: "Tempo limite da comunicação com a SEFAZ excedido.", statusCode: 504); }
    catch (HttpRequestException) { return Results.Problem(title: "Não foi possível estabelecer conexão com a SEFAZ.", statusCode: 502); }
    catch (XmlException) { return Results.Problem(title: "A SEFAZ retornou uma resposta XML inválida.", statusCode: 502); }
    catch (InvalidDataException) { return Results.Problem(title: "A SEFAZ retornou um documento compactado inválido ou acima do limite.", statusCode: 502); }
    catch (InvalidOperationException) { return Results.Problem(title: "A resposta da SEFAZ excedeu os limites de processamento.", statusCode: 502); }
})
.DisableAntiforgery()
.RequireRateLimiting("sefaz")
.WithMetadata(new RequestSizeLimitAttribute(2_100_000), new RequestFormLimitsAttribute { MultipartBodyLengthLimit = 2_100_000 });

app.Run();

static string Digits(string? value) => FiscalRules.Digits(value);

static bool IsValidAccessKey(string key) => FiscalRules.IsValidAccessKey(key);

static string? ExtractCnpj(X509Certificate2 certificate)
{
    var subject = certificate.Subject;
    var candidates = Regex.Matches(subject, @"(?<!\d)(?:\d[./\s-]?){14}(?!\d)");
    foreach (Match match in candidates)
    {
        var digits = Digits(match.Value);
        if (IsValidCnpj(digits)) return digits;
    }
    return null;
}

static bool IsValidCnpj(string value) => FiscalRules.IsValidCnpj(value);

static string BuildSoapRequest(string tpAmb, string cnpj, string key) => $"""
<?xml version="1.0" encoding="UTF-8"?>
<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/"
               xmlns:xsd="http://www.w3.org/2001/XMLSchema"
               xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <soap:Body>
    <nfeDistDFeInteresse xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe">
      <nfeDadosMsg xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe">
        <distDFeInt xmlns="http://www.portalfiscal.inf.br/nfe" versao="1.01">
          <tpAmb>{tpAmb}</tpAmb>
          <CNPJ>{cnpj}</CNPJ>
          <consChNFe>
            <chNFe>{key}</chNFe>
          </consChNFe>
        </distDFeInt>
      </nfeDadosMsg>
    </nfeDistDFeInteresse>
  </soap:Body>
</soap:Envelope>
""";


static string BuildProtocolSoapRequest(string tpAmb, string key) => $"""
<?xml version="1.0" encoding="UTF-8"?>
<soap12:Envelope xmlns:soap12="http://www.w3.org/2003/05/soap-envelope">
  <soap12:Body>
    <nfeConsultaNF xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeConsultaProtocolo4">
      <nfeDadosMsg>
        <consSitNFe xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <tpAmb>{tpAmb}</tpAmb>
          <xServ>CONSULTAR</xServ>
          <chNFe>{key}</chNFe>
        </consSitNFe>
      </nfeDadosMsg>
    </nfeConsultaNF>
  </soap12:Body>
</soap12:Envelope>
""";

static string BuildDistributionSoapRequest(string tpAmb, string cnpj, string ultNSU) => $"""
<?xml version="1.0" encoding="UTF-8"?>
<soap:Envelope xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <soap:Body>
    <nfeDistDFeInteresse xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe">
      <nfeDadosMsg xmlns="http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe">
        <distDFeInt xmlns="http://www.portalfiscal.inf.br/nfe" versao="1.01">
          <tpAmb>{tpAmb}</tpAmb>
          <CNPJ>{cnpj}</CNPJ>
          <distNSU><ultNSU>{ultNSU}</ultNSU></distNSU>
        </distDFeInt>
      </nfeDadosMsg>
    </nfeDistDFeInteresse>
  </soap:Body>
</soap:Envelope>
""";

static (string Status, string Reason, string UltNSU, string MaxNSU, List<object> Documents) ParseDistributionResponse(string xml)
{
    var document = ParseXmlSafely(xml);
    var status = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "cStat")?.Value ?? "000";
    var reason = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "xMotivo")?.Value ?? "Retorno sem motivo informado.";
    var ultNSU = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "ultNSU")?.Value ?? "000000000000000";
    var maxNSU = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "maxNSU")?.Value ?? "000000000000000";
    var parsed = ParseResponse(xml);
    return (status, reason, ultNSU, maxNSU, parsed.Documents);
}

static async Task<string> ReadLimitedAsync(HttpContent content, int maxBytes, CancellationToken ct)
{
    await using var input = await content.ReadAsStreamAsync(ct);
    await using var output = new MemoryStream();
    var buffer = new byte[81920];
    int read;
    while ((read = await input.ReadAsync(buffer, ct)) > 0)
    {
        if (output.Length + read > maxBytes)
            throw new InvalidOperationException("Resposta acima do limite.");
        await output.WriteAsync(buffer.AsMemory(0, read), ct);
    }
    return Encoding.UTF8.GetString(output.ToArray());
}

static XDocument ParseXmlSafely(string xml) => FiscalRules.ParseXmlSafely(xml);

static (string Status, string Reason, List<object> Documents) ParseResponse(string xml)
{
    var document = ParseXmlSafely(xml);
    var status = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "cStat")?.Value ?? "000";
    var reason = document.Descendants().FirstOrDefault(x => x.Name.LocalName == "xMotivo")?.Value ?? "Retorno sem motivo informado.";
    var documents = new List<object>();
    foreach (var item in document.Descendants().Where(x => x.Name.LocalName == "docZip"))
    {
        var compressed = Convert.FromBase64String(item.Value.Trim());
        using var input = new MemoryStream(compressed);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + read > 10_000_000)
                throw new InvalidDataException("Documento descompactado acima do limite.");
            output.Write(buffer, 0, read);
        }
        var fiscalXml = Encoding.UTF8.GetString(output.ToArray());
        _ = ParseXmlSafely(fiscalXml);
        var nsu = item.Attribute("NSU")?.Value ?? "documento";
        var schema = item.Attribute("schema")?.Value ?? "documento";
        documents.Add(new { nsu, schema, xml = fiscalXml, fileName = $"{SafeFilePart(schema)}-{nsu}.xml" });
    }
    return (status, reason, documents);
}

static string SafeFilePart(string value) => Regex.Replace(value, @"[^A-Za-z0-9_-]", "_");
