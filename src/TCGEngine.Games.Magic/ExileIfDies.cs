// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If that creature would die this turn, exile it instead." (and the "creature or planeswalker" / "a creature dealt damage
/// this way" wordings): a replacement effect on the spell's single target for the rest of the turn (CR 614.1a). The spell's
/// base program is read without the rider; the rider marks the target, and MagicRules.ReplaceDestination exiles a marked
/// permanent that would go to a graveyard from the battlefield this turn.
/// </summary>
internal static class ExileIfDies
{
    internal const string Kind = "magic.exile-if-dies";

    private static readonly string[] Riders =
    [
        " If that creature would die this turn, exile it instead.",
        " If the creature would die this turn, exile it instead.",
        " If that creature or planeswalker would die this turn, exile it instead.",
        " If a creature dealt damage this way would die this turn, exile it instead.",
        " If that permanent would die this turn, exile it instead.",
    ];

    /// <summary>The text without its exile rider, or null when the text has none.</summary>
    internal static string? Base(string text)
    {
        var trimmed = text.Trim();
        foreach (var rider in Riders)
            if (trimmed.EndsWith(rider, StringComparison.Ordinal)) return trimmed[..^rider.Length];
        return null;
    }

    internal static bool Marked(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);
}

/// <summary>Marks the spell's first target: if it would die this turn, it is exiled instead.</summary>
internal sealed class ExileIfDiesThisTurnEffect : EffectComponent
{
    public override string Id => "exile-if-dies-this-turn";
    public override string Describe() => "if that creature would die this turn, exile it instead";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(ExileIfDies.Kind, null, context.State.TurnNumber));
    }
}
