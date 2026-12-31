// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // CR 702.10: ignore the restriction while haste exists; do not erase the underlying sickness.
    private static bool HasHaste(MatchState state, CardInstance card) =>
        SelfAnimation.HasNoAbilities(card)
            ? SelfAnimation.GrantedAfterNoAbilities(card, MagicKeywords.Haste)
            : (!card.IsFaceDown && state.Cards.GetDefinition(card.Id).HasKeyword(MagicKeywords.Haste))
                || card.HasGranted(MagicKeywords.Haste)
                || EquipmentAttachment.GrantsKeyword(state, card.Id, MagicKeywords.Haste)
                || AuraAttachment.GrantsHaste(state, card.Id)
                || AuraAttachment.GrantsKeyword(state, card.Id, MagicKeywords.Haste)
                || StaticCreatureGrants.GrantsKeyword(state, card, MagicKeywords.Haste);
}
