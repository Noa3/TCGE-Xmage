// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Public instructions only; never predicts private choices, card identities or resolution success.</summary>
public static class MagicStackAnnouncements
{
    public static AnnouncedPlayerDraw? PlayerDraw(MatchState state, StackEntry entry)
    {
        // Normal face-up spells in the shared stack are public in Magic. An inspected hidden
        // source must not disclose its program, even to its controller through this public hint.
        if (entry.Kind != StackItemKind.Spell
            || state.Cards.TryGet(entry.SourceCard) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Stack }) return null;
        var resolution = entry.Resolution;
        if (resolution.Targets.Count != 0 || resolution.StackTargets.Count != 0 || resolution.PlayerTargets.Count != 1
            || resolution.Ability.Targets is not [PlayerTargetSpec]) return null;
        var count = resolution.Ability.Effects switch
        {
            [DrawTargetPlayerEffect { Count: > 0 } draw] => draw.Count,
            [DrawTargetPlayerEffect { Count: 2 }, LoseLifeTargetPlayerEffect { Amount: 2 }] => 2,
            _ when BraingeyserRecipe.TryGetDrawCount(entry, out var x) => x,
            _ => 0,
        };
        if (count == 0) return null;
        var target = resolution.PlayerTargets[0];
        if (!state.TryGetPlayer(target, out var recipient) || recipient.HasLost) return null;
        // Do not read Countered or payment/continuation internals. This is an announced instruction,
        // conservatively reserved until its public stack entry leaves, not guaranteed future drawing.
        return new AnnouncedPlayerDraw(target, count);
    }
}
