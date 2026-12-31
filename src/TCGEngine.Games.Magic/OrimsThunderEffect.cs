// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Kicker {R}. Destroy target artifact or enchantment. If Orim's Thunder was
/// kicked, it deals damage equal to that permanent's converted mana cost to
/// target creature." (Orim's Thunder): the artifact/enchantment is targeted
/// at cast; the creature is chosen on resolution only when kicked (a moment
/// later than CR 601.2c puts the choice, with the same legal recipients),
/// and takes damage equal to the destroyed permanent's mana value.
/// </summary>
internal static class OrimsThunderRecipe
{
    internal static string TextFor(string name) =>
        $"Destroy target artifact or enchantment. If {name} was kicked, it deals damage equal to that permanent's converted mana cost to target creature.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == TextFor(definition.Name));
}

internal sealed class OrimKickedChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "orims-thunder:kicked-creature-choice";
    public override string Describe() =>
        "if kicked, deal damage equal to that permanent's mana value to target creature";

    public override void Resolve(EffectContext context)
    {
        if (!Kicker.IsKicked(context.Resolution.ChosenModes)) return;
        base.Resolve(context);
    }

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a creature to deal damage to.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : [new OrimDamageEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Deals the destroyed permanent's mana value to the chosen creature (the kicked choice's follow-up).</summary>
internal sealed class OrimDamageEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"orims-thunder:damage:{Selected}";
    public override string Describe() => "deal damage equal to that permanent's mana value to the creature";

    public override void Resolve(EffectContext context)
    {
        if (!long.TryParse(Selected, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var creature = new CardInstanceId(value);
        if (context.State.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        if (context.Resolution.Targets.Count == 0) return;
        var first = context.Resolution.Targets[0];
        var amount = (int)MagicPermanentManaValue.Of(context.State, context.State.Cards.Get(first));
        if (amount <= 0) return;
        MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, context.Resolution.Source, creature, amount, "Orim's Thunder");
    }
}
