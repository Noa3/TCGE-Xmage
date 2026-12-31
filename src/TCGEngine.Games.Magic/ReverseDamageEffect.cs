// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The next time a source of your choice would deal damage to you this turn,
/// prevent that damage. You gain life equal to the damage prevented this way."
/// (Reverse Damage): the source is chosen on resolution like Circle of
/// Protection's shield, but the prevented damage is gained as life instead of
/// simply vanishing (CR 615.7).
/// </summary>
internal sealed class ReverseDamageChoiceEffect : ResolutionChoiceEffect
{
    internal const string Kind = "magic.reverse-damage-shield";

    public override string Id => "reverse-damage-source-shield";
    public override string Describe() =>
        "the next time a source of your choice would deal damage to you this turn, prevent that damage; you gain life equal to the damage prevented";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a source.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Select(card => card.Id)
            .Concat(state.Stack.Where(entry => entry.Kind == StackItemKind.Spell).Select(entry => entry.SourceCard))
            // The resolving spell itself is on the stack only after this question parks it;
            // excluding the source keeps the option list identical at answer time.
            .Where(id => id != source && id.IsValid && state.Cards.TryGet(id) is { } candidate && !candidate.IsFaceDown)
            .Distinct().OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || state.Cards.TryGet(CardOf(chosen)) is not { } card) return;
        card.TurnBound.Add(new TurnBoundEffect(Kind, controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), state.TurnNumber));
        runtime.Log($"The next damage {state.Cards.GetDefinition(card.Id).Name} would deal to {controller} this turn is prevented and gained as life.");
    }

    /// <summary>Consumes a reverse shield against this source for this player, if there is one.</summary>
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
