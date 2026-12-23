using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Contracts.NameSilo;
using ExternalDnsNamesiloWebhook.Core.Enums;
using ExternalDnsNamesiloWebhook.Core.Logging;
using ExternalDnsNamesiloWebhook.Core.Namesilo.Models;
using ExternalDnsNamesiloWebhook.Core.Webhook.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExternalDnsNamesiloWebhook.Core.Namesilo;

/// <summary>Maps ExternalDNS endpoints to NameSilo DNS records.</summary>
public sealed partial class NamesiloDnsService : INamesiloDnsService
{
    private const string DnsEndpointOwnershipTxtMarker = "external-dns";

    private readonly INamesiloApiClient _apiClient;
    private readonly IOptions<NamesiloOptions> _options;
    private readonly ILogger<NamesiloDnsService> _logger;

    public NamesiloDnsService(
        INamesiloApiClient apiClient,
        IOptions<NamesiloOptions> options,
        ILogger<NamesiloDnsService> logger)
    {
        _apiClient = apiClient;
        _options = options;
        _logger = logger;
    }

    public DomainFilterResponse GetDomainFilter()
    {
        return new DomainFilterResponse
        {
            Filters = _options.Value.DomainFilter.ToArray(),
        };
    }

    public async Task<IReadOnlyList<DnsEndpoint>> GetRecordsAsync(CancellationToken cancellationToken)
    {
        List<DnsEndpoint> endpoints = [];

        foreach (string domain in _options.Value.DomainFilter)
        {
            IReadOnlyList<NamesiloDnsRecord> records = await _apiClient.ListRecordsAsync(
                new ListRecordsRequest { Domain = domain },
                cancellationToken).ConfigureAwait(false);

            foreach (NamesiloDnsRecord record in records)
            {
                if (!record.RecordType.IsSupported())
                {
                    LogUnsupportedRecord(record.RecordType, domain);
                    continue;
                }

                DnsEndpoint endpoint = ToEndpoint(domain, record);
                if (DnsNameMapper.DomainFilterMatches(endpoint.DnsName, _options.Value.DomainFilter))
                {
                    endpoints.Add(endpoint);
                }
            }
        }

        string[] domainFilters = _options.Value.DomainFilter;
        LogSyncSummary("NameSilo zone state returned to ExternalDNS", endpoints, domainFilters);
        LogEndpointSet(LogLevel.Debug, "NameSilo zone state (full)", endpoints);

        return endpoints;
    }

    public async Task ApplyChangesAsync(DnsChanges changes, CancellationToken cancellationToken)
    {
        int createCount = changes.Create.Count;
        int updateCount = changes.UpdateNew.Count;
        int deleteCount = changes.Delete.Count;

        if (createCount == 0 && updateCount == 0 && deleteCount == 0)
        {
            LogEmptyChangeSet();
            return;
        }

        LogApplyingChanges(createCount, updateCount, deleteCount);

        LogChanges(changes);

        foreach (DnsEndpoint endpoint in changes.Create)
        {
            await CreateRecordAsync(endpoint, cancellationToken).ConfigureAwait(false);
        }

        for (int index = 0; index < changes.UpdateNew.Count; index++)
        {
            DnsEndpoint updateNew = changes.UpdateNew[index];
            DnsEndpoint updateOld = index < changes.UpdateOld.Count
                ? changes.UpdateOld[index]
                : updateNew;

            await UpdateRecordAsync(updateOld, updateNew, cancellationToken).ConfigureAwait(false);
        }

        foreach (DnsEndpoint endpoint in changes.Delete)
        {
            await DeleteRecordAsync(endpoint, cancellationToken).ConfigureAwait(false);
        }

        LogAppliedChanges();
    }

