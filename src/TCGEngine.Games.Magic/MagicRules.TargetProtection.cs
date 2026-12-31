// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>Battlefield shroud/hexproof permissions, independent of target type and spell timing.</summary>
    internal static bool CanTargetByShroudAndHexproof(MatchState state, PlayerId chooser, CardInstanceId id,
        IEnumerable<IReadOnlyList<PlayerId>>? teams = null)
    {
        var card = state.Cards.TryGet(id);
        if (card is null) return false;
        if (card.Zone.Kind != ZoneKind.Battlefield) return true;
        if (SelfAnimation.HasNoAbilities(card)) return true;
        if (LoseHexproofAndShroudEffect.Applies(state, card)) return true;
        var definition = state.Cards.GetDefinition(id);
        // CR 708.2: a concealed face does not contribute its underlying printed abilities.
        // An attachment's grant is not the concealed face's printed ability: it is a rule the
        // attachment applies to the permanent, so it is asked about separately and is not switched
        // off by the host being face down (CR 702.6e keeps the attachment where it is).
        var shroud = card.HasGranted(MagicKeywords.Shroud)
            || EquipmentAttachment.GrantsKeyword(state, id, MagicKeywords.Shroud)
            || AuraAttachment.GrantsKeyword(state, id, MagicKeywords.Shroud)
            || StaticCreatureGrants.GrantsKeyword(state, card, MagicKeywords.Shroud)
            || (HasPrintedAbilities(card) && definition.HasKeyword(MagicKeywords.Shroud));
        var hexproof = card.HasGranted(MagicKeywords.Hexproof)
            || EquipmentAttachment.GrantsKeyword(state, id, MagicKeywords.Hexproof)
            || AuraAttachment.GrantsKeyword(state, id, MagicKeywords.Hexproof)
            || StaticCreatureGrants.GrantsKeyword(state, card, MagicKeywords.Hexproof)
            || (HasPrintedAbilities(card) && definition.HasKeyword(MagicKeywords.Hexproof));
        return !shroud && (!hexproof || !state.OpponentsOf(chooser, teams).Any(player => player.Id == card.Controller));
    }
}
