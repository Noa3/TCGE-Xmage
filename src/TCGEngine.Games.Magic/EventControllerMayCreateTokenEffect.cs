// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "its controller may create a 1/1 colorless Sliver creature token" (Brood Sliver): the creature that dealt the
/// combat damage (the event object) — not the trigger's controller — chooses whether to create the token.
/// </summary>
internal sealed class EventControllerMayCreateTokenEffect : EffectComponent, IEventPlayerEffect, IDeclaresCardDependency
{
    private const string ChoicePrefix = "magic.event-controller-may-create-token:";
    private readonly string _tokenDefinitionId;
    private readonly string _tokenDescription;

    public EventControllerMayCreateTokenEffect(string tokenText, string? description = null)
    {
        var spec = TokenDefinitionReader.Read(tokenText) ?? throw new ArgumentException($"Unsupported token: {tokenText}", nameof(tokenText));
        _tokenDefinitionId = spec.DefinitionId;
        _tokenDescription = description ?? "a " + spec.Name;
    }

    public override string Id => $"event-controller-may-create-token:{_tokenDefinitionId}";
    public override string Describe() => $"its controller may create {_tokenDescription}";
    public IEnumerable<string> DefinitionIds { get { yield return _tokenDefinitionId; } }

    internal static string KeyFor(AbilityResolution resolution, string tokenDefinitionId) =>
        FormattableString.Invariant($"{ChoicePrefix}{resolution.Id.Value}:{tokenDefinitionId}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ChoicePrefix, StringComparison.Ordinal) == true;

    internal static string? TokenDefinitionIdFrom(DecisionRequest request)
    {
        if (request.AbilityId is not { } key || !key.StartsWith(ChoicePrefix, StringComparison.Ordinal)) return null;
        var rest = key[ChoicePrefix.Length..];
        var idx = rest.IndexOf(':');
        return idx >= 0 ? rest[(idx + 1)..] : null;
    }

    public override void Resolve(EffectContext ctx)
    {
        // "its controller" = the controller of the creature that dealt the damage (event object).
        var player = ctx.Resolution.EventController?.Object is { IsValid: true } source
            && ctx.State.Cards.TryGet(source) is { } creature
            ? creature.Controller
            : ctx.Controller;
        if (ctx.State.Player(player).HasLost) return;
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            $"Its controller may create a {_tokenDescription}. Do you want to?",
            [new DecisionOption("yes", $"Create a {_tokenDescription}."), new DecisionOption("no", "Do nothing.")],
            1, 1, KeyFor(ctx.Resolution, _tokenDefinitionId)));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyEventControllerMayCreateToken(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is ["yes"] && !state.Player(request.Player).HasLost
            && EventControllerMayCreateTokenEffect.TokenDefinitionIdFrom(request) is { Length: > 0 } tokenId)
            runtime.CreateToken(tokenId, request.Player, ZoneId.Battlefield);
        return DecisionValidation.Ok;
    }
}
