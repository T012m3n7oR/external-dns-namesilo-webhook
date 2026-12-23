using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ExternalDnsNamesiloWebhook.Controllers;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Webhook.Models;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Moq;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Controllers;

public sealed class ExternalDnsWebhookControllerTests
{
    [Fact]
    public async Task GetRecords_LogsElapsedTimeFromTimeProvider()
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

        await controller.GetRecordsAsync(CancellationToken.None);

        Assert.Contains("321ms", logger.LatestRecord!.Message, System.StringComparison.Ordinal);
    }
}
