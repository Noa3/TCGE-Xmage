// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile target creature you control, then return it to the battlefield under its owner's control" (and "under your control"):
/// the card leaves and comes back as a new object (CR 400.7), its entry handled like any other. "Exile another target permanent.
/// Return that card to the battlefield under its owner's control at the beginning of the next end step." exiles it with the end step
/// it returns on; MagicRules returns it when that end step begins (applied directly, like Unearth's and Dash's end-step actions).
/// A token does not return (CR 111.7); an Aura stays exiled (no host is chosen for it).
/// </summary>
internal static partial class Flicker
{
    internal const string ReturnPrefix = "magic.return-at-end-step:";

    [GeneratedRegex(@"\Aexile target (?<subject>[A-Za-z ,'-]+?)(?:, then return (?:it|that card|that creature|the exiled card|those cards) to the battlefield under (?<who>its owner's|your) control|\. (?:If you do, return|Return) (?:it|that card|that creature|the exiled card|those cards) to the battlefield under its owner's control at the beginning of the next end step(?<delayed>))\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static (string Subject, bool YourControl, bool Delayed)? Read(string clause) => Sentence().Match(clause) is { Success: true } match
        ? (match.Groups["subject"].Value, match.Groups["who"].Value == "your", match.Groups["delayed"].Success) : null;

    internal static string Return(int turn) => ReturnPrefix + turn.ToString(CultureInfo.InvariantCulture);

    internal static int? ReturnTurn(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(ReturnPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[ReturnPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) ? turn : null;

    internal static bool CanReturn(MatchState state, CardInstance card) => !card.IsToken && !AuraAttachment.IsAura(state.Cards.GetDefinition(card.Id));
}

internal sealed class FlickerEffect(bool yourControl, bool delayed) : EffectComponent
{
    internal bool YourControl { get; } = yourControl;
    internal bool Delayed { get; } = delayed;

    public override string Id => Delayed ? "flicker:next-end-step" : YourControl ? "flicker:yours" : "flicker:owner";
    public override string Describe() => Delayed
        ? "exile target permanent; return it under its owner's control at the beginning of the next end step"
        : $"exile target permanent, then return it under {(YourControl ? "your" : "its owner's")} control";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var id = target.Id;
        var exile = ZoneId.Of(ZoneKind.Exile, target.Owner);
        ctx.Runtime.MoveCard(id, exile);
        if (ctx.State.Cards.TryGet(id) is not { } card || card.Zone != exile || !Flicker.CanReturn(ctx.State, card)) return;
        if (Delayed)
        {
            var due = ctx.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup) ? checked(ctx.State.TurnNumber + 1) : ctx.State.TurnNumber;
            card.Tags.Add(Flicker.Return(due));
            return;
        }
        card.Controller = YourControl ? ctx.Controller : card.Owner;
        ctx.Runtime.MoveCard(id, ZoneId.Battlefield);
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
    }
}

public sealed partial class MagicRules
{
    // The exiled cards whose return is due at the beginning of this end step come back under their owners' control.
    private static void ReturnFlickered(MatchState state, IEffectRuntime runtime)
    {
        // Delayed returns tag the card where it waits: exile for flicker, the graveyard for a
        // dying card that comes back at the next end step (Ivory Gargoyle, Molten Firebird).
        foreach (var card in state.Cards.All().Where(card => card.Zone.Kind is ZoneKind.Exile or ZoneKind.Graveyard && Flicker.ReturnTurn(card) is { } turn
                     && turn <= state.TurnNumber).OrderBy(card => card.Id.Value).ToArray())
        {
            card.Tags.RemoveWhere(tag => tag.StartsWith(Flicker.ReturnPrefix, StringComparison.Ordinal));
            var tapped = card.Tags.Contains(SelfDelayedFlicker.TappedTag);
            var controller = SelfDelayedFlicker.ReturnController(card) is { } under && !state.Player(under).HasLost ? under : card.Owner;
            SelfDelayedFlicker.Clear(card);
            if (state.Player(card.Owner).HasLost) continue;
            card.Controller = controller;
            if (tapped) runtime.MoveCardToBattlefieldTapped(card.Id);
            else runtime.MoveCard(card.Id, ZoneId.Battlefield);
            if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
        }
    }
}
