// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The cards a game with shared team turns refuses before it starts, because this engine does not run
/// their team rules exactly yet (exact or absent).
/// </summary>
/// <remarks>
/// <para>
/// The phrases are matched in the card's rules text with reminder text removed and its own name replaced,
/// so a keyword whose team behaviour is exact (infect, toxic, landwalk) passes and a card named "Poison
/// ..." is not refused for its name.
/// </para>
/// <para>
/// <b>Why each phrase is here.</b> "active player", "attacking player", "defending player": with shared
/// team turns they mean one specific player of a team, picked by the creature the ability talks about or
/// chosen by the ability's controller (CR 805.9, 805.10c, 805.10e); several handlers read one combat-wide
/// seat instead. The same holds for the keywords and phrases whose handlers read that one seat: myriad and
/// dethrone (their reminder text names the defending player), "attacking you" (an attack tax such as
/// Ghostly Prison, or life per creature attacking you), and banding (the defending player who divides an
/// attacker's damage, attack bands). Life: a life total that "becomes" a number, an exchange or
/// redistribution of life totals, a starting life total, "can't lose life" (CR 810.9c-f, 810.9h,
/// 103.4a). Poison: any rules text about poison counters other than the keywords that give them, and
/// proliferate (CR 810.10a-d, 701.34b).
/// </para>
/// </remarks>
internal static partial class MagicTeamCardGate
{
    private static readonly string[] SharedTurnPhrases =
    [
        "active player", "attacking player", "defending player", "attacking you", "myriad", "dethrone", "banding",
        "bands with other",
    ];

    private static readonly string[] SharedLifePhrases =
    [
        "life total becomes", "life totals become", "life total become", "exchange life total", "exchanges life total",
        "exchange your life total", "redistribute", "starting life total", "can't lose life",
    ];

    private static readonly string[] SharedPoisonPhrases = ["poison", "proliferate", "corrupted"];

    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex ReminderText();

    /// <summary>The rules text phrase that keeps this card out of a game played with these teams, or null.</summary>
    internal static string? RefusedPhrase(CardDefinition definition, MagicTeamTurns turns)
    {
        var text = RulesText(definition);
        if (text.Length == 0)
            return null;
        var phrases = SharedTurnPhrases.AsEnumerable();
        if (turns.Teams.Any(team => team.SharedStartingLife is not null))
            phrases = phrases.Concat(SharedLifePhrases);
        if (turns.Teams.Any(team => team.SharedPoisonToLose is not null))
            phrases = phrases.Concat(SharedPoisonPhrases);
        return phrases.FirstOrDefault(phrase => text.Contains(phrase, StringComparison.Ordinal));
    }

    // Latin letters with marks as their plain letter. Spelled out: string.Normalize needs ICU, which an invariant-globalization
    // host (the server image) does not load.
    private const string Marked = "àáâãäåèéêëìíîïòóôõöùúûüñçýÀÁÂÃÄÅÈÉÊËÌÍÎÏÒÓÔÕÖÙÚÛÜÑÇÝ";
    private const string Unmarked = "aaaaaaeeeeiiiiooooouuuuncyAAAAAAEEEEIIIIOOOOOUUUUNCY";

    private static string Plain(string text)
    {
        var decoded = System.Net.WebUtility.HtmlDecode(text);
        var plain = new System.Text.StringBuilder(decoded.Length);
        foreach (var c in decoded)
            plain.Append(Marked.IndexOf(c) is var index and >= 0 ? Unmarked[index] : c);
        return plain.ToString();
    }

    internal static string RulesText(CardDefinition definition)
    {
        var text = string.IsNullOrWhiteSpace(definition.OracleText) ? definition.RulesText ?? string.Empty : definition.OracleText;
        // Older rows spell a name with an HTML entity or a diacritic the card's name lacks ("Dand&acirc;n", "Lim-D&ucirc;l's
        // Paladin"): both are read decoded and without marks, so the name is still found and replaced.
        text = Plain(ReminderText().Replace(text.Replace('\u2019', '\''), " "));
        foreach (var name in definition.Name.Split(" // ", StringSplitOptions.RemoveEmptyEntries))
            text = text.Replace(Plain(name), "~", StringComparison.Ordinal);
        return text.ToLowerInvariant();
    }
}

public sealed partial class MagicRules
{
    /// <summary>
    /// The cards of these seats that a game with these teams does not run exactly yet, as a refusal
    /// (<see cref="MagicTeamCardGate"/>); null when every card is runnable.
    /// </summary>
    private MatchAdmission? RefuseTeamUnsupportedCards(MagicTeamTurns turns, IReadOnlyList<SeatDeck> seats)
    {
        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        foreach (var id in seat.Cards.Distinct(StringComparer.Ordinal))
            if (_pool.Find(id) is { } definition && MagicTeamCardGate.RefusedPhrase(definition, turns) is { } phrase)
                diagnostics.Add(MatchAdmissionDiagnostic.ForDeck(seat.Seat, seat.DeckId,
                    $"{seat.Seat} ({seat.DisplayName}) deck '{seat.DeckId}': {definition.Name} says \"{phrase}\", which shared team turns do not run exactly yet."));

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck contains a card whose team rules are not supported yet.",
            diagnostics.ToArray());
    }
}
