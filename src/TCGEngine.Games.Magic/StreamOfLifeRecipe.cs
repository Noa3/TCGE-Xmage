// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class StreamOfLifeRecipe
{
    private const string Name = "Stream of Life";
    private const string SpellSuffix = ":spell";
    private const string Cost = "{X}{G}";
    private const string Text = "Target player gains X life.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green]);
    private static readonly PlayerTargetSpec Target = new();
    private static readonly GainLifeTargetPlayerEffect Effect = new(new XValue());

    private static readonly IReadOnlyDictionary<string, (string Edition, string Slot, string Rarity)> Printings =
        new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
        {
            ["stream-of-life|limited-edition-alpha"] = ("Limited Edition Alpha", "126", "C"),
            ["stream-of-life|limited-edition-beta"] = ("Limited Edition Beta", "126", "C"),
            ["stream-of-life|unlimited-edition"] = ("Unlimited Edition", "126", "C"),
            ["stream-of-life|revised-edition"] = ("Revised Edition", "124", "C"),
            ["stream-of-life|fourth-edition"] = ("Fourth Edition", "156", "C"),
            ["stream-of-life|fifth-edition"] = ("Fifth Edition", "190", "C"),
            ["stream-of-life|classic-sixth-edition"] = ("Classic Sixth Edition", "254", "C"),
            ["stream-of-life|seventh-edition"] = ("Seventh Edition", "272", "C"),
            ["stream-of-life|eighth-edition"] = ("Eighth Edition", "282", "U"),
            ["stream-of-life|ninth-edition"] = ("Ninth Edition", "272", "U"),
        };

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name
        && Printings.Values.Any(row => row.Edition == card.SetCode);
    internal static bool IsKnownPrinting(string id) => Printings.ContainsKey(id);
    internal static bool IsSpellId(string id) => id.EndsWith(SpellSuffix, StringComparison.Ordinal)
        && IsKnownPrinting(id[..^SpellSuffix.Length]);
    private static bool MatchesPrinting(string name, string id, string? edition, string? slot, string? rarity) =>
        name == Name && Printings.TryGetValue(id, out var row) && (edition, slot, rarity) == row;

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) =>
        MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity)
        && card.ManaCost == Cost && card.OracleText == Text && card.Types is [MagicCardTypes.Sorcery]
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null ? new([], [], []) : null;

    internal static bool Matches(CardDefinition card) =>
        MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Rarity)
        && card.PrintedManaCost == Cost && card.ManaValue == 0 && card.ManaColors is ["Green"]
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Sorcery]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Abilities.Count == 0 && card.Keywords.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + SpellSuffix, "Cast " + Name, [new MagicManaCost(Price)], [Target], [Effect], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetTiming(card) == CardTiming.MainPhase && IsBasePrice(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is { } spell && spell.Id == card.Id + SpellSuffix
        && IsProgram(spell) && pool.GetAbilities(card).Count == 0;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { Id: var id, Text: Text, Costs: [MagicManaCost cost], Targets: [var target], Effects: [var effect],
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
        && IsSpellId(id) && IsBasePrice(cost.Cost) && ReferenceEquals(target, Target) && ReferenceEquals(effect, Effect);

    private static bool IsBasePrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Green] };
}