    public IReadOnlyList<DnsEndpoint> AdjustEndpoints(IReadOnlyList<DnsEndpoint> endpoints)
    {
        string[] domainFilters = _options.Value.DomainFilter;
        LogSyncSummary("ExternalDNS desired endpoints (from cluster)", endpoints, domainFilters);
        LogEndpointSet(LogLevel.Debug, "ExternalDNS desired endpoints (from cluster, full)", endpoints);

        NamesiloOptions options = _options.Value;
        List<DnsEndpoint> adjusted = [];

        foreach (DnsEndpoint endpoint in endpoints)
        {
            DnsEndpoint copy = new()
            {
                DnsName = endpoint.DnsName,
                RecordType = endpoint.RecordType,
                SetIdentifier = endpoint.SetIdentifier,
                Labels = endpoint.Labels,
                ProviderSpecific = endpoint.ProviderSpecific,
                Targets = endpoint.Targets.ToList(),
                RecordTtl = NamesiloRecordTtl.Normalize(
                    endpoint.RecordTtl > 0 ? (int)endpoint.RecordTtl : options.DefaultTtl),
            };

            adjusted.Add(copy);
        }

        LogEndpointSet(LogLevel.Debug, "ExternalDNS desired endpoints (after TTL adjust)", adjusted);

        return adjusted;
    }

