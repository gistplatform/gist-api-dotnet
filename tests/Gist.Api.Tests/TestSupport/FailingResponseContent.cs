using System.Net;

namespace Gist.Api.Tests.TestSupport;

internal sealed class FailingResponseContent : HttpContent
{
    private readonly Func<Exception> _exceptionFactory;

    internal FailingResponseContent(Func<Exception> exceptionFactory)
    {
        _exceptionFactory = exceptionFactory;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        => SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        => Task.FromException(_exceptionFactory());

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return true;
    }
}
