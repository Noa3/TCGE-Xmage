// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activate this ability only once each turn." / "... no more than twice each turn." (CR 602.5b): a limit checked before
/// the costs are paid. Each activation leaves a turn-bound mark on its source, so the count is part of the saved match and
/// ends with the turn's other "this turn" effects at cleanup.
/// </summary>
internal sealed class ActivationsPerTurnLimit(int maximum, string printedAbility) : ICondition
{
    internal int Maximum { get; } = maximum;

    // The printed text names the ability among its card's others, and it is the same text in every incarnation and save.
    internal string Kind { get; } = "magic.activated-this-turn:" + printedAbility;

    internal int Count(MatchState state, CardInstance source) =>
        source.TurnBound.Count(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && Count(context.State, source) < Maximum;

    public string Describe() => Maximum == 1 ? "it has not been activated this turn"
        : $"it has been activated fewer than {Maximum} times this turn";

    internal static void Record(MatchState state, CardInstance source, ActivatedAbility ability)
    {
        foreach (var limit in ability.Activation.OfType<ActivationsPerTurnLimit>())
            source.TurnBound.Add(new TurnBoundEffect(limit.Kind, null, state.TurnNumber));
    }

    private static readonly (string Suffix, int Maximum)[] Suffixes =
    [
        (" Activate this ability only once each turn.", 1), (" Activate only once each turn.", 1),
        (" Activate this ability no more than twice each turn.", 2), (" Activate no more than twice each turn.", 2),
        (" Activate this ability no more than three times each turn.", 3), (" Activate no more than three times each turn.", 3),
    ];

    /// <summary>The ability text without its printed limit, and the limit; null when the text prints none.</summary>
    internal static (string Body, int Maximum)? Split(string text)
    {
        foreach (var (suffix, maximum) in Suffixes)
            if (text.EndsWith(suffix, StringComparison.Ordinal)) return (text[..^suffix.Length], maximum);
        return null;
    }
}
