// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Onslaught and Zendikar fetch lands: tap, pay one life, and sacrifice the source.</summary>
internal static class LifePaymentFetchLandRecipe
{
    internal const string SearchSuffix = ":fetch";
    private sealed record Program(string First, string Second)
    {
        public string Subject => First + " or " + Second;
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Flooded Strand"] = new("Plains", "Island"), ["Polluted Delta"] = new("Island", "Swamp"),
        ["Bloodstained Mire"] = new("Swamp", "Mountain"), ["Wooded Foothills"] = new("Mountain", "Forest"),
        ["Windswept Heath"] = new("Forest", "Plains"), ["Arid Mesa"] = new("Mountain", "Plains"),
        ["Marsh Flats"] = new("Plains", "Swamp"), ["Misty Rainforest"] = new("Forest", "Island"),
        ["Scalding Tarn"] = new("Island", "Mountain"), ["Verdant Catacombs"] = new("Swamp", "Forest"),
    };
    private static readonly IReadOnlyDictionary<string, Program> Subjects = Programs.Values.ToDictionary(p => p.Subject, StringComparer.Ordinal);

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsSearchSubject(string subject) => Subjects.ContainsKey(subject);
    internal static bool AcceptsLand(string subject, CardDefinition definition) => definition.HasType(MagicCardTypes.Land)
        && (MagicRules.HasPrintedBasicLandType(definition, Subjects[subject].First)
            || MagicRules.HasPrintedBasicLandType(definition, Subjects[subject].Second));

    private static bool TryRead(string name, string text, out Program program)
    {
        if (!Programs.TryGetValue(name, out program!)) return false;
        var article = program.First == "Island" ? "an " : "a ";
        var search = ": Search your library for " + article + program.Subject + " card";
        const string costTail = ", Pay 1 life, Sacrifice ";
        const string legacyTail = " and put it onto the battlefield. Then shuffle your library.";
        const string currentTail = ", put it onto the battlefield, then shuffle.";
        return text == "{tap}" + costTail + name + search + legacyTail
            || text == "{T}" + costTail + name + search + legacyTail
            || text == "{T}" + costTail + name + search + currentTail
            || text == "{T}" + costTail + "this land" + search + currentTail;
    }

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, text, out var program)) return new([], [text], []);
        return new([
            new ActivatedAbility(card.Id + SearchSuffix, "Search for a land of either type",
                [new TapCost(), new LifeCost(1), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect(program.Subject, optionalSearch: false, toBattlefield: true, forActivation: true)], text),
        ], [], []);
    }

    internal static bool Supports(CardDefinition card, ICardAbility ability) => card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0
        && TryRead(card.Name, card.OracleText, out var program) && !LandEntryRules.EntersTapped(card)
        && ability.Id == card.Id + SearchSuffix && ability.Text == card.OracleText
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost, LifeCost { LifeAmount: 1 }, SacrificeCost { Count: 1 }],
            Effects: [EntryLibrarySearchEffect { Subject: var subject, ForActivation: true, ForSpell: false, OptionalSearch: false,
                MaximumCards: 1, ToBattlefield: true, TapOnArrival: false, SplitToHand: false, RevealSelected: true,
                RequiresFind: false, ToLibraryTop: false, ExileTargetController: false }] }
        && subject == program.Subject;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility search] && Supports(card, search);
}
