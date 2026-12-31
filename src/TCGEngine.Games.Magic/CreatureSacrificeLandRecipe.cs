// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole land programs with a free colorless ability and a selected creature cost.</summary>
internal static class CreatureSacrificeLandRecipe
{
    private const string Market = "High Market", Backwoods = "Grim Backwoods", Tower = "Phyrexian Tower";
    internal const string Suffix = ":sacrifice_creature";
    internal static bool Knows(string name) => name is Market or Backwoods or Tower;
    private static bool TypesMatch(string name, IReadOnlyList<string> types) => name == Tower
        ? types is ["Legendary", MagicCardTypes.Land] : types is [MagicCardTypes.Land];

    private static string[]? ReadFields(string name, string text)
    {
        if (!Knows(name)) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not ["{T}: Add {C}." or "{tap}: Add {C}.", var activation]) return null;
        var prefix = name == Backwoods ? "{2}{B}{G}, " : string.Empty;
        var body = ", Sacrifice a creature: " + (name switch
        {
            Market => "You gain 1 life.", Backwoods => "Draw a card.", _ => "Add {B}{B}."
        });
        return activation == prefix + "{T}" + body || activation == prefix + "{tap}" + body ? fields : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!TypesMatch(card.Name, card.Types) || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);
        ICost[] costs = card.Name == Backwoods
            ? [new MagicManaCost(new MagicMana.ManaCost(2, [MagicColors.Black, MagicColors.Green])), new TapCost(), new SacrificeCreatureActivationCost()]
            : [new TapCost(), new SacrificeCreatureActivationCost()];
        var (label, effect) = card.Name switch
        {
            Market => ("Gain 1 life", (IEffect)new ChangeLifeEffect(1)),
            Backwoods => ("Draw a card", new DrawCardsEffect(1)),
            _ => ("Add {B}{B}", new AddManaEffect(MagicColors.Black, 2)),
        };
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, label, costs, [], [effect], fields[1], isManaAbility: card.Name == Tower),
        ], [], []);
    }

    internal static bool SupportsSelected(CardDefinition card, ActivatedAbility ability) => TypesMatch(card.Name, card.Types)
        && ReadFields(card.Name, card.OracleText) is { } fields && ability.Id == card.Id + Suffix && ability.Text == fields[1]
        && ability is { CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0 }
        && (card.Name switch
        {
            Market => ability is { IsManaAbility: false, Costs: [TapCost, SacrificeCreatureActivationCost],
                Effects: [ChangeLifeEffect { Amount: 1, Who: null }] },
            Backwoods => IsBackwoodsDraw(ability),
            Tower => ability is { IsManaAbility: true, Costs: [TapCost, SacrificeCreatureActivationCost],
                Effects: [AddManaEffect { Color: MagicColors.Black, Amount: 2 }] },
            _ => false,
        });

    internal static bool IsBackwoodsDraw(ICardAbility? ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Black, MagicColors.Green] } }, TapCost, SacrificeCreatureActivationCost],
        Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.PrintedManaCost == string.Empty
        && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && ReadFields(card.Name, card.OracleText) is { } fields
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility selected] && SupportsSelected(card, selected)
        && mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] };
}
