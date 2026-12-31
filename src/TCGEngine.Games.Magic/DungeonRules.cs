// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The four dungeons a player can venture through (CR 702.151): Undercity when they have the initiative,
/// otherwise a chosen dungeon of the Mad Mage, Tomb of Annihilation or Lost Mine of Phandelver. Progress is
/// per-player state in their resources (snapshotted with the player); entering a room places its ability on
/// the stack like Undercity's rooms. Undercity keeps its own implementation and keys (UndercityRules).
/// </summary>
public static partial class DungeonRules
{
    public enum DungeonKind { Undercity = 1, MadMage = 2, Tomb = 3, LostMine = 4 }

    public const string CurrentKey = "magic.dungeon.current";
    private const string VenturesTurnKey = "magic.dungeon.ventures.turn";
    private const string VenturesCountKey = "magic.dungeon.ventures.count";

    internal static string IdOf(DungeonKind kind) => kind switch
    {
        DungeonKind.Undercity => "undercity",
        DungeonKind.MadMage => "mad-mage",
        DungeonKind.Tomb => "tomb",
        DungeonKind.LostMine => "lost-mine",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string RoomKeyOf(DungeonKind kind) =>
        kind == DungeonKind.Undercity ? UndercityRules.RoomKey : $"magic.dungeon.{IdOf(kind)}.room";

    public static string CompletedKeyOf(DungeonKind kind) =>
        kind == DungeonKind.Undercity ? UndercityRules.CompletedKey : $"magic.dungeon.{IdOf(kind)}.completed";

    internal static string WaitingKindOf(DungeonKind kind) => $"magic.dungeon.{IdOf(kind)}.waiting";

    internal static string NameOf(DungeonKind kind) => kind switch
    {
        DungeonKind.Undercity => "Undercity",
        DungeonKind.MadMage => "Dungeon of the Mad Mage",
        DungeonKind.Tomb => "Tomb of Annihilation",
        DungeonKind.LostMine => "Lost Mine of Phandelver",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static DungeonKind CurrentDungeon(PlayerState player)
    {
        var current = player.Resources[CurrentKey];
        if (current is >= 1 and <= 4) return (DungeonKind)current;
        // Games that entered Undercity before the current-dungeon key existed (or tests that set its room).
        return player.Resources[UndercityRules.RoomKey] > 0 ? DungeonKind.Undercity : 0;
    }

    internal static int CompletedCount(PlayerState player, DungeonKind kind) => player.Resources[CompletedKeyOf(kind)];

    internal static bool HasCompleted(PlayerState player, DungeonKind? kind) =>
        kind is { } wanted ? CompletedCount(player, wanted) > 0
            : Enum.GetValues<DungeonKind>().Any(each => CompletedCount(player, each) > 0);

    internal static int CompletedTotal(PlayerState player) =>
        Enum.GetValues<DungeonKind>().Sum(each => CompletedCount(player, each));

    internal static DungeonKind? KindByName(string text) => text.Trim().ToLowerInvariant() switch
    {
        "undercity" => DungeonKind.Undercity,
        "dungeon of the mad mage" => DungeonKind.MadMage,
        "tomb of annihilation" => DungeonKind.Tomb,
        "lost mine of phandelver" => DungeonKind.LostMine,
        _ => null,
    };

    internal static string Generation(PlayerState player, DungeonKind kind) =>
        CompletedCount(player, kind).ToString(CultureInfo.InvariantCulture);

    private static void Set(PlayerState player, string key, int value, IEffectRuntime runtime)
    {
        var old = player.Resources[key];
        if (old == value) return;
        player.Resources.Set(key, value);
        runtime.Emit(new ResourceChangedEvent(player.Id, key, old, value));
    }

    private static bool SentryLocked(MatchState state, PlayerId venturer)
    {
        var player = state.Player(venturer);
        if (player.Resources[VenturesTurnKey] != state.TurnNumber || player.Resources[VenturesCountKey] == 0) return false;
        return state.Battlefields.Any(card => card.Controller != venturer
            && state.Cards.GetDefinition(card.Id).Name == "Keen-Eared Sentry");
    }

    private static void RecordVenture(MatchState state, PlayerId venturer)
    {
        var player = state.Player(venturer);
        var count = player.Resources[VenturesTurnKey] == state.TurnNumber ? player.Resources[VenturesCountKey] + 1 : 1;
        player.Resources.Set(VenturesTurnKey, state.TurnNumber);
        player.Resources.Set(VenturesCountKey, count);
    }

    /// <summary>
    /// Venture into the dungeon (CR 702.151): with the initiative into Undercity, from inside a dungeon to its
    /// next room (choice when it branches), from the final room onward completing it and venturing again, and
    /// otherwise by choosing a dungeon. Returns whether a room was entered (false while a choice is pending)
    /// and the dungeon completed by this instruction, if any.
    /// </summary>
    internal static (bool Entered, int Completed) Venture(EffectContext ctx) => VentureCore(ctx, forceUndercity: false, record: true);

    internal static (bool Entered, int Completed) VentureUndercity(EffectContext ctx) => VentureCore(ctx, forceUndercity: true, record: true);

    private static (bool Entered, int Completed) VentureCore(EffectContext ctx, bool forceUndercity, bool record)
    {
        var state = ctx.State;
        var player = state.Player(ctx.Controller);
        if (player.HasLost) return (false, 0);
        if (record && SentryLocked(state, ctx.Controller))
        {
            ctx.Runtime.Log($"{ctx.Controller} cannot venture into the dungeon more than once this turn.");
            return (false, 0);
        }
        if (record) RecordVenture(state, ctx.Controller);
        if (forceUndercity || player.Resources[RoyalDesignations.Initiative] == 1)
        {
            Set(player, CurrentKey, (int)DungeonKind.Undercity, ctx.Runtime);
            UndercityRules.Venture(ctx);
            return (ctx.Resolution.SuspendedDecision is null, 0);
        }
        var current = CurrentDungeon(player);
        if (current == 0)
        {
            AskDungeonChoice(ctx);
            return (false, 0);
        }
        if (current == DungeonKind.Undercity)
        {
            UndercityRules.Venture(ctx);
            return (ctx.Resolution.SuspendedDecision is null, 0);
        }
        var definition = DefinitionOf(current);
        var room = player.Resources[RoomKeyOf(current)];
        if (room >= definition.Rooms.Length)
        {
            Complete(ctx, current);
            var (entered, _) = VentureCore(ctx, forceUndercity: false, record: false);
            return (entered, (int)current);
        }
        var next = definition.Next(room);
        if (next.Length == 1)
        {
            EnterRoom(ctx, current, next[0]);
            return (true, 0);
        }
        AskBranch(ctx, current, next);
        return (false, 0);
    }

    private static void AskDungeonChoice(EffectContext ctx)
    {
        var options = Enum.GetValues<DungeonKind>()
            .Where(kind => kind != DungeonKind.Undercity && DefinitionOf(kind) is not null)
            .Select(kind => new DecisionOption($"dungeon:{(int)kind}", NameOf(kind), Amount: (int)kind)).ToArray();
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne,
            "Choose a dungeon.", options, abilityId: UndercityRules.Key("dungeon", ctx.Resolution));
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }

    private static void AskBranch(EffectContext ctx, DungeonKind kind, int[] next)
    {
        var definition = DefinitionOf(kind)!;
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseOne,
            $"Choose the next {definition.Name} room.",
            next.Select(n => new DecisionOption($"room:{n}", definition.Rooms[n - 1].Name, Amount: n)).ToArray(),
            abilityId: UndercityRules.Key("branch", ctx.Resolution));
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }

