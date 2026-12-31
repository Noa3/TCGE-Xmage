// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you lose N life unless an opponent has M or less life" (Vampire Lacerator's upkeep body). Not an intervening if: the
/// life totals are read as the trigger resolves, and the controller loses the life only when no opponent still in the game
/// has M or less life.
/// </summary>
internal sealed class LoseLifeUnlessOpponentLowEffect(int amount, int threshold) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal int Threshold { get; } = threshold;

    public override string Id => $"lose-life-unless-opponent-at-most:{Amount}:{Threshold}";
    public override string Describe() => $"you lose {Amount} life unless an opponent has {Threshold} or less life";

    public override void Resolve(EffectContext context)
    {
        var low = context.Runtime.OpponentsOf(context.Controller)
            .Any(player => context.State.TryGetPlayer(player, out var opponent) && !opponent.HasLost && opponent.Life <= Threshold);
        if (low)
        {
            context.Log($"An opponent has {Threshold} or less life; no life is lost.");
            return;
        }
        context.Runtime.LoseLife(context.Controller, Amount);
    }
}

internal static partial class ExactTriggerBody
{
    [GeneratedRegex(@"\Ayou lose (?<n>\w+) life unless an opponent has (?<m>\w+) or less life\z", RegexOptions.CultureInvariant)]
    private static partial Regex LoseUnlessOpponentLow();

    /// <summary>The whole body "you lose N life unless an opponent has M or less life", or null.</summary>
    private static IEffect? ReadLoseUnlessOpponentLow(string text) =>
        LoseUnlessOpponentLow().Match(text) is { Success: true } match
        && Number(match.Groups["n"].Value) is { } amount && Number(match.Groups["m"].Value) is { } threshold
            ? new LoseLifeUnlessOpponentLowEffect(amount, threshold) : null;
}
