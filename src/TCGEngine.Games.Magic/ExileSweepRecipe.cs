// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete single-instruction spells that exile one captured group face up.</summary>
internal static class ExileSweepRecipe
{
    internal const string IdentityCrisis = "Identity Crisis";
    private static readonly PlayerTargetSpec PlayerTarget = new();

    private sealed record Program(string Text, string PrintedMana, MagicMana.ManaCost Price, IEffect Effect,
        (string Id, string Set, string Number)[] Printings);

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [IdentityCrisis] = new("Exile all cards from target player's hand and graveyard.", "{2}{W}{W}{B}{B}",
            new MagicMana.ManaCost(2, [MagicColors.White, MagicColors.White, MagicColors.Black, MagicColors.Black]),
            new ExilePlayerHandAndGraveyardEffect(), [("identity-crisis|alara-reborn", "Alara Reborn", "81")]),
        ["Ravnica at War"] = new("Exile all multicolored permanents.", "{3}{W}", new MagicMana.ManaCost(3, [MagicColors.White]),
            new FilteredPermanentExileEffect(ExilePermanentGroup.Multicolored), [("ravnica-at-war|war-of-the-spark", "War of the Spark", "28")]),
        ["Beyond the Quiet"] = new("Exile all creatures and Spacecraft.", "{3}{W}{W}", new MagicMana.ManaCost(3, [MagicColors.White, MagicColors.White]),
            new FilteredPermanentExileEffect(ExilePermanentGroup.CreaturesAndSpacecraft),
            [("beyond-the-quiet|edge-of-eternities", "Edge of Eternities", "7"), ("beyond-the-quiet|edge-of-eternities#1", "Edge of Eternities", "303")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && program.Printings.Contains((card.Id, card.SetCode, card.CollectorNumber))
        && card.Types is [MagicCardTypes.Sorcery] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.OracleText == program.Text && card.RulesText == program.Text
        && card.PrintedManaCost == program.PrintedMana && card.ManaValue == program.Price.Value
        && card.ManaColors.Count == program.Price.Colors.Count
        && card.ManaColors.Zip(program.Price.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Price)],
            card.Name == IdentityCrisis ? [PlayerTarget] : [], [program.Effect], program.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == program.Text
        && MatchesTargets(card, spell.Targets) && MatchesTargets(card, pool.GetTargetSpecs(card))
        && MatchesTargets(card, pool.TargetsEntryOf(card.Id))
        && spell.Costs is [MagicManaCost paid] && MatchesPrice(paid.Cost, program.Price)
        && MatchesPrice(pool.GetManaCost(card), program.Price)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && spell.Effects is [var effect] && ReferenceEquals(effect, program.Effect);

    private static bool MatchesTargets(CardDefinition card, IReadOnlyList<ITargetSpec> targets) => card.Name == IdentityCrisis
        ? targets is [var target] && ReferenceEquals(PlayerTarget, target)
        : targets.Count == 0;

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
}

internal enum ExilePermanentGroup { Multicolored, CreaturesAndSpacecraft }

internal sealed class FilteredPermanentExileEffect(ExilePermanentGroup group) : EffectComponent
{
    public override string Id => $"exile_filtered_permanents:{group}";
    public override string Describe() => group == ExilePermanentGroup.Multicolored
        ? "exile all multicolored permanents" : "exile all creatures and Spacecraft";

    public override void Resolve(EffectContext ctx)
    {
        var cards = Members(ctx.State);
        ctx.Runtime.ExileCardsTogether(cards);
        ctx.Log($"{cards.Length} permanent(s) exiled.");
    }

    /// <summary>The permanents this instruction exiles, also read before it resolves (MagicRules.CommanderMoveQuestions.cs).</summary>
    internal CardInstanceId[] Members(MatchState state) =>
        state.Battlefields.Where(card => Includes(state, card.Id)).Select(card => card.Id).ToArray();

    private bool Includes(MatchState state, CardInstanceId card) => group switch
    {
        ExilePermanentGroup.Multicolored => MagicRules.CurrentColorSymbols(state, card)
            .Select(MagicKeywords.ProtectionColors.SymbolToName)
            .Where(color => MagicKeywords.ProtectionColors.All.Contains(color, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).Take(2).Count() == 2,
        ExilePermanentGroup.CreaturesAndSpacecraft => MagicRules.HasCurrentType(state, card, MagicCardTypes.Creature)
            || (MagicRules.HasCurrentType(state, card, MagicCardTypes.Artifact)
                && MagicRules.CurrentTypeSymbols(state, card).Any(phrase => phrase.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Contains("Spacecraft", StringComparer.OrdinalIgnoreCase))),
        _ => false,
    };
}

internal sealed class ExilePlayerHandAndGraveyardEffect : EffectComponent
{
    public override string Id => "exile_target_player_hand_and_graveyard";
    public override string Describe() => "exile all cards from target player's hand and graveyard";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target) return;
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order
            .Concat(ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, target.Id)).Order)
            .Where(id => !ctx.State.Cards.Get(id).IsToken).ToArray();
        ctx.Runtime.ExileCardsTogether(cards);
        ctx.Log($"{cards.Length} card(s) exiled from the target player's hand and graveyard.");
    }
}