    internal static void EnterRoom(EffectContext ctx, DungeonKind kind, int room)
    {
        var player = ctx.State.Player(ctx.Controller);
        Set(player, CurrentKey, (int)kind, ctx.Runtime);
        Set(player, RoomKeyOf(kind), room, ctx.Runtime);
        var detail = $"{Generation(player, kind)}:{(int)kind}";
        player.Delayed.Add(new DelayedEffect(WaitingKindOf(kind), null, WaitingKindOf(kind), room, detail));
        ctx.Runtime.Log($"{ctx.Controller} enters {DefinitionOf(kind)!.Rooms[room - 1].Name}.");
    }

    internal static void Complete(EffectContext ctx, DungeonKind kind)
    {
        var player = ctx.State.Player(ctx.Controller);
        Set(player, RoomKeyOf(kind), 0, ctx.Runtime);
        Set(player, CurrentKey, 0, ctx.Runtime);
        Set(player, CompletedKeyOf(kind), CompletedCount(player, kind) + 1, ctx.Runtime);
        ctx.Runtime.Log($"{ctx.Controller} completes {NameOf(kind)}.");
    }

    /// <summary>Answers a venture branch or dungeon-choice question: enters the chosen room (or first room).</summary>
    internal static int ApplyVentureChoice(EffectContext ctx, DecisionOption option)
    {
        var player = ctx.State.Player(ctx.Controller);
        var current = CurrentDungeon(player);
        if (current == 0)
        {
            var kind = (DungeonKind)option.Amount;
            EnterRoom(ctx, kind, 1);
            return 0;
        }
        if (current == DungeonKind.Undercity)
        {
            UndercityRules.Enter(player, option.Amount, ctx.Runtime);
            return 0;
        }
        EnterRoom(ctx, current, option.Amount);
        return 0;
    }

