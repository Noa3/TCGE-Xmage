// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy target artifact with converted mana cost X. It can't be
/// regenerated. Detonate deals X damage to that artifact's controller."
/// (Detonate): the artifact's mana value must equal the announced X, which
/// no cast-time target spec can see, so the artifact is chosen on resolution
/// (a moment later than CR 601.2c puts the choice, with the same legal
/// recipients at that moment). The announced-X machinery cannot own it (its
/// wrapper cannot suspend for this choice), so the recipe admits the cost in
/// the shared gates instead. Destroying and burning run as the follow-up.
/// </summary>
internal static class DetonateRecipe
{
    internal const string Text =
        "Destroy target artifact with converted mana cost X. It can't be regenerated. Detonate deals X damage to that artifact's controller.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Text)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

internal sealed class DetonateChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "detonate:choose-artifact";
    public override string Describe() =>
        "destroy target artifact with mana value X; it can't be regenerated; deals X damage to that artifact's controller";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose an artifact with mana value X to destroy.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var x = XValue.TryRead(resolution.ChosenModes, out var announced) ? announced : 0;
        return state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)
                && MagicPermanentManaValue.Of(state, card) == x)
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();
    }

    internal override int MinSelections(int options) => 0;

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : [new DetonateApplyEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Destroys the chosen artifact without regeneration and burns its controller (the choice's follow-up).</summary>
internal sealed class DetonateApplyEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"detonate:destroy:{Selected}";
    public override string Describe() => "destroy that artifact; it can't be regenerated; deal X damage to its controller";

    public override void Resolve(EffectContext context)
    {
        if (!long.TryParse(Selected, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var target = new CardInstanceId(value);
        if (context.State.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var x = XValue.TryRead(context.Resolution.ChosenModes, out var announced) ? announced : 0;
        var victimController = card.Controller;
        context.Runtime.DestroyPermanent(target, "Detonate", allowRegeneration: false);
        if (victimController.IsValid && context.State.TryGetPlayer(victimController, out var victim) && !victim.HasLost && x > 0)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, victimController, x));
        context.Log(FormattableString.Invariant($"Detonate destroys {MagicCardNames.Name(context, card)} and deals {x} damage to its controller."));
    }
}
