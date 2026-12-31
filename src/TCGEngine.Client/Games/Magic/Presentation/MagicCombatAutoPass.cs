// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Which Magic combat priority windows the client may pass for the player: a beginning of combat, combat damage or end of
/// combat step in which passing priority is all the player could do.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the client passes at all.</b> Every combat phase gives priority in its beginning of combat step (CR 507.2), after
/// the damage of each combat damage step (CR 510.3) and in its end of combat step (CR 511.1). A seated player passes two to
/// four more times per combat phase than before those windows were exact, mostly with nothing they could do there. The
/// player's setting (<c>ClientPreferences.SkipEmptyCombatSteps</c>, on by default) lets the client press that pass.
/// </para>
/// <para>
/// <b>Only the exact empty shape.</b> A Magic match without a result, the viewer's own priority, no question pending, one
/// of those three steps, and every received offer is the viewer's pass, a concession or a pure mana ability - an offer whose
/// <see cref="LegalAction.ResourceGain"/> the rules module filled, which it does only for a mana ability without targets
/// that just taps and adds mana. Anything else on offer - an instant, an ability, a special action, a mana ability with
/// another cost - and the window is the player's again. Every other step is the player's whatever it offers. The command
/// sent is the received pass offer, unchanged.
/// </para>
/// <para>
/// <b>A mana source is not nothing.</b> A spell or ability may be paid for with mana abilities activated while it is cast
/// or activated (CR 601.2g-h, 602.2b), but this rules module offers it only once its mana is in the pool: a player with
/// Lightning Bolt in hand and an untapped Mountain is offered the Mountain's mana ability and the pass, not the Bolt. So
/// while a mana ability is on offer, the player's own visible cards decide (<see cref="CouldSpendMana"/>); each check
/// errs towards keeping the window, because a window kept costs a click and a window passed costs a play.
/// </para>
/// </remarks>
public static class MagicCombatAutoPass
{
    /// <summary>The steps whose empty windows may be passed, with the turn guide's caption key of each.</summary>
    public static string? StepKey(string? phaseStep) => phaseStep switch
    {
        "BeginningOfCombatPriority" => "match.turn.phase.beginning_of_combat",
        "AfterDamagePriority" => "match.turn.phase.after_damage",
        "EndOfCombatPriority" => "match.turn.phase.end_of_combat",
        _ => null,
    };

    /// <summary>The received pass to send for the player, or null when the moment is theirs to decide.</summary>
    public static LegalAction? Pass(PlayerView view, string? gameId, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!enabled || !string.Equals(gameId, "magic", StringComparison.Ordinal) || view.Outcome is not null
            || !view.Viewer.IsValid || view.PendingDecisions.Count != 0 || view.Phase != "Combat"
            || StepKey(view.PhaseStep) is null || view.PriorityPlayer != view.Viewer
            || view.Players.FirstOrDefault(player => player.Id == view.Viewer) is not { HasLost: false }) return null;
        LegalAction? pass = null;
        var manaSource = false;
        foreach (var offer in view.LegalActions)
        {
            if (offer.Action is ConcedeAction) continue;
            if (offer.Action is PassPriorityAction && offer.Action.Player == view.Viewer && pass is null) { pass = offer; continue; }
            if (IsManaProduction(offer, view.Viewer)) { manaSource = true; continue; }
            // A server's own offers to pass further ahead are passes too, only longer ones.
            if (offer.Action is TakeSpecialAction special && special.PermissionId.Contains(":skip:", StringComparison.Ordinal)) continue;
            return null;
        }
        return pass is null || manaSource && CouldSpendMana(view) ? null : pass;
    }

    /// <summary>
    /// Whether one of the viewer's own visible cards could spend mana at instant speed, were mana made now.
    /// </summary>
    /// <remarks>
    /// Read from what the view shows the viewer about their own cards, never from the rules: an instant or a card with flash
    /// in hand or the command zone; a card in hand whose text names an ability that works from there (cycling, ninjutsu,
    /// channel, bloodrush, reinforce); an instant in the graveyard or exile whose text names a way to cast it from there
    /// (flashback, jump-start, retrace, escape, foretell); a priced activated ability - published activation costs, or a
    /// mana symbol before the colon of a line of an own permanent's or own card's text outside the library; an own
    /// permanent that lets spells be cast as though they had flash; an own face-down permanent, which can be turned face up.
    /// Reminder text in parentheses is not read.
    /// </remarks>
    public static bool CouldSpendMana(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.InspectableCards.Any(card => card.Zone.Kind == ZoneKind.Battlefield)) return true;
        var known = view.AllKnownCards.GroupBy(card => card.Id).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        foreach (var zone in view.Zones)
        foreach (var reference in zone.Cards)
        {
            if (!reference.Revealed || !known.TryGetValue(reference.Id, out var card)) continue;
            var text = WithoutReminders(card.OracleText);
            var own = zone.Zone.Owner == view.Viewer;
            var spends = zone.Zone.Kind switch
            {
                ZoneKind.Battlefield => card.Controller == view.Viewer && (card.ActivationCosts is { Count: > 0 }
                    || PricedActivation(text) || Mentions(text, GrantedFlash)),
                ZoneKind.Hand or ZoneKind.CommandZone => own && !HasType(card, "Land")
                    && (InstantSpeed(card, text) || Mentions(text, HandAbilities) || PricedActivation(text)),
                ZoneKind.Graveyard or ZoneKind.Exile => own
                    && (InstantSpeed(card, text) && Mentions(text, CastFromThere) || PricedActivation(text)),
                _ => false,
            };
            if (spends) return true;
        }
        return false;
    }

    private static readonly string[] HandAbilities = ["cycling", "ninjutsu", "channel", "bloodrush", "reinforce"];
    private static readonly string[] CastFromThere = ["flashback", "jump-start", "retrace", "escape", "foretell"];
    private static readonly string[] GrantedFlash = ["as though it had flash", "as though they had flash"];
    private static readonly Regex Reminder = new(@"\([^()]*\)", RegexOptions.CultureInvariant);
    private static readonly Regex Symbol = new(@"\{([^{}]+)\}", RegexOptions.CultureInvariant);

    private static string WithoutReminders(string? text) => Reminder.Replace(text ?? "", "");

    private static bool Mentions(string text, string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static bool HasType(CardView card, string type) =>
        card.Types.Any(value => value.Equals(type, StringComparison.OrdinalIgnoreCase));

    private static bool InstantSpeed(CardView card, string text) => HasType(card, "Instant")
        || card.Keywords.Any(keyword => keyword.Equals("flash", StringComparison.OrdinalIgnoreCase))
        || text.Split('\n').Any(line => line.Trim().Equals("Flash", StringComparison.OrdinalIgnoreCase));

    /// <summary>A line "cost: effect" whose cost holds a mana symbol - anything in braces but the tap, untap and energy symbols.</summary>
    private static bool PricedActivation(string text) => text.Split('\n').Any(line =>
    {
        var colon = line.IndexOf(':');
        return colon > 0 && Symbol.Matches(line[..colon])
            .Any(match => match.Groups[1].Value.ToUpperInvariant() is not ("T" or "Q" or "E"));
    });

    /// <summary>A mana ability that only taps and adds mana, as the rules module marks it; never a rules decision here.</summary>
    private static bool IsManaProduction(LegalAction offer, PlayerId viewer) =>
        offer.Action is ActivateAbilityAction { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0 } ability
        && ability.Player == viewer && offer.ResourceGain is { Count: > 0 } gains && gains.Values.All(amount => amount > 0);
}
