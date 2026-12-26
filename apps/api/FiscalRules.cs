using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ConsultaNotas.Api;

public static class FiscalRules
{
    public static string Digits(string? value) => new((value ?? "").Where(char.IsDigit).ToArray());

    public static bool IsValidAccessKey(string key)
    {
        if (!Regex.IsMatch(key, @"^\\d{44}$")) return false;
        var sum = 0; var weight = 2;
        for (var i = 42; i >= 0; i--)
        {
            sum += (key[i] - '0') * weight;
            weight = weight == 9 ? 2 : weight + 1;
        }
        var remainder = sum % 11;
        var check = remainder is 0 or 1 ? 0 : 11 - remainder;
        return key[43] - '0' == check;
    }

    public static bool IsValidCnpj(string value)
    {
        if (!Regex.IsMatch(value, @"^\\d{14}$") || value.Distinct().Count() == 1) return false;
        static int Digit(string text, int[] weights)
        {
            var sum = text.Select((c, i) => (c - '0') * weights[i]).Sum();
            var remainder = sum % 11;
            return remainder < 2 ? 0 : 11 - remainder;
        }
        int[] first = [5,4,3,2,9,8,7,6,5,4,3,2];
        int[] second = [6,5,4,3,2,9,8,7,6,5,4,3,2];
        return value[12] - '0' == Digit(value[..12], first)
            && value[13] - '0' == Digit(value[..13], second);
    }

    public static XDocument ParseXmlSafely(string xml)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 20_000_000,
            MaxCharactersFromEntities = 0
        };
        using var textReader = new StringReader(xml);
        using var reader = XmlReader.Create(textReader, settings);
        return XDocument.Load(reader);
    }

    public static (string Status, string Reason) ReadStatus(string xml)
    {
        var document = ParseXmlSafely(xml);
        return (
            document.Descendants().FirstOrDefault(x => x.Name.LocalName == "cStat")?.Value ?? "000",
            document.Descendants().FirstOrDefault(x => x.Name.LocalName == "xMotivo")?.Value ?? "Retorno sem motivo informado."
        );
    }

    public static bool IsAuthorizedNfeXml(string xml)
    {
        try
        {
            var document = ParseXmlSafely(xml);
            var root = document.Root;
            return root?.Name.LocalName == "nfeProc"
                && root.Elements().Any(x => x.Name.LocalName == "NFe")
                && root.Elements().Any(x => x.Name.LocalName == "protNFe")
                && root.Descendants().Any(x => x.Name.LocalName == "cStat" && x.Value == "100");
        }
        catch (XmlException) { return false; }
    }
}
