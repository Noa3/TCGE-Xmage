// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly TargetSpec Batch52OwnPermanent = new("target permanent you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser);

    private static readonly TargetSpec Batch52OtherPermanent = new("target permanent you don't control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller != chooser);

    private static bool IsBatch52SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch52Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch52SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var raw = program.Trim();
        var text = raw.StartsWith("Domain - ", StringComparison.Ordinal) ? raw["Domain - ".Length..] : raw;
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Return target permanent you control and target permanent you don't control to their owners' hands.")
        {
            ability = Program([Batch52OwnPermanent, Batch52OtherPermanent], [new ReturnTwoPermanentsToOwnersHandsEffect()]);
            return true;
        }
        if (text == "Until end of turn, creatures you control gain trample and get +1/+1 for each basic land type among lands you control.")
        {
            ability = Program([], [new DomainControlledCreaturesTrampleBoostEffect()]);
            return true;
        }
        if (text == "Vampire creatures you control get +2/+0 and gain first strike until end of turn.")
        {
            ability = Program([], [new ControlledSubtypeBoostKeywordEffect("Vampire", 2, 0, MagicKeywords.FirstStrike)]);
            return true;
        }
        if (text == $"{definition.Name} deals 2 damage to each attacking creature and 1 damage to you and each creature you control.")
        {
            ability = Program([], [new HailStormDamageEffect()]);
            return true;
        }
        if (text == $"{definition.Name} deals 4 damage to target creature and each other creature with the same name as that creature.")
        {
            ability = Program([MagicTargets.Creature], [new HomingLightningDamageEffect()]);
            return true;
        }
        if (text == "Each creature you control gets +3/+3 until end of turn and must be blocked this turn if able.")
        {
            ability = Program([], [new ControlledCreaturesBoostAndMustBeBlockedEffect(3, 3)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Until end of turn, creatures you control gain trample and get +1/+1 for each basic land type among lands
/// you control." (Tromp the Domains): the domain count is read as the spell resolves.</summary>
internal sealed class DomainControlledCreaturesTrampleBoostEffect : EffectComponent
{
    public override string Id => "domain-controlled-creatures-trample-boost";
    public override string Describe() => "your creatures gain trample and get +1/+1 for each basic land type among lands you control until end of turn";

    public override void Resolve(EffectContext context)
    {
        var domain = MagicBasicLands.All.Count(type => MagicRules.CountCurrentLands(context.State, context.Controller, type) > 0);
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray();
        foreach (var creature in creatures)
        {
            if (domain > 0) new ModifyStatsEffect(domain, domain, "until end of turn").ApplyTo(context, creature);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, MagicKeywords.Trample, context.State.TurnNumber);
        }
        context.Log($"Your creatures gained trample and get +{domain}/+{domain} until end of turn.");
    }
}

/// <summary>"&lt;subtype&gt; creatures you control get +P/+T and gain &lt;keyword&gt; until end of turn." (Vampiric Fury).</summary>
internal sealed class ControlledSubtypeBoostKeywordEffect(string subtype, int power, int toughness, string keyword) : EffectComponent
{
    internal string Subtype { get; } = subtype;
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string Keyword { get; } = keyword;
    public override string Id => $"controlled-subtype-boost-keyword:{Subtype}:{Power}:{Toughness}:{Keyword}";
    public override string Describe() => $"your {Subtype} creatures get {Power:+0;-0}/{Toughness:+0;-0} and gain {Keyword} until end of turn";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && MagicRules.HasCurrentSubtype(context.State, card.Id, Subtype)).ToArray();
        foreach (var creature in creatures)
        {
            new ModifyStatsEffect(Power, Toughness, "until end of turn").ApplyTo(context, creature);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, Keyword, context.State.TurnNumber);
        }
        context.Log($"{creatures.Length} {Subtype} creature(s) got {Power:+0;-0}/{Toughness:+0;-0} and {Keyword} until end of turn.");
    }
}

/// <summary>"Hail Storm deals 2 damage to each attacking creature and 1 damage to you and each creature you control."</summary>
internal sealed class HailStormDamageEffect : EffectComponent
{
    public override string Id => "hail-storm";
    public override string Describe() => "deal 2 damage to each attacking creature and 1 damage to you and each creature you control";

    public override void Resolve(EffectContext context)
    {
        var amounts = new Dictionary<CardInstanceId, int>();
        foreach (var card in context.State.Battlefields)
        {
            var damage = 0;
            if (card.IsAttacking) damage += 2;
            if (card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)) damage += 1;
            if (damage > 0) amounts[card.Id] = damage;
        }
        foreach (var group in amounts.GroupBy(pair => pair.Value))
            MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, context.Resolution.Source,
                group.Select(pair => pair.Key).ToArray(), group.Key, "Hail Storm");
        context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, context.Controller, 1));
        context.Log("Hail Storm dealt 2 damage to each attacking creature and 1 damage to its controller and their creatures.");
    }
}

/// <summary>"Homing Lightning deals 4 damage to target creature and each other creature with the same name as that creature."</summary>
internal sealed class HomingLightningDamageEffect : EffectComponent
{
    public override string Id => "homing-lightning";
    public override string Describe() => "deal 4 damage to target creature and each other creature with the same name as that creature";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        var name = context.State.Cards.GetDefinition(target.Id).Name;
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && string.Equals(context.State.Cards.GetDefinition(card.Id).Name, name, StringComparison.Ordinal))
            .Select(card => card.Id).ToArray();
        MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, context.Resolution.Source, victims, 4, "Homing Lightning");
        context.Log($"Homing Lightning dealt 4 damage to {victims.Length} creature(s) named {name}.");
    }
}

/// <summary>"Each creature you control gets +3/+3 until end of turn and must be blocked this turn if able." (Joraga Invocation).</summary>
internal sealed class ControlledCreaturesBoostAndMustBeBlockedEffect(int power, int toughness) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    public override string Id => $"controlled-creatures-boost-and-must-be-blocked:{Power}/{Toughness}";
    public override string Describe() => $"your creatures get {Power:+0;-0}/{Toughness:+0;-0} until end of turn and must be blocked this turn if able";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray();
        foreach (var creature in creatures)
        {
            new ModifyStatsEffect(Power, Toughness, "until end of turn").ApplyTo(context, creature);
            var mark = new TurnBoundEffect(LureRequirement.MustBeBlockedThisTurnKind, null, context.State.TurnNumber);
            if (!creature.TurnBound.Contains(mark)) creature.TurnBound.Add(mark);
        }
        context.Log($"{creatures.Length} creature(s) got {Power:+0;-0}/{Toughness:+0;-0} and must be blocked this turn if able.");
    }
}

/// <summary>"Return target permanent you control and target permanent you don't control to their owners' hands."
/// (Aether Tradewinds): both targets are returned to their owners' hands.</summary>
internal sealed class ReturnTwoPermanentsToOwnersHandsEffect : EffectComponent
{
    public override string Id => "return-two-permanents-owners-hands";
    public override string Describe() => "return target permanent you control and target permanent you don't control to their owners' hands";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.Resolution.Targets)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        }
    }
}
