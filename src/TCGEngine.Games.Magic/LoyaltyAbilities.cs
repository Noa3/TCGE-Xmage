// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A planeswalker's loyalty ability (CR 606): "+1: ...", "−2: ...", "0: ...". The cost puts loyalty counters on the
/// planeswalker or removes them from it (CR 606.4); a minus cost needs that many counters (CR 606.6). Each loyalty ability is
/// activated only as a sorcery and only if none of that permanent's loyalty abilities was activated this turn (CR 606.3),
/// which is one shared per-turn limit on the permanent.
/// </summary>
internal sealed partial record LoyaltyCost(int Delta) : ICost
{
    /// <summary>The per-turn limit every loyalty ability of one permanent shares.</summary>
    internal const string SharedLimit = "magic.loyalty-ability";

    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => Delta > 0 ? FormattableString.Invariant($"+{Delta} loyalty")
        : Delta < 0 ? FormattableString.Invariant($"−{-Delta} loyalty") : "0 loyalty";

    internal bool CanPay(CardInstance source) => Delta >= 0 || source.CounterTotal(MagicCounters.Loyalty) >= -Delta;

    internal void Pay(CardInstance source, IEffectRuntime runtime)
    {
        if (Delta > 0) runtime.AddCounter(source.Id, MagicCounters.Loyalty, Delta);
        else if (Delta < 0) new RemoveCountersCost(MagicCounters.Loyalty, -Delta).Pay(source);
    }

    /// <summary>The loyalty cost a planeswalker's cost text prints; null for any other text or card.</summary>
    internal static LoyaltyCost? Read(string costText, XmageCard card)
    {
        // A planeswalker whose row prints no loyalty would die to the state-based check as it enters (CR 704.5i).
        if (!card.Types.Contains(MagicCardTypes.Planeswalker) || card.Loyalty is not > 0) return null;
        // Some catalogue rows carry the minus sign as "?" (an encoding loss of U+2212).
        if (Pattern().Match(costText.Trim()) is not { Success: true } match) return null;
        var amount = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        return new LoyaltyCost(match.Groups["sign"].Value is "+" or "" ? amount : -amount);
    }

    // A loyalty ability is never a mana ability (CR 605.1a): "+1: Add {R}{R}." uses the stack and adds its mana as it resolves.
    internal static ActivatedAbility? WithTiming(ActivatedAbility? read) =>
        read is { Costs: [LoyaltyCost] } ability
            ? new ActivatedAbility(ability.Id, ability.Name, ability.Costs, ability.Targets, ability.Effects, ability.Text,
                ability.CanActivateOnSelf, [.. ability.Activation, SorceryTimingCondition.Instance, new ActivationsPerTurnLimit(1, SharedLimit)],
                isManaAbility: false)
            : read;

    [GeneratedRegex(@"\A(?<sign>[+\u2212\-?]?)(?<n>\d{1,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
