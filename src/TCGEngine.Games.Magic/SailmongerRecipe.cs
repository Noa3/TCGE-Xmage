// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SailmongerRecipe
{
    internal const string Name = "Sailmonger";
    private const string Set = "Mercadian Masques", PrintingId = "sailmonger|mercadian-masques";
    private const string Suffix = ":grant-flying", Text = "{2}: Target creature gains flying until end of turn. Any player may activate this ability.";
    private static readonly MagicManaCost Price = new(new(2, []));

    private static bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        name == Name && id == PrintingId && set == Set && number == "95" && cost == "{3}{U}" && text == Text
        && types.SequenceEqual([MagicCardTypes.Creature, "Human Monger"]);

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Text && card.Stats is { Power: 3, Toughness: 3, Extra.Count: 0 }
        && card.ManaValue == 3 && card.ManaColors is ["Blue" or "U"] && card.Keywords.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "3" && card.Toughness == "3" && card.Loyalty is null
        ? new([new ActivatedAbility(PrintingId + Suffix, "Grant flying", [Price], [MagicTargets.Creature],
            [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Flying)], Text)], [], [])
        : new([], [card.OracleText], []);

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }], Targets: [var target],
        Effects: [GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0, Keywords: [MagicKeywords.Flying] }],
    } && ReferenceEquals(target, MagicTargets.Creature) && ability.Id == PrintingId + Suffix && ability.Text == Text ? PrintingId : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card) && ActivationSource(ability) == card.Id;

    private static bool MatchesCost(MagicMana.ManaCost cost) => cost.Value == 3 && cost.Colors is [MagicColors.Blue];

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(PrintingId + ":spell", "Cast " + Name, [new MagicManaCost(new(3, [MagicColors.Blue]))], [], [], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == PrintingId + ":spell" && spell.Text == Text && MatchesCost(cast.Cost)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}
