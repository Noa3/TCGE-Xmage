// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ChannelRecipe
{
    private const string Name = "Channel";
    private const string Edition = "Limited Edition Alpha";
    internal const string Printing = "channel|limited-edition-alpha";
    private const string Text = "Until end of turn, any time you could activate a mana ability, you may pay 1 life. If you do, add {C}.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green, MagicColors.Green]);

    internal static bool IsAlphaCandidate(CardDefinition card) => card.Name == Name && card.SetCode == Edition;

    /// <summary>Every Channel printing: same text, cost and type in every catalogue row.</summary>
    internal static bool IsCandidate(CardDefinition card) => card.Name == Name;

    private static bool Matches(CardDefinition card) => IsCandidate(card)
        && card.PrintedManaCost == "{G}{G}"
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Sorcery]
        && card.ManaValue == 0 && card.ManaColors is ["Green", "Green"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card) && (cost is not { } actual || MatchesPrice(actual))
            ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [new ChannelPermissionEffect()], Text)
            : null;

    internal static bool HasBoundProgram(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.HasSpell(definition.Id) && IsProgram(pool.AsSpellAbility(definition));

    internal static bool IsProgram(ICardAbility ability) => ability is ActivatedAbility { Text: Text,
        Targets: [], Costs: [MagicManaCost cost], Effects: [ChannelPermissionEffect] } activated
        && MatchesPrice(cost.Cost)
        && activated.Id.EndsWith(":spell", StringComparison.Ordinal)
        && activated.Id[..^6].StartsWith("channel|", StringComparison.Ordinal);

    private static bool MatchesPrice(MagicMana.ManaCost cost) => cost.Value == 0 && cost.Colors.SequenceEqual(Price.Colors);
}
