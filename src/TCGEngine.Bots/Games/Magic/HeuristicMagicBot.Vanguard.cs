// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The view-only policy for Momir Vig, Simic Visionary Avatar (Momir Basic, CR 902): each turn, turn the turn's
/// mana and one card into the largest creature the avatar can make.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a policy of its own.</b> The ordinary planner funds casts from hand and resolves abilities through the
/// bot's planning pool; the avatar is in the command zone, has no printing in that pool, and its value is the X
/// the turn's lands can pay. Left to the ordinary policy the avatar's offer scores as an unplanned activation and
/// the bot never uses it, so a Momir Basic game between bots ends only when a library runs out.
/// </para>
/// <para>
/// <b>The policy, in order.</b> Play a land while another card stays in hand for the discard; tap every land the
/// view offers a fixed mana production for; then activate with the largest X offered, discarding a land where one
/// is offered. With one card left the land is kept: Momir players skip the land drop to keep a discard. Only the
/// view's own offers are chosen, like every other view policy of this bot.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    /// <summary>The avatar's decision for this window, or null when there is no avatar offer (the ordinary policy decides).</summary>
    private static GameAction? DecideMomirVig(PlayerView view, IReadOnlyList<LegalAction> offers)
    {
        var commandZone = view.Zones
            .Where(zone => zone.Zone.Kind == ZoneKind.CommandZone && zone.Zone.Owner == view.Viewer)
            .SelectMany(zone => zone.Cards).Select(card => card.Id).ToHashSet();
        if (commandZone.Count == 0)
            return null;

        var cards = new Dictionary<CardInstanceId, CardView>();
        foreach (var card in view.AllKnownCards)
            cards.TryAdd(card.Id, card);

        var momir = offers.Where(offer => offer.Action is ActivateAbilityAction activate
                && commandZone.Contains(activate.Card)
                && cards.TryGetValue(activate.Card, out var avatar) && avatar.Name == MagicVanguard.MomirVig)
            .ToArray();
        if (momir.Length == 0)
            return null;

        bool IsLand(CardInstanceId id) => cards.TryGetValue(id, out var card) && card.Types.Contains(MagicCardTypes.Land);

        var handCount = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Hand && zone.Zone.Owner == view.Viewer)
            .Sum(zone => zone.Count);
        if (handCount >= 2 && offers.FirstOrDefault(offer => offer.Action is PlayCardAction play && IsLand(play.Card)) is { } landDrop)
            return landDrop.Action;

        var tap = offers.FirstOrDefault(offer => offer.Action is ActivateAbilityAction activate
            && !commandZone.Contains(activate.Card) && offer.ResourceGain is { Count: > 0 }
            && IsLand(activate.Card) && cards[activate.Card].Controller == view.Viewer);
        if (tap is not null)
            return tap.Action;

        return momir
            .Select(offer => (Offer: offer, Activation: (ActivateAbilityAction)offer.Action))
            .OrderByDescending(entry => AnnouncedX(entry.Activation))
            .ThenByDescending(entry => entry.Activation.ChosenCostCards.Count == 1 && IsLand(entry.Activation.ChosenCostCards[0]))
            .First().Offer.Action;
    }

    /// <summary>The X an avatar offer announces (<c>x:N</c> in its choices), or -1 when it announces none.</summary>
    private static int AnnouncedX(ActivateAbilityAction activation) =>
        activation.ChosenModes.FirstOrDefault(mode => mode.StartsWith("x:", StringComparison.Ordinal)) is { } chosen
        && int.TryParse(chosen.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? x : -1;
}
