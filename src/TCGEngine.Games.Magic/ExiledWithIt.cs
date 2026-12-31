// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile up to two target cards from a single graveyard." as an activation body, linked to its source (Unlicensed Hearse):
/// every card it exiles is recorded on the source, and "~'s power and toughness are each equal to the number of cards
/// exiled with it" counts the recorded cards that are still in exile (CR 607.2a; a card that leaves exile is a new object,
/// CR 400.7). The record belongs to the permanent: it is kept in its tags (so in snapshots) and dropped when the permanent
/// leaves the battlefield, because the object that returns is a new one.
/// </summary>
internal static class ExiledWithIt
{
    internal const string Sentence = "Exile up to two target cards from a single graveyard.";
    internal const string TagPrefix = "magic.exiled-with-it:";

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(string body) =>
        body.Trim() == Sentence ? ([new CardsInSingleGraveyardTargetSpec(2)], [new ExileTargetsWithSourceEffect()]) : null;

    internal static bool IsCount(string what) => what == "cards exiled with it";

    internal static int Count(MatchState state, CardInstance source) =>
        source.Zone.Kind != ZoneKind.Battlefield || source.Tags.Count == 0 ? 0
            : Linked(source).Count(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Exile });

    internal static IEnumerable<CardInstanceId> Linked(CardInstance source) =>
        source.Tags.Where(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal))
            .Select(tag => long.TryParse(tag.AsSpan(TagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? new CardInstanceId(value) : CardInstanceId.None)
            .Where(id => id.IsValid);

    internal static void Record(CardInstance source, CardInstanceId exiled) =>
        source.Tags.Add(TagPrefix + exiled.Value.ToString(CultureInfo.InvariantCulture));

    internal static void Forget(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Tags.Count: > 0 } left)
            left.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
    }
}

/// <summary>Exiles each target card still in its graveyard and records it on the source, if the source is still on the battlefield.</summary>
internal sealed class ExileTargetsWithSourceEffect : EffectComponent
{
    public override string Id => "exile-targets-linked-to-source";
    public override string Describe() => "exile the target cards; they are exiled with this permanent";

    public override void Resolve(EffectContext ctx)
    {
        var source = ctx.State.Cards.TryGet(ctx.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } onBattlefield ? onBattlefield : null;
        foreach (var target in ctx.Resolution.Targets.Distinct())
        {
            if (ctx.State.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Graveyard } card) continue;
            ctx.Runtime.MoveCard(target, ZoneId.Of(ZoneKind.Exile, card.Owner));
            if (ctx.State.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Exile }) continue;
            ctx.Log($"{ctx.State.Cards.GetDefinition(target).Name} is exiled.");
            if (source is not null) ExiledWithIt.Record(source, target);
        }
    }
}
