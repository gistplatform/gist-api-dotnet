using System.Net;

namespace Gist.Api.Tests.TestSupport;

internal sealed class ThrowingDisposeContent : HttpContent
{
    private readonly byte[] _bytes;

    internal ThrowingDisposeContent(byte[] bytes)
    {
        _bytes = bytes;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        => stream.WriteAsync(_bytes).AsTask();

    protected override bool TryComputeLength(out long length)
    {
        length = _bytes.Length;
        return true;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        throw new IOException("closed stream");
    }
}
