using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Webhook.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace ExternalDnsNamesiloWebhook.Controllers;

[ApiController]
[Produces(WebhookMediaTypes.Version1)]
/// <summary>Handles the ExternalDNS webhook API.</summary>
public sealed partial class ExternalDnsWebhookController : WebhookControllerBase
{
    private readonly INamesiloDnsService _dnsService;
    private readonly ILogger<ExternalDnsWebhookController> _logger;
    private readonly TimeProvider _timeProvider;

    public ExternalDnsWebhookController(
        INamesiloDnsService dnsService,
        ILogger<ExternalDnsWebhookController> logger,
        TimeProvider timeProvider)
    {
        _dnsService = dnsService;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    [HttpGet(WebhookPaths.Negotiate)]
    [ProducesResponseType(typeof(DomainFilterResponse), StatusCodes.Status200OK)]
    public IActionResult Negotiate()
    {
        LogNegotiated();
        return WebhookOk(_dnsService.GetDomainFilter());
    }

    [HttpGet(WebhookPaths.Records)]
    [ProducesResponseType(typeof(IReadOnlyList<DnsEndpoint>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRecordsAsync(CancellationToken cancellationToken)
    {
        long startTimestamp = _timeProvider.GetTimestamp();
        LogListingRecords();
        IReadOnlyList<DnsEndpoint> records = await _dnsService.GetRecordsAsync(cancellationToken).ConfigureAwait(false);
        double elapsedMilliseconds = _timeProvider.GetElapsedTime(startTimestamp).TotalMilliseconds;
        LogListedRecords(elapsedMilliseconds);
        return WebhookOk(records);
    }

    [HttpPost(WebhookPaths.Records)]
    [Consumes(HttpMediaTypes.ApplicationJson, WebhookMediaTypes.Version1)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ApplyChangesAsync(
        [FromBody] DnsChanges? changes,
        CancellationToken cancellationToken)
    {
        if (changes is null)
        {
            return BadRequest();
        }

        int changeCount = changes.Create.Count + changes.UpdateNew.Count + changes.Delete.Count;
        if (changeCount > 0)
        {
            LogApplyingChanges(changes.Create.Count, changes.UpdateNew.Count, changes.Delete.Count);
        }
        else
        {
            LogEmptyChanges();
        }

        await _dnsService.ApplyChangesAsync(changes, cancellationToken).ConfigureAwait(false);
        return NoContent();
    }

    [HttpPost(WebhookPaths.AdjustEndpoints)]
    [Consumes(HttpMediaTypes.ApplicationJson, WebhookMediaTypes.Version1)]
    [ProducesResponseType(typeof(IReadOnlyList<DnsEndpoint>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult AdjustEndpoints([FromBody] IReadOnlyList<DnsEndpoint>? endpoints)
    {
        if (endpoints is null)
        {
            return BadRequest();
        }

        LogAdjustingEndpoints(endpoints.Count);
        return WebhookOk(_dnsService.AdjustEndpoints(endpoints));
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "ExternalDNS negotiate (domain filter)")]
    private partial void LogNegotiated();

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "ExternalDNS list records (NameSilo zone state)")]
    private partial void LogListingRecords();

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "ExternalDNS list records completed in {ElapsedMs}ms")]
    private partial void LogListedRecords(double elapsedMs);

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "ExternalDNS apply DNS changes (create={Create} update={Update} delete={Delete})")]
    private partial void LogApplyingChanges(int create, int update, int delete);

    [LoggerMessage(EventId = 5, Level = LogLevel.Debug, Message = "ExternalDNS apply DNS changes (empty change set)")]
    private partial void LogEmptyChanges();

    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "ExternalDNS adjust endpoints ({EndpointCount} from controller)")]
    private partial void LogAdjustingEndpoints(int endpointCount);
}
