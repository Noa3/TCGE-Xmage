// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AnimateArtifactRecipe
{
    internal const string Name = "Animate Artifact";
    private const string Cost = "{3}{U}";
    private const string Text = "Enchant artifact$As long as enchanted artifact isn't a creature, it's an artifact creature with power and toughness each equal to its converted mana cost.";
    private const string SpellSuffix = ":spell";
    private static readonly MagicMana.ManaCost Price = new(3, Array.AsReadOnly(new[] { MagicColors.Blue }));
    private static readonly string[] Blue = ["blue"];

    internal static readonly TargetSpec ArtifactTarget = new("target artifact", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact));

    // Physical LEA #48 is stored in legacy slot 49. Keep all definition IDs and slots.
    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "49", ["Limited Edition Beta"] = "49", ["Unlimited Edition"] = "49",
        ["Revised Edition"] = "48", ["Fourth Edition"] = "60", ["Masters Edition IV"] = "38",
    };
    private static string PrintingOf(string set) => "animate-artifact|" + XmageCard.Slug(set);
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(PrintingOf).ToHashSet(StringComparer.Ordinal);

    internal static bool IsPrinting(string? id) => id is not null && PrintingIds.Contains(id);
    internal static string? SpellSource(ICardAbility? ability) => ability?.Id is { } id
        && id.EndsWith(SpellSuffix, StringComparison.Ordinal) && IsPrinting(id[..^SpellSuffix.Length])
        ? id[..^SpellSuffix.Length] : null;

    private static bool IsCandidate(string name, string? set) => name == Name && set is not null && Slots.ContainsKey(set);
    internal static bool IsCandidate(CardDefinition card) => IsCandidate(card.Name, card.SetCode);
    private static bool MatchesPrinting(string name, string id, string? set, string? number, string? rarity) =>
        name == Name && set is not null && Slots.TryGetValue(set, out var slot)
        && (id, number, rarity) == (PrintingOf(set), slot, "U");

    internal static bool HandlesOracle(XmageCard card) => IsCandidate(card.Name, card.SetName);

    internal static bool HasPrintedProgram(XmageCard card) => MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity)
        && card.ManaCost == Cost && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.OracleText == Text
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => HasPrintedProgram(card)
        ? new([], [], []) : new([], [card.OracleText], []);

    internal static bool Matches(CardDefinition card) => MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Rarity)
        && card.PrintedManaCost == Cost && card.ManaValue == 3 && card.ManaColors is ["Blue" or "U"]
        && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.OracleText == Text && card.RulesText == Text
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness");

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + SpellSuffix, "Cast " + Name,
            [new MagicManaCost(Price)], [ArtifactTarget], [new AttachAuraEffect()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost) && IsPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, ArtifactTarget)
        && pool.GetTargetSpecs(card) is [var current] && ReferenceEquals(current, ArtifactTarget)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cost], Targets: [var target], Effects: [AttachAuraEffect],
        } spell && ReferenceEquals(target, ArtifactTarget) && IsPrice(cost.Cost)
        && spell.Id == card.Id + SpellSuffix && spell.Text == Text;

    private static bool IsPrice(MagicMana.ManaCost price) => price.Value == 3 && price.Colors is [MagicColors.Blue];

    // Layers 4 and 7b use the same condition, before applying this Aura's added Creature type.
    internal static bool Animates(MatchState state, CardInstance host, IReadOnlyList<string> unanimatedTypes)
    {
        if (host.Zone.Kind != ZoneKind.Battlefield
            || !unanimatedTypes.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
            || unanimatedTypes.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)) return false;

        return state.Battlefields.Any(aura => aura.Id != host.Id && aura.AttachedTo == host.Id && !aura.IsFaceDown
            && Matches(state.Cards.GetDefinition(aura.Id)) && !MagicRules.ProtectedFrom(state, host.Id, Blue));
    }
}
