// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Live permission metadata, not an executable spell effect or a credit assigned to a source.
internal sealed class AdditionalLandPlayEffect(int amount) : IEffect
{
    internal const string One = "You may play an additional land on each of your turns.";
    internal const string Two = "You may play two additional lands on each of your turns.";

    internal int Amount { get; } = amount;
    public string Id => Amount == 1 ? "land_play:additional" : "land_play:additional:2";
    public string Describe() => Amount == 1 ? One : Two;
}

/// <summary>"Each player may play an additional land on each of their turns.": the permission for every player, not only the controller.</summary>
internal sealed class AdditionalLandPlayEachPlayerEffect : IEffect
{
    internal const string Text = "Each player may play an additional land on each of their turns.";
    public string Id => "land_play:additional:each-player";
    public string Describe() => Text;
}

/// <summary>The printed land-play permission lines any permanent may carry (read as static metadata).</summary>
internal static class LandPlayPermissionLines
{
    internal static IEffect? Read(string line) => line.Trim() switch
    {
        AdditionalLandPlayEffect.One => new AdditionalLandPlayEffect(1),
        AdditionalLandPlayEffect.Two => new AdditionalLandPlayEffect(2),
        AdditionalLandPlayEachPlayerEffect.Text => new AdditionalLandPlayEachPlayerEffect(),
        _ => null,
    };
}

internal static class StaticLandPlayRecipe
{
    private const string Exploration = "Exploration";
    private const string Azusa = "Azusa, Lost but Seeking";

    internal static bool Knows(string name) => name is Exploration or Azusa;

    private static int ReadAmount(CardDefinition card)
    {
        if (card.Keywords.Count != 0 || card.Stats.Extra.Count != 0 || card.OracleText != card.RulesText)
            return 0;
        return card switch
        {
            { Name: Exploration, OracleText: AdditionalLandPlayEffect.One, PrintedManaCost: "{G}", ManaValue: 0,
              Types: [MagicCardTypes.Enchantment], Stats: { Power: 0, Toughness: 0 } } => 1,
            { Name: Azusa, OracleText: AdditionalLandPlayEffect.Two, PrintedManaCost: "{2}{G}", ManaValue: 2,
              Types: ["Legendary", MagicCardTypes.Creature, "Human Monk"], Stats: { Power: 1, Toughness: 2 } } => 2,
            _ => 0,
        };
    }

    private static bool MatchesCost(MagicMana.ManaCost cost, int amount) =>
        cost.Value == (amount == 1 ? 0 : 2) && cost.Colors is [MagicColors.Green];

    internal static IReadOnlyList<IEffect> ReadStatic(CardDefinition card) =>
        ReadAmount(card) is var amount and > 0 ? [new AdditionalLandPlayEffect(amount)] : [];

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        ReadAmount(card) is var amount and > 0 && cost is { } price && MatchesCost(price, amount)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(price)], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ReadAmount(card) is var amount and > 0
        && MatchesCost(pool.GetManaCost(card), amount) && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && spell.Costs is [MagicManaCost cost] && MatchesCost(cost.Cost, amount)
        && MagicCardPool.StaticEffectsOf(card) is [AdditionalLandPlayEffect permission] && permission.Amount == amount;
}
