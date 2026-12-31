// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete entry-draw artifacts with an independent targeted tap-and-sacrifice activation.</summary>
internal static class CreatureControlArtifactRecipe
{
    private const string Vial = "Alchemist's Vial", Dart = "Sleeper Dart";
    private const string EntrySuffix = ":trigger0", ActivationSuffix = ":ability", CastText = "{2}";

    private sealed record Printing(string Name, string Set, string Number, string ActivationText)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string EntryText => $"When {Name} enters the battlefield, draw a card.";
        internal string Text => EntryText + "$" + ActivationText;
        internal bool Matches(string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Set == set && Number == number && cost == CastText && types is [MagicCardTypes.Artifact] && Text == text;
    }

    private static readonly IReadOnlyDictionary<string, Printing> Sources = new Printing[]
    {
        new(Vial, "Magic Origins", "220", "{1}, {t}: Sacrifice Alchemist's Vial: Target creature can't attack or block this turn."),
        new(Vial, "Jumpstart 2022", "753", "{1}, {T}, Sacrifice Alchemist's Vial: Target creature can't attack or block this turn."),
        new(Dart, "Ikoria: Lair of Behemoths", "240", "{T}, Sacrifice Sleeper Dart: Target creature doesn't untap during its controller's next untap step."),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Vial or Dart;

    private static Printing? Match(CardDefinition definition) => Sources.TryGetValue(definition.Id, out var printing)
        && definition.Name == printing.Name && definition.OracleText == definition.RulesText && definition.Keywords.Count == 0
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && definition.ManaValue == 2
        && printing.Matches(definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText) ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Sources.TryGetValue(card.Id, out var printing) || card.Name != printing.Name || card.Loyalty is not null
            || card.Power.Length != 0 || card.Toughness.Length != 0
            || !printing.Matches(card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var vial = printing.Name == Vial;
        ICost[] costs = vial ? [new MagicManaCost(new(1, [])), new TapCost(), new SacrificeCost(1)]
            : [new TapCost(), new SacrificeCost(1)];
        IEffect effect = vial ? new CannotAttackOrBlockUntilEndOfTurnEffect() : new SkipTargetsNextUntapEffect();
        return new([
            new TriggeredAbility(card.Id + EntrySuffix, "Triggered ability", TriggerType.OnEnterBattlefield,
                [], [], [new DrawCardsEffect(1)], printing.EntryText),
            new ActivatedAbility(card.Id + ActivationSuffix, effect.Describe(), costs, [MagicTargets.Creature], [effect], printing.ActivationText),
        ], [], []);
    }

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0 }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
        && Sources.TryGetValue(ability.Id[..^EntrySuffix.Length], out var printing) && ability.Text == printing.EntryText
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]
        ? printing.Id : null;

    internal static bool SupportsEntry(CardDefinition definition, TriggeredAbility ability) =>
        EntrySource(ability) == definition.Id && Match(definition) is not null;

    internal static bool SupportsActivation(CardDefinition definition, ICardAbility ability) => Match(definition) is { } printing
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0 }
        && ability.Id == definition.Id + ActivationSuffix && ability.Text == printing.ActivationText
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && (printing.Name == Vial
            ? ability.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }]
                && ability.Effects is [CannotAttackOrBlockUntilEndOfTurnEffect]
            : ability.Costs is [TapCost, SacrificeCost { Count: 1 }] && ability.Effects is [SkipTargetsNextUntapEffect]);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility entry, ActivatedAbility activation]
        && SupportsEntry(definition, entry) && SupportsActivation(definition, activation)
        && pool.GetManaCost(definition) is { Value: 2, Colors.Count: 0 }
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;
}
