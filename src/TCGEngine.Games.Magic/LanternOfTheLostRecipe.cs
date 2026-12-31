// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class LanternOfTheLostRecipe
{
    internal const string Name = "Lantern of the Lost";
    private const string Id = "lantern-of-the-lost|innistrad-crimson-vow";
    private const string Set = "Innistrad: Crimson Vow";
    private const string Number = "259";
    private const string EntryId = Id + ":event0";
    private const string SweepId = Id + ":tap_exile_source_sweep_graveyards_draw";
    private const string Entry = "When Lantern of the Lost enters the battlefield, exile target card from a graveyard.";
    private const string Sweep = "{1}, {T}, Exile Lantern of the Lost: Exile all cards from all graveyards, then draw a card.";
    private const string ModernEntry = "When this artifact enters, exile target card from a graveyard.";
    private const string ModernSweep = "{1}, {T}, Exile this artifact: Exile all cards from all graveyards, then draw a card.";

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is [Entry, Sweep] or [ModernEntry, ModernSweep];
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Id != Id || card.SetName != Set || card.CollectorNumber != Number
            || card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{1}"
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !Text(card.OracleText, out var fields)) return new([], [card.OracleText], []);
        return new([
            new TriggeredAbility(EntryId, Name, TriggerType.OnEnterBattlefield, [],
                [MagicTargets.CardInAnyGraveyard], [new ExileEffect()], fields[0]),
            new ActivatedAbility(SweepId, "Exile all graveyards and draw a card",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new TapCost(), new ExileSourceActivationCost()],
                [], [new ExileAllGraveyardsEffect(), new DrawCardsEffect(1)], fields[1]),
        ], [], []);
    }

    private static bool Matches(CardDefinition card, out string[] fields) => Text(card.OracleText, out fields)
        && card.Name == Name && card.Id == Id && card.SetCode == Set && card.CollectorNumber == Number
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool IsEntry(TriggeredAbility ability) => ability.Id == EntryId && ability.Name == Name
        && ability.Text is Entry or ModernEntry && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard)
        && ability.Effects is [ExileEffect];

    internal static bool SupportsEntry(CardDefinition card, TriggeredAbility ability) => Matches(card, out var fields)
        && IsEntry(ability) && ability.Text == fields[0];

    internal static bool IsSweep(ICardAbility ability) => ability.Id == SweepId && ability.Text is Sweep or ModernSweep
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, TapCost, ExileSourceActivationCost],
            Effects: [ExileAllGraveyardsEffect, DrawCardsEffect { Count: 1, Who: null }] };

    internal static bool SupportsSweep(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && IsSweep(ability) && ability.Text == fields[1];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility sweep]
        && SupportsEntry(card, entry) && SupportsSweep(card, sweep);
}
