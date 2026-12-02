using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddCors(options =>
{
    var origin = builder.Configuration["Web:Origin"];
    options.AddDefaultPolicy(policy =>
    {
        if (Uri.TryCreate(origin, UriKind.Absolute, out var allowedOrigin) &&
            allowedOrigin.Scheme is "http" or "https")
            policy.WithOrigins(allowedOrigin.ToString());
        policy.AllowAnyHeader().AllowAnyMethod();
    });
});
builder.Services.AddHealthChecks();

var app = builder.Build();
app.UseCors();
app.MapHealthChecks("/health");

app.MapPost("/api/nfe/consultar-chave", async (HttpRequest request, IConfiguration configuration, CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { erro = "Envie multipart/form-data." });

    var form = await request.ReadFormAsync(cancellationToken);
    var accessKey = AccessKeyValidator.Normalize(form["chave"]);
    if (!AccessKeyValidator.IsValid(accessKey))
        return Results.BadRequest(new { erro = "A chave de acesso é inválida." });

    var certificateFile = form.Files.GetFile("certificado");
    var password = form["senha"].ToString();
    var interestedCnpj = DigitsOnly(form["cnpjInteressado"]);

    if (certificateFile is null || certificateFile.Length == 0 || string.IsNullOrWhiteSpace(password))
        return Results.BadRequest(new { erro = "Certificado A1 e senha são obrigatórios." });
    if (certificateFile.Length > 2_000_000)
        return Results.BadRequest(new { erro = "O certificado excede o limite de 2 MB." });
    if (!certificateFile.FileName.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) &&
        !certificateFile.FileName.EndsWith(".p12", StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest(new { erro = "Use um certificado A1 .pfx ou .p12." });
    if (!CnpjValidator.IsValid(interestedCnpj))
        return Results.BadRequest(new { erro = "O CNPJ do interessado é inválido." });

    try
    {
        await using var certificateStream = new MemoryStream();
        await certificateFile.CopyToAsync(certificateStream, cancellationToken);
        using var certificate = new X509Certificate2(
            certificateStream.ToArray(), password, X509KeyStorageFlags.EphemeralKeySet);

        if (!certificate.HasPrivateKey)
            return Results.BadRequest(new { erro = "O certificado não possui chave privada." });
        if (certificate.NotAfter <= DateTime.UtcNow || certificate.NotBefore > DateTime.UtcNow)
            return Results.BadRequest(new { erro = "O certificado está fora do período de validade." });

        var environment = configuration["Sefaz:Ambiente"]?.Equals("producao", StringComparison.OrdinalIgnoreCase) == true
            ? SefazEnvironment.Production : SefazEnvironment.Homologation;
        if (environment == SefazEnvironment.Production && !configuration.GetValue<bool>("Sefaz:PermitirProducao"))
            return Results.Problem(title: "Produção desabilitada.", statusCode: StatusCodes.Status403Forbidden);

        var endpoint = configuration[$"Sefaz:Endpoints:{environment}:91"] ?? string.Empty;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps)
            return Results.Problem(title: "Endpoint SEFAZ não configurado.", statusCode: StatusCodes.Status503ServiceUnavailable);

        var soap = SefazSoap.BuildDistributionRequest(environment, interestedCnpj, accessKey);
        using var handler = new HttpClientHandler();
        handler.ClientCertificateOptions = ClientCertificateOption.Manual;
        handler.ClientCertificates.Add(certificate);
        using var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(configuration.GetValue("Sefaz:TimeoutSeconds", 45))
        };
        using var content = new StringContent(soap, Encoding.UTF8, "application/soap+xml");
        content.Headers.ContentType.Parameters.Add(new NameValueHeaderValue(
            "action", "\"http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe/nfeDistDFeInteresse\""));

        using var response = await client.PostAsync(endpointUri, content, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return Results.Problem(title: "Falha na comunicação com a SEFAZ.", statusCode: StatusCodes.Status502BadGateway);

        var responseXml = await response.Content.ReadAsStringAsync(cancellationToken);
        var result = SefazResponseParser.Parse(responseXml);
        return Results.Ok(new
        {
            ambiente = environment.ToString().ToLowerInvariant(),
            chave = accessKey[..4] + "..." + accessKey[^4..],
            cStat = result.StatusCode,
            xMotivo = result.Reason,
            documentos = result.Documents
        });
    }
    catch (CryptographicException)
    {
        return Results.BadRequest(new { erro = "Não foi possível abrir o certificado. Confira o arquivo e a senha." });
    }
    catch (XmlException)
    {
        return Results.Problem(title: "A resposta da SEFAZ não é um XML válido.", statusCode: StatusCodes.Status502BadGateway);
    }
    catch (InvalidDataException)
    {
        return Results.Problem(title: "A SEFAZ retornou um documento compactado inválido.", statusCode: StatusCodes.Status502BadGateway);
    }
    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Problem(title: "Tempo limite da SEFAZ excedido.", statusCode: StatusCodes.Status504GatewayTimeout);
    }
    catch (HttpRequestException)
    {
        return Results.Problem(title: "Não foi possível conectar ao serviço da SEFAZ.", statusCode: StatusCodes.Status502BadGateway);
    }
});

