// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Tokens named by batch 33 modal modes.</summary>
internal static class ModalBatch33Tokens
{
    internal static readonly TokenDefinitionSpec Goblin =
        TokenDefinitionReader.Read("create a 1/1 red Goblin creature token.")!;
}

/// <summary>
/// "Add two mana of any one color and two mana of any other color. Spend this mana only to cast
/// creature or enchantment spells." (Open the Omenpaths).
/// </summary>
internal sealed class OpenTheOmenpathsManaEffect : ResolutionChoiceEffect
{
    private static readonly (MagicColors First, MagicColors Second)[] Pairs =
    [
        (MagicColors.White, MagicColors.Blue), (MagicColors.White, MagicColors.Black),
        (MagicColors.White, MagicColors.Red), (MagicColors.White, MagicColors.Green),
        (MagicColors.Blue, MagicColors.Black), (MagicColors.Blue, MagicColors.Red),
        (MagicColors.Blue, MagicColors.Green), (MagicColors.Black, MagicColors.Red),
        (MagicColors.Black, MagicColors.Green), (MagicColors.Red, MagicColors.Green),
    ];

    public override string Id => "open-the-omenpaths-two-colors";
    public override string Describe() =>
        "add two mana of any one color and two mana of any other color; spend this mana only to cast creature or enchantment spells";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose two different colors of mana to add.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. Pairs.Select(pair => new DecisionOption($"colors:{pair.First}:{pair.Second}",
            $"{pair.First} and {pair.Second}"))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("colors:", StringComparison.Ordinal)) return [];
        var parts = option["colors:".Length..].Split(':');
        if (parts.Length != 2 || !Enum.TryParse<MagicColors>(parts[0], out var first)
            || !Enum.TryParse<MagicColors>(parts[1], out var second) || first == second) return [];
        return [new RestrictedManaEffect("to cast creature or enchantment spells",
            [new AddManaEffect(first, 2), new AddManaEffect(second, 2)])];
    }
}

/// <summary>
/// "Exile the top two cards of your library. Choose one of them. Until the end of your next turn,
/// you may play that card." (Heroes' Hangout).
/// </summary>
internal sealed class ExileTopTwoChooseOnePlayableEffect : ResolutionChoiceEffect
{
    internal const string TagPrefix = "magic.exile-top-two-playable:";

    public override string Id => "exile-top-two-choose-one-playable";
    public override string Describe() =>
        "exile the top two cards of your library; choose one; until the end of your next turn, you may play that card";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose one of the exiled cards to play until the end of your next turn.";

    private static string TagFor(AbilityResolution resolution) =>
        TagPrefix + resolution.Id.Value.ToString(CultureInfo.InvariantCulture);

    public override void Resolve(EffectContext context)
    {
        var library = ZoneId.Of(ZoneKind.Library, context.Controller);
        var top = context.State.Zone(library).Order.Take(2).ToArray();
        if (top.Length == 0)
        {
            NoOptions(context);
            return;
        }
        var tag = TagFor(context.Resolution);
        foreach (var id in top)
        {
            context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, context.State.Cards.Get(id).Owner));
            if (context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Exile } card)
                card.Tags.Add(tag);
        }
        context.Log($"{context.Controller} exiles the top {top.Length} card(s) of their library and chooses one to play.");
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var tag = TagFor(resolution);
        return [.. state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Exile && card.Owner == chooser && card.Tags.Contains(tag))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(card.Id).Name, card.Id))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var cardId = CardOf(chosen);
        if (state.Cards.TryGet(cardId) is not { Zone.Kind: ZoneKind.Exile } card) return;
        var tag = card.Tags.FirstOrDefault(item => item.StartsWith(TagPrefix, StringComparison.Ordinal));
        if (tag is not null)
            foreach (var other in state.Cards.All())
                other.Tags.Remove(tag);
        ImpulsePermission.Grant(card, controller, lands: true, ImpulsePermission.EndOfNextTurn(state, controller));
        runtime.Log($"{controller} may play {state.Cards.GetDefinition(cardId).Name} until the end of their next turn.");
    }

    internal override void NoOptions(EffectContext context) => context.Log("The library is empty; no card was exiled.");
}

/// <summary>"Each creature blocks this turn if able." (You've Been Caught Stealing).</summary>
internal sealed class AllCreaturesMustBlockThisTurnEffect : EffectComponent
{
    internal const string Key = "magic.all-creatures-must-block.turn";
    public override string Id => "all-creatures-must-block-until-eot";
    public override string Describe() => "each creature blocks this turn if able";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log("Each creature blocks this turn if able.");
    }

    internal static bool Applies(MatchState state) =>
        state.TurnNumber > 0 && state.Players.Any(player => player.Resources[Key] == state.TurnNumber);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var before = player.Resources[Key];
            if (before <= 0 || before > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, 0));
        }
    }
}

/// <summary>"You create a Treasure token for each opponent who was dealt damage this turn." (You've Been Caught Stealing).</summary>
internal sealed record NumberOfOpponentsDealtDamageThisTurn : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.OpponentsOf(resolution.Controller)
            .Count(opponent => state.Player(opponent.Id).Resources[SimulacrumEffect.DamageDealtTurnKey] > 0);

    public string Describe() => "the number of opponents who were dealt damage this turn";
}
