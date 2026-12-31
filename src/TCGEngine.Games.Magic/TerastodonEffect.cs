// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may destroy up to three target noncreature permanents. For each permanent put into a graveyard this
/// way, its controller puts a 3/3 green Elephant creature token onto the battlefield." (Terastodon).
/// </summary>
internal sealed class TerastodonDestroyEffect(string tokenDefinitionId) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    public override string Id => $"terastodon-destroy:{TokenDefinitionId}";
    public override string Describe() => "destroy up to three target noncreature permanents; their controllers create Elephant tokens";
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }

    public override void Resolve(EffectContext context)
    {
        foreach (var targetId in context.Resolution.Targets.ToArray())
        {
            if (context.State.Cards.TryGet(targetId) is not { Zone.Kind: ZoneKind.Battlefield } target) continue;
            var controller = target.Controller;
            var name = context.State.Cards.GetDefinition(target.Id).Name;
            context.Runtime.DestroyPermanent(targetId, "destroy target permanent", true);
            if (context.State.Cards.TryGet(targetId) is { Zone.Kind: ZoneKind.Graveyard })
            {
                context.Runtime.CreateToken(TokenDefinitionId, controller, ZoneId.Battlefield);
                context.Log($"{name} is destroyed; {controller} creates an Elephant token.");
            }
            else
                context.Log($"{name} was not destroyed.");
        }
    }
}