    internal static DecisionRequest? ExpectedVentureQuestion(MatchState state, StackEntry entry, DecisionRequest question)
    {
        if (entry.Kind != StackItemKind.TriggeredAbility && entry.Kind != StackItemKind.ActivatedAbility
            && entry.Kind != StackItemKind.Spell) return null;
        if (entry.Resolution.Ability.Effects is not { Count: > 0 } effects || effects[^1] is not VentureIntoDungeonEffect
            || entry.Controller != question.Player || entry.Resolution.SuspendedDecision != question.Id) return null;
        var player = state.Player(question.Player);
        if (question.AbilityId == UndercityRules.Key("dungeon", entry.Resolution))
        {
            if (CurrentDungeon(player) != 0) return null;
            var options = Enum.GetValues<DungeonKind>()
                .Where(kind => kind != DungeonKind.Undercity && DefinitionOf(kind) is not null)
                .Select(kind => new DecisionOption($"dungeon:{(int)kind}", NameOf(kind), Amount: (int)kind)).ToArray();
            return new(question.Id, question.Player, DecisionKind.ChooseOne, "Choose a dungeon.", options,
                abilityId: question.AbilityId);
        }
        if (question.AbilityId == UndercityRules.Key("branch", entry.Resolution))
        {
            var current = CurrentDungeon(player);
            if (current is 0 or DungeonKind.Undercity) return null;
            var definition = DefinitionOf(current);
            if (definition is null) return null;
            var room = player.Resources[RoomKeyOf(current)];
            if (room < 1 || room >= definition.Rooms.Length) return null;
            var next = definition.Next(room);
            if (next.Length < 2) return null;
            return new(question.Id, question.Player, DecisionKind.ChooseOne, $"Choose the next {definition.Name} room.",
                next.Select(n => new DecisionOption($"room:{n}", definition.Rooms[n - 1].Name, Amount: n)).ToArray(),
                abilityId: question.AbilityId);
        }
        return null;
    }

    internal sealed record RoomDef(string Name, string Text, ITargetSpec[] Targets, IEffect Effect);
    internal sealed record DungeonDef(DungeonKind Kind, string Name, RoomDef[] Rooms, Func<int, int[]> Next);

    private static TargetSpec Creature() => new("target creature", (s, id) => s.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(s, id, MagicCardTypes.Creature));

    internal static readonly TokenDefinitionSpec SkeletonToken =
        new(1, 1, ["black"], ["Creature", "Skeleton"], "Skeleton") { UseDefaultCreatureName = true };
    internal static readonly TokenDefinitionSpec GoblinToken =
        new(1, 1, ["red"], ["Creature", "Goblin"], "Goblin") { UseDefaultCreatureName = true };

