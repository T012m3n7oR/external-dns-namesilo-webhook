using System;
using ExternalDnsNamesiloWebhook.Core.Namesilo;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace ExternalDnsNamesiloWebhook.Filters;

/// <summary>Converts NameSilo service exceptions to HTTP responses.</summary>
public sealed partial class NamesiloServiceExceptionFilter : IExceptionFilter
{
    private readonly ILogger<NamesiloServiceExceptionFilter> _logger;

    public NamesiloServiceExceptionFilter(ILogger<NamesiloServiceExceptionFilter> logger)
    {
        _logger = logger;
    }

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is not NamesiloServiceException exception)
        {
            return;
        }

        LogServiceException(context.Exception, exception.Message);
        context.Result = new StatusCodeResult(StatusCodes.Status500InternalServerError);
        context.ExceptionHandled = true;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "NameSilo service error: {Message}")]
    private partial void LogServiceException(Exception exception, string message);
}
