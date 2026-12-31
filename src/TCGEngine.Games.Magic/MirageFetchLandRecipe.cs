// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Mirage fetch cycle: tapped source, tap and sacrifice, either printed land subtype.</summary>
internal static class MirageFetchLandRecipe
{
    internal const string SearchSuffix = ":fetch";
    private sealed record Program(string First, string Second)
    {
        public string Subject => First + " or " + Second;
    }
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Bad River"] = new("Island", "Swamp"), ["Flood Plain"] = new("Plains", "Island"),
        ["Grasslands"] = new("Forest", "Plains"), ["Mountain Valley"] = new("Mountain", "Forest"),
        ["Rocky Tar Pit"] = new("Swamp", "Mountain"),
    };
    private static readonly IReadOnlyDictionary<string, Program> Subjects = Programs.Values.ToDictionary(p => p.Subject, StringComparer.Ordinal);

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsSearchSubject(string subject) => Subjects.ContainsKey(subject);
    internal static bool AcceptsLand(string subject, CardDefinition definition) => definition.HasType(MagicCardTypes.Land)
        && (MagicRules.HasPrintedBasicLandType(definition, Subjects[subject].First)
            || MagicRules.HasPrintedBasicLandType(definition, Subjects[subject].Second));

    private static bool TryRead(string name, string text, out Program program, out string activation)
    {
        activation = string.Empty;
        if (!Programs.TryGetValue(name, out program!) || text.Split('$', StringSplitOptions.TrimEntries) is not [var entry, var ability]) return false;
        var article = program.First == "Island" ? "an " : "a ";
        var search = ": Search your library for " + article + program.Subject + " card";
        if (entry == "This land enters tapped.")
        {
            if (ability != "{T}, Sacrifice this land" + search + ", put it onto the battlefield, then shuffle.") return false;
        }
        else
        {
            if (entry != name + " enters the battlefield tapped.") return false;
            var start = ", Sacrifice " + name + search;
            if (ability != "{T}" + start + ", put it onto the battlefield, then shuffle."
                && ability != "{T}" + start + ", put it onto the battlefield, then shuffle your library."
                && ability != "{T}" + start + " and put it onto the battlefield. Then shuffle your library."
                && ability != "{tap}" + start + " and put it onto the battlefield. Then shuffle your library.") return false;
        }
        activation = ability;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.OracleText, out var program, out var activation)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + SearchSuffix, "Search for a land of either type", [new TapCost(), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect(program.Subject, optionalSearch: false, toBattlefield: true, forActivation: true)], activation),
        ], [], []);
    }

    internal static bool Supports(CardDefinition card, ICardAbility ability) => card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0
        && TryRead(card.Name, card.OracleText, out var program, out var activation) && LandEntryRules.EntersTapped(card)
        && ability.Id == card.Id + SearchSuffix && ability.Text == activation
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }], Effects: [EntryLibrarySearchEffect { Subject: var subject,
                ForActivation: true, ForSpell: false, OptionalSearch: false, MaximumCards: 1, ToBattlefield: true, TapOnArrival: false,
                SplitToHand: false, RevealSelected: true, RequiresFind: false, ToLibraryTop: false, ExileTargetController: false }] }
        && subject == program.Subject;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility search] && Supports(card, search);
}
