// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counter a spell, then apply an unconditional instruction to the specified spell's controller.</summary>
internal sealed class CounterSpellWithControllerFollowupEffect : EffectComponent, IDeclaresCardDependency
{
    private static readonly CounterTargetSpellEffect Counter = new();
    private readonly string? _tokenId;
    private readonly int _amount;
    private readonly bool _forCounterCaster;

    private CounterSpellWithControllerFollowupEffect(string? tokenId, int amount, bool forCounterCaster = false)
        => (_tokenId, _amount, _forCounterCaster) = (tokenId, amount, forCounterCaster);

    internal static CounterSpellWithControllerFollowupEffect CreateTokens(string tokenId, int count) => new(tokenId, count);
    internal static CounterSpellWithControllerFollowupEffect CreateTokenForCaster(string tokenId) => new(tokenId, 1, forCounterCaster: true);
    internal static CounterSpellWithControllerFollowupEffect LoseLife(int amount) => new(null, amount);

    public IEnumerable<string> DefinitionIds => _tokenId is { } id ? [id] : [];
    public override string Id => _tokenId is { } id
        ? $"counter_then_{(_forCounterCaster ? "caster" : "stack_controller")}_tokens:{id}:{_amount}"
        : $"counter_then_stack_controller_life_loss:{_amount}";
    public override string Describe() => _tokenId is { } id
        ? $"Counter the targeted spell. {(_forCounterCaster ? "You create" : "Its controller creates")} {_amount} {id} token(s)."
        : $"Counter the targeted spell. Its controller loses {_amount} life.";

    public override void Resolve(EffectContext ctx)
    {
        // The resolution gate has already checked the sole target. Capture its controller
        // before countering removes the stack object. An unsuccessful attempt still pays out.
        if (ctx.StackTargetOrNull(0) is not { Countered: false } target) return;
        var controller = _forCounterCaster ? ctx.Controller : target.Controller;
        Counter.Resolve(ctx);
        if (target.Countered)
        {
            // Unlike a plain counter, another observable instruction follows in this resolution.
            ctx.State.RemoveFromStack(target.Id);
            MagicRules.MoveCounteredSpellCardToGraveyard(ctx.State, ctx.Runtime, target);
        }

        if (_tokenId is not { } id)
        {
            ctx.Runtime.LoseLife(controller, _amount);
            return;
        }

        foreach (var token in ctx.Runtime.CreateBattlefieldTokensTogether(id, controller, _amount))
            ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
    }
}
