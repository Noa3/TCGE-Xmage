// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact next-end-step exile/return programs. Preserve the original Journey save identifiers.</summary>
internal static class OtherworldlyJourneyRecipe
{
    private const string Journey = "Otherworldly Journey";
    private const string Road = "Long Road Home";
    internal const string TriggerSuffix = ":next-end-step-return";
    internal const string ReturnText = "At the beginning of the next end step, return that card to the battlefield under its owner's control with a +1/+1 counter on it.";
    private const string Text = "Exile target creature. " + ReturnText;
    private const string Cost = "{1}{W}";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.White]);
    private static readonly (string Id, string Name, string Set, string Number)[] Printings =
    [
        ("otherworldly-journey|champions-of-kamigawa", Journey, "Champions of Kamigawa", "37"),
        ("otherworldly-journey|duel-decks-divine-vs-demonic", Journey, "Duel Decks: Divine vs. Demonic", "16"),
        ("otherworldly-journey|modern-masters", Journey, "Modern Masters", "23"),
        ("otherworldly-journey|duel-decks-anthology-divine-vs-demonic", Journey, "Duel Decks Anthology: Divine vs. Demonic", "16"),
        ("otherworldly-journey|modern-masters-2015", Journey, "Modern Masters 2015", "30"),
        ("long-road-home|eldritch-moon", Road, "Eldritch Moon", "34"),
        ("long-road-home|battlebond", Road, "Battlebond", "96"),
        ("long-road-home|jumpstart", Road, "Jumpstart", "120"),
    ];

    internal static bool Knows(string name) => name is Journey or Road;

    private static bool Matches(string id, string name, string set, string number, string? cost, string text) =>
        cost == Cost && text == Text && Printings.Contains((id, name, set, number));

    private static bool MatchesTypes(string name, IReadOnlyList<string> types) => name switch
    {
        Journey => types is [MagicCardTypes.Instant, "Arcane"],
        Road => types is [MagicCardTypes.Instant],
        _ => false,
    };

    internal static OracleInterpreter.Result? Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText)
        && MatchesTypes(card.Name, card.Types) && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([], [], []) : null;

    private static bool Matches(CardDefinition card) =>
        Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText)
        && card.RulesText == Text && MatchesTypes(card.Name, card.Types)
        && card.ManaValue == 1 && card.ManaColors is ["White"] && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static ActivatedAbility? Spell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", card.Name, [new MagicManaCost(Price)], [MagicTargets.Creature], [new ExileInstruction()], Text)
        : null;

    internal static bool MatchesSpell(CardDefinition card, ActivatedAbility spell) =>
        Matches(card) && spell is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Text: Text,
            Effects: [ExileInstruction], Targets: [var target] }
        && spell.Id == card.Id + ":spell" && ReferenceEquals(target, MagicTargets.Creature);

    internal static string? TriggerSource(ICardAbility ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnTurnEnd, Step: nameof(MagicPhase.End), NeedsOnBattlefield: false,
          Conditions.Count: 0, Costs.Count: 0, Targets.Count: 0, Effects: [ReturnInstruction instruction] }
        && ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal) && ability.Text == instruction.Describe()
        && ability.Id[..^TriggerSuffix.Length] is var source && instruction.AddsCounter == (source != VoyagerStaffRecipe.Printing)
        && NameOf(source) is not null ? source : null;

    internal static bool IsReturnSource(CardDefinition card) => Matches(card) || VoyagerStaffRecipe.Matches(card);

    internal static bool SupportsTrigger(CardDefinition card, TriggeredAbility ability) => IsReturnSource(card) && TriggerSource(ability) == card.Id;

    private static string? NameOf(string definition) => definition == VoyagerStaffRecipe.Printing
        ? VoyagerStaffRecipe.Name : Printings.FirstOrDefault(printing => printing.Id == definition).Name;

    internal static TriggeredAbility Trigger(string definition)
    {
        var instruction = new ReturnInstruction(definition != VoyagerStaffRecipe.Printing);
        return new(definition + TriggerSuffix, NameOf(definition) ?? throw new InvalidOperationException("Unknown end-step return source."),
            TriggerType.OnTurnEnd, [], [], [instruction], instruction.Describe(), needsOnBattlefield: false, step: nameof(MagicPhase.End));
    }

    internal sealed class ExileInstruction : EffectComponent
    {
        // Keep the original program IDs for the shared instructions; stack abilities retain distinct printing IDs.
        public override string Id => "otherworldly-journey:exile-and-schedule-return";
        public override string Describe() => Text;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Otherworldly Journey requires the Magic resolver.");
    }

    internal sealed class ReturnInstruction(bool addsCounter) : EffectComponent
    {
        internal bool AddsCounter { get; } = addsCounter;
        public override string Id => AddsCounter ? "otherworldly-journey:return-with-counter" : "voyager-staff:return";
        public override string Describe() => AddsCounter ? ReturnText : VoyagerStaffRecipe.ReturnText;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("The end-step return requires the Magic resolver.");
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptOtherworldlyJourney(MagicCardPool pool, CardDefinition card) =>
        pool.SpellEntryOf(card.Id) is ActivatedAbility spell && OtherworldlyJourneyRecipe.MatchesSpell(card, spell)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && PriceMatches(pool, card, spell, 1, [MagicColors.White]);
}
