// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact enchantment printings whose activated ability counters a spell of the named color.</summary>
internal static class AlphaColorCounterRecipe
{
    private sealed record Printing(string Id, string Collector, string Rarity, string Price, MagicColors Color, string TargetColor)
    {
        internal string Text => $"{Price}: Counter target {TargetColor} spell.";
        internal MagicMana.ManaCost Cost => new(0, [Color, Color]);
        internal string ActivationId => Id + ":ability";
        internal string SpellId => Id + ":spell";
        internal StackTargetSpec Target { get; } = new($"target {TargetColor} spell", (state, entry) =>
            entry.Kind == StackItemKind.Spell
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
            && MagicRules.HasCurrentColor(state, card.Id, TargetColor));

        internal bool MatchesPrice(MagicMana.ManaCost cost) => cost.Value == 0
            && cost.Colors is [var first, var second] && first == Color && second == Color;

        internal bool Matches(string id, string? collector, string? rarity, string? price, IReadOnlyList<string> types, string text) =>
            id == Id && collector == Collector && rarity == Rarity && price == Price
            && types is [MagicCardTypes.Enchantment] && text == Text;
    }

    private static readonly IReadOnlyDictionary<(string Name, string Edition), Printing> Printings = BuildPrintings();

    private static IReadOnlyDictionary<(string, string), Printing> BuildPrintings()
    {
        var printings = new Dictionary<(string, string), Printing>();
        Add("Deathgrip", "{B}{B}", MagicColors.Black, "green",
            ("Limited Edition Alpha", "9", "U"), ("Limited Edition Beta", "9", "U"), ("Unlimited Edition", "9", "U"),
            ("Revised Edition", "9", "U"), ("Fourth Edition", "14", "U"), ("Fifth Edition", "16", "U"), ("Masters Edition IV", "75", "R"));
        Add("Lifeforce", "{G}{G}", MagicColors.Green, "black",
            ("Limited Edition Alpha", "115", "U"), ("Limited Edition Beta", "115", "U"), ("Unlimited Edition", "115", "U"),
            ("Revised Edition", "114", "U"), ("Fourth Edition", "141", "U"), ("Fifth Edition", "172", "U"), ("Masters Edition IV", "160", "R"));
        return printings;

        void Add(string name, string price, MagicColors color, string targetColor,
            params (string Edition, string Slot, string Rarity)[] slots)
        {
            foreach (var (edition, slot, rarity) in slots)
                printings.Add((name, edition), new(XmageCard.Slug(name) + "|" + XmageCard.Slug(edition),
                    slot, rarity, price, color, targetColor));
        }
    }

    private static Printing? Find(string name, string? edition) => edition is null ? null : Printings.GetValueOrDefault((name, edition));

    internal static bool IsCandidate(string name, string? edition) => Find(name, edition) is not null;

    internal static OracleInterpreter.Result Read(XmageCard card) => Find(card.Name, card.SetName) is { } printing
        && printing.Matches(card.Id, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.ManaValue == 0 && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new ActivatedAbility(printing.ActivationId, $"Counter {printing.Target.Describe()}",
            [new MagicManaCost(printing.Cost)], [printing.Target], [new CounterTargetSpellEffect()], printing.Text)], [], [])
        : new([], [card.OracleText], []);

    private static Printing? Match(CardDefinition card) => Find(card.Name, card.SetCode) is { } printing
        && printing.Matches(card.Id, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == printing.Text && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.ManaValue == 0
        && card.ManaColors is [var first, var second] && first == printing.Color.ToString() && second == first
        ? printing : null;

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Match(card) is { } printing
        ? new(printing.SpellId, "Cast " + card.Name, [new MagicManaCost(printing.Cost)], [], [], printing.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && pool.GetAbilities(card) is [ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets: [var target], Effects: [CounterTargetSpellEffect { Slot: 0 }], Costs: [MagicManaCost activationCost],
        } activation] && activation.Id == printing.ActivationId && activation.Text == printing.Text
        && ReferenceEquals(target, printing.Target) && printing.MatchesPrice(activationCost.Cost)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost spellCost],
        } spell && spell.Id == printing.SpellId && spell.Text == printing.Text && printing.MatchesPrice(spellCost.Cost)
        && printing.MatchesPrice(pool.GetManaCost(card)) && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;
}
