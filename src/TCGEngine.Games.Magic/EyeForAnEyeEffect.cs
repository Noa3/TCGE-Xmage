// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The next time a source of your choice would deal damage to you this turn,
/// instead that source deals that much damage to you and Eye for an Eye deals
/// that much damage to that source's controller." (Eye for an Eye): the
/// source (a permanent or a spell on the stack) is chosen on resolution and
/// stamped on the chosen object (the Circle of Protection shield pattern,
/// one-shot, this turn); MagicRules.ApplyPlayerDamage consumes it and burns
/// the source's controller for the damage actually dealt to you.
/// </summary>
internal sealed class EyeChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "eye-for-an-eye:choose-source";
    public override string Describe() =>
        "the next time a source of your choice would deal damage to you this turn, it deals that much damage to you and Eye for an Eye deals that much damage to its controller";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a source.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Select(card => card.Id)
            .Concat(state.Stack.Where(entry => entry.Kind == StackItemKind.Spell).Select(entry => entry.SourceCard))
            .Where(id => id.IsValid && state.Cards.TryGet(id) is { } candidate && candidate.Id != source)
            .Distinct().OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : [new EyeStampEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Stamps the chosen source (the choice's follow-up, with the Eye card at hand).</summary>
internal sealed class EyeStampEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"eye-for-an-eye:stamp:{Selected}";
    public override string Describe() => "stamp that source for this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(ResolutionChoiceEffect.CardOf(Selected)) is not { } card) return;
        EyeForAnEyeStatics.Stamp(card, context.Controller, context.Resolution.Source, context.State.TurnNumber);
        context.Runtime.Log($"The next damage {context.State.Cards.GetDefinition(card.Id).Name} would deal to {context.Controller} this turn also burns its controller.");
    }
}

internal static class EyeForAnEyeStatics
{
    internal const string Kind = "magic.eye-for-an-eye";

    /// <summary>Consumes the Eye stamp against this source for this player, welding in the Eye card id.</summary>
    internal static bool TryConsume(MatchState state, CardInstanceId source, PlayerId player, out CardInstanceId eyeCard)
    {
        eyeCard = default;
        if (state.Cards.TryGet(source) is not { } card) return false;
        var index = card.TurnBound.FindIndex(effect => effect.Kind == Kind
            && effect.Keyword is { } keyword && keyword.StartsWith(FormattableString.Invariant($"{player.Value}:"), StringComparison.Ordinal)
            && effect.ExpiresOnTurn is { } turn && turn >= state.TurnNumber);
        if (index < 0) return false;
        var stamp = card.TurnBound[index];
        card.TurnBound.RemoveAt(index);
        if (stamp.Keyword is { } text && long.TryParse(text[(text.IndexOf(':') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var eyeValue))
            eyeCard = new CardInstanceId(eyeValue);
        return true;
    }

    internal static void Stamp(CardInstance card, PlayerId player, CardInstanceId eyeCard, int turn) =>
        card.TurnBound.Add(new TurnBoundEffect(Kind,
            FormattableString.Invariant($"{player.Value}:{eyeCard.Value}"), turn));
}
