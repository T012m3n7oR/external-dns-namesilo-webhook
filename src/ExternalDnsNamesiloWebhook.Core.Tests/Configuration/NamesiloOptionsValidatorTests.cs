using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Configuration;

public class NamesiloOptionsValidatorTests : UnitTestBase<NamesiloOptionsValidator>
{
    private readonly FakeLogger<NamesiloOptionsValidator> _logger = new();

    [Fact]
    public void ValidateWithMissingApiKeyFailsAndLogsError()
    {
        NamesiloOptionsValidator sut = CreateSut();

        ValidateOptionsResult result = sut.Validate(Options.DefaultName, new NamesiloOptions());

        Assert.False(result.Succeeded);
        Assert.Contains("NameSilo API key is not configured.", Assert.Single(result.Failures!));
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Level == LogLevel.Error);
    }

    [Fact]
    public void ValidateWithApiKeySucceeds()
    {
        NamesiloOptionsValidator sut = CreateSut();
        NamesiloOptions options = new() { ApiKey = "configured-key" };

        ValidateOptionsResult result = sut.Validate(Options.DefaultName, options);

        Assert.True(result.Succeeded);
        Assert.Empty(_logger.Collector.GetSnapshot());
    }

    protected override NamesiloOptionsValidator CreateSut() => new(_logger);
}