    private static bool IsNotableForSync(DnsEndpoint endpoint, IEnumerable<string> domainFilters)
    {
        if (endpoint.RecordType is DnsRecordType.A or DnsRecordType.AAAA)
        {
            return DnsNameMapper.DomainFilterMatches(endpoint.DnsName, domainFilters);
        }

        return endpoint.RecordType == DnsRecordType.TXT &&
            endpoint.DnsName.Contains(DnsEndpointOwnershipTxtMarker, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatTtl(long recordTtl)
    {
        return recordTtl > 0
            ? recordTtl.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "default";
    }

    private static DnsEndpoint ToEndpoint(string domain, NamesiloDnsRecord record)
    {
        if (!record.RecordType.IsSupported())
        {
            throw new NamesiloServiceException($"Unsupported NameSilo record type '{record.RecordType}'.");
        }

        return new DnsEndpoint
        {
            DnsName = DnsNameMapper.ToDnsName(domain, record.Host),
            RecordType = record.RecordType,
            RecordTtl = record.Ttl,
            Targets = [record.Value],
        };
    }

    private static string FormatTarget(DnsEndpoint endpoint)
    {
        if (endpoint.Targets.Count == 0)
        {
            return "(no targets)";
        }

        return DnsLogRedaction.FormatRecordTarget(
            endpoint.RecordType,
            DnsNameMapper.PrimaryTarget(endpoint.Targets));
    }

    private void LogChanges(DnsChanges changes)
    {
        LogEndpointSet(LogLevel.Debug, "ApplyChanges create", changes.Create);
        LogEndpointSet(LogLevel.Debug, "ApplyChanges delete", changes.Delete);

        for (int index = 0; index < changes.UpdateNew.Count; index++)
        {
            DnsEndpoint updateNew = changes.UpdateNew[index];
            DnsEndpoint updateOld = index < changes.UpdateOld.Count
                ? changes.UpdateOld[index]
                : updateNew;

            if (_logger.IsEnabled(LogLevel.Information))
            {
                string oldTarget = FormatTarget(updateOld);
                string newTarget = FormatTarget(updateNew);
                LogUpdatingRecord(
                    updateNew.RecordType,
                    updateNew.DnsName,
                    oldTarget,
                    newTarget);
            }
        }
    }

    private async Task CreateRecordAsync(DnsEndpoint endpoint, CancellationToken cancellationToken)
    {
        string domain = RequireDomain(endpoint.DnsName);
        string host = DnsNameMapper.ToRecordHost(domain, endpoint.DnsName);
        int ttl = ResolveTtl(endpoint.RecordTtl);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            string target = DnsLogRedaction.FormatRecordTarget(
                endpoint.RecordType,
                DnsNameMapper.PrimaryTarget(endpoint.Targets));
            LogCreatingRecord(
                endpoint.RecordType,
                endpoint.DnsName,
                target);
        }

        await _apiClient.AddRecordAsync(
            new AddRecordRequest
            {
                Domain = domain,
                RecordType = endpoint.RecordType,
                RecordHost = host,
                RecordValue = DnsNameMapper.PrimaryTarget(endpoint.Targets),
                Ttl = ttl,
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task UpdateRecordAsync(
        DnsEndpoint updateOld,
        DnsEndpoint updateNew,
        CancellationToken cancellationToken)
    {
        string domain = RequireDomain(updateNew.DnsName);
        NamesiloDnsRecord existing = await FindRecordAsync(domain, updateOld, cancellationToken)
            .ConfigureAwait(false);

        string host = DnsNameMapper.ToRecordHost(domain, updateNew.DnsName);
        int ttl = ResolveTtl(updateNew.RecordTtl);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            string target = DnsLogRedaction.FormatRecordTarget(
                updateNew.RecordType,
                DnsNameMapper.PrimaryTarget(updateNew.Targets));
            LogUpdatingEndpoint(
                updateNew.RecordType,
                updateNew.DnsName,
                target);
        }

        await _apiClient.UpdateRecordAsync(
            new UpdateRecordRequest
            {
                Domain = domain,
                RecordId = existing.RecordId,
                RecordHost = host,
                RecordValue = DnsNameMapper.PrimaryTarget(updateNew.Targets),
                Ttl = ttl,
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task DeleteRecordAsync(DnsEndpoint endpoint, CancellationToken cancellationToken)
    {
        string domain = RequireDomain(endpoint.DnsName);
        NamesiloDnsRecord existing = await FindRecordAsync(domain, endpoint, cancellationToken)
            .ConfigureAwait(false);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            LogDeletingRecord(endpoint.RecordType, endpoint.DnsName);
        }

        await _apiClient.DeleteRecordAsync(
            new DeleteRecordRequest { Domain = domain, RecordId = existing.RecordId },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<NamesiloDnsRecord> FindRecordAsync(
        string domain,
        DnsEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<NamesiloDnsRecord> records = await _apiClient.ListRecordsAsync(
            new ListRecordsRequest { Domain = domain },
            cancellationToken).ConfigureAwait(false);

        string expectedHost = DnsNameMapper.ToRecordHost(domain, endpoint.DnsName);
        string expectedValue = DnsNameMapper.PrimaryTarget(endpoint.Targets);

        foreach (NamesiloDnsRecord record in records)
        {
            if (record.RecordType != endpoint.RecordType)
            {
                continue;
            }

            string recordHost = DnsNameMapper.NormalizeRecordHost(domain, record.Host);
            if (!string.Equals(recordHost, expectedHost, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.Equals(record.Value, expectedValue, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return record;
        }

        throw new NamesiloServiceException(
            $"Could not find NameSilo record for {endpoint.RecordType} {endpoint.DnsName} -> {expectedValue}.");
    }

    private string RequireDomain(string dnsName)
    {
        string? domain = DnsNameMapper.FindDomainForDnsName(dnsName, _options.Value.DomainFilter);
        if (domain == null)
        {
            throw new NamesiloServiceException($"DNS name '{dnsName}' is outside configured domain filters.");
        }

        return domain;
    }

    private int ResolveTtl(long recordTtl)
    {
        int ttl = recordTtl > 0 ? (int)recordTtl : _options.Value.DefaultTtl;
        return NamesiloRecordTtl.Normalize(ttl);
    }

    private void LogSyncSummary(
        string label,
        IReadOnlyList<DnsEndpoint> endpoints,
        IEnumerable<string> domainFilters)
    {
        if (!_logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        LogEndpointSummaryInformation(label, endpoints.Count);
        List<DnsEndpoint> notable = endpoints
            .Where(endpoint => IsNotableForSync(endpoint, domainFilters))
            .OrderBy(static endpoint => endpoint.DnsName, StringComparer.Ordinal)
            .ThenBy(static endpoint => endpoint.RecordType)
            .ToList();

        foreach (DnsEndpoint endpoint in notable)
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                string target = FormatTarget(endpoint);
                string ttl = FormatTtl(endpoint.RecordTtl);
                LogNotableEndpoint(
                    label,
                    endpoint.RecordType,
                    endpoint.DnsName,
                    target,
                    ttl);
            }
        }

        int omitted = endpoints.Count - notable.Count;
        if (omitted > 0 && _logger.IsEnabled(LogLevel.Debug))
        {
            LogOmittedEndpoints(label, omitted);
        }
    }

    private void LogEndpointSet(LogLevel level, string label, IReadOnlyList<DnsEndpoint> endpoints)
    {
        if (!_logger.IsEnabled(level))
        {
            return;
        }

        if (level == LogLevel.Debug)
        {
            LogEndpointSummaryDebug(label, endpoints.Count);
        }

        foreach (DnsEndpoint endpoint in endpoints
                     .OrderBy(static item => item.DnsName, StringComparer.Ordinal)
                     .ThenBy(static item => item.RecordType))
        {
            if (level == LogLevel.Debug && _logger.IsEnabled(LogLevel.Debug))
            {
                string target = FormatTarget(endpoint);
                string ttl = FormatTtl(endpoint.RecordTtl);
                LogEndpointDebug(label, endpoint.RecordType, endpoint.DnsName, target, ttl);
            }
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Debug, Message = "Skipping unsupported NameSilo record type {RecordType} in {Domain}")]
    private partial void LogUnsupportedRecord(DnsRecordType recordType, string domain);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "ApplyChanges: empty change set (no NameSilo API mutations)")]
    private partial void LogEmptyChangeSet();

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Applying changes create={Create} update={Update} delete={Delete}")]
    private partial void LogApplyingChanges(int create, int update, int delete);

    [LoggerMessage(EventId = 4, Level = LogLevel.Debug, Message = "Applied DNS change batch successfully")]
    private partial void LogAppliedChanges();

    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "ApplyChanges update: {RecordType} {DnsName} {OldTarget} -> {NewTarget}")]
    private partial void LogUpdatingRecord(DnsRecordType recordType, string dnsName, string oldTarget, string newTarget);

    [LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "Creating {Type} {DnsName} -> {Target}")]
    private partial void LogCreatingRecord(DnsRecordType type, string dnsName, string target);

    [LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "Updating {Type} {DnsName} -> {Target}")]
    private partial void LogUpdatingEndpoint(DnsRecordType type, string dnsName, string target);

    [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Deleting {Type} {DnsName}")]
    private partial void LogDeletingRecord(DnsRecordType type, string dnsName);

    [LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "{Label}: {EndpointCount} DNS endpoint(s)")]
    private partial void LogEndpointSummaryInformation(string label, int endpointCount);

    [LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "{Label} notable: {RecordType} {DnsName} -> {Target} ttl={RecordTtl}")]
    private partial void LogNotableEndpoint(string label, DnsRecordType recordType, string dnsName, string target, string recordTtl);

    [LoggerMessage(EventId = 11, Level = LogLevel.Debug, Message = "{Label}: {OmittedCount} other endpoint(s) omitted from Information summary")]
    private partial void LogOmittedEndpoints(string label, int omittedCount);

    [LoggerMessage(EventId = 12, Level = LogLevel.Debug, Message = "{Label}: {EndpointCount} DNS endpoint(s)")]
    private partial void LogEndpointSummaryDebug(string label, int endpointCount);

    [LoggerMessage(EventId = 13, Level = LogLevel.Debug, Message = "{Label} record: {RecordType} {DnsName} -> {Target} ttl={RecordTtl}")]
    private partial void LogEndpointDebug(string label, DnsRecordType recordType, string dnsName, string target, string recordTtl);
}
