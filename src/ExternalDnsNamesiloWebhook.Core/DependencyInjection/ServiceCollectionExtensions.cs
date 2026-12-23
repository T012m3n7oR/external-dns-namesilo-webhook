using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Namesilo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Extensions.Http;

namespace ExternalDnsNamesiloWebhook.Core.DependencyInjection;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddNamesiloWebhookCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<NamesiloOptions>()
            .Bind(configuration.GetSection(NamesiloOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IPostConfigureOptions<NamesiloOptions>, NamesiloOptionsPostConfigure>();
        services.AddSingleton<IValidateOptions<NamesiloOptions>, NamesiloOptionsValidator>();
        services.AddHttpClient(HttpClientNames.NameSilo)
            .ConfigureHttpClient((serviceProvider, client) =>
            {
                NamesiloOptions options = serviceProvider.GetRequiredService<IOptions<NamesiloOptions>>().Value;
                client.BaseAddress = new Uri(NormalizeApiBaseUrl(options.ApiBaseUrl ?? NamesiloApiDefaults.BaseUrl));
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .AddPolicyHandler(request => IsListRecordsRequest(request)
                ? CreateListRecordsRetryPolicy()
                : Policy.NoOpAsync<HttpResponseMessage>());
        services.AddScoped<INamesiloApiClient, NamesiloApiClient>();
        services.AddScoped<INamesiloDnsService, NamesiloDnsService>();
        DependencyInjectionScopingValidator.Validate(services);
        return services;
    }

    internal static string NormalizeApiBaseUrl(string apiBaseUrl)
    {
        return apiBaseUrl.TrimEnd('/') + "/";
    }

    private static bool IsListRecordsRequest(HttpRequestMessage request)
    {
        return request.RequestUri?.AbsolutePath.EndsWith(
            NamesiloApiOperations.ListRecords,
            StringComparison.Ordinal) == true;
    }

    private static Polly.Retry.AsyncRetryPolicy<HttpResponseMessage> CreateListRecordsRetryPolicy()
    {
        return HttpPolicyExtensions
            .HandleTransientHttpError()
            .Or<TaskCanceledException>(exception => !exception.CancellationToken.IsCancellationRequested)
            .WaitAndRetryAsync(
                retryCount: 2,
                sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));
    }
}
