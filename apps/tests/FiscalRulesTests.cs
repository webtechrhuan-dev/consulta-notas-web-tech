using System.Xml;
using ConsultaNotas.Api;
using Xunit;

namespace ConsultaNotas.Tests;

public class FiscalRulesTests
{
    [Fact]
    public void AccessKey_AcceptsValid44DigitKey()
    {
        Assert.True(FiscalRules.IsValidAccessKey("35261212345678000195550010000000011000000000"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("35261212345678000195550010000000011000000001")]
    [InlineData("352612123456780001955500100000000110000000000")]
    public void AccessKey_RejectsInvalidLengthOrCheckDigit(string key)
    {
        Assert.False(FiscalRules.IsValidAccessKey(key));
    }

    [Theory]
    [InlineData("11222333000181", true)]
    [InlineData("00000000000000", false)]
    [InlineData("11222333000180", false)]
    [InlineData("123", false)]
    public void Cnpj_ValidatesCheckDigits(string cnpj, bool expected)
    {
        Assert.Equal(expected, FiscalRules.IsValidCnpj(cnpj));
    }

    [Fact]
    public void XmlParser_ReadsStatusAndReason()
    {
        const string xml = "<retDistDFeInt><cStat>138</cStat><xMotivo>Documento localizado</xMotivo></retDistDFeInt>";
        var result = FiscalRules.ReadStatus(xml);
        Assert.Equal("138", result.Status);
        Assert.Equal("Documento localizado", result.Reason);
    }

    [Fact]
    public void XmlParser_RejectsDtdAndExternalEntities()
    {
        const string xml = "<!DOCTYPE x [<!ENTITY ext SYSTEM 'file:///etc/passwd'>]><x>&ext;</x>";
        Assert.Throws<XmlException>(() => FiscalRules.ParseXmlSafely(xml));
    }

    [Fact]
    public void DanfeEligibility_RejectsSummaryAndAcceptsAuthorizedProcNfe()
    {
        const string summary = "<resNFe><chNFe>35261212345678000195550010000000011000000000</chNFe></resNFe>";
        const string authorized = "<nfeProc><NFe><infNFe /></NFe><protNFe><infProt><cStat>100</cStat></infProt></protNFe></nfeProc>";
        Assert.False(FiscalRules.IsAuthorizedNfeXml(summary));
        Assert.True(FiscalRules.IsAuthorizedNfeXml(authorized));
    }
}
