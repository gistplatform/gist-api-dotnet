namespace Gist.Api;

internal sealed class MultipartPayload
{
    internal MultipartPayload(string boundary, string contentType, byte[] body)
    {
        Boundary = boundary;
        ContentType = contentType;
        Body = body;
    }

    internal string Boundary { get; }

    internal string ContentType { get; }

    internal byte[] Body { get; }
}
