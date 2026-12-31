// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you cast a spell, if mana from a Treasure was spent to cast it, this Class deals damage
/// equal to that spell's mana value to each opponent." (Alchemist's Talent level 3): the intervening
/// condition reads the cast's recorded spent restrictions (SpentManaEntry), which the treasure mana
/// marker pool writes when its mana is taken.
 /// </summary>
internal static class TreasureCastTriggers
{
    private const string Head = "Whenever you cast a spell, if mana from a Treasure was spent to cast it, ";
    private const string Body = "this Class deals damage equal to that spell's mana value to each opponent.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (!text.StartsWith(Head, StringComparison.Ordinal) || text[Head.Length..] != Body) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", Head.TrimEnd(' ', ','), TriggerType.OnSpellCast, [], [],
            [new CastSpellManaValueDamageEffect()], text,
            [new SpellCasterCondition(SpellCastWatcher.You), new CastWithTreasureManaCondition()],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Effects: [CastSpellManaValueDamageEffect] }
        && ability.Conditions.Count == 2
        && ability.Conditions[0] is SpellCasterCondition { Watcher: SpellCastWatcher.You }
        && ability.Conditions[1] is CastWithTreasureManaCondition
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>"Mana from a Treasure was spent to cast it": the cast's recorded restrictions include the treasure marker.</summary>
internal sealed class CastWithTreasureManaCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) =>
        context.Resolution.EventController?.Object is { } spell && SpentTreasure(context.State, spell);

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var spell] && SpentTreasure(context.State, spell);

    private static bool SpentTreasure(MatchState state, CardInstanceId spell) =>
        state.Cards.TryGet(spell) is { } card
        && SpentManaEntry.RecordedRestrictions(card).Contains("treasure", StringComparer.Ordinal);

    public string Describe() => "mana from a Treasure was spent to cast it";
}

/// <summary>"This Class deals damage equal to that spell's mana value to each opponent."</summary>
internal sealed class CastSpellManaValueDamageEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "cast-spell-mana-value-damage";

    public override string Describe() => "deals damage equal to that spell's mana value to each opponent";

    public override void Resolve(EffectContext context)
    {
        var caster = EventPlayer.Of(context) ?? context.Controller;
        var spell = context.Resolution.EventController?.Object is { IsValid: true } chosen
            ? chosen : context.Resolution.Source;
        if (context.State.Cards.TryGet(spell) is not { } spellCard) return;
        var amount = context.State.Cards.GetDefinition(spellCard.Id).ManaValue;
        if (amount <= 0) return;
        foreach (var opponent in context.State.OpponentsOf(caster))
            if (!opponent.HasLost)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, caster, opponent.Id, amount));
    }
}