    internal static void RegisterTokens(MagicCardPool pool)
    {
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(SkeletonToken));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(GoblinToken));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(AtropalToken));
    }

    internal static readonly DungeonDef MadMage = new(DungeonKind.MadMage, NameOf(DungeonKind.MadMage), [
        new("Yawning Portal", "You gain 1 life.", [], new ChangeLifeEffect(1)),
        new("Dungeon Level", "Scry 1.", [], new DungeonScryEffect(1)),
        new("Goblin Bazaar", "Create a Treasure token.", [], new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, 1)),
        new("Twisted Caverns", "Target creature can't attack until your next turn.", [Creature()], new CannotAttackUntilNextTurnEffect()),
        new("Lost Level", "Scry 2.", [], new DungeonScryEffect(2)),
        new("Runestone Caverns", "Exile the top two cards of your library. You may play them.", [], new ImpulseExileEffect(2, lands: true, ImpulseDuration.WhileExiled)),
        new("Muiral's Graveyard", "Create two 1/1 black Skeleton creature tokens.", [], new CreateTokenEffect(SkeletonToken.DefinitionId, 2)),
        new("Deep Mines", "Scry 3.", [], new DungeonScryEffect(3)),
        new("Mad Wizard's Lair", "Draw three cards and reveal them. You may cast one of them without paying its mana cost.", [], new DungeonLairEffect()),
    ], room => room switch
    {
        1 => [2], 2 => [3, 4], 3 or 4 => [5], 5 => [6, 7], 6 or 7 => [8], 8 => [9],
        _ => throw new InvalidOperationException("Invalid Mad Mage room."),
    });

    internal static readonly DungeonDef LostMine = new(DungeonKind.LostMine, NameOf(DungeonKind.LostMine), [
        new("Cave Entrance", "Scry 1.", [], new DungeonScryEffect(1)),
        new("Goblin Lair", "Create a 1/1 red Goblin creature token.", [], new CreateTokenEffect(GoblinToken.DefinitionId, 1)),
        new("Mine Tunnels", "Create a Treasure token.", [], new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, 1)),
        new("Storeroom", "Put a +1/+1 counter on target creature.", [Creature()], new AddCounterEffect(MagicCounters.PlusOnePlusOne)),
        new("Dark Pool", "Each opponent loses 1 life and you gain 1 life.", [], new DarkPoolEffect()),
        new("Fungi Cavern", "Target creature gets -4/-0 until your next turn.", [Creature()], new ModifyStatsEffect(-4, 0, "until your next turn")),
        new("Temple of Dumathoin", "Draw a card.", [], new DrawCardsEffect(1)),
    ], room => room switch
    {
        1 => [2, 3], 2 => [4, 5], 3 => [5, 6], 4 or 5 or 6 => [7],
        _ => throw new InvalidOperationException("Invalid Lost Mine room."),
    });

    internal static DungeonDef? DefinitionOf(DungeonKind kind) => kind switch
    {
        DungeonKind.MadMage => MadMage,
        DungeonKind.Tomb => Tomb,
        DungeonKind.LostMine => LostMine,
        _ => null,
    };

    internal static readonly TokenDefinitionSpec AtropalToken =
        new(4, 4, ["black"], ["Legendary", "Creature", "God", "Horror"], "The Atropal") { Keywords = [MagicKeywords.Deathtouch] };

    internal static readonly DungeonDef Tomb = new(DungeonKind.Tomb, NameOf(DungeonKind.Tomb), [
        new("Trapped Entry", "Each player loses 1 life.", [], new LoseLifeEachPlayerEffect(1)),
        new("Veils of Fear", "Each player loses 2 life unless they discard a card.", [], new DungeonTombEffect(TombKind.Veils)),
        new("Sandfall Cell", "Each player loses 2 life unless they sacrifice a creature, artifact, or land of their choice.", [], new DungeonTombEffect(TombKind.Sandfall)),
        new("Oubliette", "Discard a card and sacrifice a creature, an artifact, and a land.", [], new DungeonTombEffect(TombKind.Oubliette)),
        new("Cradle of the Death God", "Create The Atropal, a legendary 4/4 black God Horror creature token with deathtouch.", [], new CreateTokenEffect(AtropalToken.DefinitionId, 1)),
    ], room => room switch
    {
        1 => [2, 4], 2 or 4 => [3], 3 => [5],
        _ => throw new InvalidOperationException("Invalid Tomb room."),
    });

    internal enum TombKind { Veils, Sandfall, Oubliette }

    internal static IReadOnlyList<PlayerId> TombOrder(MatchState state)
    {
        var order = state.TurnOrder;
        var at = -1;
        for (var i = 0; i < order.Count; i++) if (order[i] == state.ActivePlayer) { at = i; break; }
        return at < 0 ? order.ToArray() : order.Skip(at).Concat(order.Take(at)).ToArray();
    }

    internal static string TombPrompt(TombKind kind, int step) => kind switch
    {
        TombKind.Veils => "Discard a card or lose 2 life.",
        TombKind.Sandfall => "Sacrifice a creature, artifact, or land or lose 2 life.",
        _ => step switch
        {
            0 => "Discard a card.",
            1 => "Sacrifice a creature.",
            2 => "Sacrifice an artifact.",
            _ => "Sacrifice a land.",
        },
    };

    internal static PlayerId TombPlayer(MatchState state, PlayerId controller, TombKind kind, int step) =>
        kind == TombKind.Oubliette ? controller : TombOrder(state)[step];

    internal static DecisionOption[] TombOptions(MatchState state, PlayerId player, TombKind kind, int step)
    {
        var options = new List<DecisionOption>();
        IEnumerable<CardInstanceId> cards = kind switch
        {
            TombKind.Veils => state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order,
            TombKind.Sandfall => state.Battlefields.Where(c => c.Controller == player
                    && (MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Creature)
                        || MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Artifact)
                        || MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Land))).Select(c => c.Id),
            _ => step switch
            {
                0 => state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order,
                1 => state.Battlefields.Where(c => c.Controller == player && MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Creature)).Select(c => c.Id),
                2 => state.Battlefields.Where(c => c.Controller == player && MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Artifact)).Select(c => c.Id),
                _ => state.Battlefields.Where(c => c.Controller == player && MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Land)).Select(c => c.Id),
            },
        };
        foreach (var id in cards) options.Add(new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id));
        if (kind != TombKind.Oubliette) options.Add(new DecisionOption("lose-life", "Lose 2 life"));
        return options.ToArray();
    }

    private static bool TombActionable(MatchState state, PlayerId player, TombKind kind, int step) =>
        kind == TombKind.Oubliette
            ? TombOptions(state, player, kind, step).Length > 0
            : TombOptions(state, player, kind, step).Length > 1;

    /// <summary>Advances a Tomb sequence from a step, applying automatic losses/skips until a decision or the end.</summary>
    internal static int? AdvanceTomb(EffectContext ctx, TombKind kind, int fromStep)
    {
        var order = TombOrder(ctx.State);
        var total = kind == TombKind.Oubliette ? 4 : order.Count;
        for (var step = fromStep; step < total; step++)
        {
            var player = TombPlayer(ctx.State, ctx.Controller, kind, step);
            if (ctx.State.TryGetPlayer(player, out var state) && state.HasLost) continue;
            if (TombActionable(ctx.State, player, kind, step)) return step;
            if (kind != TombKind.Oubliette) ctx.Runtime.LoseLife(player, 2);
        }
        return null;
    }

    internal static void BeginTomb(EffectContext ctx, TombKind kind)
    {
        if (AdvanceTomb(ctx, kind, 0) is { } step) AskTomb(ctx, kind, step);
    }

    internal static void AskTomb(EffectContext ctx, TombKind kind, int step)
    {
        var player = TombPlayer(ctx.State, ctx.Controller, kind, step);
        var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            TombPrompt(kind, step), TombOptions(ctx.State, player, kind, step),
            abilityId: DungeonTombEffect.KeyFor(kind, step, ctx.Resolution));
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }

    internal static bool TryParseTombStep(string? abilityId, AbilityResolution resolution, out int step)
    {
        step = 0;
        if (abilityId is null) return false;
        var parts = abilityId.Split(':');
        return parts.Length == 5 && parts[0] == "magic.undercity" && parts[1] == "tomb"
            && parts[4] == resolution.Id.Value.ToString(CultureInfo.InvariantCulture)
            && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out step);
    }

    internal static DecisionRequest? ExpectedTombQuestion(MatchState state, StackEntry entry, DecisionRequest question)
    {
        if (entry.Resolution.Ability.Effects is not [DungeonTombEffect tomb]) return null;
        if (!TryParseTombStep(question.AbilityId, entry.Resolution, out var step)) return null;
        var player = TombPlayer(state, entry.Controller, tomb.Kind, step);
        if (player != question.Player) return null;
        return new DecisionRequest(question.Id, player, DecisionKind.ChooseOne, TombPrompt(tomb.Kind, step),
            TombOptions(state, player, tomb.Kind, step), abilityId: question.AbilityId);
    }

    /// <summary>One room's triggered ability, source-less like Undercity's room abilities.</summary>
    internal sealed class DungeonRoomAbility(DungeonKind kind, int room, string text, ITargetSpec[] targets, IEffect effect) : ICardAbility
    {
        public DungeonKind Kind { get; } = kind;
        public int Room { get; } = room;
        public string Id => $"magic.dungeon.{IdOf(kind)}.room:{room}";
        public string Name => DefinitionOf(kind)!.Rooms[room - 1].Name;
        public string Text { get; } = text;
        public IReadOnlyList<ICost> Costs => [];
        public IReadOnlyList<ITargetSpec> Targets { get; } = targets;
        public IReadOnlyList<IEffect> Effects { get; } = [effect];
    }

    internal static DungeonRoomAbility? RoomAbilityOf(DungeonKind kind, int room)
    {
        var definition = DefinitionOf(kind);
        if (definition is null || room < 1 || room > definition.Rooms.Length) return null;
        var def = definition.Rooms[room - 1];
        return new DungeonRoomAbility(kind, room, def.Text, def.Targets, def.Effect);
    }

    internal static ICardAbility? Parse(string id, string text)
    {
        foreach (var kind in Enum.GetValues<DungeonKind>())
        {
            if (kind == DungeonKind.Undercity) continue;
            var prefix = $"magic.dungeon.{IdOf(kind)}.room:";
            if (id.StartsWith(prefix, StringComparison.Ordinal)
                && int.TryParse(id[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var room))
            {
                var ability = RoomAbilityOf(kind, room);
                return ability is not null && ability.Text == text ? ability : null;
            }
        }
        return null;
    }

    /// <summary>The expected scry question of a room ability suspended on it, rebuilt from the live library.</summary>
    internal static DecisionRequest? ExpectedRoomQuestion(MatchState state, StackEntry entry, DungeonRoomAbility ability, DecisionRequest question)
    {
        if (ability.Effects is [DungeonScryEffect scry])
            return scry.Question(state, entry.Controller, entry.Resolution, question.Id);
        if (ability.Effects is [DungeonLairEffect] && question.AbilityId == DungeonLairEffect.ChoiceKey(entry.Resolution))
        {
            // The revealed cards are the question's own options; each must still be in the chooser's hand.
            var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, question.Player)).Order;
            var options = question.Options.Where(option =>
                option.Id == DecisionOptions.Decline || option.Card is { } card && hand.Contains(card)).ToArray();
            return options.SequenceEqual(question.Options) ? question : null;
        }
        return null;
    }

    internal static void ApplyRoomChoice(EffectContext ctx, DungeonRoomAbility ability, DecisionOption option)
    {
        if (ability.Effects is [DungeonScryEffect scry]) DungeonScryEffect.Apply(ctx, option, scry.Count);
        // The Lair's cast choice is applied by MagicRules (it casts through the ordinary cast path).
    }

    private sealed class DarkPoolEffect : EffectComponent
    {
        public override string Id => "magic.dungeon.dark-pool";
        public override string Describe() => "Each opponent loses 1 life and you gain 1 life.";
        public override void Resolve(EffectContext ctx)
        {
            foreach (var opponent in ctx.State.OpponentsOf(ctx.Controller, null)) ctx.Runtime.LoseLife(opponent.Id, 1);
            new ChangeLifeEffect(1).Resolve(ctx);
        }
    }
}

/// <summary>"Venture into the dungeon." — resolved by the rules loop (DungeonRules.Venture) so dungeon
/// completion can collect its triggers; creating the effect here keeps the readers uniform.</summary>
internal sealed class VentureIntoDungeonEffect : EffectComponent
{
    internal const string EffectId = "venture:dungeon";
    public override string Id => EffectId;
    public override string Describe() => "venture into the dungeon";

    public override void Resolve(EffectContext ctx) => DungeonRules.Venture(ctx);
}

/// <summary>"Target creature can't attack until your next turn."</summary>
internal sealed class CannotAttackUntilNextTurnEffect : EffectComponent
{
    internal const string Kind = "magic.cannot-attack-until-next-turn";
    public override string Id => Kind;
    public override string Describe() => "target creature can't attack until your next turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var expires = DelayedTurns.NextTurnNumberOf(context.State, context.Controller) - 1;
        var mark = new TurnBoundEffect(Kind, null, expires);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }
}
