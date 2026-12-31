// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole fixed instant programs with one mandatory draw at the next global upkeep.</summary>
internal static class NextUpkeepCantripRecipe
{
    internal const string DrawText = "Draw a card at the beginning of the next turn's upkeep.";
    internal const string TriggerSuffix = ":next-upkeep-draw";
    private enum Immediate { Tap, Untap, Life, PlusOne, PlusTwoPower, FirstStrike, Flying }
    private sealed record Program(string Cost, int Generic, MagicColors Color, string Text, Immediate First);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Enervate"] = new("{1}{U}", 1, MagicColors.Blue, "Tap target artifact, creature, or land.$$" + DrawText, Immediate.Tap),
        ["Infuse"] = new("{2}{U}", 2, MagicColors.Blue, "Untap target artifact, creature, or land.$$" + DrawText, Immediate.Untap),
        ["Blessed Wine"] = new("{1}{W}", 1, MagicColors.White, "You gain 1 life.$" + DrawText, Immediate.Life),
        ["Feral Instinct"] = new("{1}{G}", 1, MagicColors.Green, "Target creature gets +1/+1 until end of turn.$" + DrawText, Immediate.PlusOne),
        ["Fevered Strength"] = new("{2}{B}", 2, MagicColors.Black, "Target creature gets +2/+0 until end of turn.$$" + DrawText, Immediate.PlusTwoPower),
        ["Lightning Blow"] = new("{1}{W}", 1, MagicColors.White, "Target creature gains first strike until end of turn.$$" + DrawText, Immediate.FirstStrike),
        ["Updraft"] = new("{1}{U}", 1, MagicColors.Blue, "Target creature gains flying until end of turn.$$" + DrawText, Immediate.Flying),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && definition.OracleText == program.Text && definition.RulesText == program.Text
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Instant })
        && definition.PrintedManaCost == program.Cost && definition.ManaValue == program.Generic
        && definition.ManaColors.SequenceEqual(new[] { program.Color.ToString() });
    internal static bool Matches(CardDefinition definition) => Matches(definition, out _);
    // Also any instant or sorcery that prints the sentence: the walk reads it as a DelayedDrawEffect (ReadClauseSentence), and the
    // delayed record exists only when that program ran.
    internal static bool IsDelayedDrawSource(CardDefinition definition) => Matches(definition) || ForesightRecipe.Matches(definition)
        || (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            && definition.OracleText.Split('$').Any(field => field.Trim() == DrawText || field.Trim().EndsWith(" " + DrawText, StringComparison.Ordinal))
        // A permanent's trigger whose body is the delayed draw ("When ~ enters, draw a card at the beginning of the next turn's upkeep.").
        || MagicCardTypes.IsPermanent(definition.Types)
            && definition.OracleText.Split('$').Any(field => field.Trim().EndsWith(", " + char.ToLowerInvariant(DrawText[0]) + DrawText[1..], StringComparison.Ordinal));
    internal static MagicMana.ManaCost PriceOf(string name) => new(Programs[name].Generic, [Programs[name].Color]);
    private static ITargetSpec[] Targets(Immediate first) => first switch
    {
        Immediate.Life => [], Immediate.Tap or Immediate.Untap => [new ArtifactCreatureOrLandTargetSpec()],
        _ => [MagicTargets.Creature],
    };
    private static IEffect FirstEffect(Immediate first) => first switch
    {
        Immediate.Tap => new TapTargetEffect(), Immediate.Untap => new UntapTargetEffect(), Immediate.Life => new ChangeLifeEffect(1),
        Immediate.PlusOne => new ModifyStatsEffect(1, 1, "until end of turn"),
        Immediate.PlusTwoPower => new ModifyStatsEffect(2, 0, "until end of turn"),
        Immediate.FirstStrike => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.FirstStrike),
        Immediate.Flying => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Flying),
        _ => throw new ArgumentOutOfRangeException(nameof(first)),
    };
    internal static ActivatedAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition, out var program)
        ? new ActivatedAbility(definition.Id + ":spell", definition.Name, [new MagicManaCost(cost ?? PriceOf(definition.Name))],
            Targets(program.First), [FirstEffect(program.First), new DelayedDrawEffect()], definition.OracleText) : null;
    internal static bool HasExpectedTargets(CardDefinition definition, IReadOnlyList<ITargetSpec> targets) => Matches(definition, out var program) && (program.First switch
    {
        Immediate.Life => targets.Count == 0,
        Immediate.Tap or Immediate.Untap => targets is [ArtifactCreatureOrLandTargetSpec],
        _ => targets.Count == 1 && ReferenceEquals(targets[0], MagicTargets.Creature),
    });
    internal static bool HasExpectedEffects(CardDefinition definition, IReadOnlyList<IEffect> effects) => Matches(definition, out var program)
        && effects.Count == 2 && effects[1] is DelayedDrawEffect { Amount: 1, NextTurn: true } && (program.First switch
        {
            Immediate.Tap => effects[0] is TapTargetEffect,
            Immediate.Untap => effects[0] is UntapTargetEffect,
            Immediate.Life => effects[0] is ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null },
            Immediate.PlusOne => effects[0] is ModifyStatsEffect { Power: 1, Toughness: 1, DurationText: "until end of turn" },
            Immediate.PlusTwoPower => effects[0] is ModifyStatsEffect { Power: 2, Toughness: 0, DurationText: "until end of turn" },
            Immediate.FirstStrike => effects[0] is GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0, Keywords: [MagicKeywords.FirstStrike] },
            Immediate.Flying => effects[0] is GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0, Keywords: [MagicKeywords.Flying] },
            _ => false,
        });
    internal static TriggeredAbility Trigger(CardDefinition definition) => new(definition.Id + TriggerSuffix,
        definition.Name, TriggerType.OnTurnStart, [], [], [new DrawCardsEffect(1)], DrawText,
        needsOnBattlefield: false, step: nameof(MagicPhase.Upkeep));
    // The delayed draw is the same program for every card that creates one (CR 603.7a), so its shape alone identifies it.
    internal static bool IsDelayedTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability.Id == definition.Id + TriggerSuffix && ability.Name == definition.Name && ability.Text == DrawText
        && ability.Trigger == TriggerType.OnTurnStart && ability.Step == nameof(MagicPhase.Upkeep)
        && !ability.NeedsOnBattlefield && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Conditions.Count == 0 && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }];
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptNextUpkeepCantrip(MagicCardPool pool, CardDefinition definition)
    {
        if (!NextUpkeepCantripRecipe.Matches(definition)) return false;
        var price = NextUpkeepCantripRecipe.PriceOf(definition.Name);
        return definition.Keywords.Count == 0 && definition.Abilities.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
            && NextUpkeepCantripRecipe.HasExpectedTargets(definition, pool.TargetsEntryOf(definition.Id))
            && NextUpkeepCantripRecipe.HasExpectedTargets(definition, pool.GetTargetSpecs(definition))
            && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
            && spell.Id == definition.Id + ":spell" && spell.Name == definition.Name && spell.Text == definition.OracleText
            && !spell.IsManaAbility && spell.CanActivateOnSelf && spell.Activation.Count == 0
            && NextUpkeepCantripRecipe.HasExpectedTargets(definition, spell.Targets)
            && NextUpkeepCantripRecipe.HasExpectedEffects(definition, spell.Effects)
            && PriceMatches(pool, definition, spell, price.Value, price.Colors);
    }
}
