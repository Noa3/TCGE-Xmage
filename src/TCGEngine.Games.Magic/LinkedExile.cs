// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ enters the battlefield, exile [another] target ..." paired with "When ~ leaves the battlefield, return the exiled
/// card to the battlefield under its owner's control." (Oblivion Ring, Fiend Hunter, Journey to Nowhere): two linked
/// triggered abilities (CR 607.2a). The entry exile records the exiled card on the permanent only while the permanent is
/// still on the battlefield, so an entry trigger that resolves after the permanent left exiles the card for good; the
/// departure trigger (TriggerType.OnLeavesBattlefield, queued by MagicRules.OnBattlefieldDeparture) returns what was recorded.
/// </summary>
internal static class LinkedExile
{
    private const string LinkPrefix = "magic.linked-exile:";

    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature", "this enchantment", "this permanent", "this artifact" }
            .Select(subject => $"When {subject} leaves the battlefield, ");

    private const string Body = "return the exiled card to the battlefield under its owner's control.";
    private const string HandBody = "return the exiled card to its owner's hand.";

    // "When ~ leaves the battlefield, return all cards exiled with it to the battlefield under their owners' control." (Admonition Angel).
    private const string AllBody = "return all cards exiled with it to the battlefield under their owners' control.";
    // "When ~ dies, put each permanent card exiled with it onto the battlefield under the control of that card's owner." (Trove Warden).
    internal const string DiesBody = "put each permanent card exiled with it onto the battlefield under the control of that card's owner.";

    private static bool IsLine(string text, string name) =>
        Heads(name).Any(head => text.Trim() == head + Body || text.Trim() == head + HandBody || text.Trim() == head + AllBody);

    private static bool IsHandLine(string text, string name) =>
        Heads(name).Any(head => text.Trim() == head + HandBody);

