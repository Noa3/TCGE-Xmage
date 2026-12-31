// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Emeria Shepherd: "Landfall — Whenever a land enters the battlefield under your control, you may return target nonland
/// permanent card from your graveyard to your hand. If that land is a Plains, you may return that nonland permanent card to the
/// battlefield instead." The card is targeted as the trigger is put on the stack (CR 603.3d); on resolution its controller picks
/// hand, battlefield (offered only when the land that entered is a Plains, CR 608.2h: as it is now, or as it last existed on the
/// battlefield) or neither (both instructions are "you may").
/// </summary>
internal static class EmeriaShepherdRecipe
{
    internal const string Name = "Emeria Shepherd";

    private const string Body = "you may return target nonland permanent card from your graveyard to your hand. If that land is a Plains, you may return that nonland permanent card to the battlefield instead.";

    /// <summary>"target nonland permanent card in your graveyard": a card (not a token) its chooser owns.</summary>
    internal static readonly TargetSpec Target = new("target nonland permanent card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser && state.Cards.GetDefinition(id) is var definition
            && MagicCardTypes.IsPermanent(definition.Types) && !definition.HasType(MagicCardTypes.Land));

    internal static TargetedBody? Read(string body, string cardName) =>
        cardName == Name && body.Trim() is var text && (text == Body || "you may " + text == Body)
            ? new TargetedBody(Target, [new EmeriaShepherdReturnEffect()])
            : null;
}

/// <summary>The resolution question of Emeria Shepherd's landfall: hand, battlefield (that land is a Plains) or neither. The
/// landfall collector records the land that entered as the event object (IEventPlayerEffect), as for Oran-Rief Hydra.</summary>
internal sealed class EmeriaShepherdReturnEffect : ResolutionChoiceEffect, IEventPlayerEffect
{
    internal const string Hand = "hand";
    internal const string Battlefield = "battlefield";
    internal const string Neither = "neither";

    public override string Id => "emeria-shepherd-return";

    public override string Describe() =>
        "you may return target nonland permanent card from your graveyard to your hand; if that land is a Plains, you may return it to the battlefield instead";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return the target card from your graveyard to your hand, to the battlefield (that land is a Plains), or neither?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        // CR 608.2b: a target that left the graveyard is illegal, and the ability does nothing.
        if (resolution.Targets is not [var target] || !EmeriaShepherdRecipe.Target.IsLegalTarget(state, target, chooser)) return [];
        return LandIsPlains(state, resolution)
            ? [new(Hand, "Return it to your hand"), new(Battlefield, "Return it to the battlefield"), new(Neither, "Do neither")]
            : [new(Hand, "Return it to your hand"), new(Neither, "Do neither")];
    }

    // "that land": the land whose entry triggered the ability, as it is now or as it last existed on the battlefield.
    private static bool LandIsPlains(MatchState state, AbilityResolution resolution)
    {
        if (resolution.EventController is not { Object: var land } || !land.IsValid || state.Cards.TryGet(land) is not { } card) return false;
        return card.Zone.Kind == ZoneKind.Battlefield
            ? MagicRules.HasCurrentSubtype(state, land, "Plains")
            : state.Cards.GetDefinition(land).Types.Any(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("Plains", StringComparer.Ordinal));
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => selected switch
    {
        [Hand] => [new ReturnToHandEffect { ToController = true }],
        [Battlefield] => [new ReanimateTargetEffect(EmeriaShepherdRecipe.Target)],
        _ => [],
    };
}
