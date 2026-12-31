// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy each nonland permanent with mana value X or less. Add {B} or {G} for each
/// permanent destroyed this way." (Culling Ritual): the sweep at the announced X, then
/// one dispatcher question splitting the destroyed count between black and green mana
/// (the mana pools only ever see the totals, so one split question is the whole choice).
/// </summary>
internal sealed class CullingRitualEffect(IDynamicValue limit) : EffectComponent
{
    internal IDynamicValue Limit { get; } = limit;

    public override string Id => "magic:culling-ritual-process";
    public override string Describe() =>
        "destroy each nonland permanent with mana value X or less; add {B} or {G} for each permanent destroyed this way";

    public override void Resolve(EffectContext context)
    {
        var x = Limit.Amount(context.State, context.Resolution);
        var victims = context.State.Battlefields
            .Where(card => !MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land)
                && MagicPermanentManaValue.OfDefinition(context.State.Cards.GetDefinition(card.Id)) <= x)
            .ToArray();
        var destroyed = 0;
        foreach (var victim in victims)
        {
            context.Runtime.DestroyPermanent(victim.Id, "Culling Ritual");
            if (context.State.Cards.TryGet(victim.Id) is not { Zone.Kind: ZoneKind.Battlefield }) destroyed++;
        }
        context.Log(FormattableString.Invariant($"{destroyed} permanent(s) destroyed."));
        if (destroyed == 0) return;
        CullingRitual.AskBlackCount(context.State, context.Runtime, context.Resolution.Id, context.Controller, destroyed);
    }
}

internal static class CullingRitual
{
    internal const string Prefix = "magic.culling-ritual:";
    internal const string PromptText = "Add black mana for how many of the destroyed permanents?";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] BlackOptions(int destroyed) =>
        Enumerable.Range(0, destroyed + 1)
            .Select(black => new DecisionOption(
                black.ToString(CultureInfo.InvariantCulture),
                FormattableString.Invariant($"Add {black} black and {destroyed - black} green mana")))
            .ToArray();

    internal static void AskBlackCount(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId controller, int destroyed)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), controller, DecisionKind.ChooseOne,
            PromptText, BlackOptions(destroyed), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:{destroyed}:0")));
    }
}

internal static class CullingRitualRecipe
{
    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Contains("Destroy each nonland permanent with mana value X or less", StringComparison.Ordinal)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyCullingRitual(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Culling Ritual choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(CullingRitual.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var destroyed)
            || !long.TryParse(key[3], NumberStyles.None, CultureInfo.InvariantCulture, out var _)
            || entry.Resolution.Id.Value != resolutionId
            || request.Player != entry.Controller
            || phase != 0
            || destroyed <= 0)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != CullingRitual.PromptText
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(CullingRitual.BlackOptions(destroyed)))
            return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var black = int.Parse(answer.SelectedOptionIds[0], NumberStyles.None, CultureInfo.InvariantCulture);
        if (black > 0) MagicMana.AddProduced(state, request.Player, entry.SourceCard, MagicColors.Black, black, runtime);
        if (destroyed - black > 0) MagicMana.AddProduced(state, request.Player, entry.SourceCard, MagicColors.Green, destroyed - black, runtime);
        runtime.Log(FormattableString.Invariant($"{request.Player} adds {black} black and {destroyed - black} green mana."));
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is CullingRitualEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