    internal static bool HasLine(CardDefinition definition) =>
        (definition.OracleText.Contains("leaves the battlefield, return the exiled card", StringComparison.Ordinal)
            || definition.OracleText.Contains("leaves the battlefield, return all cards exiled with it", StringComparison.Ordinal))
        && definition.OracleText.Split('$').Any(field => IsLine(PrintedEntities.Fold(field), definition.Name))
        // Trove Warden: the dies sentence returns what its landfall exile linked to it.
        || definition.OracleText.Contains(" dies, " + DiesBody, StringComparison.Ordinal);

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (!IsLine(text, card.Name) || !card.OracleText.Split('$').Any(IsEntryExile)) return null;
        IEffect effect = IsHandLine(text, card.Name) ? new ReturnLinkedExileToHandEffect() : new ReturnLinkedExileEffect();
        return new TriggeredAbility(id, Heads(card.Name).First(head => text.Trim().StartsWith(head, StringComparison.Ordinal)).TrimEnd(' ', ','),
            TriggerType.OnLeavesBattlefield, [], [], [effect], text.Trim(), [], needsOnBattlefield: false, step: "");
    }

    // The paired entry line exiles one target permanent or a chosen card from the revealed hand.
    private static bool IsEntryExile(string field)
    {
        var text = AbilityWords.Strip(field.Trim());
        // "Landfall - Whenever a land enters the battlefield under your control, you may exile target nonland permanent ..." (Admonition Angel).
        if (text.StartsWith("Whenever a land enters", StringComparison.Ordinal)
            && (text.Contains(", exile target ", StringComparison.Ordinal) || text.Contains(", you may exile target ", StringComparison.Ordinal))
            && !text.Contains(" all ", StringComparison.Ordinal) && !text.Contains(" until ", StringComparison.Ordinal)) return true;
        if (!text.StartsWith("When ", StringComparison.Ordinal)
            || !(text.Contains(" enters the battlefield, ", StringComparison.Ordinal) || text.Contains(" enters, ", StringComparison.Ordinal)))
            return false;
        if (text.Contains("reveals their hand", StringComparison.Ordinal)
            && text.Contains("Exile that card", StringComparison.Ordinal)) return true;
        return (text.Contains(", exile ", StringComparison.Ordinal) || text.Contains(", you may exile ", StringComparison.Ordinal))
            && text.Contains(" target ", StringComparison.Ordinal) && !text.Contains(" all ", StringComparison.Ordinal)
            && !text.Contains(" until ", StringComparison.Ordinal);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnLeavesBattlefield, NeedsOnBattlefield: false, Costs.Count: 0, Targets.Count: 0,
                Conditions.Count: 0, Step.Length: 0 }) return false;
        var expectedHand = IsHandLine(ability.Text, definition.Name);
        return IsLine(ability.Text, definition.Name)
            && (ability.Effects is [ReturnLinkedExileEffect] && !expectedHand
                || ability.Effects is [ReturnLinkedExileToHandEffect] && expectedHand)
            && definition.OracleText.Split('$').Any(IsEntryExile);
    }

    internal static void RecordFromSource(MatchState state, CardInstanceId sourceId, CardInstanceId exiled)
    {
        if (state.Cards.TryGet(sourceId) is not { Zone.Kind: ZoneKind.Battlefield } source
            || state.Cards.TryGet(exiled) is not { Zone.Kind: ZoneKind.Exile }) return;
        var definition = state.Cards.GetDefinition(source.Id);
        if (HasLine(definition))
            source.Tags.Add(LinkPrefix + exiled.Value.ToString(CultureInfo.InvariantCulture));
        // Imprint (CR 607.3): the exile is linked for the source's static abilities,
        // not returned when it leaves; only the last imprinted card shapes it.
        if (DuplicantStatics.IsSource(definition))
        {
            source.Tags.RemoveWhere(tag => tag.StartsWith(DuplicantStatics.ImprintTagPrefix, StringComparison.Ordinal));
            source.Tags.Add(DuplicantStatics.ImprintTagPrefix + exiled.Value.ToString(CultureInfo.InvariantCulture));
        }
    }

    internal static void Record(EffectContext ctx, CardInstanceId exiled) =>
        RecordFromSource(ctx.State, ctx.Resolution.Source, exiled);

    internal static IReadOnlyList<CardInstanceId> Linked(CardInstance source) =>
        source.Tags.Where(tag => tag.StartsWith(LinkPrefix, StringComparison.Ordinal))
            .Select(tag => long.TryParse(tag.AsSpan(LinkPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? new CardInstanceId(value) : CardInstanceId.None)
            .Where(id => id.IsValid).ToArray();

    internal static void Forget(CardInstance source) => source.Tags.RemoveWhere(tag => tag.StartsWith(LinkPrefix, StringComparison.Ordinal));
}

/// <summary>Returns the cards the entry ability of this object exiled from a revealed hand to their owners' hands.</summary>
internal sealed class ReturnLinkedExileToHandEffect : EffectComponent
{
    public override string Id => "return-linked-exile-to-hand";
    public override string Describe() => "return the exiled card to its owner's hand";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source) return;
        var linked = LinkedExile.Linked(source);
        LinkedExile.Forget(source);
        foreach (var id in linked)
        {
            if (ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Exile } exiled) continue;
            ctx.Runtime.MoveCard(exiled.Id, ZoneId.Of(ZoneKind.Hand, exiled.Owner));
            ctx.Log($"{ctx.State.Cards.GetDefinition(exiled.Id).Name} returns to its owner's hand.");
        }
    }
}

/// <summary>Returns the cards the entry ability of this object exiled to the battlefield under their owners' control.</summary>
internal sealed class ReturnLinkedExileEffect : EffectComponent
{
    public override string Id => "return-linked-exile";
    public override string Describe() => "return the exiled card to the battlefield under its owner's control";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source) return;
        var linked = LinkedExile.Linked(source);
        LinkedExile.Forget(source);
        foreach (var id in linked)
        {
            if (ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Exile } exiled) continue;
            exiled.Controller = exiled.Owner;
            ctx.Runtime.MoveCard(exiled.Id, ZoneId.Battlefield);
            ctx.Log($"{ctx.State.Cards.GetDefinition(exiled.Id).Name} returns to the battlefield.");
        }
    }
}

public sealed partial class MagicRules
{
    // CR 603.6c/603.10a: a leaves-the-battlefield ability looks back; queued as the permanent leaves.
    private void CollectLinkedExileDeparture(MatchState state, CardInstanceId id)
    {
        var card = state.Cards.Get(id);
        if (card.IsFaceDown || !HasPrintedAbilities(card)) return;
        var definition = state.Cards.GetDefinition(id);
        if (!LinkedExile.HasLine(definition)) return;
        var ability = _pool.GetTriggeredAbilities(definition).FirstOrDefault(candidate => LinkedExile.Supports(definition, candidate));
        if (ability is null || !state.TryGetPlayer(card.Controller, out var player) || player.HasLost) return;
        _waitingTriggers.Add(new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{ability.Trigger}:{id}:{_triggers.NextSequence++}"),
            Ability = ability, Source = id, Controller = card.Controller, TriggerObject = new(id, IncarnationOf(id)),
            Reason = "leaving the battlefield",
        });
    }
}
