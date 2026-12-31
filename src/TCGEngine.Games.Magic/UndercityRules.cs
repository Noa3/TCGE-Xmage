// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Personal Undercity progress. Initiative ownership is deliberately not consulted here.</summary>
public static partial class UndercityRules
{
    public const string RoomKey = "magic.dungeon.undercity.room";
    public const string CompletedKey = "magic.dungeon.undercity.completed";
    internal const string Prefix = "magic.undercity:";
    internal const string Waiting = Prefix + "waiting";
    internal const string Target = Prefix + "target:";
    internal const string Goader = Prefix + "goader:";
    internal static readonly string[] Names = ["", "Secret Entrance", "Forge", "Lost Well", "Trap!", "Arena", "Stash", "Archives", "Catacombs", "Throne of the Dead Three"];

    private static int[] Next(int room) => room switch
    {
        0 => [1], 1 => [2, 3], 2 => [4, 5], 3 => [5, 6], 4 => [7],
        5 => [7, 8], 6 => [8], 7 or 8 => [9], _ => throw new InvalidOperationException("Invalid Undercity room.")
    };

    public static void Venture(EffectContext ctx)
    {
        var player = ctx.State.Player(ctx.Controller);
        if (player.HasLost) return;
        // A second venture in response to the last room completes this dungeon, but does not counter its ability.
        if (player.Resources[RoomKey] == 9) Complete(player, ctx.Runtime);
        var rooms = Next(player.Resources[RoomKey]);
        if (rooms.Length == 1) Enter(player, rooms[0], ctx.Runtime);
        else Ask(ctx, Branch(ctx.State, ctx.Controller, ctx.Resolution, ctx.Runtime.NewDecisionId()));
    }

    private static DecisionRequest Branch(MatchState state, PlayerId player, AbilityResolution resolution, DecisionId id) =>
        new(id, player, DecisionKind.ChooseOne, "Choose the next Undercity room.",
            Next(state.Player(player).Resources[RoomKey]).Select(n => new DecisionOption($"room:{n}", Names[n], Amount: n)).ToArray(),
            abilityId: Key("branch", resolution));

    internal static string Key(string choice, AbilityResolution resolution) => $"{Prefix}{choice}:{resolution.Id.Value}";
    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static void Ask(EffectContext ctx, DecisionRequest request)
    {
        ctx.Resolution.SuspendForDecision(request.Id);
        ctx.Runtime.CreateDecision(request);
    }

    internal static void Enter(PlayerState player, int room, IEffectRuntime runtime)
    {
        Set(player, RoomKey, room, runtime);
        player.Delayed.Add(new DelayedEffect(Waiting, null, Waiting, room, Generation(player)));
        runtime.Log($"{player.DisplayName} enters {Names[room]}.");
    }

    internal static string Generation(PlayerState player) => player.Resources[CompletedKey].ToString(System.Globalization.CultureInfo.InvariantCulture);
    internal static void Complete(PlayerState player, IEffectRuntime runtime)
    {
        Set(player, RoomKey, 0, runtime);
        Set(player, CompletedKey, checked(player.Resources[CompletedKey] + 1), runtime);
        runtime.Log($"{player.DisplayName} completes Undercity.");
    }

    private static void Set(PlayerState player, string key, int value, IEffectRuntime runtime)
    {
        var old = player.Resources[key];
        player.Resources.Set(key, value);
        runtime.Emit(new ResourceChangedEvent(player.Id, key, old, value));
    }

    internal static readonly TokenDefinitionSpec Skeleton = new(4, 1, ["black"], ["Creature", "Skeleton"], "Skeleton")
        { Keywords = [MagicKeywords.Menace], UseDefaultCreatureName = true };

    internal static void RegisterTokens(MagicCardPool pool)
    {
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(Skeleton));
        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(TreasureSpellRecipe.Treasure));
    }

    // Source-less rule abilities, never registered as castable cards or battlefield watchers.
    internal sealed class RoomAbility(int room, string text, ITargetSpec[] targets, IEffect effect) : ICardAbility
    {
        public int Room => room;
        public string Id => $"{Prefix}room:{room}";
        public string Name => Names[room];
        public string Text => text;
        public IReadOnlyList<ICost> Costs => [];
        public IReadOnlyList<ITargetSpec> Targets { get; } = targets;
        public IReadOnlyList<IEffect> Effects { get; } = [effect];
    }

    private static TargetSpec Creature() => new("target creature", (s, id) => s.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(s, id, MagicCardTypes.Creature));
    internal static readonly RoomAbility[] Abilities = [
        new(1, "Search your library for a basic land card, reveal it, put it into your hand, then shuffle.", [], new LibraryEffect(1)),
        new(2, "Put two +1/+1 counters on target creature.", [Creature()], new ForgeEffect()),
        new(3, "Scry 2.", [], new LibraryEffect(3)),
        new(4, "Target player loses 5 life.", [new PlayerTargetSpec()], new LoseLifeTargetPlayerEffect(5)),
        new(5, "Goad target creature.", [Creature()], new ArenaEffect()),
        new(6, "Create a Treasure token.", [], new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, 1)),
        new(7, "Draw a card.", [], new DrawCardsEffect(1)),
        new(8, "Create a 4/1 black Skeleton creature token with menace.", [], new CreateTokenEffect(Skeleton.DefinitionId, 1)),
        new(9, "Reveal the top ten cards of your library. Put a creature card from among them onto the battlefield with three +1/+1 counters on it. It gains hexproof until your next turn. Then shuffle.", [], new LibraryEffect(9))];

    internal static ICardAbility? Parse(string id, string text) => Abilities.FirstOrDefault(a => a.Id == id && a.Text == text);

    private sealed class ArenaEffect : EffectComponent
    {
        public override string Id => Prefix + "arena";
        public override string Describe() => "Goad target creature.";
        public override void Resolve(EffectContext ctx)
        {
            var grants = ctx.TargetOrNull(0)!.TurnBound;
            var mark = new TurnBoundEffect(Goad.Kind, Goader + ctx.Controller.Value, null);
            if (!grants.Contains(mark)) grants.Add(mark);
        }
    }

    private sealed class ForgeEffect : EffectComponent
    {
        public override string Id => Prefix + "forge";
        public override string Describe() => "Put two +1/+1 counters on target creature.";
        public override void Resolve(EffectContext ctx) => ctx.Runtime.AddCounter(ctx.Targets.Single(), "+1/+1", 2);
    }
}
