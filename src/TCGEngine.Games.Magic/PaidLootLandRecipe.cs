// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact land programs with separate mana and paid draw-discard abilities.</summary>
internal static class PaidLootLandRecipe
{
    private const string ManaSuffix = ":tap_mana";
    private const string LootSuffix = ":tap_draw_discard";
    private sealed record Program(string? EntryText, string ManaText, MagicColors ManaColor,
        string LootText, MagicMana.ManaCost LootCost);
    private static readonly Program Agna = new("This land enters tapped unless you control a basic land.",
        "{T}: Add {U}.", MagicColors.Blue, "{2}{U}, {T}: Draw a card, then discard a card.", new(2, [MagicColors.Blue]));
    private static readonly Program Lighthouse = new(null,
        "{T}: Add {C}.", MagicColors.Colorless, "{1}{U}{R}, {T}: Draw a card, then discard a card.", new(1, [MagicColors.Blue, MagicColors.Red]));

    private static Program? ProgramFor(string name) => name switch
    {
        "Agna Qel'a" => Agna,
        "Desolate Lighthouse" => Lighthouse,
        _ => null,
    };

    internal static bool Knows(string name) => ProgramFor(name) is not null;

    private static bool Matches(Program program, IReadOnlyList<string> types, string text) =>
        types is [MagicCardTypes.Land] && (program.EntryText is { } entry
            ? text.Split('$', StringSplitOptions.TrimEntries).SequenceEqual([entry, program.ManaText, program.LootText])
            : text.Split('$', StringSplitOptions.TrimEntries).SequenceEqual([program.ManaText, program.LootText]));

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (ProgramFor(card.Name) is not { } program || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null
            || !Matches(program, card.Types, card.OracleText)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, program.ManaText["{T}: ".Length..^1], [new TapCost()], [],
                [new AddManaEffect(program.ManaColor)], program.ManaText, isManaAbility: true),
            new ActivatedAbility(card.Id + LootSuffix, "Draw a card, then discard a card", [new MagicManaCost(program.LootCost), new TapCost()], [],
                [new DrawCardsEffect(1), new DiscardEffect(1)], program.LootText)
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, Program program) => definition.PrintedManaCost == string.Empty
        && definition.ManaValue == 0 && definition.Costs.Count == 0 && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText && Matches(program, definition.Types, definition.OracleText);

    internal static bool IsLootActivation(ICardAbility? ability) => IsLootActivation(ability, Agna) || IsLootActivation(ability, Lighthouse);

    private static bool IsLootActivation(ICardAbility? ability, Program program) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0 }
        && ability.Id.EndsWith(LootSuffix, StringComparison.Ordinal) && ability.Text == program.LootText
        && ability.Costs is [MagicManaCost mana, TapCost] && mana.Cost.Value == program.LootCost.Value
        && mana.Cost.Colors.SequenceEqual(program.LootCost.Colors)
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }, DiscardEffect { Count: 1, Whom: null }];

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        ProgramFor(definition.Name) is { } program && Matches(definition, program)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana, ActivatedAbility loot]
        && mana.Id == definition.Id + ManaSuffix && mana.Text == program.ManaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
        && mana.Effects is [AddManaEffect { Amount: 1 } add] && add.Color == program.ManaColor
        && loot.Id == definition.Id + LootSuffix && IsLootActivation(loot, program);

    internal static bool EntersTapped(MatchState state, CardInstance entering)
    {
        var definition = state.Cards.GetDefinition(entering.Id);
        // Only Agna has an entry exception. Check it before any member of a batch is placed.
        return ProgramFor(definition.Name) == Agna && Matches(definition, Agna)
            && MagicRules.CountCurrentLands(state, entering.Controller, basicLandType: null, basicOnly: true) == 0;
    }
}
