using ExternalDnsNamesiloWebhook.Controllers;
using ExternalDnsNamesiloWebhook.Core.Constants;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Controllers;

public sealed class HealthControllerTests
{
    [Fact]
    public void GetReturnsPlainTextHealthResponse()
    {
        HealthController controller = CreateSut();

        ContentResult result = controller.Get();

        Assert.Equal(HealthConstants.OkBody, result.Content);
        Assert.Equal(HttpMediaTypes.TextPlain, result.ContentType);
    }

    private HealthController CreateSut() => new();
}
