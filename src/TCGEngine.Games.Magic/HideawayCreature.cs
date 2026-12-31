// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Hideaway on a permanent that is not a land (Watcher for Tomorrow, CR 702.75a): the same entry look-and-exile as the lands,
/// without entering tapped (only the land rows print that), and "When ~ leaves the battlefield, put the exiled card into its
/// owner's hand." for the card this permanent hid away.
/// </summary>
internal static partial class Hideaway
{
    internal const string LeavingPrefix = "magic.hideaway.left:";

    internal static string LeavingTag(CardInstanceId source) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{LeavingPrefix}{source.Value}");

    internal static bool IsLeavesToHandLine(string name, string line) =>
        line.Trim() is var text && (text == $"When {name} leaves the battlefield, put the exiled card into its owner's hand."
            || text == "When this creature leaves the battlefield, put the exiled card into its owner's hand."
            || text == "When this creature leaves, put the exiled card into its owner's hand.");

    /// <summary>The two triggers above, exactly as read, on a permanent card that is not a land.</summary>
    internal static bool SupportsNonLand(CardDefinition definition, TriggeredAbility ability) =>
        !definition.HasType(MagicCardTypes.Land) && definition.OracleText.Split('$').Any(IsLine)
        && (ability is { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0, Effects: [HideawayExileEffect] }
                && ability.Id == definition.Id + ":hideaway" && IsLine(ability.Text)
            || ability is { Trigger: TriggerType.OnLeavesBattlefield, Targets.Count: 0, Effects: [HideawayToHandEffect] }
                && IsLeavesToHandLine(definition.Name, ability.Text));

    internal static TriggeredAbility? ReadLeavesToHand(XmageCard card, string line, string id) =>
        IsLeavesToHandLine(card.Name, line) && card.OracleText.Split('$').Any(IsLine)
            ? new TriggeredAbility(id, $"When {card.Name} leaves the battlefield", TriggerType.OnLeavesBattlefield, [], [],
                [new HideawayToHandEffect()], line.Trim(), [], needsOnBattlefield: false, step: "")
            : null;
}

/// <summary>"put the exiled card into its owner's hand": the card this permanent's hideaway exiled, if it is still in exile.</summary>
internal sealed class HideawayToHandEffect : EffectComponent
{
    public override string Id => "hideaway-to-hand";
    public override string Describe() => "put the exiled card into its owner's hand";

    public override void Resolve(EffectContext ctx)
    {
        // The card is the one hidden away by the permanent as it last existed: marked when it left (CollectHideawayDeparture),
        // so a hideaway of the returned object (a blink) is not taken instead.
        var leaving = Hideaway.LeavingTag(ctx.Resolution.Source);
        if (ctx.State.Cards.All().FirstOrDefault(card => card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(leaving)) is not { } linked) return;
        linked.Tags.Remove(leaving);
        Hideaway.Unoffer(linked);
        linked.IsFaceDown = false;
        ctx.Runtime.MoveCard(linked.Id, ZoneId.Of(ZoneKind.Hand, linked.Owner));
        ctx.Log("The hidden card goes to its owner's hand.");
    }
}

public sealed partial class MagicRules
{
    // A non-land hideaway permanent left the battlefield: its "put the exiled card into its owner's hand" trigger waits.
    private void CollectHideawayDeparture(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        if (card.IsFaceDown || !HasPrintedAbilities(card)) return;
        var definition = state.Cards.GetDefinition(id);
        if (definition.HasType(MagicCardTypes.Land) || !definition.OracleText.Contains("put the exiled card into its owner's hand", StringComparison.Ordinal)) return;
        var ability = _pool.GetTriggeredAbilities(definition).FirstOrDefault(candidate =>
            candidate.Trigger == TriggerType.OnLeavesBattlefield && Hideaway.SupportsNonLand(definition, candidate));
        if (ability is null || !state.TryGetPlayer(card.Controller, out var player) || player.HasLost) return;
        // CR 607.2a: the link belongs to the object that left; read it now, before the card can return as a new object.
        if (Hideaway.LinkedCard(state, id) is { } hidden)
        {
            hidden.Tags.Remove(Hideaway.LinkedTag(id));
            hidden.Tags.Add(Hideaway.LeavingTag(id));
        }
        _waitingTriggers.Add(new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{ability.Trigger}:{id}:{_triggers.NextSequence++}"),
            Ability = ability, Source = id, Controller = card.Controller, TriggerObject = new(id, IncarnationOf(id)),
            Reason = "leaving the battlefield",
        });
    }
}
