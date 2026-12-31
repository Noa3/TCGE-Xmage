// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

public sealed partial class XmageGameProjection
{
    /// <summary>
    /// The skips to offer beside the plain pass (<see cref="XmageSkips"/>), and the one that takes a running skip back.
    /// </summary>
    /// <remarks>
    /// A skip is offered only in the priority window, because XMage starts it from there. The one that ends it is offered
    /// in any moment that has no question open, since a running skip is exactly a time in which XMage asks nothing. The client's own pass of an empty
    /// combat window ignores these ids (<c>xmage:skip:</c>), so they are offered there too.
    /// </remarks>
    private IReadOnlyList<LegalAction> SkipOffers(XmageGameView view, XmageWindow window, XmagePrompt? dialog, List<LegalAction> offers)
    {
        var mine = view.Players.FirstOrDefault(seat => seat.Id == view.MyPlayerId)?.Passed;
        var running = XmageSkips.Running(mine);
        if (window == XmageWindow.Priority)
        {
            Add(offers, XmageSkips.MyNextTurn);
            if (view.Step != "END_TURN") Add(offers, XmageSkips.EndOfTurn);
            if (view.Stack.Count > 0) Add(offers, XmageSkips.StackResolved);
        }

        if (running && window != XmageWindow.Payment && (window == XmageWindow.Priority || dialog is null)) Add(offers, XmageSkips.Cancel);
        return offers;
    }

    private void Add(List<LegalAction> offers, string permissionId)
    {
        var skip = XmageSkips.Find(permissionId)!;
        offers.Add(new LegalAction(new TakeSpecialAction { Player = Viewer, PermissionId = skip.PermissionId }, skip.Label));
    }

    /// <summary>
    /// Whether the priority window in front of this seat has nothing in it that anybody could act on: XMage stops at the
    /// declare-attackers step of every turn although nobody attacked (<c>UserSkipPrioritySteps</c> has no setting for that
    /// step, and the steps after it are skipped when there are no attackers), and the only things this seat could do there
    /// are mana abilities that pay for nothing.
    /// </summary>
    /// <remarks>
    /// Nothing is passed when anything else could be done: the stack is not empty, XMage has a special action, a card is
    /// playable, or an ability is not a plain tap for fixed mana. A view that does not say is not passed either.
    /// </remarks>
    public bool IsEmptyDeclareAttackersWindow(XmageGameView view)
    {
        if (IsWatcher || view.Step != "DECLARE_ATTACKERS" || view.Special || view.Stack.Count > 0
            || view.Combat.Any(group => group.Attackers.Count > 0)) return false;
        foreach (var selectable in view.SelectableObjects())
        {
            var name = selectable.Card is { } card ? Display(card) : string.Empty;
            foreach (var ability in selectable.Playable.Abilities)
            {
                if (ability.Kind == XmageAbilityKind.BasicMana) continue;
                if (!IsPlay(ability) && FixedMana(Words(ability, selectable.Card, name)) is not null) continue;
                return false;
            }
        }

        return true;
    }
}
