using System.Collections.Generic;
using System.Globalization;
using ExternalDnsNamesiloWebhook.Core.Enums;

namespace ExternalDnsNamesiloWebhook.Core.Namesilo.Models;

public sealed class AddRecordRequest : INamesiloApiRequest
{
    public required string Domain { get; init; }

    public required DnsRecordType RecordType { get; init; }

    public required string RecordHost { get; init; }

    public required string RecordValue { get; init; }

    public required int Ttl { get; init; }

    public IReadOnlyDictionary<string, string> ToQueryParameters()
    {
        return new Dictionary<string, string>(System.StringComparer.Ordinal)
        {
            ["domain"] = Domain,
            ["rrtype"] = RecordType == DnsRecordType.ReverseDns
                ? "PTR"
                : RecordType.ToString().ToUpperInvariant(),
            ["rrhost"] = RecordHost,
            ["rrvalue"] = RecordValue,
            ["rrttl"] = Ttl.ToString(CultureInfo.InvariantCulture),
        };
    }
}
