// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ManaShortRecipe
{
    private const string Name = "Mana Short";
    private const string Price = "{2}{U}";
    private const string Text = "Tap all lands target player controls and empty their mana pool.";
    private static readonly PlayerTargetSpec Target = new();

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Physical lea:65 (Gatherer 113) is stored in the catalogue's legacy slot 66.
        ["Limited Edition Alpha"] = "66", ["Limited Edition Beta"] = "66", ["Unlimited Edition"] = "66",
        ["Revised Edition"] = "67", ["Fourth Edition"] = "85", ["Classic Sixth Edition"] = "80", ["Seventh Edition"] = "86",
    };

    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);

    private static bool MatchesPrinting(string name, string? edition, string id, string slot) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var expected)
        && slot == expected && id == "mana-short|" + XmageCard.Slug(edition);

    internal static bool Matches(XmageCard card) => MatchesPrinting(card.Name, card.SetName, card.Id, card.CollectorNumber)
        && card.Rarity == "R" && card.ManaCost == Price
        && card.Types is [MagicCardTypes.Instant] && card.ManaValue == 2 && card.ManaColors is ["U"]
        && card.Rules is [Text] && card.OracleText == Text
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => Matches(card)
        ? new([], [], []) : new([], card.Rules, []);

    private static bool Match(CardDefinition card) => MatchesPrinting(card.Name, card.SetCode, card.Id, card.CollectorNumber)
        && card.Rarity == "R" && card.PrintedManaCost == Price
        && card.Types is [MagicCardTypes.Instant] && card.ManaValue == 2 && card.ManaColors is ["Blue" or "U"]
        && card.OracleText == Text && card.RulesText == Text && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness")
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost);

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 2, Colors: [MagicColors.Blue] };

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Match(card)
        ? new(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(new MagicMana.ManaCost(2, [MagicColors.Blue]))],
            [Target], [new ManaShortEffect()], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registeredCost] && IsPrice(registeredCost.Cost)
        && IsPrice(pool.GetManaCost(card)) && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card) is [var registeredTarget] && ReferenceEquals(registeredTarget, Target)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            Id: var id, Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost castCost], Targets: [var target], Effects: [ManaShortEffect],
        } && id == card.Id + ":spell" && IsPrice(castCost.Cost) && ReferenceEquals(target, Target);

    private sealed class ManaShortEffect : EffectComponent
    {
        public override string Id => "mana-short";
        public override string Describe() => "Tap all lands target player controls and that player loses all unspent mana.";

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.PlayerTargetOrNull(0) is not { } target) return;

            var lands = ctx.State.Battlefields.Where(card => card.Controller == target.Id && !card.IsTapped
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Land)).Select(card => card.Id).ToArray();
            foreach (var land in lands)
                ctx.Runtime.Tap(land);

            MagicMana.EmptyAllPools(ctx.State, target.Id, ctx.Runtime);
        }
    }
}
