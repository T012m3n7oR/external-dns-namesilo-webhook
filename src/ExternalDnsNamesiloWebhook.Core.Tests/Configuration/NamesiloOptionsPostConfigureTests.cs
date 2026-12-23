using AutoFixture;
using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Testing;
using System;
using System.Collections.Generic;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Configuration;

public class NamesiloOptionsPostConfigureTests : UnitTestBase<NamesiloOptionsPostConfigure>
{
    private readonly Fixture _fixture;
    private readonly FakeLogger<NamesiloOptionsPostConfigure> _logger = new();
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
    public void PostConfigureWhenApiKeyMissingThrowsAndLogsError()
    {
        _configuration = CreateConfiguration(new Dictionary<string, string?>(StringComparer.Ordinal));
        NamesiloOptionsPostConfigure sut = CreateSut();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => sut.PostConfigure(null, new NamesiloOptions()));

        Assert.Equal("NameSilo API key is not configured.", exception.Message);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Level == Microsoft.Extensions.Logging.LogLevel.Error);
    }

    private static IConfiguration CreateConfiguration(Dictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    protected override NamesiloOptionsPostConfigure CreateSut()
    {
        return new NamesiloOptionsPostConfigure(_configuration, _logger);
    }
}
