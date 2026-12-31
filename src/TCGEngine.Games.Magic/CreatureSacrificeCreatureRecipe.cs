// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete targetless abilities with a selected creature sacrifice and no tap cost.</summary>
internal static class CreatureSacrificeCreatureRecipe
{
    private const string Seer = "Viscera Seer", Rusalka = "Starved Rusalka", Ghoul = "Gutless Ghoul";
    internal const string Suffix = ":sacrifice_creature";
    private const string ScryText = "Sacrifice a creature: Scry 1.";
    private const string LifeText = "{G}, Sacrifice a creature: You gain 1 life.";
    private const string GhoulText = "{1}, Sacrifice a creature: You gain 2 life.";
    private static readonly string[] Reminders = ["",
        " (Look at the top card of your library. You may put that card on the bottom of your library.)",
        " (To scry 1, look at the top card of your library, then you may put that card on the bottom of your library.)"];

    internal static bool Knows(string name) => name is Seer or Rusalka or Ghoul;
    private static string PrintedCost(string name) => name switch { Ghoul => "{2}{B}", Seer => "{B}", _ => "{G}" };
    private static bool IsScryText(string text) => Reminders.Any(reminder => text == ScryText + reminder);
    private static bool Matches(string name, IReadOnlyList<string> types, string? cost, string text) => name switch
    {
        Seer => types is [MagicCardTypes.Creature, "Vampire Wizard"] && cost == "{B}" && IsScryText(text),
        Rusalka => types is [MagicCardTypes.Creature, "Spirit"] && cost == "{G}" && text == LifeText,
        Ghoul => types is ["Snow", MagicCardTypes.Creature, "Zombie"] && cost == "{2}{B}" && text == GhoulText,
        _ => false,
    };

    private static bool HasPrintedProgram(XmageCard card) => Matches(card.Name, card.Types, card.ManaCost, card.OracleText)
        && card.Power == (card.Name == Ghoul ? "2" : "1") && card.Toughness == card.Power && card.Loyalty is null;

    internal static bool HasPrintedGhoulProgram(XmageCard card) => card.Name == Ghoul && HasPrintedProgram(card);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!HasPrintedProgram(card)) return new([], [card.OracleText], []);
        var sacrifice = new SacrificeCreatureActivationCost();
        ICost[] costs = card.Name switch
        {
            Seer => [sacrifice],
            Ghoul => [new MagicManaCost(new(1, [])), sacrifice],
            _ => [new MagicManaCost(new(0, [MagicColors.Green])), sacrifice],
        };
        var life = card.Name == Ghoul ? 2 : 1;
        var label = card.Name == Seer ? "Scry 1" : $"Gain {life} life";
        IEffect effect = card.Name == Seer ? new EntryScryEffect(1, forActivation: true) : new ChangeLifeEffect(life);
        return new([new ActivatedAbility(card.Id + Suffix, label, costs, [], [effect], card.OracleText)], [], []);
    }

    private static bool IsTargetlessActivation(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0 };

    internal static bool IsScryActivation(ICardAbility ability) => IsTargetlessActivation(ability)
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && IsScryText(ability.Text)
        && ability.Costs is [SacrificeCreatureActivationCost { AnotherCreature: false }]
        && ability.Effects is [EntryScryEffect { Count: 1, ForActivation: true }];

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) =>
        Matches(card.Name, card.Types, card.PrintedManaCost, card.OracleText) && card.RulesText == card.OracleText
        && card.Stats.Power == (card.Name == Ghoul ? 2 : 1) && card.Stats.Toughness == card.Stats.Power
        && card.Stats.Extra.Count == 0 && card.Keywords.Count == 0
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText
        && IsTargetlessActivation(ability) && (card.Name switch
        {
            Seer => IsScryActivation(ability),
            Ghoul => ability is
            {
                Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeCreatureActivationCost { AnotherCreature: false }],
                Effects: [ChangeLifeEffect { Amount: 2, Who: null }],
            },
            Rusalka => ability is
            {
                Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Green] } }, SacrificeCreatureActivationCost { AnotherCreature: false }],
                Effects: [ChangeLifeEffect { Amount: 1, Who: null }],
            },
            _ => false,
        });

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        var color = card.Name == Rusalka ? MagicColors.Green : MagicColors.Black;
        var generic = card.Name == Ghoul ? 2 : 0;
        // Imported ManaValue stores the generic component; the colored symbol is separate.
        return card.PrintedManaCost == PrintedCost(card.Name) && card.ManaValue == generic
            && ExactCastCost(card.Costs, generic, color) && ExactCastCost(pool.CostsEntryOf(card.Id), generic, color)
            && pool.GetManaCost(card) is { Value: var value, Colors: [var effective] } && value == generic && effective == color
            && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
            && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
            && pool.GetAbilities(card) is [ActivatedAbility selected] && SupportsSelected(card, selected);
    }

    private static bool ExactCastCost(IReadOnlyList<ICost> costs, int generic, MagicColors color) =>
        costs is [MagicManaCost { Cost: { Value: var value, Colors: [var actual] } }] && value == generic && actual == color;
}
