// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Several different tokens created by one instruction and one battlefield arrival.</summary>
internal sealed class MixedBattlefieldTokenGroupEffect(IEnumerable<string> definitionIds) : EffectComponent, IDeclaresCardDependency
{
    internal IReadOnlyList<string> Tokens { get; } = Array.AsReadOnly(definitionIds.ToArray());
    public IEnumerable<string> DefinitionIds => Tokens;
    public override string Id => "mixed_token_group:" + string.Join(":", Tokens);
    public override string Describe() => "create a group of different tokens";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var token in ctx.Runtime.CreateBattlefieldTokensTogether(Tokens, ctx.Controller))
            ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name}.");
    }
}
