// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Infect, wither and toxic (CR 702.90, 702.80, 702.164) and the poison-counter loss (CR 704.5c). Poison counters are kept
/// in the player's resource pool, like the other player designations, so they are snapshotted with the player.
/// </summary>
internal static partial class PoisonDamage
{
    internal const int LosingPoison = 10;

    [GeneratedRegex(@"\AToxic (?<n>[1-9])(?:\s*(?:<i>)?\(Players dealt combat damage by this creature also get (?:a|one|two|three|four|five|\d+) poison counters?\.\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex ToxicLine();

    internal static int? ReadToxic(string line) =>
        ToxicLine().Match(line.Trim()) is { Success: true } match ? match.Groups["n"].Value[0] - '0' : null;

    /// <summary>The total toxic value of a face-up source (several instances add up, CR 702.164b).</summary>
    internal static int ToxicOf(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { IsFaceDown: false } card && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Contains("Toxic ", StringComparison.Ordinal)
            ? text.Split('$').Select(ReadToxic).Sum(value => value ?? 0) : 0;

    internal static int PoisonOf(MatchState state, PlayerId player) => state.Player(player).Resources[MagicCounters.Poison];

    internal static void Give(MatchState state, IEffectRuntime runtime, PlayerId player, int amount)
    {
        if (amount <= 0 || !state.TryGetPlayer(player, out var target) || target.HasLost) return;
        // Solemnity: "Players can't get counters." (CR 122.1)
        if (CounterReplacementStatics.PlayersCantGetCounters(state)) return;
        // Innkeeper's Talent level 3 doubles counters put on a player too (CR 614.1).
        amount = CounterReplacement.ApplyToPlayer(state, amount);
        target.Resources.Add(MagicCounters.Poison, amount);
        runtime.Log($"{player} gets {amount} poison counter{(amount == 1 ? "" : "s")} ({PoisonOf(state, player)} total).");
    }
}
