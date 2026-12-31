// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What passed between XMage and a table, one line each, for finding out why a table stands still. Off unless
/// <c>TCGE_XMAGE_TRACE</c> names a file.
/// </summary>
/// <remarks>It holds a game's questions and answers and nothing of the sign-in: no session id, no name, no password.</remarks>
internal static class BridgeTrace
{
    private static readonly object Gate = new();
    private static readonly string? Path = Environment.GetEnvironmentVariable("TCGE_XMAGE_TRACE") is { Length: > 0 } path ? path : null;

    public static bool On => Path is not null;

    public static void Pushed(XmageGameEvent game)
    {
        if (!On) return;
        var prompt = game.Prompt;
        Write($"< {game.Kind} view={(game.View is null ? "-" : "yes")}" + (prompt is null ? "" :
            $" {prompt.Method} \"{XmageText.Plain(prompt.Message)}\" required={prompt.Required} cards={prompt.Cards.Count} abilities={prompt.Abilities.Count}"
            + $" options=[{string.Join(",", prompt.Options.Keys.Union(prompt.RawOptions.Keys))}]")
            + (game.Message is { Length: > 0 } said ? $" said=\"{XmageText.Plain(said)}\"" : ""));
    }

    /// <summary>A call by its name and its plain values; the session id is left out.</summary>
    public static void Called(XmageGameCall call, string? sessionId)
    {
        if (!On) return;
        Write($"> {call.Method} {string.Join(" ", call.Arguments.Select(argument => argument.Value.ToString()).Where(text => sessionId is null || text?.Contains(sessionId, StringComparison.Ordinal) != true))}");
    }

    public static void Note(string text) { if (On) Write("  " + text); }

    private static void Write(string line)
    {
        lock (Gate)
            try { File.AppendAllText(Path!, DateTime.Now.ToString("HH:mm:ss.fff ", CultureInfo.InvariantCulture) + line + Environment.NewLine); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The game goes on without its trace. */ }
    }
}
