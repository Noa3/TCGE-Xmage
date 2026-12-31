// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Khalni Heart Expedition: the landfall quest-counter trigger reads generically; the activation
/// (remove three quest counters and sacrifice it: search up to two basic lands onto the battlefield
/// tapped) is this bounded recipe, in the Blighted Woodland shape.
/// </summary>
internal static class KhalniHeartExpeditionRecipe
{
    internal const string Name = "Khalni Heart Expedition";
    private const string FetchSuffix = ":fetch";
    private const string Subject = "basic land";

    private static string[]? ReadFields(string text)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2) return null;
        if (LandfallText(fields[0]) != "Whenever a land enters the battlefield under your control, you may put a quest counter on Khalni Heart Expedition.")
            return null;
        const string header = "Remove three quest counters from Khalni Heart Expedition and sacrifice it: Search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle";
        return fields[1] == header + " your library." || fields[1] == header + "." ? fields : null;
    }

    // The Landfall ability word prints with -, -- or an em dash depending on the printing.
    private static string LandfallText(string field) =>
        field.StartsWith("Landfall - ", StringComparison.Ordinal) ? field["Landfall - ".Length..]
        : field.StartsWith("Landfall -- ", StringComparison.Ordinal) ? field["Landfall -- ".Length..]
        : field.StartsWith("Landfall \u2014 ", StringComparison.Ordinal) ? field["Landfall \u2014 ".Length..]
        : field;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Enchantment] || card.ManaCost != "{1}{G}"
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.OracleText) is not { } fields
            || ExactTriggerFallback.Read(card, fields[0], 0) is not { } landfall)
            return new([], [card.OracleText], []);
        return new([
            landfall,
            new ActivatedAbility(card.Id + FetchSuffix, "Fetch up to two basic lands",
                [new RemoveCountersCost("quest", 3), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect(Subject, optionalSearch: false, toBattlefield: true, tapOnArrival: true,
                    maximumCards: 2, forActivation: true)], fields[1]),
        ], [], []);
    }

    private static bool Matches(CardDefinition card) => card.Name == Name && card.Types is [MagicCardTypes.Enchantment]
        && card.PrintedManaCost == "{1}{G}" && card.ManaValue == 1
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0
        && card.ManaColors is ["Green"];

    internal static bool SupportsSearch(CardDefinition card, ICardAbility ability) =>
        ReadFields(card.OracleText) is { } fields && SupportsFetch(card, ability, fields[1]);

    private static bool SupportsFetch(CardDefinition card, ICardAbility ability, string text) =>
        ability.Id == card.Id + FetchSuffix && ability.Text == text
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [RemoveCountersCost { Kind: "quest", Count: 3 }, SacrificeCost { Count: 1 }],
            Effects: [EntryLibrarySearchEffect { Subject: Subject, OptionalSearch: false, ForSpell: false, ForActivation: true,
                ToBattlefield: true, TapOnArrival: true, MaximumCards: 2, SplitToHand: false, RevealSelected: true,
                ToLibraryTop: false, ExileTargetController: false }] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && ReadFields(card.OracleText) is { } fields && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility landfall, ActivatedAbility search]
        && landfall.Text == LandfallText(fields[0])
        && MagicRules.SupportsAutomaticTrigger(card, landfall)
        && SupportsFetch(card, search, fields[1]);
}
