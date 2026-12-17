using System.Collections.Generic;

namespace ExternalDnsNamesiloWebhook.Core.Namesilo.Models;

public sealed class DeleteRecordRequest : INamesiloApiRequest
{
    public required string Domain { get; init; }

    public required string RecordId { get; init; }

    public IReadOnlyDictionary<string, string> ToQueryParameters()
    {
        return new Dictionary<string, string>(System.StringComparer.Ordinal)
        {
            ["domain"] = Domain,
            ["rrid"] = RecordId,
        };
    }
}
