using ExternalDnsNamesiloWebhook.Core.Namesilo;
using ExternalDnsNamesiloWebhook.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Testing;
using System.Collections.Generic;
using Xunit;

namespace ExternalDnsNamesiloWebhook.Tests.Filters;

public sealed class NamesiloServiceExceptionFilterTests
{
    [Fact]
    public void OnException_LogsServiceErrorThroughTypedLogger()
    {
        FakeLogger<NamesiloServiceExceptionFilter> logger = new();
        NamesiloServiceException exception = new("API request failed.");
        ExceptionContext context = new(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>())
        {
            Exception = exception,
        };
        NamesiloServiceExceptionFilter filter = new(logger);

        filter.OnException(context);

        Assert.Equal(500, ((StatusCodeResult)context.Result!).StatusCode);
        Assert.True(context.ExceptionHandled);
        Assert.Contains(logger.Collector.GetSnapshot(), record => record.Exception == exception);
    }
}
