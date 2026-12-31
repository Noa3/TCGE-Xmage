// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class IdyllicGrangeRecipe
{
    internal const string Name = "Idyllic Grange";
    internal const string Printing = "idyllic-grange|throne-of-eldraine";
    private const string Set = "Throne of Eldraine";
    private const string ManaText = "{T}: Add {W}.";
    private const string EntryText = "Idyllic Grange enters the battlefield tapped unless you control three or more other Plains.";
    private const string TriggerText = "When Idyllic Grange enters the battlefield untapped, put a +1/+1 counter on target creature you control.";
    private const string TriggerId = Printing + ":entry_creature_counter";
    private static readonly TargetSpec OwnCreature = new("target creature you control", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
    private static readonly AddCounterEffect Counter = new(MagicCounters.PlusOnePlusOne);

    private static bool MatchesPrinting(string name, string id, string set, string number, IReadOnlyList<string> types, string oracle) =>
        name == Name && id == Printing && set == Set && number == "246" && types is [MagicCardTypes.Land, MagicBasicLands.Plains]
        && oracle == $"({ManaText})${EntryText}${TriggerText}";

    internal static OracleInterpreter.Result Read(XmageCard card) => card.ManaCost.Length == 0 && card.Power.Length == 0
        && card.Toughness.Length == 0 && card.Loyalty is null
        && MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.OracleText)
        ? new([
            new ActivatedAbility(Printing + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.White)], ManaText, isManaAbility: true),
            new TriggeredAbility(TriggerId, Name, TriggerType.OnEnterBattlefield, [], [OwnCreature], [Counter], TriggerText),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card) => card.PrintedManaCost == string.Empty && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.OracleText == card.RulesText
        && MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.OracleText);

    internal static bool IsTrigger(TriggeredAbility ability) => ability.Id == TriggerId && ability.Name == Name && ability.Text == TriggerText
        && ability is { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Conditions.Count: 0,
            Costs.Count: 0, Targets: [var target], Effects: [var effect] }
        && ReferenceEquals(target, OwnCreature) && ReferenceEquals(effect, Counter);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card) && IsTrigger(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility trigger] && IsTrigger(trigger)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && mana.Id == Printing + ":tap_mana" && mana.Text == ManaText
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.White, Amount: 1 }] };

    internal static bool EntersTapped(MatchState state, CardInstance entering, CardDefinition card) => card.Name == Name && Matches(card)
        && MagicRules.CountCurrentLands(state, entering.Controller, MagicBasicLands.Plains) < 3;
}
