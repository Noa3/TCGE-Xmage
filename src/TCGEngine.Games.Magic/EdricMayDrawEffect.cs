// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "its controller may draw a card" (Edric, Spymaster of Trest): the creature that dealt the
/// combat damage (the event object) - not the trigger's controller - chooses whether to draw.
/// The question is asked of that player at resolution and answered through the routed
/// ApplyEventControllerMayDraw in MagicRules.
/// </summary>
internal sealed class EventControllerMayDrawEffect : EffectComponent, IEventPlayerEffect
{
    private const string ChoicePrefix = "magic.event-controller-may-draw:";

    public override string Id => "event-controller-may-draw";
    public override string Describe() => "its controller may draw a card";

    internal static string KeyFor(AbilityResolution resolution) =>
        FormattableString.Invariant($"{ChoicePrefix}{resolution.Id.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ChoicePrefix, StringComparison.Ordinal) == true;

    public override void Resolve(EffectContext ctx)
    {
        var player = ctx.Resolution.EventController?.Object is { IsValid: true } source
            && ctx.State.Cards.TryGet(source) is { } creature
            ? creature.Controller
            : ctx.Controller;
        if (ctx.State.Player(player).HasLost) return;
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            "Its controller may draw a card. Do you want to?",
            [new DecisionOption("yes", "Draw a card."), new DecisionOption("no", "Do nothing.")],
            1, 1, KeyFor(ctx.Resolution)));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyEventControllerMayDraw(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is ["yes"] && !state.Player(request.Player).HasLost)
            runtime.DrawCard(request.Player, 1);
        return DecisionValidation.Ok;
    }
}
