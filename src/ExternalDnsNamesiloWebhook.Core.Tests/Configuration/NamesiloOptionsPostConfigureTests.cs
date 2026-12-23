using AutoFixture;
using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Configuration;

public class NamesiloOptionsPostConfigureTests : UnitTestBase<NamesiloOptionsPostConfigure>
{
    private readonly Fixture _fixture;
    private IConfiguration _configuration = new ConfigurationBuilder().Build();

    public NamesiloOptionsPostConfigureTests()
    {
        _fixture = new Fixture();
    }

    [Fact]
    public void PostConfigureLoadsApiKeyFromConfigurationWhenOptionsEmpty()
    {
        string apiKey = _fixture.Create<string>();
        _configuration = CreateConfiguration(new Dictionary<string, string?>(StringComparer.Ordinal) { ["namesilo-api-key"] = apiKey });
        NamesiloOptions options = new();
        NamesiloOptionsPostConfigure sut = CreateSut();

        sut.PostConfigure(null, options);

        Assert.Equal(apiKey, options.ApiKey);
    }

    [Fact]
    public void PostConfigureDoesNotOverwriteExistingApiKey()
    {
        string configuredKey = _fixture.Create<string>();
        string secretKey = _fixture.Create<string>();
        _configuration = CreateConfiguration(new Dictionary<string, string?>(StringComparer.Ordinal) { ["namesilo-api-key"] = secretKey });
        NamesiloOptions options = new() { ApiKey = configuredKey };
        NamesiloOptionsPostConfigure sut = CreateSut();

        sut.PostConfigure(null, options);

        Assert.Equal(configuredKey, options.ApiKey);
    }

    [Fact]
    public void PostConfigureWhenApiKeyAndRootSecretAreMissingLeavesApiKeyAtDefault()
    {
        _configuration = CreateConfiguration([]);
        NamesiloOptionsPostConfigure sut = CreateSut();
        NamesiloOptions options = new();

        sut.PostConfigure(null, options);

        Assert.Equal(string.Empty, options.ApiKey);
    }

    protected static IConfiguration CreateConfiguration(IEnumerable<KeyValuePair<string, string?>> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    protected override NamesiloOptionsPostConfigure CreateSut()
    {
        return new NamesiloOptionsPostConfigure(_configuration);
    }
}
