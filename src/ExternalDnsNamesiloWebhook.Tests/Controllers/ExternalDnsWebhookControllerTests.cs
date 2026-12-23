using ExternalDnsNamesiloWebhook.Controllers;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Webhook.Models;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Moq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Controllers;

public sealed class ExternalDnsWebhookControllerTests : UnitTestBase<ExternalDnsWebhookController>
{
    private readonly Mock<INamesiloDnsService> _dnsService = new();
    private readonly FakeLogger<ExternalDnsWebhookController> _logger = new();
    private readonly FakeTimeProvider _timeProvider = new();

    [Fact]
    public void NegotiateReturnsDomainFilterAsWebhookJson()
    {
        DomainFilterResponse domainFilter = new() { Filters = ["example.test"] };
        _dnsService.Setup(service => service.GetDomainFilter()).Returns(domainFilter);
        ExternalDnsWebhookController controller = CreateSut();

        JsonResult result = Assert.IsType<JsonResult>(controller.Negotiate());

        Assert.Same(domainFilter, result.Value);
        Assert.Equal(WebhookMediaTypes.Version1, result.ContentType);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Message.Contains("negotiate", System.StringComparison.Ordinal));
    }

    [Fact]
    public async Task GetRecordsLogsElapsedTimeFromTimeProvider()
    {
        _dnsService.Setup(service => service.GetRecordsAsync(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                _timeProvider.Advance(System.TimeSpan.FromMilliseconds(321));
                return Task.FromResult<IReadOnlyList<DnsEndpoint>>([]);
            });

        ExternalDnsWebhookController controller = CreateSut();

        JsonResult result = Assert.IsType<JsonResult>(await controller.GetRecordsAsync(CancellationToken.None));

        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<DnsEndpoint>>(result.Value));
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Message.Contains("list records (NameSilo", System.StringComparison.Ordinal));
        Assert.Contains("321ms", _logger.LatestRecord!.Message, System.StringComparison.Ordinal);
        _dnsService.Verify(service => service.GetRecordsAsync(CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithChangesCallsServiceAndReturnsNoContent()
    {
        DnsEndpoint endpoint = new();
        DnsChanges changes = new()
        {
            Create = [endpoint],
            UpdateNew = [endpoint],
            Delete = [endpoint],
        };
        ExternalDnsWebhookController controller = CreateSut();

        IActionResult result = await controller.ApplyChangesAsync(changes, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Message.Contains("create=1 update=1 delete=1", System.StringComparison.Ordinal));
        _dnsService.Verify(service => service.ApplyChangesAsync(changes, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithoutMutationsLogsEmptyChangeSet()
    {
        ExternalDnsWebhookController controller = CreateSut();

        IActionResult result = await controller.ApplyChangesAsync(new DnsChanges(), CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Message.Contains("empty change set", System.StringComparison.Ordinal));
        _dnsService.Verify(service => service.ApplyChangesAsync(It.IsAny<DnsChanges>(), CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task ApplyChangesAsyncWithoutChangesReturnsBadRequest()
    {
        ExternalDnsWebhookController controller = CreateSut();

        IActionResult result = await controller.ApplyChangesAsync(null, CancellationToken.None);

        Assert.IsType<BadRequestResult>(result);
        _dnsService.VerifyNoOtherCalls();
    }

    [Fact]
    public void AdjustEndpointsWithoutEndpointsReturnsBadRequest()
    {
        ExternalDnsWebhookController controller = CreateSut();

        IActionResult result = controller.AdjustEndpoints(null);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public void AdjustEndpointsReturnsAdjustedEndpointsAsWebhookJson()
    {
        IReadOnlyList<DnsEndpoint> expected = [];
        _dnsService.Setup(service => service.AdjustEndpoints(It.IsAny<IReadOnlyList<DnsEndpoint>>())).Returns(expected);
        ExternalDnsWebhookController controller = CreateSut();

        JsonResult result = Assert.IsType<JsonResult>(controller.AdjustEndpoints([]));

        Assert.Same(expected, result.Value);
        Assert.Equal(WebhookMediaTypes.Version1, result.ContentType);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Message.Contains("adjust endpoints", System.StringComparison.Ordinal));
        _dnsService.Verify(service => service.AdjustEndpoints(It.IsAny<IReadOnlyList<DnsEndpoint>>()), Times.Once);
    }

    protected override ExternalDnsWebhookController CreateSut()
    {
        return new ExternalDnsWebhookController(_dnsService.Object, _logger, _timeProvider);
    }
}
