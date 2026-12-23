using ExternalDnsNamesiloWebhook.DependencyInjection;
using ExternalDnsNamesiloWebhook.Filters;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.DependencyInjection;

public sealed class WebApplicationBuilderExtensionsTests
{
    [Fact]
    public void AddWebhookControllersRegistersTimeProviderAndExceptionFilter()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();

        builder.AddWebhookControllers();

        ServiceDescriptor timeProvider = Assert.Single(
            builder.Services,
            descriptor => descriptor.ServiceType == typeof(TimeProvider));
        Assert.Same(TimeProvider.System, timeProvider.ImplementationInstance);
        Assert.Contains(
            builder.Services,
            descriptor => descriptor.ServiceType == typeof(NamesiloServiceExceptionFilter)
                && descriptor.Lifetime == ServiceLifetime.Scoped);

        using ServiceProvider serviceProvider = builder.Services.BuildServiceProvider();
        MvcOptions options = serviceProvider.GetRequiredService<IOptions<MvcOptions>>().Value;
        Assert.Contains(
            options.Filters,
            filter => filter is ServiceFilterAttribute attribute
                && attribute.ServiceType == typeof(NamesiloServiceExceptionFilter));
    }
}
