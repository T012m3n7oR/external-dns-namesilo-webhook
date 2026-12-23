using ExternalDnsNamesiloWebhook.DependencyInjection;
using ExternalDnsNamesiloWebhook.Filters;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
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
    }
}
