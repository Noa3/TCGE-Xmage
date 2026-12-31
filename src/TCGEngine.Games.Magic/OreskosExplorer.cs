// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Search your library for up to X Plains cards, where X is the number of players who control
/// more lands than you. Reveal those cards, put them into your hand, then shuffle your library."
/// (Oreskos Explorer): X is counted against the controller's current land count at resolution;
/// up to X of the matching library cards (here: Plains) go to the hand, then the library shuffles.
/// </summary>
internal sealed class OreskosSearchEffect(string kind) : ResolutionChoiceEffect
{
    public override string Id => "oreskos-search:" + kind;
    public override string Describe() =>
        $"search your library for up to X {kind} cards, where X is the number of players who control more lands than you, put them into your hand, then shuffle";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Search your library for up to X {kind} cards, where X is the number of players who control more lands than you. Reveal those cards and put them into your hand, then shuffle your library.";
    internal override int MinSelections(int options) => 0;
    internal override bool LooksAtLibrary => true;

    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options)
    {
        var mine = MagicRules.CountCurrentLands(state, resolution.Controller, basicLandType: null);
        var ahead = state.Players.Count(player =>
            MagicRules.CountCurrentLands(state, player.Id, basicLandType: null) > mine);
        return Math.Min(ahead, options);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => state.Cards.GetDefinition(id) is { } definition
                && definition.HasType(MagicCardTypes.Land) && definition.HasType(kind))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void NoOptions(EffectContext context) =>
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var option in selected)
        {
            if (state.Cards.TryGet(CardOf(option)) is { Zone.Kind: ZoneKind.Library } card && card.Owner == controller)
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, controller));
        }
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }
}
