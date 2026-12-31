// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BurrowingRecipe
{
    internal const string Name = "Burrowing";
    private const string SpellSuffix = ":spell";
    private const string PrintedCost = "{R}";
    private const string Text = "Enchant creature$Enchanted creature has mountainwalk.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Red]);

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "139", ["Limited Edition Beta"] = "140", ["Unlimited Edition"] = "139",
        ["Revised Edition"] = "139", ["Fourth Edition"] = "198", ["Classic Sixth Edition"] = "170",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(PrintingOf).ToHashSet(StringComparer.Ordinal);

    private static string PrintingOf(string edition) => "burrowing|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(CardDefinition definition) => IsCandidate(definition.Name, definition.SetCode);
    private static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);

    private static bool MatchesPrinting(string id, string? edition, string? slot, string? rarity) =>
        edition is not null && Slots.TryGetValue(edition, out var expectedSlot)
        && (id, slot, rarity) == (PrintingOf(edition), expectedSlot, "U");

    internal static string? SpellSource(ICardAbility? ability) => ability?.Id is { } id
        && id.EndsWith(SpellSuffix, StringComparison.Ordinal) && PrintingIds.Contains(id[..^SpellSuffix.Length])
        ? id[..^SpellSuffix.Length] : null;

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card)
    {
        if (!IsCandidate(card.Name, card.SetName)) return null;
        return MatchesPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity)
            && (card.ManaCost, card.OracleText) == (PrintedCost, Text)
            && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);
    }

    internal static bool Matches(CardDefinition card) => card.Name == Name && MatchesPrinting(card.Id, card.SetCode, card.CollectorNumber, card.Rarity)
        && card.PrintedManaCost == PrintedCost && card.ManaValue == 0 && card.ManaColors is ["Red"]
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Enchantment, "Aura"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + SpellSuffix, "Cast " + Name, [new MagicManaCost(Price)], [MagicTargets.Creature], [new AttachAuraEffect()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost) && IsPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, MagicTargets.Creature)
        && pool.GetTargetSpecs(card) is [var castTarget] && ReferenceEquals(castTarget, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Effects: [AttachAuraEffect],
            Costs: [MagicManaCost castingCost], Targets: [var target], IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
            spell && spell.Id == card.Id + SpellSuffix && spell.Text == Text && IsPrice(castingCost.Cost) && ReferenceEquals(target, MagicTargets.Creature)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Red] };
}
