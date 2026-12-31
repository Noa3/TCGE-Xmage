// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Gain control of ... until end of turn" as a bounded control change. The change lives on the permanent as a
/// turn-bound record "previous&gt;new", so a snapshot carries it and the rules module can end it at cleanup
/// (CR 514.2) or when the player who took control leaves the game (CR 800.4a).
/// </summary>
internal static class ControlUntilEndOfTurn
{
    internal const string Kind = "magic.control-until-eot";
    private const string TapSuffix = ":tap";

    internal static string Encode(PlayerId previous, PlayerId thief, bool tapWhenControlEnds) =>
        string.Create(CultureInfo.InvariantCulture, $"{previous.Value}>{thief.Value}{(tapWhenControlEnds ? TapSuffix : "")}");

    internal static bool TryDecode(string? text, out PlayerId previous, out PlayerId thief, out bool tapWhenControlEnds)
    {
        previous = thief = PlayerId.None;
        tapWhenControlEnds = false;
        if (text is null) return false;
        if (text.EndsWith(TapSuffix, StringComparison.Ordinal))
        {
            tapWhenControlEnds = true;
            text = text[..^TapSuffix.Length];
        }
        var parts = text.Split('>');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var from)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var to) || from == to) return false;
        previous = new PlayerId(from);
        thief = new PlayerId(to);
        return text == string.Create(CultureInfo.InvariantCulture, $"{from}>{to}");
    }

    /// <summary>Takes control now. Having it already is not a change, so nothing is recorded.</summary>
    internal static void Take(MatchState state, CardInstance card, PlayerId thief, bool tapWhenControlEnds)
    {
        var previous = card.Controller;
        if (previous == thief) return;
        card.TurnBound.Add(new TurnBoundEffect(Kind, Encode(previous, thief, tapWhenControlEnds), state.TurnNumber));
        card.Controller = thief;
        // CR 302.6: the new controller has not controlled it since their turn began; haste, if granted, ignores this.
        card.HasSummoningSickness = true;
    }

    /// <summary>
    /// Ends the selected changes, newest first, so a chain of thefts unwinds to the original controller.
    /// A change that a later one has already superseded only disappears; it does not move the permanent.
    /// </summary>
    internal static void End(MatchState state, IEffectRuntime runtime, CardInstance card, Func<TurnBoundEffect, PlayerId, bool> ends)
    {
        for (var index = card.TurnBound.Count - 1; index >= 0; index--)
        {
            var effect = card.TurnBound[index];
            if (effect.Kind != Kind || !TryDecode(effect.Keyword, out var previous, out var thief, out var tap) || !ends(effect, thief)) continue;
            card.TurnBound.RemoveAt(index);
            if (card.Controller != thief) continue;
            // If the earlier controller is gone, the permanent's owner is the next candidate.
            card.Controller = state.TryGetPlayer(previous, out var heir) && !heir.HasLost ? previous : card.Owner;
            card.HasSummoningSickness = true;
            if (tap && card.Zone.Kind == ZoneKind.Battlefield && !card.IsTapped) runtime.Tap(card.Id);
        }
    }
}

/// <summary>
/// "Gain control of target creature until end of turn. Untap it. It gains haste until end of turn." Ray of Command also
/// taps the creature when control ends.
/// </summary>
internal sealed class GainControlUntilEndOfTurnEffect(bool tapWhenControlEnds = false, bool untapAndHaste = true, bool creatureOnly = true)
    : EffectComponent
{
    public bool TapWhenControlEnds { get; } = tapWhenControlEnds;
    public bool UntapAndHaste { get; } = untapAndHaste;
    public bool CreatureOnly { get; } = creatureOnly;

    public override string Id => (UntapAndHaste ? "gain_control_until_eot_untap_haste" : "gain_control_until_eot" + (CreatureOnly ? "" : ":permanent"))
        + (TapWhenControlEnds ? ":tap_when_control_ends" : "");

    public override string Describe() => UntapAndHaste
        ? "gain control of target creature until end of turn, untap it, and it gains haste" + (TapWhenControlEnds ? "; tap it when you lose control" : "")
        : "gain control of target " + (CreatureOnly ? "creature" : "permanent") + " until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || CreatureOnly && !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature))
        {
            ctx.Log("The target is no longer on the battlefield.");
            return;
        }
        ControlUntilEndOfTurn.Take(ctx.State, target, ctx.Controller, TapWhenControlEnds);
        if (!UntapAndHaste) return;
        ctx.Runtime.Untap(target.Id);
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Haste).Resolve(ctx);
    }
}
