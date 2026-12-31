// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Syphon Flesh: "Each other player sacrifices a creature. You create a 2/2 black Zombie creature token for each creature
/// sacrificed this way." (older printings: "put ... onto the battlefield"). An exact program bound to the whole printed text.
/// Each other player with two or more creatures chooses one in turn order (CR 101.4); a player with one creature has no
/// choice. The choices ride as announced modes on the resolution; when nobody is left to choose, every chosen creature is
/// sacrificed at the same time and the controller creates one Zombie per creature that left the battlefield this way.
/// </summary>
internal sealed class SyphonFleshEffect(CreateTokenEffect token) : ResolutionChoiceEffect, IDeclaresCardDependency
{
    private const string ChosenPrefix = "syphon-flesh-chosen:";

    private static readonly string[] Texts =
    [
        "Each other player sacrifices a creature. You put a 2/2 black Zombie creature token onto the battlefield for each creature sacrificed this way.",
        "Each other player sacrifices a creature. You create a 2/2 black Zombie creature token for each creature sacrificed this way.",
    ];

    /// <summary>The Zombie this program creates (registered through the shared token reader).</summary>
    internal CreateTokenEffect Token { get; } = token;

    public IEnumerable<string> DefinitionIds => Token.DefinitionIds;

    public override string Id => "syphon-flesh:each-other-player-sacrifices";
    public override string Describe() =>
        "each other player sacrifices a creature; you create a 2/2 black Zombie creature token for each creature sacrificed this way";

    /// <summary>The whole sorcery program, or null when the definition prints anything else.</summary>
    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, string? programText)
    {
        if (!own.HasType(MagicCardTypes.Sorcery) || own.HasType(MagicCardTypes.Instant)
            || !Texts.Contains(programText?.Trim(), StringComparer.Ordinal)
            || ExactTriggerBody.Read("create a 2/2 black Zombie creature token.", own.Name) is not [CreateTokenEffect zombie]) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new SyphonFleshEffect(zombie)], own.OracleText);
    }

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Sacrifice a creature.";

    private static IEnumerable<PlayerId> OthersInOrder(MatchState state, PlayerId controller)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        return order.Where(seat => seat != controller && state.TryGetPlayer(seat, out var player) && !player.HasLost);
    }

    private static CardInstance[] CreaturesOf(MatchState state, PlayerId player) => state.Battlefields
        .Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
        .OrderBy(card => card.Id.Value).ToArray();

    private static Dictionary<long, long> ChosenOf(AbilityResolution resolution) =>
        (resolution.ChosenModes ?? []).Where(mode => mode.StartsWith(ChosenPrefix, StringComparison.Ordinal))
            .Select(mode => mode[ChosenPrefix.Length..].Split(':'))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => long.Parse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture),
                parts => long.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture));

    // The next player who still has to choose: two or more creatures and no recorded choice.
    private static PlayerId? Current(MatchState state, AbilityResolution resolution)
    {
        var chosen = ChosenOf(resolution);
        foreach (var player in OthersInOrder(state, resolution.Controller))
            if (!chosen.ContainsKey(player.Value) && CreaturesOf(state, player).Length > 1) return player;
        return null;
    }

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        Current(state, resolution) ?? resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        Current(state, resolution) is { } player && player == chooser
            ? CreaturesOf(state, player).Select(card => new DecisionOption(
                $"sacrifice:{player.Value.ToString(CultureInfo.InvariantCulture)}:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                card.IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray()
            : [];

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    // The choice is recorded by the follow-up (it has the resolution); nothing moves before every player has chosen.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 1 && selected[0].Split(':') is [_, var player, var card]
            ? [new SyphonFleshChoiceEffect(player, card), this] : [];

    // Nobody is left to choose: sacrifice every chosen creature and each one-creature player's creature together.
    internal override void NoOptions(EffectContext context)
    {
        var state = context.State;
        var chosen = ChosenOf(context.Resolution);
        var victims = new List<CardInstanceId>();
        foreach (var player in OthersInOrder(state, context.Controller))
        {
            var creatures = CreaturesOf(state, player);
            if (chosen.TryGetValue(player.Value, out var pick) && creatures.FirstOrDefault(card => card.Id.Value == pick) is { } picked)
                victims.Add(picked.Id);
            else if (creatures.Length == 1)
                victims.Add(creatures[0].Id);
        }
        if (victims.Count == 1) Sacrifices.One(context.Runtime, victims[0]);
        else if (victims.Count > 1) Sacrifices.Together(context.Runtime, victims);
        var sacrificed = victims.Count(id => state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        context.Log($"{sacrificed} creature(s) sacrificed this way.");
        if (sacrificed > 0) new CreateTokenEffect(Token.TokenDefinitionId, sacrificed).Resolve(context);
    }
}

/// <summary>Records one player's chosen creature on the resolution (the progress marker of <see cref="SyphonFleshEffect"/>).</summary>
internal sealed class SyphonFleshChoiceEffect(string player, string card) : EffectComponent
{
    public override string Id => $"syphon-flesh:chosen:{player}:{card}";
    public override string Describe() => "that player has chosen a creature to sacrifice";

    public override void Resolve(EffectContext context) =>
        context.Resolution.AnnounceChosenMode($"syphon-flesh-chosen:{player}:{card}");
}

public static partial class SpellInterpreter
{
    private static ICardAbility? WithSyphonFlesh(CardDefinition own, MagicMana.ManaCost? cost) =>
        SyphonFleshEffect.ReadSpell(own, cost, ProgramText(own));
}
