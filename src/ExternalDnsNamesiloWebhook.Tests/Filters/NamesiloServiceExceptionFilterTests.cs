using ExternalDnsNamesiloWebhook.Core.Namesilo;
using ExternalDnsNamesiloWebhook.Filters;
using ExternalDnsNamesiloWebhook.Tests.Fixtures;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Testing;
using System.Collections.Generic;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Filters;

public sealed class NamesiloServiceExceptionFilterTests : UnitTestBase<NamesiloServiceExceptionFilter>
{
    private readonly FakeLogger<NamesiloServiceExceptionFilter> _logger = new();

    [Fact]
    public void OnExceptionLogsServiceErrorThroughTypedLogger()
    {
        NamesiloServiceException exception = new("API request failed.");
        ExceptionContext context = new(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>())
        {
            Exception = exception,
        };
        NamesiloServiceExceptionFilter filter = CreateSut();

        filter.OnException(context);

        Assert.Equal(500, ((StatusCodeResult)context.Result!).StatusCode);
        Assert.True(context.ExceptionHandled);
        Assert.Contains(_logger.Collector.GetSnapshot(), record => record.Exception == exception);
    }

    protected override NamesiloServiceExceptionFilter CreateSut() => new(_logger);
}
