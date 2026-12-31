// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class UndercityRules
{
    // Permutations of the looked-at prefix, split at TopCount. None of these ids names a private card.
    private sealed record Placement(string Id, string Label, int TopCount, bool Reverse);
    private static readonly Placement[] ScryOne = [new("top", "Keep on top", 1, false), new("bottom", "Put on bottom", 0, false)];
    private static readonly Placement[] ScryTwo = [
        new("keep-12", "Keep 1 then 2 on top", 2, false), new("keep-21", "Keep 2 then 1 on top", 2, true),
        new("split-12", "Keep 1 on top; put 2 on bottom", 1, false), new("split-21", "Keep 2 on top; put 1 on bottom", 1, true),
        new("bottom-12", "Put 1 then 2 on bottom", 0, false), new("bottom-21", "Put 2 then 1 on bottom", 0, true)];

    private sealed class LibraryEffect(int room) : EffectComponent
    {
        public override string Id => $"{Prefix}library:{room}";
        public override string Describe() => Names[room];
        public override void Resolve(EffectContext ctx)
        {
            var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
            if (room == 9)
                ctx.Runtime.Log($"{ctx.Controller} reveals: " + string.Join(", ", library.Order.Take(10).Select(id => ctx.State.Cards.GetDefinition(id).Name)) + ".");
            var question = LibraryQuestion(ctx.State, ctx.Controller, ctx.Resolution, room, ctx.Runtime.NewDecisionId());
            if (question is not null) Ask(ctx, question);
            else if (room != 3) ctx.Runtime.Shuffle(library.Id);
        }
    }

    private static DecisionRequest? LibraryQuestion(MatchState state, PlayerId player, AbilityResolution resolution, int room, DecisionId id)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (room == 3)
        {
            var look = library.Order.Take(2).ToArray();
            if (look.Length == 0) return null;
            var placements = look.Length == 1 ? ScryOne : ScryTwo;
            return new(id, player, DecisionKind.ChooseOne,
                "Scry 2: " + string.Join("; ", look.Select((card, index) => $"{index + 1}: {state.Cards.GetDefinition(card).Name}")),
                placements.Select((p, i) => new DecisionOption(p.Id, p.Label, look[i % look.Length])).ToArray(), abilityId: Key("scry", resolution));
        }
        bool search = room == 1;
        var domain = search ? library.Order : library.Order.Take(10);
        var options = domain.Where(card => search ? MagicBasicLands.Is(state.Cards.GetDefinition(card))
            : state.Cards.GetDefinition(card).HasType(MagicCardTypes.Creature))
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)).ToList();
        if (search) options.Add(new DecisionOption(DecisionOptions.Decline, "Find no basic land"));
        if (options.Count == 0) return null;
        return new(id, player, DecisionKind.ChooseCard, search ? "Find a basic land to reveal, or fail to find." : "Choose a revealed creature to enter the battlefield.",
            options, abilityId: Key(search ? "search" : "throne", resolution));
    }

    internal static DecisionRequest? ExpectedResolutionQuestion(MatchState state, StackEntry entry, DecisionRequest question)
    {
        // Dungeon questions first: a venture can trail a spell's other instructions (Bar the Gate), so its
        // entry is a spell, not the triggered ability the Undercity branch question rides on.
        if (entry.Resolution.Ability is DungeonRules.DungeonRoomAbility dungeonRoom
            && !entry.Countered && entry.Controller == question.Player && entry.Resolution.SuspendedDecision == question.Id)
            return DungeonRules.ExpectedRoomQuestion(state, entry, dungeonRoom, question);
        if (entry.Resolution.Ability.Effects is { Count: > 0 } ventureEffects && ventureEffects[^1] is VentureIntoDungeonEffect
            && !entry.Countered && entry.Controller == question.Player && entry.Resolution.SuspendedDecision == question.Id)
            return DungeonRules.ExpectedVentureQuestion(state, entry, question);
        if (entry.Kind != StackItemKind.TriggeredAbility || entry.Countered || entry.Controller != question.Player
            || entry.Resolution.SuspendedDecision != question.Id) return null;
        if (entry.Resolution.Ability is RoomAbility { Room: 1 or 3 or 9 } room)
            return LibraryQuestion(state, entry.Controller, entry.Resolution, room.Room, question.Id);
        if (entry.Resolution.Ability.Effects is not [VentureUndercityEffect] || question.AbilityId != Key("branch", entry.Resolution)
            || state.Player(entry.Controller).Resources[RoomKey] is not (1 or 2 or 3 or 5)) return null;
        return Branch(state, entry.Controller, entry.Resolution, question.Id);
    }

    // Caller has already checked that this is the viewer's own library and their own question.
    internal static bool CanInspect(MatchState state, DecisionRequest question, CardInstanceId card)
    {
        if (!IsQuestion(question) || state.Stack.LastOrDefault() is not { Countered: false } entry
            || entry.Controller != question.Player || entry.Resolution.SuspendedDecision != question.Id) return false;
        if (entry.Resolution.Ability is DungeonRules.DungeonRoomAbility dungeonRoom)
            return dungeonRoom.Effects is [DungeonScryEffect scry]
                && question.AbilityId == Key($"scry{scry.Count}", entry.Resolution)
                && state.Zone(ZoneId.Of(ZoneKind.Library, question.Player)).Order.Take(scry.Count).Contains(card);
        if (entry.Resolution.Ability is not RoomAbility room) return false;
        return room.Room == 1 && question.AbilityId == Key("search", entry.Resolution)
            || room.Room == 3 && question.AbilityId == Key("scry", entry.Resolution)
                && state.Zone(ZoneId.Of(ZoneKind.Library, question.Player)).Order.Take(2).Contains(card);
    }

    internal static int ApplyResolutionChoice(EffectContext ctx, DecisionOption option, Action<CardInstanceId> throneEntry)
    {
        if (ctx.Resolution.Ability.Effects is { Count: > 0 } ventureEffects && ventureEffects[^1] is VentureIntoDungeonEffect)
            return DungeonRules.ApplyVentureChoice(ctx, option);
        if (ctx.Resolution.Ability is DungeonRules.DungeonRoomAbility dungeonRoom)
        {
            DungeonRules.ApplyRoomChoice(ctx, dungeonRoom, option);
            return 0;
        }
        if (ctx.Resolution.Ability is not RoomAbility room)
        {
            Enter(ctx.State.Player(ctx.Controller), option.Amount, ctx.Runtime);
            return 0;
        }
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        if (room.Room == 3)
        {
            var prefix = library.Order.Take(2).ToArray();
            var placement = (prefix.Length == 1 ? ScryOne : ScryTwo).Single(p => p.Id == option.Id);
            var order = placement.Reverse ? prefix.Reverse().ToArray() : prefix;
            ctx.Runtime.ReorderLibraryPrefix(ctx.Controller, prefix, order.Take(placement.TopCount).ToArray(), order.Skip(placement.TopCount).ToArray());
            return 0;
        }
        if (option.Card is { } card)
        {
            if (room.Room == 9) throneEntry(card);
            else
            {
                ctx.Runtime.Log($"{ctx.Controller} reveals {ctx.State.Cards.GetDefinition(card).Name} and puts it into their hand.");
                ctx.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
            }
        }
        ctx.Runtime.Shuffle(library.Id);
        return 0;
    }
}
