// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target player searches their library for a basic land card and puts it onto the battlefield tapped.
/// Then that player shuffles their library." (Fertilid): the player target answers the search question
/// (the PartnerSearchEffect pattern) and may find nothing only when no basic land is there.
/// </summary>
internal sealed class TargetPlayerSearchBasicLandTappedEffect : ResolutionChoiceEffect
{
    public override string Id => "target-player-search-basic-land-tapped";
    public override string Describe() => "target player searches their library for a basic land card and puts it onto the battlefield tapped, then shuffles";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Search your library for a basic land card and put it onto the battlefield tapped, then shuffle.";
    internal override int MinSelections(int options) => options > 0 ? 1 : 0;
    internal override bool LooksAtLibrary => true;

    internal override PlayerId? ChooserOf(AbilityResolution resolution) => resolution.PlayerTargets is [var target] ? target : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => state.Cards.GetDefinition(id) is { } definition
                && definition.HasType(MagicCardTypes.Land) && definition.HasType("Basic"))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void NoOptions(EffectContext context)
    {
        if (ChooserOf(context.Resolution) is { } chooser) context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, chooser));
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var option] && state.Cards.TryGet(CardOf(option)) is { Zone.Kind: ZoneKind.Library } card && card.Owner == controller)
            runtime.MoveCardToBattlefieldTapped(card.Id);
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }
}