app.Run();

static string DigitsOnly(string? value) => new((value ?? string.Empty).Where(char.IsDigit).ToArray());

enum SefazEnvironment { Homologation, Production }

static class AccessKeyValidator
{
    private static readonly Regex Digits = new("^\\d{44}$", RegexOptions.Compiled);
    public static string Normalize(string? value) => new((value ?? string.Empty).Where(char.IsDigit).ToArray());
    public static bool IsValid(string value)
    {
        if (!Digits.IsMatch(value)) return false;
        var body = value[..43];
        var factor = 2;
        var sum = 0;
        for (var index = body.Length - 1; index >= 0; index--)
        {
            sum += (body[index] - '0') * factor;
            factor = factor == 9 ? 2 : factor + 1;
        }
        var remainder = sum % 11;
        var digit = (remainder is 0 or 1 ? 0 : 11 - remainder).ToString()[0];
        return digit == value[43] && int.Parse(value[0..2]) is >= 11 and <= 99;
    }
}

static class CnpjValidator
{
    public static bool IsValid(string value)
    {
        if (value.Length != 14 || !value.All(char.IsDigit) || value.Distinct().Count() == 1) return false;
        var first = CheckDigit(value[..12], 5);
        var second = CheckDigit(value[..12] + first, 6);
        return value[12] == first && value[13] == second;
    }
    private static char CheckDigit(string value, int weight)
    {
        var sum = 0;
        foreach (var digit in value)
        {
            sum += (digit - '0') * weight--;
            if (weight == 1) weight = 9;
        }
        var remainder = sum % 11;
        return (remainder < 2 ? 0 : 11 - remainder).ToString()[0];
    }
}

static class SefazSoap
{
    public static string BuildDistributionRequest(SefazEnvironment environment, string cnpj, string accessKey)
    {
        var tpAmb = environment == SefazEnvironment.Production ? "1" : "2";
        return string.Join(Environment.NewLine, new[]
        {
            "<?xml version='1.0' encoding='utf-8'?>",
            "<soap12:Envelope xmlns:soap12='http://www.w3.org/2003/05/soap-envelope'>",
            "  <soap12:Body>",
            "    <nfeDistDFeInteresse xmlns='http://www.portalfiscal.inf.br/nfe/wsdl/NFeDistribuicaoDFe'>",
            "      <nfeDadosMsg><distDFeInt versao='1.01' xmlns='http://www.portalfiscal.inf.br/nfe'>",
            $"        <tpAmb>{tpAmb}</tpAmb><cUFAutor>91</cUFAutor><CNPJ>{cnpj}</CNPJ>",
            $"        <consChNFe><chNFe>{accessKey}</chNFe></consChNFe>",
            "      </distDFeInt></nfeDadosMsg>",
            "    </nfeDistDFeInteresse>",
            "  </soap12:Body>",
            "</soap12:Envelope>"
        });
    }
}

static class SefazResponseParser
{
    public static SefazResult Parse(string xml)
    {
        var document = XDocument.Parse(xml, LoadOptions.None);
        var status = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "cStat")?.Value;
        var reason = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "xMotivo")?.Value;
        if (string.IsNullOrWhiteSpace(status)) throw new XmlException("cStat ausente.");

        var documents = new List<SefazDocument>();
        foreach (var docZip in document.Descendants().Where(e => e.Name.LocalName == "docZip"))
        {
            var compressed = Convert.FromBase64String(docZip.Value.Trim());
            using var input = new MemoryStream(compressed);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            var fiscalXml = Encoding.UTF8.GetString(output.ToArray());
            XDocument.Parse(fiscalXml, LoadOptions.None);
            documents.Add(new SefazDocument(docZip.Attribute("NSU")?.Value, docZip.Attribute("schema")?.Value, fiscalXml));
        }
        return new SefazResult(status, reason ?? "Retorno sem motivo informado.", documents);
    }
}

sealed record SefazResult(string StatusCode, string Reason, IReadOnlyList<SefazDocument> Documents);
sealed record SefazDocument(string? Nsu, string? Schema, string Xml);

