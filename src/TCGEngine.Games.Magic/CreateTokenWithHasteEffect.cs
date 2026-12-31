// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Create a [token]. That token gains haste until end of turn." (Loyal Apprentice's Thopter):
/// the token is created under the controller's control and immediately stamped with the
/// until-end-of-turn haste grant, so it can attack the turn it appears.
/// </summary>
internal sealed class CreateTokenWithHasteEffect(string tokenDefinitionId) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;

    public override string Id => $"create-token-haste:{TokenDefinitionId}";
    public override string Describe() => "create a token; it gains haste until end of turn";

    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }

    public override void Resolve(EffectContext context)
    {
        var token = context.Runtime.CreateToken(TokenDefinitionId, context.Controller, ZoneId.Battlefield);
        if (context.State.Cards.TryGet(token.Id) is { } card
            && GrantKeywordUntilEndOfTurnEffect.TryGrant(card, MagicKeywords.Haste, context.State.TurnNumber))
            context.Log($"{MagicCardNames.Name(context, card)} gains haste until end of turn.");
    }
}
