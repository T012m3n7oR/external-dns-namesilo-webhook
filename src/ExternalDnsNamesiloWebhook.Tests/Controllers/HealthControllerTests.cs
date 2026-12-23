using ExternalDnsNamesiloWebhook.Controllers;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Controllers;

public sealed class HealthControllerTests : UnitTestBase<HealthController>
{
    [Fact]
    public void GetReturnsPlainTextHealthResponse()
    {
        HealthController controller = CreateSut();

        ContentResult result = controller.Get();

        Assert.Equal(HealthConstants.OkBody, result.Content);
        Assert.Equal(HttpMediaTypes.TextPlain, result.ContentType);
    }

    protected override HealthController CreateSut() => new();
}
