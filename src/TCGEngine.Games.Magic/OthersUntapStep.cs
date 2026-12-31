// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Untap all green and/or blue creatures you control during each other player's untap step." (Murkfiend Liege, Prophet of
/// Kruphix, Drumbellower, Unwinding Clock): the Seedborn Muse rule (CR 502.3) for a described group of the source's controller's
/// permanents. The subject is read by PermanentSubject; MagicRules.UntapAll untaps, in another player's untap step, every tapped
/// permanent of a player who controls a face-up source printing such a line and that matches the line's subject.
/// </summary>
internal static partial class OthersUntapStep
{
    [GeneratedRegex(@"\AUntap (?:all|each) (?<subject>[A-Za-z ,/+1'-]+? you control(?: with [^.]+)?) during each other player's untap step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>The subject of the line, or null when the line is not this rule or its subject is not understood.</summary>
    internal static PermanentSubject.Test? Read(string line) =>
        Line().Match(Unconditioned(line.Trim())) is { Success: true } match ? PermanentSubject.Read(Singular(match.Groups["subject"].Value)) : null;

    // PermanentSubject reads one permanent: "creatures and lands you control" is "creature or land you control".
    private static string Singular(string subject) => Regex.Replace(
        Regex.Replace(subject, @"\b(creature|land|artifact|enchantment|permanent|planeswalker)s\b", "$1", RegexOptions.CultureInvariant),
        @"\b(creature|land|artifact|enchantment|permanent|planeswalker) and (creature|land|artifact|enchantment|permanent|planeswalker)\b", "$1 or $2",
        RegexOptions.CultureInvariant);

    internal static bool IsLine(string line) => line.Trim() != UntapStepRules.OthersUntap && Read(line) is not null;

    /// <summary>Whether a permanent of a player other than the active one untaps during this untap step.</summary>
    internal static bool Untaps(MatchState state, CardInstance card, PlayerId active)
    {
        if (card.Controller == active) return false;
        foreach (var source in state.Battlefields)
        {
            if (source.Controller != card.Controller || source.IsFaceDown || source.PhasedOut) continue;
            var text = state.Cards.GetDefinition(source.Id).OracleText;
            if (!text.Contains(" during each other player's untap step.", StringComparison.Ordinal)) continue;
            foreach (var field in text.Split('$'))
                if (IsLine(field) && ConditionHolds(state, source, field) && Read(field) is { } subject && subject(state, card, source.Controller)) return true;
        }
        return false;
    }
}
