// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The next time a [color] source of your choice would deal damage to you this turn, prevent that damage." (Circle of
/// Protection): the source — a permanent or a spell of that color — is chosen on resolution (CR 609.7a), and a one-shot
/// shield on it prevents the next damage it would deal to the controller this turn (CR 615.7). The shield is a turn-bound
/// mark on the chosen object, so it is snapshotted and expires with the turn; MagicRules.ApplyPlayerDamage consumes it.
/// </summary>
internal sealed class ChooseSourceShieldEffect(string color) : ResolutionChoiceEffect
{
    internal const string Kind = "magic.source-shield";
    internal string Color { get; } = color;
    public override string Id => "source-shield:" + Color;
    public override string Describe() => Color == "any"
        ? "the next time a source of your choice would deal damage to you this turn, prevent that damage"
        : $"the next time {(Color == "artifact" ? "an" : "a")} {Color} source of your choice would deal damage to you this turn, prevent that damage";
    internal override string Prompt(MatchState state, PlayerId controller) => Color == "any" ? "Choose a source." : $"Choose a {Color} source.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Select(card => card.Id)
            .Concat(state.Stack.Where(entry => entry.Kind == StackItemKind.Spell).Select(entry => entry.SourceCard))
            .Where(id => id.IsValid && state.Cards.TryGet(id) is { } candidate
                && (Color == "any" || Color == "artifact" ? (Color == "any" || MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact))
                    : !candidate.IsFaceDown && MagicRules.HasCurrentColor(state, id, Color)))
            .Distinct().OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || state.Cards.TryGet(CardOf(chosen)) is not { } card) return;
        card.TurnBound.Add(new TurnBoundEffect(Kind, controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), state.TurnNumber));
        runtime.Log($"The next damage {state.Cards.GetDefinition(card.Id).Name} would deal to {controller} this turn is prevented.");
    }

    /// <summary>Consumes a shield against this source for this player, if there is one.</summary>
    internal static bool TryConsume(MatchState state, CardInstanceId source, PlayerId player)
    {
        if (state.Cards.TryGet(source) is not { } card) return false;
        var key = player.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var index = card.TurnBound.FindIndex(effect => effect.Kind == Kind && effect.Keyword == key
            && effect.ExpiresOnTurn is { } turn && turn >= state.TurnNumber);
        if (index < 0) return false;
        card.TurnBound.RemoveAt(index);
        return true;
    }
}
