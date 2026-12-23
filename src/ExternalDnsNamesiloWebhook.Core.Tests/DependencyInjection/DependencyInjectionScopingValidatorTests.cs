using ExternalDnsNamesiloWebhook.Core.DependencyInjection;
using ExternalDnsNamesiloWebhook.Core.Tests.Fixtures.Compliance;
using Microsoft.Extensions.DependencyInjection;
using System;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Core.Tests.DependencyInjection;

public class DependencyInjectionScopingValidatorTests
{
    [Fact]
    public void ValidateSingletonDependingOnScopedThrows()
    {
        ServiceCollection services = new();
        services.AddScoped<IScopedDependency, ScopedDependency>();
        services.AddSingleton<CapturingScopedSingleton>();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => DependencyInjectionScopingValidator.Validate(services));

        Assert.Contains("scoped service IScopedDependency", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateSingletonDependingOnTransientThrows()
    {
        ServiceCollection services = new();
        services.AddTransient<ITransientDependency, TransientDependency>();
        services.AddSingleton<CapturingTransientSingleton>();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => DependencyInjectionScopingValidator.Validate(services));

        Assert.Contains("transient service ITransientDependency", exception.Message, StringComparison.Ordinal);
    }
}
