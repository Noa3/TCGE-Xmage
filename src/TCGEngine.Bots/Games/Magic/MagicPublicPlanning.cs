// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>Conservative strategy estimates over allowed public facts, never casting or payment permission.</summary>
public static class MagicPublicPlanning
{
    public static bool IsOtherWaitingStackEntry(PlayerId self, StackItemId target,
        IReadOnlyList<KeyValuePair<StackItemId, PlayerId>> publicControllers)
    {
        var matches = publicControllers.Where(entry => entry.Key == target).Take(2).ToArray();
        return matches.Length == 1 && matches[0].Value != self;
    }

    public static bool IsOtherWaitingStackEntry(PlayerView view, StackItemId target) =>
        IsOtherWaitingStackEntry(view.Viewer, target, view.Stack.Select(entry => KeyValuePair.Create(entry.Id, entry.Controller)).ToArray());

    public static bool CanReserveDraw(PlayerId self, int life, int libraryCount, int count, int lifeLoss,
        IReadOnlyList<AnnouncedPlayerDraw?> pending)
    {
        if (!self.IsValid || count < 0 || lifeLoss < 0 || libraryCount < 0 || lifeLoss > 0 && life <= lifeLoss) return false;
        long remaining = (long)libraryCount - count;
        if (remaining < 0) return false;
        foreach (var announcement in pending)
        {
            if (announcement is null || announcement.Player != self) continue;
            if (announcement.Count < 0) return false;
            remaining -= announcement.Count;
            if (remaining < 0) return false;
        }
        return true;
    }

    public static bool CanReserveDraw(PlayerView view, int count, int lifeLoss)
    {
        var self = view.Players.Where(player => player.Id == view.Viewer).Take(2).ToArray();
        var libraries = view.Zones.Where(zone => zone.Zone == ZoneId.Of(ZoneKind.Library, view.Viewer)).Take(2).ToArray();
        return view.Outcome is null && self.Length == 1 && !self[0].HasLost && libraries.Length == 1
            && CanReserveDraw(view.Viewer, self[0].Life, libraries[0].Count, count, lifeLoss, view.Stack.Select(entry => entry.AnnouncedDraw).ToArray());
    }
}
