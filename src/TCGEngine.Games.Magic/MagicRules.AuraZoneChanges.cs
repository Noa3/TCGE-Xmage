// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static void RetireAuraAttachmentsOnZoneChange(
        MatchState state, CardInstanceId movedId, ZoneId from, ZoneId to)
    {
        // CR 400.7 / 303.4c: a departed battlefield object is not the permanent that later returns,
        // even when the runtime reuses its physical card ID. Stack-to-battlefield Aura resolution
        // must retain the new relationship established before entry, and same-zone moves retain it.
        var leftBattlefield = from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield;
        var leftGraveyard = from.Kind == ZoneKind.Graveyard && from != to;
        if (!leftBattlefield && !leftGraveyard)
            return;

        var moved = state.Cards.TryGet(movedId);
        if (leftBattlefield && moved is not null && state.Cards.TryGetDefinition(moved.DefinitionId, out var movedDefinition)
            && (AuraAttachment.SupportedEnchantTarget(movedDefinition) is not null || BestowRecipe.Read(movedDefinition) is not null))
            moved.AttachedTo = null;

        // Retire only relationships covered by the modeled enchant restriction. Do not infer
        // legality or implement Equipment/other enchant mechanics from a generic host pointer.
        foreach (var aura in state.Battlefields.Where(card => card.AttachedTo == movedId).ToArray())
        {
            if (state.Cards.TryGetDefinition(aura.DefinitionId, out var definition)
                && (leftBattlefield ? AuraAttachment.SupportedEnchantTarget(definition) is not null || BestowRecipe.Read(definition) is not null
                    : AnimateDeadRecipe.Matches(definition)))
                aura.AttachedTo = null;
        }
        // Aura disposal remains the ordinary SBA, not a nested zone move or invented death event.
    }
}
