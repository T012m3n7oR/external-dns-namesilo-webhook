using RichardSzalay.MockHttp;
using System;

namespace ExternalDnsNamesiloWebhook.Tests.Fixtures;

public abstract class HttpUnitTestBase<TSut> : UnitTestBase<TSut>, IDisposable
{
    private readonly MockHttpMessageHandler _mockHttp = new();

    protected MockHttpMessageHandler MockHttp => _mockHttp;

    public void Dispose()
    {
        _mockHttp.Dispose();
        GC.SuppressFinalize(this);
    }
}
