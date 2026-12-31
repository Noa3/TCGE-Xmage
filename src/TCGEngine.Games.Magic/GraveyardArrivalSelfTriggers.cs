// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ is put into a graveyard from anywhere, shuffle it into its owner's library." (Serra Avatar) and "When ~ is put into
/// a graveyard from anywhere, its owner shuffles their graveyard into their library." (Emrakul, the Aeons Torn): the card's own
/// trigger on arriving in a graveyard from any zone (CR 603.6a, 603.10a looks back), collected by the move hook
/// (MagicRules.OnCardMoved) for the card itself while it is in the graveyard.
/// </summary>
internal static class GraveyardArrivalSelfTriggers
{
    private const string Tail = " is put into a graveyard from anywhere, ";
    private const string ShuffleItself = "shuffle it into its owner's library.";
    private const string ShuffleGraveyard = "its owner shuffles their graveyard into their library.";

    private static IEnumerable<string> Heads(string name)
    {
        yield return "When " + name + Tail;
        if (name.Contains(',')) yield return "When " + name[..name.IndexOf(',')] + Tail;
        yield return "When this card" + Tail;
        yield return "When this creature" + Tail;
    }

    private static string? Body(string name, string line)
    {
        var text = line.Trim();
        return Heads(name).FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } head ? text[head.Length..] : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        IEffect? effect = Body(card.Name, line) switch
        {
            ShuffleItself => new ShuffleArrivedCardIntoLibraryEffect(),
            ShuffleGraveyard => new OwnerShufflesGraveyardIntoLibraryEffect(),
            _ => null,
        };
        var text = line.Trim();
        return effect is null ? null
            : new TriggeredAbility($"{card.Id}:event{index}", text[..text.IndexOf(", ", StringComparison.Ordinal)], TriggerType.OnLeftGraveyard,
                [], [], [effect], text, [new PutIntoGraveyardFromAnywhereCondition()], needsOnBattlefield: false, step: "");
    }

    internal static bool Is(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLeftGraveyard, NeedsOnBattlefield: false, Conditions: [PutIntoGraveyardFromAnywhereCondition] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        Is(ability) && ability is { Costs.Count: 0, Targets.Count: 0, Step.Length: 0 }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && Body(definition.Name, ability.Text) is var body
        && (body == ShuffleItself && ability.Effects is [ShuffleArrivedCardIntoLibraryEffect]
            || body == ShuffleGraveyard && ability.Effects is [OwnerShufflesGraveyardIntoLibraryEffect]);
}

/// <summary>The condition marking a card's own "put into a graveyard from anywhere" trigger (never checked on resolution).</summary>
internal sealed class PutIntoGraveyardFromAnywhereCondition : ICondition
{
    public string Describe() => "this card was put into a graveyard";
    public bool IsMet(EffectContext ctx) => true;
}

/// <summary>"shuffle it into its owner's library": the source card, if it is still in a graveyard.</summary>
internal sealed class ShuffleArrivedCardIntoLibraryEffect : EffectComponent
{
    public override string Id => "shuffle-arrived-card-into-library";
    public override string Describe() => "shuffle it into its owner's library";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        var library = ZoneId.Of(ZoneKind.Library, card.Owner);
        ctx.Runtime.MoveCard(card.Id, library);
        ctx.Runtime.Shuffle(library);
    }
}

/// <summary>"its owner shuffles their graveyard into their library" (the source's owner's whole graveyard).</summary>
internal sealed class OwnerShufflesGraveyardIntoLibraryEffect : EffectComponent
{
    public override string Id => "owner-shuffles-graveyard-into-library";
    public override string Describe() => "its owner shuffles their graveyard into their library";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } card) return;
        var library = ZoneId.Of(ZoneKind.Library, card.Owner);
        foreach (var id in ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Owner)).Order.ToArray())
            ctx.Runtime.MoveCard(id, library);
        ctx.Runtime.Shuffle(library);
    }
}

public sealed partial class MagicRules
{
    /// <summary>The arriving card's own "put into a graveyard from anywhere" triggers (GraveyardArrivalSelfTriggers).</summary>
    private void CollectGraveyardArrivalSelfTriggers(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (to.Kind != ZoneKind.Graveyard || from.Kind == ZoneKind.Graveyard || state.Cards.TryGet(id) is not { } card) return;
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(id)).Where(GraveyardArrivalSelfTriggers.Is))
        {
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"{ability.Trigger}:{id}:{_triggers.NextSequence++}"),
                Ability = ability, Source = id, Controller = card.Owner, Reason = "this card was put into a graveyard",
                Targets = ability.Targets,
            });
            runtime.Log($"{card.Owner} has a waiting trigger: {ability.Name}");
        }
    }
}
