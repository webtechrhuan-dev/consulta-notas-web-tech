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

public class DistributionNsuPolicyTests
{
    [Theory]
    [InlineData("137", "000000000000010", "000000000000020", true)]
    [InlineData("138", "000000000000019", "000000000000020", true)]
    [InlineData("138", "000000000000020", "000000000000020", true)]
    [InlineData("656", "000000000000020", "000000000000020", false)]
    [InlineData("138", "000000000000021", "000000000000020", false)]
    [InlineData("138", "invalid", "000000000000020", false)]
    public void ShouldPersistOnlyValidSequentialNsuForDocumentStatuses(
        string status, string ultNsu, string maxNsu, bool expected)
    {
        Assert.Equal(expected, DistributionNsuPolicy.ShouldPersistNsu(status, ultNsu, maxNsu));
    }

    [Theory]
    [InlineData("137", "000000000000010", "000000000000020", true)]
    [InlineData("656", "000000000000020", "000000000000020", true)]
    [InlineData("138", "000000000000020", "000000000000020", true)]
    [InlineData("138", "000000000000019", "000000000000020", false)]
    [InlineData("138", "invalid", "000000000000020", false)]
    [InlineData("999", "000000000000020", "000000000000020", false)]
    public void CooldownFollowsSefazDistributionRules(
        string status, string ultNsu, string maxNsu, bool expected)
    {
        Assert.Equal(expected, DistributionNsuPolicy.RequiresOneHourCooldown(status, ultNsu, maxNsu));
    }

    [Fact]
    public void NsuComparison_IsLexicographicAndRequiresExactly15Digits()
    {
        Assert.True(DistributionNsuPolicy.IsValidNsuPair("000000000000099", "000000000000100"));
        Assert.False(DistributionNsuPolicy.IsValidNsuPair("000000000000100", "000000000000099"));
        Assert.False(DistributionNsuPolicy.IsValidNsuPair("100", "000000000000100"));
    }
}


public class SefazKeyQueryLimitTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(19, false)]
    [InlineData(20, true)]
    [InlineData(21, true)]
    public void Limit_IsReachedAtTwentyRequests(long count, bool expected)
    {
        Assert.Equal(expected, SefazKeyQueryLimit.IsReached(count));
    }

    [Fact]
    public void RetryAt_IsOneHourAfterOldestRequest()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 30, 0, TimeSpan.Zero);
        var oldest = now.AddMinutes(-45);

        Assert.Equal(oldest.AddHours(1), SefazKeyQueryLimit.GetRetryAt(oldest, now));
    }

    [Fact]
    public void RetryAt_NeverReturnsTimeInThePast()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 30, 0, TimeSpan.Zero);
        var oldest = now.AddHours(-2);

        Assert.Equal(now, SefazKeyQueryLimit.GetRetryAt(oldest, now));
    }

    [Fact]
    public void RetryAt_UsesOneHourWhenThereIsNoOldestRequest()
    {
        var now = new DateTimeOffset(2026, 12, 28, 12, 30, 0, TimeSpan.Zero);

        Assert.Equal(now.AddHours(1), SefazKeyQueryLimit.GetRetryAt(null, now));
    }
}
