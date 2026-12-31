// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete common Thunder Junction Desert cycle and its exact reprints.</summary>
internal static class ThunderJunctionDesertRecipe
{
    private const string ManaSuffix = ":tap_mana", TriggerSuffix = ":entry_opponent_damage";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Pairs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Abraded Bluffs"] = (MagicColors.Red, MagicColors.White),
            ["Bristling Backwoods"] = (MagicColors.Red, MagicColors.Green),
            ["Creosote Heath"] = (MagicColors.Green, MagicColors.White),
            ["Eroded Canyon"] = (MagicColors.Blue, MagicColors.Red),
            ["Festering Gulch"] = (MagicColors.Black, MagicColors.Green),
            ["Forlorn Flats"] = (MagicColors.White, MagicColors.Black),
            ["Jagged Barrens"] = (MagicColors.Black, MagicColors.Red),
            ["Lonely Arroyo"] = (MagicColors.White, MagicColors.Blue),
            ["Lush Oasis"] = (MagicColors.Green, MagicColors.Blue),
            ["Soured Springs"] = (MagicColors.Blue, MagicColors.Black),
        };

    internal static bool Knows(string name) => Pairs.ContainsKey(name);

    private static bool Matches(string name, IReadOnlyList<string> types, string oracle,
        out string[] fields, out (MagicColors First, MagicColors Second) pair)
    {
        fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        return Pairs.TryGetValue(name, out pair) && types is [MagicCardTypes.Land, "Desert"]
            && fields is [var entry, var trigger, var mana] && LandEntryRules.IsTappedClause(name, types, entry)
            && (trigger == $"When {name} enters the battlefield, it deals 1 damage to target opponent."
                || trigger == "When this land enters, it deals 1 damage to target opponent.")
            && mana == $"{{T}}: Add {{{pair.First.Letter()}}} or {{{pair.Second.Letter()}}}.";
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost != string.Empty || card.Power != string.Empty || card.Toughness != string.Empty || card.Loyalty is not null
            || !Matches(card.Name, card.Types, card.OracleText, out var fields, out var pair))
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(pair.First, pair.Second)], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + TriggerSuffix, card.Name, TriggerType.OnEnterBattlefield,
                [], [new PlayerTargetSpec(opponentsOnly: true)], [new EntryDamageToOpponentEffect()], fields[1])
        ], [], []);
    }

    internal static bool IsTrigger(TriggeredAbility trigger) => trigger.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && trigger.Trigger == TriggerType.OnEnterBattlefield && trigger.NeedsOnBattlefield && trigger.Step.Length == 0
        && trigger.Conditions.Count == 0 && trigger.Costs.Count == 0
        && trigger.Targets is [PlayerTargetSpec { OpponentsOnly: true }] && trigger.Effects is [EntryDamageToOpponentEffect];

    private static bool DefMatches(CardDefinition card, out string[] fields, out (MagicColors First, MagicColors Second) pair) =>
        Matches(card.Name, card.Types, card.OracleText, out fields, out pair)
        && card.PrintedManaCost == string.Empty && card.RulesText == card.OracleText && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => DefMatches(card, out var fields, out _)
        && IsTrigger(trigger) && trigger.Id == card.Id + TriggerSuffix && trigger.Text == fields[1];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => DefMatches(card, out var fields, out var pair)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility trigger]
        && IsTrigger(trigger) && trigger.Id == card.Id + TriggerSuffix && trigger.Text == fields[1]
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[2] && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Activation.Count == 0 && mana.Costs is [TapCost] && mana.Targets.Count == 0
        && mana.Effects is [AddManaOfEitherEffect output] && output.First == pair.First && output.Second == pair.Second;
}

internal sealed class EntryDamageToOpponentEffect : EffectComponent
{
    public override string Id => "entry-damage-to-opponent:1";
    public override string Describe() => "deal 1 damage to the targeted opponent";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is { HasLost: false } opponent)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, opponent.Id, 1));
    }
}
