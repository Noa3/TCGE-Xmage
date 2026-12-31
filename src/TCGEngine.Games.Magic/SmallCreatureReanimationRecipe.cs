// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Driver of the Dead and the target domain shared with Tethmos High Priest.</summary>
internal static class SmallCreatureReanimationRecipe
{
    private const string Driver = "Driver of the Dead";
    private const string Suffix = ":death-return-small-creature";
    private const string Cost = "{3}{B}";
    private static readonly string[] Types = [MagicCardTypes.Creature, "Vampire"];
    private static readonly (string Set, string Number, bool UsesManaValue)[] Printings =
    [
        ("Avacyn Restored", "99", false), ("Conspiracy: Take the Crown", "133", false),
        ("Duel Decks: Blessed vs. Cursed", "56", false), ("Double Masters", "90", false), ("Foundations", "605", true),
    ];

    internal static string Instruction(bool usesManaValue) =>
        $"return target creature card with {(usesManaValue ? "mana value" : "converted mana cost")} 2 or less from your graveyard to the battlefield.";

    internal static readonly TargetSpec Target = new("target creature card with mana value 2 or less in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { IsToken: false } card
            && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser)
            && state.Cards.GetDefinition(id) is { } definition && definition.HasType(MagicCardTypes.Creature)
            && MagicPermanentManaValue.OfDefinition(definition) <= 2);

    internal static bool Knows(string name) => name == Driver;

    private static bool Matches(string name, string id, string set, string number, string? cost,
        IReadOnlyList<string> types, string text) => Knows(name) && cost == Cost && types.SequenceEqual(Types)
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && Printings.Any(printing => printing.Set == set && printing.Number == number
            && text == $"When {name} dies, {Instruction(printing.UsesManaValue)}");

    private static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.OracleText == card.RulesText && card.ManaValue == 3 && card.Stats.Extra.Count == 0
        && card.Stats is { Power: 3, Toughness: 2 } && card.Keywords.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "3" && card.Toughness == "2" && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + Suffix, card.Name + " — return a creature", TriggerType.OnDestroyed,
            [], [Target], [new ReturnGraveyardCreatureToBattlefieldEffect()], card.OracleText, [new DiesAsItselfCondition()])], [], [])
        : new([], [card.OracleText], []);

    internal static bool HasInstruction(ICardAbility ability) => ability.Targets is [var target]
        && ReferenceEquals(target, Target) && ability.Effects is [ReturnGraveyardCreatureToBattlefieldEffect];

    internal static string? DeathSource(ICardAbility ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions: [DiesAsItselfCondition] }
        && HasInstruction(ability) && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card)
        && DeathSource(ability) == card.Id && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetManaCost(card) is { Value: 3, Colors: [MagicColors.Black] }
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}
