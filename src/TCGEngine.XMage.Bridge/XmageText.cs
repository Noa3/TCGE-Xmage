// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// XMage's text, as words a player can read.
/// </summary>
/// <remarks>
/// <para>
/// <b>XMage sends its sentences marked up, not plain.</b> A prompt, a status line and a card's rules
/// all arrive with HTML-ish markup: <c>&lt;br&gt;</c> for a line break, <c>&lt;b&gt;</c> and friends
/// for emphasis, entities for the special characters (<c>scratch/xmage-bridge/mage-src</c> builds them
/// into the messages the server sends; the reference client has the same problem and solves it the same
/// way, <c>scratch/xmage-bridge/xmage-rust/src/game.rs:2120-2133</c> - <c>plain_text</c>: newline for
/// <c>&lt;br&gt;</c>, drop everything between a <c>&lt;</c> and a <c>&gt;</c>, decode entities).
/// </para>
/// <para>
/// <b>Why the bridge does this and the client does not.</b> The client renders a card's rules text and
/// a prompt's question verbatim (the client's <c>CardFace</c>),
/// so the markup has to be gone before the text enters a view - the protocol carries words, and a tag
/// reaching the screen is a rendering bug the client cannot fix without learning XMage's markup. That
/// keeps the client presentation-only, which is the plan's rule
/// (<c>execplan/xmage-bridge.md</c>: "the client itself stays a presentation and input layer").
/// </para>
/// <para>
/// <b>Words out, words in: nothing is added.</b> This only removes decoration. It never substitutes a
/// name, never re-words a question and never fills an empty string with a friendly default, because a
/// bridge that improves on the server's sentences has started writing the game itself.
/// </para>
/// </remarks>
public static class XmageText
{
    /// <summary>
    /// What XMage writes into a chat when somebody comes or goes (<c>ChatSession</c>, <c>ChatManagerImpl</c>,
    /// <c>DisconnectReason</c>, <c>GameController</c>), and the sentence a player reads instead.
    /// </summary>
    private static readonly (string Ending, Func<string, string> Sentence)[] ComingsAndGoings =
    [
        ("has joined", name => $"{name} joined the chat."),
        ("has reconnected", name => $"{name} reconnected."),
        ("has lost connection", name => $"{name} lost the connection."),
        ("has left the table", name => $"{name} left the table."),
        ("has left XMage", name => $"{name} left XMage."),
        ("has left XMage for app restart/reconnect", name => $"{name} left XMage."),
        ("session expired", name => $"{name} left XMage."),
        ("has started watching", name => $"{name} is watching the game."),
        ("has stopped watching", name => $"{name} stopped watching the game."),
    ];

    /// <summary>Whom a status line of XMage's chat is about and the sentence for it, when it says that somebody came or went; else null.</summary>
    public static (string Name, string Sentence)? ComingOrGoing(string sender, string text)
    {
        text = text.Trim();
        foreach (var (ending, sentence) in ComingsAndGoings)
        {
            // XMage names the person inside the text, or in front of it as the sender.
            var name = text == ending ? sender : text.EndsWith(" " + ending, StringComparison.Ordinal) ? text[..^(ending.Length + 1)] : string.Empty;
            if (name.Length > 0) return (name, sentence(name));
        }

        return null;
    }

    /// <summary>The first paragraph of a message of several, which is the sentence itself.</summary>
    public static string FirstParagraph(string words) => Plain(words.Replace("\r", "", StringComparison.Ordinal).Split("\n\n")[0]);

    /// <summary>The text as a player reads it: markup removed, line breaks kept, entities decoded.</summary>
    /// <remarks>
    /// A question names the card it is about on a second line, which XMage writes as a block of its own
    /// (<c>HumanPlayer.addSecondLineWithObjectName</c>: <c>&lt;div style='font-size:11pt'&gt;</c>) and with the
    /// object's log name, <c>Craw Wurm [471]</c>. The bracket is the start of the object's id
    /// (<c>MageObject.getLogName</c>), which says nothing to a player.
    /// </remarks>
    public static string Plain(string? marked)
    {
        if (string.IsNullOrEmpty(marked)) return string.Empty;
        var normalized = Blocks.Replace(marked, "\n").Trim('\n')
            .Replace("<br>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase);
        var builder = new System.Text.StringBuilder(normalized.Length);
        var inside = false;
        foreach (var character in normalized)
        {
            // Same rule as the reference: a tag is anything between < and >, and an unbalanced < drops
            // the rest, which is what a real HTML label looks like when the server truncated it.
            if (character == '<') { inside = true; continue; }
            if (inside)
            {
                if (character == '>') inside = false;
                continue;
            }

            builder.Append(character);
        }

        return LogId.Replace(System.Net.WebUtility.HtmlDecode(builder.ToString()), string.Empty);
    }

    /// <summary>The start or end of a block, which is where a line ends.</summary>
    private static readonly Regex Blocks = new(@"</?(?:div|p)(?:\s[^>]*)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The three hex digits of an object's id behind its name (<c>MageObject.getLogName</c>).</summary>
    private static readonly Regex LogId = new(@" \[[0-9a-f]{3}\]", RegexOptions.CultureInvariant);

    /// <summary>XMage's rules lines as one text, the way the client's card face wraps it.</summary>
    /// <remarks>
    /// A <c>mage.view.CardView</c> sends its rules as a list of lines (<c>XmageCard.Rules</c>), and the
    /// protocol's <c>CardView.OracleText</c> is one string the client wraps itself
    /// (<c>CardFace.cs:67-70</c>). Joining with a newline is the only faithful choice: the client's
    /// Magic branch turns this module's catalogue separator <c>$</c> back into a newline
    /// (<c>Scripts/Presentation/CardOracleText.cs:11</c>), so a newline in is a newline on screen.
    /// </remarks>
    public static string Rules(IReadOnlyList<string> lines)
        => string.Join("\n", lines.Select(Plain).Where(line => line.Length > 0));

    /// <summary>XMage's enum-ish names as words: <c>CREATURE</c> reads as <c>Creature</c>.</summary>
    /// <remarks>
    /// The client draws <c>string.Join(" · ", Card.Types)</c> as the type line
    /// (<c>CardFace.cs:66</c>) and decides whether a card shows its numbers by looking for the word
    /// "Creature" in that list (<c>Scripts/Presentation/CardCombatStats.cs:15-16</c>). XMage sends the
    /// <c>mage.constants.CardType</c> constant names, so the case has to change on the way in or every
    /// creature at the table would hide its power and toughness. Nothing else is touched: the set of
    /// types, their order and their spelling all stay XMage's.
    /// </remarks>
    public static string Word(string? constant)
    {
        if (string.IsNullOrWhiteSpace(constant)) return string.Empty;
        var spaced = constant.Replace('_', ' ').Trim();
        return char.ToUpperInvariant(spaced[0]) + spaced[1..].ToLowerInvariant();
    }
}
