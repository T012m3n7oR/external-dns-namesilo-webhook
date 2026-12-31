using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExternalDnsNamesiloWebhook.Core.Configuration;

/// <summary>Validates required NameSilo settings.</summary>
public sealed partial class NamesiloOptionsValidator : IValidateOptions<NamesiloOptions>
{
    private const string ApiKeyMissingMessage = "NameSilo API key is not configured.";

    private readonly ILogger<NamesiloOptionsValidator> _logger;

    public NamesiloOptionsValidator(ILogger<NamesiloOptionsValidator> logger)
    {
        _logger = logger;
    }

    public ValidateOptionsResult Validate(string? name, NamesiloOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            LogApiKeyMissing();
            return ValidateOptionsResult.Fail(ApiKeyMissingMessage);
        }

        return ValidateOptionsResult.Success;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = ApiKeyMissingMessage)]
    private partial void LogApiKeyMissing();
}
