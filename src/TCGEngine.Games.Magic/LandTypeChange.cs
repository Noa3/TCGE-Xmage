// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target land becomes the basic land type of your choice until end of turn." (Jinx, Shimmering
/// Mirage): the choice is asked on resolution (LandTypeChoiceEffect), and the stamped basic type
/// replaces the land's other basic types in CurrentTypeSymbols until end of turn.
/// </summary>
internal static class LandTypeStamp
{
    internal const string Prefix = "magic.landtype:";

    internal static bool IsKind(string kind) => kind.StartsWith(Prefix, StringComparison.Ordinal);

    internal static string? Of(MatchState state, CardInstance card)
    {
        for (var i = card.TurnBound.Count - 1; i >= 0; i--)
        {
            var effect = card.TurnBound[i];
            if (effect.Kind.StartsWith(Prefix, StringComparison.Ordinal)
                && effect.ExpiresOnTurn == state.TurnNumber)
                return effect.Kind[Prefix.Length..];
        }
        return null;
    }
}

/// <summary>Stamps the chosen basic type on the target land until end of turn.</summary>
internal sealed class StampLandTypeEffect(string landType) : EffectComponent
{
    internal string LandType { get; } = landType;
    public override string Id => "stamp-landtype:" + LandType;
    public override string Describe() => $"it becomes a {LandType} until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (!MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Land)) return;
        target.TurnBound.Add(new TurnBoundEffect(LandTypeStamp.Prefix + LandType, null, ctx.State.TurnNumber));
        ctx.Log($"{MagicCardNames.Name(ctx, target)} becomes a {LandType} until end of turn.");
    }
}

/// <summary>"...becomes the basic land type of your choice until end of turn": the type is chosen on
/// resolution; the stamp (and any trailing draw the card prints) runs as the follow-up.</summary>
internal sealed class LandTypeChoiceEffect(bool delayedDraw) : ResolutionChoiceEffect
{
    internal bool DelayedDraw { get; } = delayedDraw;
    public override string Id => DelayedDraw ? "land-type-choice:delayed-draw" : "land-type-choice";
    public override string Describe() => "it becomes the basic land type of your choice until end of turn";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a basic land type.";
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        MagicBasicLands.All.Select(type => new DecisionOption("type:" + type, type)).ToArray();
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        if (selected.Count != 1 || !selected[0].StartsWith("type:", StringComparison.Ordinal)) return [];
        var type = selected[0]["type:".Length..];
        if (!MagicBasicLands.All.Contains(type, StringComparer.Ordinal)) return [];
        IEffect[] stamp = [new StampLandTypeEffect(type)];
        return DelayedDraw ? [.. stamp, new DelayedDrawEffect()] : [.. stamp, new DrawCardsEffect(1)];
    }
}
