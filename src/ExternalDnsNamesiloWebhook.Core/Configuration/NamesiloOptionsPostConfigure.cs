using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace ExternalDnsNamesiloWebhook.Core.Configuration;

/// <summary>Loads a root-level NameSilo API key into the bound options when needed.</summary>
public sealed class NamesiloOptionsPostConfigure : IPostConfigureOptions<NamesiloOptions>
{
    private readonly IConfiguration _configuration;

    public NamesiloOptionsPostConfigure(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public void PostConfigure(string? name, NamesiloOptions options)
    {
        string? apiKey = _configuration["namesilo-api-key"];
        if (string.IsNullOrWhiteSpace(options.ApiKey)
            && !string.IsNullOrWhiteSpace(apiKey))
        {
            options.ApiKey = apiKey;
        }
    }
}
