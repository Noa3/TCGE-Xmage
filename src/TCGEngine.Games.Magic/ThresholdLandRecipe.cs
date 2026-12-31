// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Odyssey pain lands with a separate, seven-card threshold activation.</summary>
internal static class ThresholdLandRecipe
{
    private const string Ring = "Barbarian Ring", Pit = "Cabal Pit", Garden = "Centaur Garden", Stadium = "Nomad Stadium",
        Coliseum = "Cephalid Coliseum";
    private const string ManaSuffix = ":tap_pain_mana", ThresholdSuffix = ":threshold_sacrifice";
    private const string UntilEndOfTurn = "until end of turn";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];
    private static readonly string[] ThresholdPrefixes = ["Threshold - ", "Threshold   ", "Threshold -- ", "Threshold — "];
    private static readonly string[] Restrictions = [" Activate this ability only if seven or more cards are in your graveyard.",
        " Activate only if seven or more cards are in your graveyard.", " Activate only if there are seven or more cards in your graveyard."];
    private static readonly DamageTargetSpec DamageTarget = new();
    private static readonly ICondition Threshold = new SevenGraveyardCards();
    private sealed record Program(MagicColors Color, string Body, string Label);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [Ring] = new(MagicColors.Red, "deals 2 damage to any target.", "Deal 2 damage to any target"),
        [Pit] = new(MagicColors.Black, "Target creature gets -2/-2 until end of turn.", "Target creature gets -2/-2 until end of turn"),
        [Garden] = new(MagicColors.Green, "Target creature gets +3/+3 until end of turn.", "Target creature gets +3/+3 until end of turn"),
        [Stadium] = new(MagicColors.White, "You gain 4 life.", "Gain 4 life"),
        [Coliseum] = new(MagicColors.Blue, "Target player draws three cards, then discards three cards.",
            "Target player draws three cards, then discards three cards"),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string text, Program program)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        var color = $"{{{program.Color.Letter()}}}";
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {color}. {name} deals 1 damage to you."
            || fields[0] == $"{tap}: Add {color}. This land deals 1 damage to you.")) return null;
        foreach (var prefix in ThresholdPrefixes)
            foreach (var tap in TapSymbols)
                foreach (var subject in new[] { name, "this land" })
                {
                    var header = $"{prefix}{color}, {tap}, Sacrifice {subject}: ";
                    if (!fields[1].StartsWith(header, StringComparison.Ordinal)) continue;
                    var body = fields[1][header.Length..];
                    if (Restrictions.Any(restriction => name == Ring
                        ? body == $"{name} {program.Body}{restriction}" || body == $"It {program.Body}{restriction}"
                        : body == program.Body + restriction)) return fields;
                }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        ITargetSpec[] targets = card.Name switch
        {
            Ring => [DamageTarget],
            Pit or Garden => [MagicTargets.Creature],
            Coliseum => [new PlayerTargetSpec()],
            _ => [],
        };
        IEffect[] effects = card.Name switch
        {
            Ring => [new DamageTargetEffect(2)],
            Pit => [new ModifyStatsEffect(-2, -2, UntilEndOfTurn)],
            Garden => [new ModifyStatsEffect(3, 3, UntilEndOfTurn)],
            Stadium => [new ChangeLifeEffect(4)],
            Coliseum => [new DrawTargetPlayerEffect(3), new DiscardEffect(3, "target player")],
            _ => throw new InvalidOperationException("Unknown threshold land program."),
        };
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, $"Add {{{program.Color.Letter()}}} and take 1 damage", [new TapCost()], [],
                [new PainManaEffect(program.Color, program.Color)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + ThresholdSuffix, program.Label,
                [new MagicManaCost(new MagicMana.ManaCost(0, [program.Color])), new TapCost(), new SacrificeCost(1)],
                targets, effects, fields[1], activation: [Threshold]),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.Costs.Count != 0 || card.ManaColors.Count != 0
            || card.Keywords.Count != 0 || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 } || card.RulesText != card.OracleText
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0 || pool.CostsEntryOf(card.Id).Count != 0
            || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility threshold]) return false;
        return mana.Id == card.Id + ManaSuffix && mana.Text == fields[0]
            && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
                Effects: [PainManaEffect { Choices: [var produced], Amount: 1, Damage: 1 }] } && produced == program.Color
            && threshold.Id == card.Id + ThresholdSuffix && threshold.Text == fields[1] && !threshold.IsManaAbility && threshold.CanActivateOnSelf
            && threshold.Costs is [MagicManaCost { Cost: { Value: 0, Colors: [var paid] } }, TapCost, SacrificeCost { Count: 1 }]
            && paid == program.Color && threshold.Activation is [SevenGraveyardCards]
            && (card.Name switch
            {
                Ring => threshold.Targets is [DamageTargetSpec { CreaturesOnly: false }]
                    && threshold.Effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 }, Preventable: true }],
                Pit => HasCreatureTarget(threshold) && threshold.Effects is [ModifyStatsEffect { Power: -2, Toughness: -2, DurationText: UntilEndOfTurn }],
                Garden => HasCreatureTarget(threshold) && threshold.Effects is [ModifyStatsEffect { Power: 3, Toughness: 3, DurationText: UntilEndOfTurn }],
                Stadium => threshold.Targets.Count == 0 && threshold.Effects is [ChangeLifeEffect { Value: StaticValue { Value: 4 }, Who: null }],
                Coliseum => IsTargetedDrawDiscardProgram(threshold),
                _ => false,
            });
    }

    internal static bool IsTargetedDrawDiscardProgram(ICardAbility? ability) =>
        ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Targets: [PlayerTargetSpec { OpponentsOnly: false }], Activation: [SevenGraveyardCards],
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Blue] } }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [DrawTargetPlayerEffect { Count: 3 }, DiscardEffect { Count: 3, Whom: "target player" }] }
        && ability.Id.EndsWith(ThresholdSuffix, StringComparison.Ordinal);

    private static bool HasCreatureTarget(ActivatedAbility ability) => ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature);

    private sealed class SevenGraveyardCards : ICondition
    {
        public bool IsMet(EffectContext context) => context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Count >= 7;
        public string Describe() => "there are seven or more cards in your graveyard";
    }
}
