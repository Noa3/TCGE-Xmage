// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class MeekstoneRecipe
{
    private const string Name = "Meekstone";
    private const string Text = "Creatures with power 3 or greater don't untap during their controllers' untap steps.";
    private static readonly MagicManaCost Price = new(new(1, []));
    private static readonly UntapRestriction Restriction = new();

    private static readonly IReadOnlyDictionary<string, (string Slot, string Rarity)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("260", "R"), ["Limited Edition Beta"] = ("262", "R"),
            ["Unlimited Edition"] = ("261", "R"), ["Revised Edition"] = ("264", "R"), ["Fourth Edition"] = ("353", "R"),
            ["Fifth Edition"] = ("389", "R"), ["Classic Sixth Edition"] = ("299", "R"), ["Seventh Edition"] = ("307", "R"),
            ["Masterpiece Series"] = ("40", "M"),
        };
    private static readonly HashSet<string> PrintingIds = Printings.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    internal static bool IsCandidate(string name, string edition) => name == Name && Printings.ContainsKey(edition);
    private static string IdForEdition(string edition) => "meekstone|" + XmageCard.Slug(edition);

    private static bool Matches(string id, string name, string edition, string slot, string rarity, string? cost,
        IReadOnlyList<string> types, string text) => name == Name && Printings.TryGetValue(edition, out var printing)
        && id == IdForEdition(edition) && (slot, rarity) == printing
        && cost == "{1}" && text == Text && types is [MagicCardTypes.Artifact];

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card) && card.Abilities.Count == 0
        ? new(card.Id + ":spell", "Cast " + Name, [Price], [], [Restriction], Text) : null;

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == Text && card.Keywords.Count == 0 && card.ManaValue == 1 && card.ManaColors.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }];

    internal static bool IsActiveSource(MatchState state, CardInstance card) => PrintingIds.Contains(card.DefinitionId)
        && MagicRules.HasPrintedAbilities(card)
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(card.Id)) is [UntapRestriction];

    internal sealed class UntapRestriction : EffectComponent
    {
        public override string Id => "meekstone:restrict-step-untap";
        public override string Describe() => Text;

        // The printed ability applies on the battlefield, not during spell resolution.
        public override void Resolve(EffectContext context) { }
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && card.Abilities.Count == 0
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card) is [UntapRestriction]
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            Id: var id, Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects: [UntapRestriction], Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }],
        }
        && id == card.Id + ":spell"
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }];
}
