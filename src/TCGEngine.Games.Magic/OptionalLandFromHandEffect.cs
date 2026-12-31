// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A flat optional resolution choice, not a land play and not an effect target.</summary>
internal sealed class OptionalLandFromHandEffect(bool basicTapped = false, bool basicOnly = false) : EffectComponent
{
    internal const string BasicTappedPrompt = "You may put a basic land card from your hand onto the battlefield tapped.";
    internal const string BasicTappedKeyPrefix = "magic.terrain-generator:";
    internal const string AnyLandKeyPrefix = "magic.optional-land:";
    internal bool BasicTapped { get; } = basicTapped;
    /// <summary>"{T}: You may put a basic land card from your hand onto the battlefield." (Murasa Rootgrazer): untapped, basic only.</summary>
    internal bool BasicOnly { get; } = basicOnly;
    internal const string BasicPrompt = "You may put a basic land card from your hand onto the battlefield.";
    internal string Prompt => BasicTapped ? BasicTappedPrompt : BasicOnly ? BasicPrompt : "You may put a land card from your hand onto the battlefield.";
    public override string Id => BasicTapped ? "optional-basic-land-from-hand-tapped" : BasicOnly ? "optional-basic-land-from-hand" : "optional-land-from-hand";
    public override string Describe() => "you" + Prompt[3..^1];
    internal static string KeyFor(AbilityResolution resolution) =>
        (resolution.Ability.Effects is [OptionalLandFromHandEffect { BasicTapped: true }] ? BasicTappedKeyPrefix : AnyLandKeyPrefix)
        + resolution.Id.Value;
    internal DecisionOption[] OptionsFor(MatchState state, PlayerId player, IEnumerable<CardInstanceId> order) =>
        order.Where(id => state.Cards.TryGet(id) is { } card && card.Zone == ZoneId.Of(ZoneKind.Hand, player)
                && (BasicTapped || BasicOnly ? !card.IsToken && card.Owner == player && MagicBasicLands.Is(state.Cards.GetDefinition(id))
                    : state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)))
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id)).ToArray();
    internal DecisionOption[] OptionsFor(MatchState state, PlayerId player) =>
        OptionsFor(state, player, state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order);
    public override void Resolve(EffectContext ctx)
    {
        var options = OptionsFor(ctx.State, ctx.Controller);
        if (options.Length == 0) return;
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseCard,
            Prompt, options, 0, 1, KeyFor(ctx.Resolution))
            { MoveToZone = BasicTapped ? ZoneId.Battlefield : null, TapOnArrival = BasicTapped };
        if (BasicTapped) ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }
}
