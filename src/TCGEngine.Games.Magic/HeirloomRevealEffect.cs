// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever equipped creature dies, you may reveal cards from the top of your library
/// until you reveal a creature card that shares a creature type with it. Put that card
/// into your hand and the rest on the bottom of your library in a random order."
/// (Heirloom Blade): the may-reveal question suspends the resolution; the reveal then
/// runs to the first creature sharing a type with the dead host (last-known types), the
/// rest going to the bottom in revealed order (the printed random order is not modelable
/// deterministically — documented deviation).
/// </summary>
internal sealed class HeirloomRevealEffect : EffectComponent, IEventPlayerEffect
{
    internal const string BodyText =
        "you may reveal cards from the top of your library until you reveal a creature card that shares a creature type with it. Put that card into your hand and the rest on the bottom of your library in a random order.";
    internal const string Prefix = "magic.heirloom-reveal:";
    internal const string YesId = "yes";
    internal const string NoId = "no";

    public override string Id => "heirloom-reveal";
    public override string Describe() => BodyText;

    internal static string PromptFor(MatchState state, CardInstanceId deceased) =>
        FormattableString.Invariant(
            $"Reveal cards until a creature card sharing a type with {state.Cards.GetDefinition(deceased).Name}?");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController?.Object is not { } deceased || !deceased.IsValid) return;
        var id = context.Runtime.NewDecisionId();
        context.Resolution.SuspendForDecision(id);
        context.Runtime.CreateDecision(new DecisionRequest(id, context.Controller, DecisionKind.ChooseOne,
            PromptFor(context.State, deceased),
            [new DecisionOption(YesId, "Reveal cards"),
             new DecisionOption(NoId, "Do not reveal")],
            1, 1, FormattableString.Invariant($"{Prefix}{context.Resolution.Id.Value}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyHeirloomReveal(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That reveal choice is no longer available.";
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var entry = state.Stack.LastOrDefault();
        if (entry is null || entry.Resolution.SuspendedDecision != request.Id
            || request.Player != entry.Controller
            || request.AbilityId != FormattableString.Invariant($"{HeirloomRevealEffect.Prefix}{entry.Resolution.Id.Value}"))
            return DecisionValidation.Fail(unavailable);
        if (entry.Resolution.EventController?.Object is not { } deceased || !deceased.IsValid)
            return DecisionValidation.Fail(unavailable);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != HeirloomRevealEffect.PromptFor(state, deceased)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2 || request.Options[0].Id != HeirloomRevealEffect.YesId
            || request.Options[1].Id != HeirloomRevealEffect.NoId)
            return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        state.PopStack();
        if (answer.SelectedOptionIds is [HeirloomRevealEffect.YesId])
        {
            var deceasedDefinition = state.Cards.GetDefinition(deceased);
            var deceasedTypes = CreatureTypes.Read(deceasedDefinition.Types);
            var revealed = new List<CardInstanceId>();
            CardInstanceId? match = null;
            foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.ToArray())
            {
                revealed.Add(id);
                var definition = state.Cards.GetDefinition(id);
                // CreatureTypes.Read splits a packed "Human Soldier" type entry; HasSubtype adds changeling.
                if (definition.HasType(MagicCardTypes.Creature)
                    && (CreatureTypes.Read(definition.Types).Any(type => deceasedTypes.Contains(type))
                        || deceasedTypes.Any(type => CountSubtypePermanents.HasSubtype(definition, type))
                        || CreatureTypes.Read(definition.Types).Any(type => CountSubtypePermanents.HasSubtype(deceasedDefinition, type))))
                {
                    match = id;
                    break;
                }
            }
            if (match is { } found)
            {
                runtime.MoveCard(found, ZoneId.Of(ZoneKind.Hand, request.Player));
                runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(found).Name} is put into {request.Player}'s hand."));
            }
            foreach (var id in revealed)
            {
                if (id != match)
                    runtime.MoveCard(id, ZoneId.Of(ZoneKind.Library, request.Player));
            }
        }
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is HeirloomRevealEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
