// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Scry N as a dungeon room ability: look at the top N, then a private keep/bottom choice over every
/// ordering (the Undercity Lost Well pattern, generalized to any count).
/// </summary>
internal sealed class DungeonScryEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"magic.dungeon.scry:{count}";
    public override string Describe() => $"Scry {count}.";

    internal sealed record Placement(string Id, string Label, int TopCount, int[] Order);

    internal static IReadOnlyList<Placement> Placements(MatchState state, PlayerId player, int count)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        var look = library.Order.Take(count).ToArray();
        var names = look.Select(id => state.Cards.GetDefinition(id).Name).ToArray();
        var result = new List<Placement>();
        foreach (var perm in Permutations(look.Length))
            for (var top = look.Length; top >= 0; top--)
            {
                var kept = perm.Take(top).Select(i => names[i]).ToArray();
                var bottom = perm.Skip(top).Select(i => names[i]).ToArray();
                var label = top == look.Length ? $"Keep on top: {string.Join(", ", kept)}"
                    : top == 0 ? $"Put on bottom: {string.Join(", ", bottom)}"
                    : $"Keep {string.Join(", ", kept)} on top; put {string.Join(", ", bottom)} on bottom";
                result.Add(new Placement($"s{top}:{(string.Join("-", perm))}", label, top, perm.ToArray()));
            }
        return result;
    }

    private static IEnumerable<int[]> Permutations(int n)
    {
        var current = Enumerable.Range(0, n).ToArray();
        yield return current.ToArray();
        while (NextPermutation(current)) yield return current.ToArray();
    }

    private static bool NextPermutation(int[] a)
    {
        var i = a.Length - 2;
        while (i >= 0 && a[i] >= a[i + 1]) i--;
        if (i < 0) return false;
        var j = a.Length - 1;
        while (a[j] <= a[i]) j--;
        (a[i], a[j]) = (a[j], a[i]);
        Array.Reverse(a, i + 1, a.Length - i - 1);
        return true;
    }

    internal DecisionRequest? Question(MatchState state, PlayerId player, AbilityResolution resolution, DecisionId id)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        var look = library.Order.Take(Count).ToArray();
        if (look.Length == 0) return null;
        return new DecisionRequest(id, player, DecisionKind.ChooseOne,
            $"Scry {Count}: " + string.Join("; ", look.Select((card, index) => $"{index + 1}: {state.Cards.GetDefinition(card).Name}")),
            Placements(state, player, Count).Select(p => new DecisionOption(p.Id, p.Label, look[p.Order.Length > 0 ? p.Order[0] : 0])).ToArray(),
            abilityId: UndercityRules.Key($"scry{Count}", resolution));
    }

    internal static void Apply(EffectContext ctx, DecisionOption option, int count)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        var prefix = library.Order.Take(count).ToArray();
        var placement = Placements(ctx.State, ctx.Controller, count).Single(p => p.Id == option.Id);
        var order = placement.Order.Select(i => prefix[i]).ToArray();
        ctx.Runtime.ReorderLibraryPrefix(ctx.Controller, prefix,
            order.Take(placement.TopCount).ToArray(), order.Skip(placement.TopCount).ToArray());
    }

    public override void Resolve(EffectContext ctx)
    {
        var question = Question(ctx.State, ctx.Controller, ctx.Resolution, ctx.Runtime.NewDecisionId());
        if (question is null) return;
        ctx.Resolution.SuspendForDecision(question.Id);
        ctx.Runtime.CreateDecision(question);
    }
}

/// <summary>
/// Tomb of Annihilation's sequential room instructions: each player in turn order discards or sacrifices
/// or loses life (Veils of Fear, Sandfall Cell), or the controller works through Oubliette's list.
/// The step (player index or Oubliette step) rides in the decision's AbilityId, so the sequence survives
/// a snapshot without side state; MagicRules applies each answer and asks the next (DungeonRuntime).
/// </summary>
internal sealed class DungeonTombEffect(DungeonRules.TombKind kind) : EffectComponent
{
    internal DungeonRules.TombKind Kind { get; } = kind;

    public override string Id => $"magic.dungeon.tomb:{kind.ToString().ToLowerInvariant()}";
    public override string Describe() => kind switch
    {
        DungeonRules.TombKind.Veils => "Each player loses 2 life unless they discard a card.",
        DungeonRules.TombKind.Sandfall => "Each player loses 2 life unless they sacrifice a creature, artifact, or land of their choice.",
        _ => "Discard a card and sacrifice a creature, an artifact, and a land.",
    };

    internal static string KeyFor(DungeonRules.TombKind kind, int step, AbilityResolution resolution) =>
        UndercityRules.Key($"tomb:{kind.ToString().ToLowerInvariant()}:{step}", resolution);

    public override void Resolve(EffectContext ctx) => DungeonRules.BeginTomb(ctx, Kind);
}

/// <summary>
/// Mad Wizard's Lair: draw three cards and reveal them; you may cast one of them without paying its mana
/// cost. The cast choice (and any targets) is asked here; MagicRules applies the cast on the answer.
/// </summary>
internal sealed class DungeonLairEffect : EffectComponent
{
    internal const string OfferPrefix = "magic.dungeon.lair:";

    internal static bool IsOffered(CardInstance card) =>
        card.Tags.Any(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    internal static void Unoffer(CardInstance card) =>
        card.Tags.RemoveWhere(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    public override string Id => "magic.dungeon.mad-mage.lair";
    public override string Describe() => "Draw three cards and reveal them. You may cast one of them without paying its mana cost.";

    internal static string ChoiceKey(AbilityResolution resolution) => UndercityRules.Key("lair", resolution);
    internal static string TargetsKey(AbilityResolution resolution) => UndercityRules.Key("lair-targets", resolution);

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        var top = library.Order.Take(3).ToArray();
        new DrawCardsEffect(3).Resolve(ctx);
        if (ctx.Resolution.SuspendedDecision is not null) return;
        ctx.Runtime.Log($"{ctx.Controller} reveals: " + string.Join(", ", top.Select(id => ctx.State.Cards.GetDefinition(id).Name)) + ".");
        var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, ctx.Controller)).Order;
        foreach (var id in top.Where(hand.Contains)) ctx.State.Cards.Get(id).Tags.Add(OfferPrefix + ctx.Resolution.Id.Value);
        var options = top.Where(hand.Contains)
            .Select(id => new DecisionOption($"card:{id.Value}", ctx.State.Cards.GetDefinition(id).Name, id)).ToList();
        options.Add(new DecisionOption(DecisionOptions.Decline, "Cast none of them"));
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne,
            "You may cast one of the revealed cards without paying its mana cost.", options,
            abilityId: ChoiceKey(ctx.Resolution));
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }
}
