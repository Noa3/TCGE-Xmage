// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool IsBatch58SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch58Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch58SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Prevent all damage one or two target creatures would deal this turn.")
        {
            ability = Program([new UpToTargetsSpec(MagicTargets.Creature, 2, 1)], [new PreventAllDamageByTargetCreaturesEffect()]);
            return true;
        }
        if (text == "Prevent all damage that would be dealt this turn to up to two target creatures.")
        {
            ability = Program([new UpToTargetsSpec(MagicTargets.Creature, 2, 0)], [new PreventAllDamageToTargetCreaturesEffect()]);
            return true;
        }
        if (text == $"{definition.Name} deals 2 damage to each white creature and each player who controls a white creature.")
        {
            ability = Program([], [new DisorderDamageEffect()]);
            return true;
        }
        if (text == "Target player mills cards equal to your life total.")
        {
            ability = Program([new PlayerTargetSpec()], [new MillTargetPlayerByControllerLifeEffect()]);
            return true;
        }
        return false;
    }
}

/// <summary>"Prevent all damage one or two target creatures would deal this turn." (Soul Parry).</summary>
internal sealed class PreventAllDamageByTargetCreaturesEffect : EffectComponent
{
    public override string Id => "prevent-all-damage-by-target-creatures";
    public override string Describe() => "prevent all damage one or two target creatures would deal this turn";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.Resolution.Targets)
            if (context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card)
                PreventAllDamageBySource.Mark(card, context.State.TurnNumber);
        context.Log("All damage from the chosen creatures is prevented this turn.");
    }
}

/// <summary>"Prevent all damage that would be dealt this turn to up to two target creatures." (Redeem).</summary>
internal sealed class PreventAllDamageToTargetCreaturesEffect : EffectComponent
{
    internal const string Kind = "magic.prevent-all-damage-to-target-this-turn";
    public override string Id => "prevent-all-damage-to-target-creatures";
    public override string Describe() => "prevent all damage that would be dealt this turn to up to two target creatures";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.Resolution.Targets)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            if (!card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == context.State.TurnNumber))
                card.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
        }
        context.Log("All damage to the chosen creatures is prevented this turn.");
    }

    internal static bool Prevents(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);
}

/// <summary>"Disorder deals 2 damage to each white creature and each player who controls a white creature."</summary>
internal sealed class DisorderDamageEffect : EffectComponent
{
    public override string Id => "disorder-damage-white-creatures-and-controllers";
    public override string Describe() => "deal 2 damage to each white creature and each player who controls a white creature";

    public override void Resolve(EffectContext context)
    {
        var whiteCreatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && MagicRules.HasCurrentColor(context.State, card.Id, "white")).ToArray();
        var controllers = whiteCreatures.Select(card => card.Controller).Distinct().ToArray();
        if (whiteCreatures.Length > 0)
            MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, context.Resolution.Source,
                whiteCreatures.Select(card => card.Id).ToArray(), 2, "Disorder");
        foreach (var player in controllers)
            if (context.State.TryGetPlayer(player, out var state) && !state.HasLost)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, 2));
        context.Log($"Disorder dealt 2 damage to {whiteCreatures.Length} white creature(s) and {controllers.Length} player(s).");
    }
}

/// <summary>"Target player mills cards equal to your life total." (Space-Time Anomaly).</summary>
internal sealed class MillTargetPlayerByControllerLifeEffect : EffectComponent
{
    public override string Id => "mill-target-player-equal-controller-life";
    public override string Describe() => "target player mills cards equal to your life total";

    internal static CardInstanceId[] TopCards(MatchState state, PlayerId target, PlayerId controller)
    {
        var count = Math.Max(0, state.Player(controller).Life);
        return state.Zone(ZoneId.Of(ZoneKind.Library, target)).Order.Take(count).ToArray();
    }

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var cards = TopCards(context.State, target.Id, context.Controller);
        if (cards.Length > 0) context.Runtime.MillCardsTogether(target.Id, cards);
        context.Log($"{target.Id} mills {cards.Length} card(s).");
    }
}
