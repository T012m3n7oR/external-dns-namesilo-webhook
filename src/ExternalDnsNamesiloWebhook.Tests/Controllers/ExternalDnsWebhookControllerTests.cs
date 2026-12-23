using ExternalDnsNamesiloWebhook.Controllers;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Webhook.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Moq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Controllers;

public sealed class ExternalDnsWebhookControllerTests
{
    [Fact]
    public void NegotiateReturnsDomainFilterAsWebhookJson()
    {
        DomainFilterResponse domainFilter = new() { Filters = ["example.test"] };
        FakeLogger<ExternalDnsWebhookController> logger = new();
        Mock<INamesiloDnsService> dnsService = new();
        dnsService.Setup(service => service.GetDomainFilter()).Returns(domainFilter);
        ExternalDnsWebhookController controller = new(dnsService.Object, logger, new FakeTimeProvider());

        JsonResult result = Assert.IsType<JsonResult>(controller.Negotiate());

        Assert.Same(domainFilter, result.Value);
        Assert.Equal(WebhookMediaTypes.Version1, result.ContentType);
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Message.Contains("negotiate", System.StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetRecordsLogsElapsedTimeFromTimeProvider()
    {
        FakeTimeProvider timeProvider = new();
        FakeLogger<ExternalDnsWebhookController> logger = new();
        Mock<INamesiloDnsService> dnsService = new();
        dnsService.Setup(service => service.GetRecordsAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                timeProvider.Advance(System.TimeSpan.FromMilliseconds(321));
                return Task.FromResult<IReadOnlyList<DnsEndpoint>>([]);
            });

        ExternalDnsWebhookController controller = new(dnsService.Object, logger, timeProvider);

        JsonResult result = Assert.IsType<JsonResult>(await controller.GetRecordsAsync(CancellationToken.None));

        Assert.Empty(Assert.IsType<IReadOnlyList<DnsEndpoint>>(result.Value));
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Message.Contains("list records (NameSilo", System.StringComparison.Ordinal));
        Assert.Contains("321ms", logger.LatestRecord!.Message, System.StringComparison.Ordinal);
        dnsService.Verify(service => service.GetRecordsAsync(CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithChangesCallsServiceAndReturnsNoContent()
    {
        FakeLogger<ExternalDnsWebhookController> logger = new();
        Mock<INamesiloDnsService> dnsService = new();
        DnsEndpoint endpoint = new();
        DnsChanges changes = new()
        {
            Create = [endpoint],
            UpdateNew = [endpoint],
            Delete = [endpoint],
        };
        ExternalDnsWebhookController controller = new(dnsService.Object, logger, new FakeTimeProvider());

        IActionResult result = await controller.ApplyChangesAsync(changes, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Message.Contains("create=1 update=1 delete=1", System.StringComparison.Ordinal));
        dnsService.Verify(service => service.ApplyChangesAsync(changes, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithoutMutationsLogsEmptyChangeSet()
    {
        FakeLogger<ExternalDnsWebhookController> logger = new();
        Mock<INamesiloDnsService> dnsService = new();
        ExternalDnsWebhookController controller = new(dnsService.Object, logger, new FakeTimeProvider());

        IActionResult result = await controller.ApplyChangesAsync(new DnsChanges(), CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Message.Contains("empty change set", System.StringComparison.Ordinal));
        dnsService.Verify(service => service.ApplyChangesAsync(It.IsAny<DnsChanges>(), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithoutChangesReturnsBadRequest()
    {
        Mock<INamesiloDnsService> dnsService = new();
        ExternalDnsWebhookController controller = CreateController(dnsService.Object);

        IActionResult result = await controller.ApplyChangesAsync(null, CancellationToken.None);

        Assert.IsType<BadRequestResult>(result);
        dnsService.VerifyNoOtherCalls();
    }

    [Fact]
    public void AdjustEndpointsWithoutEndpointsReturnsBadRequest()
    {
        ExternalDnsWebhookController controller = CreateController(Mock.Of<INamesiloDnsService>());

        IActionResult result = controller.AdjustEndpoints(null);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public void AdjustEndpointsReturnsAdjustedEndpointsAsWebhookJson()
    {
        IReadOnlyList<DnsEndpoint> expected = [];
        FakeLogger<ExternalDnsWebhookController> logger = new();
        Mock<INamesiloDnsService> dnsService = new();
        dnsService.Setup(service => service.AdjustEndpoints(It.IsAny<IReadOnlyList<DnsEndpoint>>())).Returns(expected);
        ExternalDnsWebhookController controller = new(dnsService.Object, logger, new FakeTimeProvider());

        JsonResult result = Assert.IsType<JsonResult>(controller.AdjustEndpoints([]));

        Assert.Same(expected, result.Value);
        Assert.Equal(WebhookMediaTypes.Version1, result.ContentType);
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Message.Contains("adjust endpoints", System.StringComparison.Ordinal));
        dnsService.Verify(service => service.AdjustEndpoints(It.IsAny<IReadOnlyList<DnsEndpoint>>()), Times.Once);
    }

    private static ExternalDnsWebhookController CreateController(INamesiloDnsService dnsService)
    {
        return new ExternalDnsWebhookController(dnsService, new FakeLogger<ExternalDnsWebhookController>(), new FakeTimeProvider());
    }
}
