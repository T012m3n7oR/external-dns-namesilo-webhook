using System.Collections.Generic;
using System.Globalization;

namespace ExternalDnsNamesiloWebhook.Core.Namesilo.Models;

public sealed class UpdateRecordRequest : INamesiloApiRequest
{
    public required string Domain { get; init; }

    public required string RecordId { get; init; }

    public required string RecordHost { get; init; }

    public required string RecordValue { get; init; }

    public required int Ttl { get; init; }

    public IReadOnlyDictionary<string, string> ToQueryParameters()
    {
        return new Dictionary<string, string>(System.StringComparer.Ordinal)
        {
            ["domain"] = Domain,
            ["rrid"] = RecordId,
            ["rrhost"] = RecordHost,
            ["rrvalue"] = RecordValue,
            ["rrttl"] = Ttl.ToString(CultureInfo.InvariantCulture),
        };
    }
}
