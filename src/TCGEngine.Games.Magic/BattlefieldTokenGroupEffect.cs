// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A group of identical tokens entering in a single instruction.</summary>
internal sealed class BattlefieldTokenGroupEffect(string definitionId, int count, bool tapped = false) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = definitionId;
    internal int Count { get; } = count;
    internal bool Tapped { get; } = tapped;
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }
    public override string Id => $"token_group:{TokenDefinitionId}:{Count}";
    public override string Describe() => $"create {Count} {TokenDefinitionId} token(s)";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var token in ctx.Runtime.CreateBattlefieldTokensTogether(TokenDefinitionId, ctx.Controller, Count, Tapped))
            ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
    }
}
