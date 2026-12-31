// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole spells that put a fixed number of counters on each controlled creature.</summary>
internal static class ControlledCreatureCounterSpellRecipe
{
    private const string One = "Put a +1/+1 counter on each creature you control.";
    private const string Two = "Put two +1/+1 counters on each creature you control.";
    private const string PledgeText = One + " You gain 1 life for each creature you control.";
    private sealed record Program(string PrintedCost, MagicMana.ManaCost Cost, string Text, int Amount,
        string Type = MagicCardTypes.Sorcery, bool GainLife = false);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Titania's Boon"] = new("{3}{G}", new(3, [MagicColors.Green]), One, 1),
        ["Inspiring Roar"] = new("{3}{W}", new(3, [MagicColors.White]), One, 1),
        ["Basri's Solidarity"] = new("{1}{W}", new(1, [MagicColors.White]), One, 1),
        ["Strength of the Pack"] = new("{4}{G}{G}", new(4, [MagicColors.Green, MagicColors.Green]), Two, 2),
        ["Pledge of Unity"] = new("{1}{G}{W}", new(1, [MagicColors.Green, MagicColors.White]), PledgeText, 1,
            Type: MagicCardTypes.Instant, GainLife: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool Matches(CardDefinition definition, Program program) => definition.Types is [var type] && type == program.Type
        && definition.PrintedManaCost == program.PrintedCost && definition.OracleText == program.Text
        && definition.RulesText == program.Text && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0;

    private static bool MatchesCost(MagicMana.ManaCost cost, Program program) => cost.Value == program.Cost.Value
        && cost.Colors.SequenceEqual(program.Cost.Colors);

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!Programs.TryGetValue(definition.Name, out var program) || !Matches(definition, program)
            || cost is not { } parsed || !MatchesCost(parsed, program)) return null;
        var counters = new PutCounterOnControlledCreaturesEffect(program.Amount);
        IEffect[] effects = program.GainLife ? [counters, new ChangeLifeEffect(new CountCreaturesYouControl())] : [counters];
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(parsed)], [], effects, program.Text);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Programs.TryGetValue(definition.Name, out var program) && Matches(definition, program)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MatchesCost(pool.GetManaCost(definition), program)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == program.Text
        && spell.Costs is [MagicManaCost price] && MatchesCost(price.Cost, program)
        && (program.GainLife
            ? spell.Effects is [PutCounterOnControlledCreaturesEffect { Amount: 1 },
                ChangeLifeEffect { Value: CountCreaturesYouControl { Kind: MagicFilter.PermanentKind.Creature }, Who: null }]
            : spell.Effects is [PutCounterOnControlledCreaturesEffect counters] && counters.Amount == program.Amount);
}
