using System.IO.Compression;

namespace TCGEngine.XMage;

/// <summary>
/// One push the server sent over a callback socket, with the transport's answer already decided.
/// </summary>
/// <remarks>
/// WHAT THE SERVER ACTUALLY PUSHES, from <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_3_p17179.bin</c>:
/// an <c>InvocationRequest</c> on subsystem <c>CALLBACK</c> whose session id is
/// <c>1f46c16d-e90f-4eb4-8663-615e59c6e0ac+8f718e05-e7e0-40eb-9d73-8248810e8aa8</c> - the game session id
/// and the listener id, joined by a <c>+</c>, which is how a push says which registration it belongs to -
/// carrying a <c>handleCallback</c> whose one parameter is an <c>org.jboss.remoting.callback.Callback</c>
/// wrapping the <c>mage.interfaces.callback.ClientCallback</c> this record is built from.
/// </remarks>
/// <param name="Method">
/// The <c>ClientCallbackMethod</c> constant: <c>CHATMESSAGE</c>, <c>JOINED_TABLE</c>, <c>GAME_UPDATE</c>,
/// and the rest. Kept as text rather than an enum on purpose: XMage adds methods, and a push whose method
/// this layer has never heard of is still evidence a bridge can act on, where an enum parse would drop it.
/// </param>
/// <param name="MessageId">The server's counter for this callback, which a reply to a prompt quotes back.</param>
/// <param name="ObjectId">The game, table or room the push is about, when it names one.</param>
/// <param name="Payload">
/// The callback's <c>data</c>, already inflated when it arrived as a <c>ZippedObjectImpl</c>. Null when the
/// server sent no payload, which <c>SERVER_MESSAGE</c> and a few others do.
/// </param>
/// <param name="SessionId">The session id the push arrived with, in the <c>&lt;session&gt;+&lt;listener&gt;</c> form.</param>
/// <param name="OnewayInvocation">Whether the request was wrapped in an <c>OnewayInvocation</c>, which means the transport owes no answer at all.</param>
/// <param name="OnewayPayload">Whether the request payload said <c>oneway=true</c>, which means a version byte is the whole answer.</param>
public sealed record XmageCallback(
    string Method,
    long MessageId,
    Guid? ObjectId,
    JavaValue? Payload,
    string? SessionId,
    bool OnewayInvocation,
    bool OnewayPayload)
{
    /// <summary>The class name of the payload, or <c>null</c> when there is none. A switch target for a bridge that routes on it.</summary>
    public string? PayloadClass => Payload?.ClassName;
}

/// <summary>
/// Reads a callback out of the <c>InvocationRequest</c> a callback socket carries, and inflates the gzip
/// payload XMage wraps its bigger pushes in.
/// </summary>
public static class XmageCallbacks
{
    /// <summary>The class whose single <c>data</c> field is a gzip stream - XMage's <c>CompressUtil.compress</c>.</summary>
    public const string ZippedObjectClass = "mage.remote.traffic.ZippedObjectImpl";

    /// <summary>
    /// Reads one callback message.
    /// </summary>
    /// <remarks>
    /// The nesting is the reference client's reading of the same bytes
    /// (<c>scratch/xmage-bridge/xmage-rust/src/wire.rs:327-351</c>) and is verified against the capture
    /// end to end by <c>XmageBisocketReplayTests.TheCapturedPushDecodesToTheChatLineTheServerSent</c>.
    /// An unexpected class here is a protocol error rather than an ignored message: a push we cannot read
    /// is a state the bridge never learns about, which is exactly the silent failure the plan forbids.
    /// </remarks>
    /// <exception cref="XmageProtocolException">The request is not the shape a callback socket carries.</exception>
    public static XmageCallback Read(JavaValue request)
    {
        if (request is not JavaObject envelope || envelope.ClassName != "org.jboss.remoting.InvocationRequest")
        {
            throw new XmageProtocolException($"a callback socket carried {request.ClassName} instead of an InvocationRequest");
        }

        var onewayInvocation = envelope.Field("arg").ClassName == "org.jboss.remoting.invocation.OnewayInvocation";
        var invocation = onewayInvocation
            ? envelope.Field("arg").AsObject().Field("params").AsItems()[0]
            : envelope.Field("arg");
        if (invocation is not JavaObject inner)
        {
            throw new XmageProtocolException($"expected the handleCallback invocation, got {invocation.ClassName}");
        }

        var method = inner.StringField("methodName");
        if (method != "handleCallback")
        {
            throw new XmageProtocolException($"a callback socket carried the remoting command '{method}', which is not a push");
        }

        var wrapper = inner.Field("params").AsItems()[0].AsObject();
        if (wrapper.ClassName != "org.jboss.remoting.callback.Callback")
        {
            throw new XmageProtocolException($"expected an org.jboss.remoting.callback.Callback, got {wrapper.ClassName}");
        }

        var callback = wrapper.Field("arg").AsObject();
        if (callback.ClassName != "mage.interfaces.callback.ClientCallback")
        {
            throw new XmageProtocolException($"expected a mage.interfaces.callback.ClientCallback, got {callback.ClassName}");
        }

        var payload = Inflate(callback.Field("data"));
        var objectId = callback.TryField("objectId", out var id) && id is JavaObject idObject && idObject.TryGetGuid(out var parsed)
            ? parsed
            : (Guid?)null;

        return new XmageCallback(
            callback.Field("method").AsText(),
            callback.IntegerField("messageId"),
            objectId,
            payload,
            envelope.TryField("sessionId", out var session) && session is JavaString text ? text.Value : null,
            onewayInvocation,
            OnewayPayloadOf(envelope));
    }

    /// <summary>
    /// The payload of a push, with <c>ZippedObjectImpl</c> taken apart.
    ///
    /// The compressed form is a Java stream inside a Java stream: the class has one field, <c>data</c>,
    /// and that <c>byte[]</c> is a gzip stream whose content is another serialized object. The capture of
    /// the lobby chat push is the whole story - 304 compressed bytes inflating to 503 that start with
    /// <c>AC ED 00 05</c> and hold one <c>mage.view.ChatMessage</c>. Anything else, including a plain
    /// uncompressed payload, is handed through unchanged, because XMage compresses selectively and
    /// deciding which pushes arrive compressed is the server's business.
    /// </summary>
    public static JavaValue? Inflate(JavaValue payload)
    {
        if (payload.IsNull) return null;
        if (payload is not JavaObject objectValue || !objectValue.TryGetZippedPayload(out var compressed))
        {
            return payload;
        }

        if (compressed is null)
        {
            throw new XmageProtocolException($"{ZippedObjectClass} arrived without a byte array");
        }

        using var gzip = new GZipStream(new MemoryStream(compressed, writable: false), CompressionMode.Decompress);
        using var inflated = new MemoryStream();
        gzip.CopyTo(inflated);
        var bytes = inflated.ToArray();
        var reader = new JavaStreamReader(new MemoryStream(bytes, writable: false));
        return reader.ReadObject();
    }

    /// <summary>Whether the request's own payload map says <c>oneway=true</c>, the flag that reduces the answer to a version byte (<c>wire.rs:335-341</c>).</summary>
    private static bool OnewayPayloadOf(JavaObject request)
        => request.TryField("requestPayload", out var value)
            && value is JavaObject map && JavaObject.IsMap(map.Class)
            && map.TryMapValue("oneway", out var oneway)
            && oneway is JavaString text && text.Value == "true";
}
