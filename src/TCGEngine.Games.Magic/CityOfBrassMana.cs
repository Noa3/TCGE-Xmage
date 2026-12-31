// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CityOfBrassMana
{
    internal static bool CompleteText(string text)
    {
        var fields = text.Trim().Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 2
            && fields[0] is "Whenever City of Brass becomes tapped, it deals 1 damage to you." or "Whenever this land becomes tapped, it deals 1 damage to you."
            && fields[1] is "{T}: Add one mana of any color." or "{tap}: Add one mana of any color.";
    }
    internal static IReadOnlyList<ICardAbility>? Read(XmageCard card)
    {
        if (card.Name != "City of Brass" || card.ManaCost != "" || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land }) || !CompleteText(card.OracleText)) return null;
        var fields = card.OracleText.Trim().Split('$', StringSplitOptions.TrimEntries);
        return new ICardAbility[] {
            new TriggeredAbility(card.Id + ":tapped_damage", "City of Brass damage", TriggerType.OnTapped, Array.Empty<ICost>(), Array.Empty<ITargetSpec>(),
                new IEffect[] { new DamagePlayerEffect(1) }, fields[0], new ICondition[] { new TappedAsItselfCondition() }),
            new ActivatedAbility(card.Id + ":tap_mana", "Add colored mana", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddAnyManaEffect() }, fields[1], isManaAbility: true)
        };
    }
    internal static bool IsDamageTrigger(CardDefinition definition, TriggeredAbility ability) =>
        definition.Name == "City of Brass" && CompleteText(definition.OracleText)
        && ability.Id == definition.Id + ":tapped_damage" && ability.Trigger == TriggerType.OnTapped
        && ability.Text == definition.OracleText.Trim().Split('$', StringSplitOptions.TrimEntries)[0]
        && ability.Targets.Count == 0 && ability.Costs.Count == 0 && ability.NeedsOnBattlefield && ability.Step == ""
        && ability.Conditions is [TappedAsItselfCondition] && ability.Effects is [DamagePlayerEffect { Amount: 1, Who: null }];
}

public sealed class TappedAsItselfCondition : IEventAwareCondition
{
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(context.Resolution.Source);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this permanent became tapped";
}

public sealed partial class MagicRules
{
    public void OnCardTapped(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield } tapped) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnTapped, "A permanent became tapped.", new[] { card }))
            // "That land's controller" (Kudzu) is asked after the land is gone: the event remembers who controlled it.
            _waitingTriggers.Add(pending.Ability.Effects.Any(effect => effect is KudzuReattachChoiceEffect)
                ? pending with { EventController = new EventController(tapped.Controller, card) } : pending);
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptCityOfBrass(MagicCardPool pool, CardDefinition definition)
    {
        if (!CityOfBrassMana.CompleteText(definition.OracleText) || !TextEquals(definition, definition.OracleText.Trim())
            || !definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }) || definition.PrintedManaCost != ""
            || definition.ManaValue != 0 || definition.ManaColors.Count != 0 || definition.Keywords.Count != 0
            || definition.Abilities.Count != 0 || definition.Costs.Count != 0 || definition.Stats.Power != 0 || definition.Stats.Toughness != 0
            || definition.Stats.Extra.Count != 0 || pool.SpellEntryOf(definition.Id) is not null || pool.CostsEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetAbilities(definition) is not [TriggeredAbility trigger, ActivatedAbility mana]) return false;
        return CityOfBrassMana.IsDamageTrigger(definition, trigger)
            && mana.Id == definition.Id + ":tap_mana" && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Activation.Count == 0
            && mana.Targets.Count == 0 && mana.Costs is [TapCost] && mana.Effects is [AddAnyManaEffect { Amount: 1 } output]
            && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours)
            && mana.Text == definition.OracleText.Trim().Split('$', StringSplitOptions.TrimEntries)[1];
    }
}
