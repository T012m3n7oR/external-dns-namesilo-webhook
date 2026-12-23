using AutoFixture;
using ExternalDnsNamesiloWebhook.Core.Configuration;
using ExternalDnsNamesiloWebhook.Core.Constants;
using ExternalDnsNamesiloWebhook.Core.Enums;
using ExternalDnsNamesiloWebhook.Core.Namesilo;
using ExternalDnsNamesiloWebhook.Core.Namesilo.Models;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RichardSzalay.MockHttp;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Namesilo;

public class NamesiloApiClientTests : IDisposable
{
    private readonly Fixture _fixture;
    private readonly TestMockHttpMessageHandler _mockHttp = new();
    private readonly Mock<IHttpClientFactory> _httpClientFactoryMock = new();
    private bool _dryRun;
    private string? _apiKey;

    public NamesiloApiClientTests()
    {
        _fixture = new Fixture();
    }

    public void Dispose()
    {
        _mockHttp.Dispose();
    }

    [Fact]
    public async Task ListRecordsAsyncParsesReplyWrapper()
    {
        string domain = TestData.CreateDomain(_fixture);
        NamesiloDnsRecord expected = TestData.CreateNamesiloRecord(_fixture, domain, DnsRecordType.A);
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.ListRecords}*")
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildListRecordsJson(expected));
        NamesiloApiClient sut = CreateSut();

        IReadOnlyList<NamesiloDnsRecord> records = await sut.ListRecordsAsync(
            new ListRecordsRequest { Domain = domain },
            CancellationToken.None);

        Assert.Single(records);
        Assert.Equal(expected.RecordId, records[0].RecordId);
        Assert.Equal(expected.RecordType, records[0].RecordType);
        Assert.Equal(expected.Value, records[0].Value);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task ListRecordsAsyncParsesSingleResourceRecordObject()
    {
        string domain = TestData.CreateDomain(_fixture);
        NamesiloDnsRecord expected = TestData.CreateNamesiloRecord(_fixture, domain, DnsRecordType.TXT);
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.ListRecords}*")
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildSingleObjectListRecordsJson(expected));
        NamesiloApiClient sut = CreateSut();

        IReadOnlyList<NamesiloDnsRecord> records = await sut.ListRecordsAsync(
            new ListRecordsRequest { Domain = domain },
            CancellationToken.None);

        Assert.Single(records);
        Assert.Equal(expected.RecordId, records[0].RecordId);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task AddRecordAsyncThrowsWhenApiReturnsErrorCode()
    {
        string domain = TestData.CreateDomain(_fixture);
        int errorCode = _fixture.Create<int>() + 301;
        string detail = "DNS modification error";
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.AddRecord}*")
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildSuccessReplyJson(errorCode, detail));
        NamesiloApiClient sut = CreateSut();

        NamesiloServiceException exception = await Assert.ThrowsAsync<NamesiloServiceException>(() =>
            sut.AddRecordAsync(
                new AddRecordRequest
                {
                    Domain = domain,
                    RecordType = DnsRecordType.A,
                    RecordHost = NamesiloDns.ApexRecordHost,
                    RecordValue = _fixture.Create<string>(),
                    Ttl = _fixture.Create<int>() + 1,
                },
                CancellationToken.None));

        Assert.Contains(errorCode.ToString(System.Globalization.CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
        Assert.Contains(detail, exception.Message, StringComparison.Ordinal);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task ListRecordsAsyncReturnsEmptyWhenNoRecordsInReply()
    {
        string domain = TestData.CreateDomain(_fixture);
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.ListRecords}*")
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildSuccessReplyJson(NamesiloDns.SuccessReplyCode));
        NamesiloApiClient sut = CreateSut();

        IReadOnlyList<NamesiloDnsRecord> records = await sut.ListRecordsAsync(
            new ListRecordsRequest { Domain = domain },
            CancellationToken.None);

        Assert.Empty(records);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task ListRecordsAsyncParsesCaaRecordType()
    {
        string domain = TestData.CreateDomain(_fixture);
        NamesiloDnsRecord expected = TestData.CreateNamesiloRecord(_fixture, domain, DnsRecordType.CAA);
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.ListRecords}*")
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildListRecordsJson(expected));
        NamesiloApiClient sut = CreateSut();

        IReadOnlyList<NamesiloDnsRecord> records = await sut.ListRecordsAsync(
            new ListRecordsRequest { Domain = domain },
            CancellationToken.None);

        Assert.Single(records);
        Assert.Equal(DnsRecordType.CAA, records[0].RecordType);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task ListRecordsAsyncThrowsWhenHttpRequestFails()
    {
        string domain = TestData.CreateDomain(_fixture);
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.ListRecords}*")
            .Respond(HttpStatusCode.BadGateway, HttpMediaTypes.TextPlain, "error");
        NamesiloApiClient sut = CreateSut();

        await Assert.ThrowsAsync<NamesiloServiceException>(() =>
            sut.ListRecordsAsync(new ListRecordsRequest { Domain = domain }, CancellationToken.None));

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task AddRecordAsyncCallsDnsAddRecord()
    {
        string domain = TestData.CreateDomain(_fixture);
        string target = _fixture.Create<string>();
        int ttl = _fixture.Create<int>() + 1;
        string recordId = _fixture.Create<Guid>().ToString("N");
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.AddRecord}*")
            .WithQueryString("rrtype", "A")
            .WithQueryString("rrhost", NamesiloDns.ApexRecordHost)
            .WithQueryString("rrvalue", target)
            .WithQueryString("rrttl", ttl.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Respond(
                HttpStatusCode.OK,
                HttpMediaTypes.ApplicationJson,
                TestData.BuildAddRecordSuccessJson(recordId));
        NamesiloApiClient sut = CreateSut();

        string actualRecordId = await sut.AddRecordAsync(
            new AddRecordRequest
            {
                Domain = domain,
                RecordType = DnsRecordType.A,
                RecordHost = NamesiloDns.ApexRecordHost,
                RecordValue = target,
                Ttl = ttl,
            },
            CancellationToken.None);

        Assert.Equal(recordId, actualRecordId);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task AddRecordAsyncDryRunDoesNotCallHttp()
    {
        string domain = TestData.CreateDomain(_fixture);
        _dryRun = true;
        NamesiloApiClient sut = CreateSut();

        string recordId = await sut.AddRecordAsync(
            new AddRecordRequest
            {
                Domain = domain,
                RecordType = DnsRecordType.A,
                RecordHost = NamesiloDns.ApexRecordHost,
                RecordValue = _fixture.Create<string>(),
                Ttl = _fixture.Create<int>() + 1,
            },
            CancellationToken.None);

        Assert.Equal(NamesiloDns.DryRunRecordId, recordId);
        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task UpdateRecordAsyncCallsDnsUpdateRecord()
    {
        string domain = TestData.CreateDomain(_fixture);
        string recordId = _fixture.Create<Guid>().ToString("N");
        string target = _fixture.Create<string>();
        int ttl = _fixture.Create<int>() + 1;
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.UpdateRecord}*")
            .WithQueryString("rrid", recordId)
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildSuccessReplyJson(NamesiloDns.SuccessReplyCode));
        NamesiloApiClient sut = CreateSut();

        await sut.UpdateRecordAsync(
            new UpdateRecordRequest
            {
                Domain = domain,
                RecordId = recordId,
                RecordHost = NamesiloDns.ApexRecordHost,
                RecordValue = target,
                Ttl = ttl,
            },
            CancellationToken.None);

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task UpdateRecordAsyncDryRunDoesNotCallHttp()
    {
        string domain = TestData.CreateDomain(_fixture);
        _dryRun = true;
        NamesiloApiClient sut = CreateSut();

        await sut.UpdateRecordAsync(
            new UpdateRecordRequest
            {
                Domain = domain,
                RecordId = _fixture.Create<Guid>().ToString("N"),
                RecordHost = NamesiloDns.ApexRecordHost,
                RecordValue = _fixture.Create<string>(),
                Ttl = _fixture.Create<int>() + 1,
            },
            CancellationToken.None);

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task DeleteRecordAsyncCallsDnsDeleteRecord()
    {
        string domain = TestData.CreateDomain(_fixture);
        string recordId = _fixture.Create<Guid>().ToString("N");
        _mockHttp.Expect(HttpMethod.Get, $"*{NamesiloApiOperations.DeleteRecord}*")
            .WithQueryString("rrid", recordId)
            .Respond(HttpStatusCode.OK, HttpMediaTypes.ApplicationJson, TestData.BuildSuccessReplyJson(NamesiloDns.SuccessReplyCode));
        NamesiloApiClient sut = CreateSut();

        await sut.DeleteRecordAsync(
            new DeleteRecordRequest { Domain = domain, RecordId = recordId },
            CancellationToken.None);

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task DeleteRecordAsyncDryRunDoesNotCallHttp()
    {
        string domain = TestData.CreateDomain(_fixture);
        _dryRun = true;
        NamesiloApiClient sut = CreateSut();

        await sut.DeleteRecordAsync(
            new DeleteRecordRequest { Domain = domain, RecordId = _fixture.Create<Guid>().ToString("N") },
            CancellationToken.None);

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    [Fact]
    public async Task ListRecordsAsyncThrowsWhenApiKeyMissing()
    {
        string domain = TestData.CreateDomain(_fixture);
        _apiKey = string.Empty;
        NamesiloApiClient sut = CreateSut();

        await Assert.ThrowsAsync<NamesiloServiceException>(() =>
            sut.ListRecordsAsync(new ListRecordsRequest { Domain = domain }, CancellationToken.None));

        _mockHttp.VerifyNoOutstandingExpectation();
    }

    private NamesiloApiClient CreateSut()
    {
        NamesiloOptionsBuilder builder = NamesiloOptionsBuilder.New();
        if (_dryRun)
        {
            builder.WithDryRun();
        }

        if (_apiKey == string.Empty)
        {
            builder.WithoutApiKey();
        }
        else if (_apiKey != null)
        {
            builder.WithApiKey(_apiKey);
        }

        IOptions<NamesiloOptions> options = Options.Create(builder.Build());

        _httpClientFactoryMock
            .Setup(factory => factory.CreateClient(HttpClientNames.NameSilo))
            .Returns(() =>
            {
                HttpClient client = _mockHttp.ToHttpClient();
                client.BaseAddress = new Uri(NamesiloApiDefaults.BaseUrl);
                return client;
            });

        return new NamesiloApiClient(_httpClientFactoryMock.Object, options, NullLogger<NamesiloApiClient>.Instance);
    }

    private sealed class TestMockHttpMessageHandler : MockHttpMessageHandler
    {
    }
}
