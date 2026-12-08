using DriverAI.Core.Interfaces;
using DriverAI.Core.Services;
using Xunit;

namespace DriverAI.Tests;

public sealed class PnpUtilServiceTests
{
    [Fact]
    public void ParseDriversXml_ValidXml_ReturnsParsedPackages()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <PnpUtil>
              <Driver>
                <PublishedName>oem12.inf</PublishedName>
                <OriginalName>nv_dispi.inf</OriginalName>
                <ProviderName>NVIDIA</ProviderName>
                <ClassName>Display</ClassName>
                <Version>31.0.15.5123</Version>
                <SignerName>Microsoft Windows Hardware Compatibility Publisher</SignerName>
              </Driver>
              <Driver>
                <PublishedName>oem45.inf</PublishedName>
                <OriginalName>netrtw6e.inf</OriginalName>
                <ProviderName>Realtek</ProviderName>
                <ClassName>Net</ClassName>
                <Version>6001.16.119.0</Version>
                <SignerName>Microsoft Windows Hardware Compatibility Publisher</SignerName>
              </Driver>
            </PnpUtil>
            """;

        var result = PnpUtilService.ParseDriversXml(xml);

        Assert.Equal(2, result.Count);
        Assert.Equal("oem12.inf", result[0].PublishedName);
        Assert.Equal("NVIDIA", result[0].ProviderName);
        Assert.Equal("31.0.15.5123", result[0].Version);
        Assert.Equal("oem45.inf", result[1].PublishedName);
        Assert.Equal("Net", result[1].ClassName);
    }

    [Fact]
    public void ParseDriversXml_MissingPublishedName_SkipsEntry()
    {
        const string xml = """
            <PnpUtil>
              <Driver>
                <OriginalName>broken.inf</OriginalName>
                <ProviderName>Unknown</ProviderName>
              </Driver>
            </PnpUtil>
            """;

        var result = PnpUtilService.ParseDriversXml(xml);

        Assert.Empty(result);
    }
}