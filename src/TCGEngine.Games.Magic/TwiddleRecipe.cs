// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class TwiddleRecipe
{
    private const string Name = "Twiddle";
    private const string SpellSuffix = ":spell";
    private const string Price = "{U}";
    private const string Text = "You may tap or untap target artifact, creature, or land.";
    private static readonly ArtifactCreatureOrLandTargetSpec Target = new();
    private static readonly MagicManaCost Cost = new(new MagicMana.ManaCost(0, [MagicColors.Blue]));

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Physical lea:85 is stored in the catalogue's legacy slot 86.
        ["Limited Edition Alpha"] = "86", ["Limited Edition Beta"] = "86", ["Unlimited Edition"] = "86",
        ["Fourth Edition"] = "109", ["Fifth Edition"] = "130", ["Seventh Edition"] = "107", ["Eighth Edition"] = "111",
    };
    private static readonly HashSet<string> Ids = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    internal static bool IsCandidate(string name, string? edition) => name == Name && edition is not null && Slots.ContainsKey(edition);
    internal static bool IsPrinting(string? id) => id is not null && Ids.Contains(id);
    private static string IdForEdition(string edition) => "twiddle|" + XmageCard.Slug(edition);

    private static bool MatchesPrinting(string name, string? edition, string id, string slot) =>
        name == Name && edition is not null && Slots.TryGetValue(edition, out var expected)
        && slot == expected && id == IdForEdition(edition);

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) =>
        MatchesPrinting(card.Name, card.SetName, card.Id, card.CollectorNumber)
        && card.Rarity == "C" && card.ManaCost == Price && card.Types is [MagicCardTypes.Instant]
        && card.ManaValue == 0 && card.ManaColors is ["U"] && card.Rules is [Text] && card.OracleText == Text
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], card.Rules, []);

    private static bool Matches(CardDefinition card) => MatchesPrinting(card.Name, card.SetCode, card.Id, card.CollectorNumber)
        && card.Rarity == "C" && card.PrintedManaCost == Price
        && card.Types is [MagicCardTypes.Instant] && card.ManaValue == 0 && card.ManaColors is ["Blue"]
        && card.OracleText == Text && card.RulesText == Text && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness")
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost);

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Blue] };

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + SpellSuffix, "Cast " + Name, [Cost], [Target], [new TwiddleChoiceEffect()], Text) : null;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost cost], Targets: [var target], Effects: [TwiddleChoiceEffect],
    } && id.EndsWith(SpellSuffix, StringComparison.Ordinal) && IsPrinting(id[..^SpellSuffix.Length])
        && IsPrice(cost.Cost) && ReferenceEquals(target, Target);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost cost] && IsPrice(cost.Cost) && IsPrice(pool.GetManaCost(card))
        && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is { } spell && spell.Id == card.Id + SpellSuffix && IsProgram(spell);
}

// MagicRules parks and resumes this instruction on the paid spell's stack entry.
internal sealed class TwiddleChoiceEffect : EffectComponent
{
    public override string Id => "twiddle-choice";
    public override string Describe() => "You may tap or untap target artifact, creature, or land.";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Twiddle requires its resolving spell entry.");
}
