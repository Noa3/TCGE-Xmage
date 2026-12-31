// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Two exact creature programs that sacrifice their source to exile one graveyard card.</summary>
internal static class GraveyardSacrificeExileRecipe
{
    private const string Creeper = "Crypt Creeper";
    private const string Doll = "Heap Doll";
    private const string Suffix = ":sacrifice_exile_graveyard_card";
    private const string Tail = ": Exile target card from a graveyard.";

    internal static bool Knows(string name) => name is Creeper or Doll;

    private static bool MatchesPrinting(string name, string id, string set, string number) =>
        id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) && (name, set, number) is
        ((Creeper, "Avacyn Restored", "91") or (Creeper, "Odyssey", "125") or (Doll, "Shadowmoor", "253"));

    private static bool MatchesText(string name, string text) =>
        text == "Sacrifice " + name + Tail || text == "Sacrifice this creature" + Tail;

    private static bool MatchesBody(string name, string? price, IReadOnlyList<string> types) => name switch
    {
        Creeper => price == "{1}{B}" && types is [MagicCardTypes.Creature, "Zombie"],
        Doll => price == "{1}" && types is [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Scarecrow"],
        _ => false,
    };

    internal static bool HasPrintedProgram(XmageCard card) => MatchesBody(card.Name, card.ManaCost, card.Types)
        && card.Power == (card.Name == Creeper ? "2" : "1") && card.Toughness == "1" && card.Loyalty is null
        && MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber) && MatchesText(card.Name, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Exile target card from a graveyard",
            [new SacrificeCost(1)], [MagicTargets.CardInAnyGraveyard], [new ExileEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) =>
        ability.Id == card.Id + Suffix && ability.Text == card.OracleText && MatchesText(card.Name, ability.Text)
        && ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [SacrificeCost { Count: 1 }], Targets: [var target], Effects: [ExileEffect],
        } && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => MatchesBody(card.Name, card.PrintedManaCost, card.Types)
        && card.Stats.Power == (card.Name == Creeper ? 2 : 1) && card.Stats is { Toughness: 1, Extra.Count: 0 }
        && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.SetCode is { } set && card.CollectorNumber is { } number && MatchesPrinting(card.Name, card.Id, set, number)
        && ExactPrice(card.Name, pool.GetManaCost(card))
        && card.Costs is [MagicManaCost direct] && ExactPrice(card.Name, direct.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && ExactPrice(card.Name, registered.Cost)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsActivation(card, activation);

    private static bool ExactPrice(string name, MagicMana.ManaCost cost) => name == Creeper
        ? cost is { Value: 1, Colors: [MagicColors.Black] }
        : cost is { Value: 1, Colors.Count: 0 };
}
