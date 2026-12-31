// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text;
using System.Text.Json;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What a bridge needs to give a player back a seat XMage still holds: the server, the guest name, the restore id, the
/// table and its game, and the host bots that played for the player there.
/// </summary>
/// <remarks>
/// <para>
/// <b>Self-contained, because the bridge that issued it may be gone.</b> The client keeps the token across a program
/// end, and the next bridge is a new process with nothing in memory (on a phone it is the same app started again). So
/// the token carries the facts and not a key into the bridge's memory.
/// </para>
/// <para>
/// <b>The restore id is the secret.</b> It is the XMage session id of the line that held the seat; XMage hands its
/// user, tables and games to the next <c>connectUser</c> that names it (<c>Session.connectUserHandling</c>). So the
/// token is a credential like the own server's: it travels only in <c>RejoinToken</c> fields, which
/// <c>Redact</c> keeps out of every text, and <see cref="ToString"/> leaves the restore id out. It is not signed:
/// a bridge has no key that outlives its process, and a forged token without the real restore id gets nothing that
/// XMage would not give anybody signing in under that name.
/// </para>
/// </remarks>
public sealed record XmageReturnTicket(
    string Endpoint, string Guest, string RestoreSessionId, Guid TableId, Guid? GameId, IReadOnlyList<string> Bots)
{
    private const string Prefix = "xmage-return.1.";

    /// <summary>The room id the client knows the table by.</summary>
    public string LobbyId => TableId.ToString("N");

    /// <summary>The token as the client stores it.</summary>
    public string Encode()
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("e", Endpoint);
            json.WriteString("g", Guest);
            json.WriteString("r", RestoreSessionId);
            json.WriteString("t", TableId.ToString("N"));
            if (GameId is { } game) json.WriteString("m", game.ToString("N"));
            json.WriteStartArray("b");
            foreach (var bot in Bots) json.WriteStringValue(bot);
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Prefix + Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>Reads a token this bridge wrote, or answers false for anything else.</summary>
    public static bool TryDecode(string? token, out XmageReturnTicket? ticket)
    {
        ticket = null;
        if (token is null || !token.StartsWith(Prefix, StringComparison.Ordinal) || token.Length > 4096) return false;
        var body = token[Prefix.Length..].Replace('-', '+').Replace('_', '/');
        body = body.PadRight(body.Length + (4 - body.Length % 4) % 4, '=');
        try
        {
            using var document = JsonDocument.Parse(Convert.FromBase64String(body));
            var root = document.RootElement;
            var endpoint = root.GetProperty("e").GetString();
            var guest = root.GetProperty("g").GetString();
            var restore = root.GetProperty("r").GetString();
            if (string.IsNullOrEmpty(endpoint) || string.IsNullOrEmpty(guest) || string.IsNullOrEmpty(restore)
                || !Guid.TryParse(root.GetProperty("t").GetString(), out var table)) return false;
            Guid? game = root.TryGetProperty("m", out var named) && Guid.TryParse(named.GetString(), out var parsed) ? parsed : null;
            var bots = root.TryGetProperty("b", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(bot => bot.GetString() ?? string.Empty).Where(bot => bot.Length > 0).ToList()
                : new List<string>();
            ticket = new XmageReturnTicket(endpoint, guest, restore, table, game, bots);
            return true;
        }
        catch (Exception error) when (error is FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Everything but the restore id.</summary>
    public override string ToString()
        => new StringBuilder("XmageReturnTicket { Endpoint = ").Append(Endpoint).Append(", Guest = ").Append(Guest)
            .Append(", RestoreSessionId = (secret), TableId = ").Append(TableId.ToString("N"))
            .Append(", GameId = ").Append(GameId?.ToString("N") ?? "none")
            .Append(", Bots = ").Append(Bots.Count).Append(" }").ToString();
}
