// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Until end of turn, creatures your opponents control lose hexproof and shroud and can't have hexproof or shroud."
/// (Arcane Lighthouse). The affected set is locked as the ability resolves (CR 611.2c): each creature an opponent controls
/// then is marked for this turn, and <see cref="MagicRules.CanTargetByShroudAndHexproof"/> ignores hexproof and shroud on a
/// marked creature, whatever grants them, until the mark expires in the cleanup step.
/// </summary>
internal sealed class LoseHexproofAndShroudEffect : EffectComponent
{
    internal const string Kind = "magic.lose-hexproof-shroud";

    internal const string Sentence =
        "Until end of turn, creatures your opponents control lose hexproof and shroud and can't have hexproof or shroud.";

    public override string Id => "opponents-creatures-lose-hexproof-shroud";
    public override string Describe() =>
        "until end of turn, creatures your opponents control lose hexproof and shroud and can't have hexproof or shroud";

    /// <summary>The activation body, read whole, or null for any other text.</summary>
    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(string body) =>
        body.Trim() == Sentence ? ([], [new LoseHexproofAndShroudEffect()]) : null;

    /// <summary>Whether this creature lost hexproof and shroud this turn.</summary>
    internal static bool Applies(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn >= state.TurnNumber);

    public override void Resolve(EffectContext ctx)
    {
        var opponents = ctx.State.OpponentsOf(ctx.Controller).Select(player => player.Id).ToHashSet();
        var marked = 0;
        foreach (var card in ctx.State.Battlefields.Where(card => opponents.Contains(card.Controller)
                     && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).ToArray())
        {
            card.TurnBound.RemoveAll(effect => effect.Kind == Kind && effect.ExpiresOnTurn < ctx.State.TurnNumber);
            if (Applies(ctx.State, card)) continue;
            card.TurnBound.Add(new TurnBoundEffect(Kind, null, ctx.State.TurnNumber));
            marked++;
        }
        ctx.Log($"{marked} creature(s) your opponents control lose hexproof and shroud until end of turn.");
    }
}
