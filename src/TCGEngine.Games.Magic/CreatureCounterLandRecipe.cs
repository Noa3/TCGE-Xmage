// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Two whole land programs that share an untargeted creature-counter effect.</summary>
internal static class CreatureCounterLandRecipe
{
    private const string Temple = "Abandoned Air Temple";
    private const string Township = "Gavony Township";
    private const string BasicEntry = "This land enters tapped unless you control a basic land.";
    private const string WhiteMana = "{T}: Add {W}.";
    private const string ColorlessMana = "{T}: Add {C}.";
    private const string CounterInstruction = "Put a +1/+1 counter on each creature you control.";
    private const string TempleGrowth = "{3}{W}, {T}: " + CounterInstruction;
    private const string TownshipGrowth = "{2}{G}{W}, {T}: " + CounterInstruction;
    private const string ManaSuffix = ":tap_mana";
    private const string CounterSuffix = ":tap_creature_counters";

    internal static bool Knows(string name) => name is Temple or Township;

    private static bool Matches(string name, IReadOnlyList<string> types, string text)
    {
        if (types is not [MagicCardTypes.Land]) return false;
        var clauses = text.Replace("{tap}", "{T}", StringComparison.Ordinal).Split('$', StringSplitOptions.TrimEntries);
        return name switch
        {
            Temple => clauses is [BasicEntry, WhiteMana, TempleGrowth],
            Township => clauses is [ColorlessMana, TownshipGrowth],
            _ => false,
        };
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !Matches(card.Name, card.Types, card.OracleText)) return new([], [card.OracleText], []);
        var temple = card.Name == Temple;
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, temple ? "Add {W}" : "Add {C}", [new TapCost()], [],
                [new AddManaEffect(temple ? MagicColors.White : MagicColors.Colorless)], temple ? WhiteMana : ColorlessMana, isManaAbility: true),
            new ActivatedAbility(card.Id + CounterSuffix, CounterInstruction,
                [temple ? new MagicManaCost(new(3, [MagicColors.White])) : new MagicManaCost(new(2, [MagicColors.Green, MagicColors.White])),
                    new TapCost()], [], [new PutCounterOnControlledCreaturesEffect()], temple ? TempleGrowth : TownshipGrowth)
        ], [], []);
    }

    private static bool Matches(CardDefinition definition) => definition.PrintedManaCost == string.Empty
        && definition.ManaValue == 0 && definition.Costs.Count == 0 && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText && Matches(definition.Name, definition.Types, definition.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition) || MagicCardPool.StaticEffectsOf(definition).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || pool.CostsEntryOf(definition.Id).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.SpellEntryOf(definition.Id) is not null
            || pool.GetAbilities(definition) is not [ActivatedAbility mana, ActivatedAbility growth]) return false;
        var temple = definition.Name == Temple;
        return mana.Id == definition.Id + ManaSuffix && mana.Text == (temple ? WhiteMana : ColorlessMana)
            && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
            && mana.Effects is [AddManaEffect { Amount: 1 } production] && production.Color == (temple ? MagicColors.White : MagicColors.Colorless)
            && growth.Id == definition.Id + CounterSuffix && growth.Text == (temple ? TempleGrowth : TownshipGrowth)
            && !growth.IsManaAbility && growth.CanActivateOnSelf && growth.Targets.Count == 0 && growth.Activation.Count == 0
            && growth.Costs is [MagicManaCost payment, TapCost]
            && (temple ? payment.Cost is { Value: 3, Colors: [MagicColors.White] }
                : payment.Cost is { Value: 2, Colors: [MagicColors.Green, MagicColors.White] })
            && growth.Effects is [PutCounterOnControlledCreaturesEffect { Amount: 1 }];
    }

    internal static bool EntersTapped(MatchState state, CardInstance entering) => state.Cards.GetDefinition(entering.Id) is { Name: Temple } definition
        && Matches(definition) && MagicRules.CountCurrentLands(state, entering.Controller, basicLandType: null, basicOnly: true) == 0;
}

/// <summary>Each current creature controlled by the resolving spell or ability's controller receives +1/+1 counters.</summary>
internal sealed class PutCounterOnControlledCreaturesEffect : EffectComponent
{
    internal PutCounterOnControlledCreaturesEffect(int amount = 1) => Amount = amount is 1 or 2
        ? amount : throw new ArgumentOutOfRangeException(nameof(amount));

    internal int Amount { get; }
    public override string Id => Amount == 1 ? "controlled_creature_counter:+1/+1" : "controlled_creature_counter:+1/+1:2";
    public override string Describe() => Amount == 1 ? "put a +1/+1 counter on each creature you control"
        : "put two +1/+1 counters on each creature you control";

    public override void Resolve(EffectContext ctx)
    {
        // Determine the complete group during resolution. Counter events are recorded by the runtime;
        // no priority or state-based action intervenes between recipients.
        var recipients = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).Select(card => card.Id).ToArray();
        foreach (var id in recipients)
            ctx.Runtime.AddCounter(id, MagicCounters.PlusOnePlusOne, Amount);
    }
}
