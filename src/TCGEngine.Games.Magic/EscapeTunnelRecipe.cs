// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EscapeTunnelRecipe
{
    internal const string Name = "Escape Tunnel";
    internal const string SearchSuffix = ":fetch";
    private const string SearchText = "Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.";
    private const string EvasionText = "Target creature with power 2 or less can't be blocked this turn.";
    private static readonly ITargetSpec SmallCreature = UnblockableLandRecipe.CreatureTarget("target creature with power 2 or less", 2);

    private static bool ReadFields(string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not [var search, var evasion]) return false;
        foreach (var subject in new[] { Name, "this land" })
        {
            var cost = $"{{T}}, Sacrifice {subject}: ";
            if (search == cost + SearchText && evasion == cost + EvasionText) return true;
        }
        return false;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !ReadFields(card.OracleText, out var fields)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + SearchSuffix, "Fetch a basic land", [new TapCost(), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect("basic land", optionalSearch: false, toBattlefield: true, tapOnArrival: true, forActivation: true)], fields[0]),
            new ActivatedAbility(card.Id + UnblockableLandRecipe.Suffix, "Make a creature unblockable this turn",
                [new TapCost(), new SacrificeCost(1)], [SmallCreature], [new CannotBeBlockedThisTurnEffect()], fields[1]),
        ], [], []);
    }

    private static bool MatchesCard(CardDefinition card, out string[] fields) => ReadFields(card.OracleText, out fields)
        && card.Name == Name && card.Types is [MagicCardTypes.Land] && card.PrintedManaCost == string.Empty
        && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool MatchesCost(ICardAbility ability, string id, string text) => ability.Id == id && ability.Text == text
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }] };

    private static bool MatchesSearch(CardDefinition card, ICardAbility ability, string text) => MatchesCost(ability, card.Id + SearchSuffix, text)
        && ability.Targets.Count == 0 && ability.Effects is [EntryLibrarySearchEffect { Subject: "basic land",
            ForActivation: true, ForSpell: false, MaximumCards: 1, OptionalSearch: false, ToBattlefield: true, TapOnArrival: true,
            ToLibraryTop: false, SplitToHand: false, ExileTargetController: false, RequiresFind: false, RevealSelected: true }];

    internal static bool SupportsSearch(CardDefinition card, ICardAbility ability) => MatchesCard(card, out var fields)
        && MatchesSearch(card, ability, fields[0]);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => MatchesCard(card, out var fields)
        && pool.GetTargetSpecs(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && pool.GetAbilities(card) is [ActivatedAbility search, ActivatedAbility evasion]
        && MatchesSearch(card, search, fields[0]) && MatchesCost(evasion, card.Id + UnblockableLandRecipe.Suffix, fields[1])
        && evasion.Targets is [var target] && ReferenceEquals(target, SmallCreature)
        && evasion.Effects is [CannotBeBlockedThisTurnEffect];
}
