// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "{1}: The next time a source of your choice would deal damage to target creature
/// this turn, that source deals that damage to you instead." (Jade Monolith): the
/// creature is targeted at activation; the source is chosen on resolution and
/// stamped — the next damage that source would deal to that creature this turn is
/// redirected to the activator (CR 614.9-11), consumed in
/// MagicRules.DealSourceDamageToPermanent.
/// </summary>
internal sealed class JadeMonolithChoiceEffect : ResolutionChoiceEffect
{
    internal const string Kind = "magic.jade-monolith-redirect";

    public override string Id => "jade-monolith-redirect:choice";
    public override string Describe() =>
        "the next time a source of your choice would deal damage to target creature this turn, that source deals that damage to you instead";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a source.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Select(card => card.Id)
            .Concat(state.Stack.Where(entry => entry.Kind == StackItemKind.Spell).Select(entry => entry.SourceCard))
            .Where(id => id.IsValid && state.Cards.TryGet(id) is { } candidate && !candidate.IsFaceDown)
            .Distinct().OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [new JadeRedirectStampEffect(CardOf(chosen))] : [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    /// <summary>Consumes a redirect stamp for this source and target creature, if any.</summary>
    internal static bool TryConsumeRedirect(MatchState state, CardInstanceId source, CardInstanceId target, out PlayerId redirectedTo)
    {
        redirectedTo = PlayerId.None;
        if (state.Cards.TryGet(source) is not { } card) return false;
        var prefix = FormattableString.Invariant($"{target.Value}:");
        var index = card.TurnBound.FindIndex(effect => effect.Kind == Kind
            && effect.Keyword is { } key && key.StartsWith(prefix, StringComparison.Ordinal)
            && effect.ExpiresOnTurn is { } turn && turn >= state.TurnNumber);
        if (index < 0) return false;
        var stamp = card.TurnBound[index];
        card.TurnBound.RemoveAt(index);
        if (!int.TryParse(stamp.Keyword![prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var player))
            return false;
        redirectedTo = new PlayerId(player);
        return true;
    }
}

/// <summary>Stamps the chosen source to redirect its next damage to the target creature onto the activator.</summary>
internal sealed class JadeRedirectStampEffect(CardInstanceId source) : EffectComponent
{
    internal CardInstanceId Source { get; } = source;

    public override string Id => $"jade-monolith-redirect:{Source.Value}";
    public override string Describe() => "that source deals that damage to you instead";

    public override void Resolve(EffectContext context)
    {
        var target = context.TargetOrNull(0);
        if (target is null || context.State.Cards.TryGet(Source) is not { } card) return;
        card.TurnBound.Add(new TurnBoundEffect(JadeMonolithChoiceEffect.Kind,
            FormattableString.Invariant($"{target.Id.Value}:{context.Controller.Value}"), context.State.TurnNumber));
        context.Log(FormattableString.Invariant(
            $"The next damage {context.State.Cards.GetDefinition(Source).Name} would deal to {MagicCardNames.Name(context, target)} this turn is dealt to {context.Controller} instead."));
    }
}
