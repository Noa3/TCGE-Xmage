// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public static partial class DecisionLabels
{
    private static readonly DecisionOption[] EntryLibrarySearchOptionalOptions =
    [new("yes", "Search your library."), new("no", "Do not search.")];

    private static bool IsArtifactGraveyardSearchOrder(DecisionView decision) =>
        decision.Prompt == "Order the chosen artifact cards for your graveyard, top first."
        && decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
        && decision.Options is { Count: 2 or 3 } options
        && decision.MinSelections == options.Count && decision.MaxSelections == options.Count
        && options.Select(option => option.Card).Distinct().Count() == options.Count
        && options.All(option => option.Enabled && IsEntryLibrarySearchCard(option));

    private static bool TryEntryLibrarySearch(DecisionView decision, out string subject, out bool selecting)
    {
        (subject, selecting) = decision.Prompt switch
        {
            "Search your library for a basic land card to put onto the battlefield tapped for the exiled creature?" => ("basic_land_battlefield_tapped_exiled_controller_spell", false),
            "Choose up to one basic land card from your library to put onto the battlefield tapped for the exiled creature." => ("basic_land_battlefield_tapped_exiled_controller_spell", true),
            "Choose up to one artifact or enchantment card from your library to put on top of your library for this spell." => ("artifact_or_enchantment_top_spell", true),
            "Choose up to one instant or sorcery card from your library to put on top of your library for this spell." => ("instant_or_sorcery_top_spell", true),
            "Choose up to one sorcery card from your library to put on top of your library for this spell." => ("sorcery_top_spell", true),
            "Choose up to one creature card from your library to put on top of your library for this spell." => ("creature_top_spell", true),
            "Choose one card from your library for this spell." => ("card_hand_spell", true),
            "Choose one card from your library to put into your graveyard for this spell."
                or "Choose one card from your library to put into your graveyard for this triggered ability." => ("card_graveyard_spell", true),
            "Choose one card from your library to put into your graveyard for this activated ability." => ("card_graveyard_activation", true),
            "Choose one card from your library to put on top of your library for this spell." => ("card_top_spell", true),
            "Choose one card from your library to put third from the top for this spell." => ("card_third_spell", true),
            "Choose three cards from your library to exile for this spell (or all cards if fewer remain)." => ("three_cards_exile_spell", true),
            "Choose any number of artifact cards from your library to exile for this activated ability." => ("artifacts_exile_activation", true),
            "Choose up to three artifact cards from your library to put into your graveyard for this triggered ability." => ("artifacts_graveyard_trigger", true),
            "Choose up to one artifact card from your library for this spell." => ("artifact_hand_spell", true),
            "Choose up to one enchantment card from your library for this spell." => ("enchantment_hand_spell", true),
            "Choose up to one creature card from your library for this spell." => ("creature_hand_spell", true),
            "Choose up to one basic land card from your library to put onto the battlefield tapped for this activated ability." => ("basic_land_battlefield_tapped_activation", true),
            "Choose up to one eligible basic land card from your library to put onto the battlefield tapped for this activated ability." => ("eligible_basic_land_battlefield_tapped_activation", true),
            "Choose up to one eligible land card from your library to put onto the battlefield for this activated ability." => ("eligible_land_battlefield_activation", true),
            "Choose up to two basic land cards from your library to put onto the battlefield tapped for this activated ability." => ("two_basic_land_battlefield_tapped_activation", true),
            "Choose up to one basic land card from your library for this activated ability." => ("basic_land_hand_activation", true),
            "Choose up to one land card from your library for this activated ability." => ("land_hand_activation", true),
            "Choose up to two basic land cards from your library for this activated ability." => ("two_basic_land_hand_activation", true),
            "Choose up to two basic land cards from your library to reveal, put one onto the battlefield tapped and the other into your hand for this spell." => ("split_basic_land_spell", true),
            "Choose one of the revealed basic land cards to put onto the battlefield tapped and put the other into your hand for this spell." => ("split_basic_land_place_spell", true),
            "Choose up to two basic land cards from your library to put onto the battlefield tapped for this spell." => ("two_basic_land_battlefield_tapped_spell", true),
            "Choose up to ten land cards from your library to put onto the battlefield tapped for this spell." => ("ten_land_battlefield_tapped_spell", true),
            "Choose up to two Forest cards from your library to put onto the battlefield for this spell." => ("two_forest_battlefield_spell", true),
            "Choose up to two Forest cards from your library to put onto the battlefield tapped for this spell." => ("two_forest_battlefield_tapped_spell", true),
            "Choose up to two basic land cards or Gate cards from your library to put onto the battlefield tapped for this spell." => ("two_basic_land_or_gate_battlefield_tapped_spell", true),
            "Choose up to one basic land card from your library for this spell." => ("basic_land_hand_spell", true),
            "Choose up to one land card from your library for this spell." => ("land_hand_spell", true),
            "Choose up to one basic land card or Gate card from your library for this spell." => ("basic_land_or_gate_hand_spell", true),
            "Choose up to one basic land card from your library to put onto the battlefield tapped for this spell." => ("basic_land_battlefield_tapped_spell", true),
            "Choose up to one Plains, Island, Swamp, or Mountain card from your library to put onto the battlefield tapped for this spell." => ("nonforest_land_battlefield_tapped_spell", true),
            "Choose up to one Forest card from your library to put onto the battlefield for this spell." => ("forest_battlefield_spell", true),
            "Search your library for a basic land card to put onto the battlefield tapped for this triggered ability?" => ("basic_land_battlefield_tapped", false),
            "Choose up to one basic land card from your library to put onto the battlefield tapped for this triggered ability." => ("basic_land_battlefield_tapped", true),
            "Search your library for a Plains card to put onto the battlefield tapped for this triggered ability?" => ("plains_battlefield_tapped", false),
            "Choose up to one Plains card from your library to put onto the battlefield tapped for this triggered ability." => ("plains_battlefield_tapped", true),
            "Choose up to one Forest card from your library to put onto the battlefield for this triggered ability." => ("forest_battlefield", true),
            "Search your library for a basic land card for this triggered ability?" => ("basic_land", false),
            "Search your library for an Aura card for this triggered ability?" => ("aura", false),
            "Search your library for a creature card with mana value 6 or greater for this triggered ability?" => ("creature_mv6_plus", false),
            "Search your library for a Myr card for this triggered ability?" => ("myr", false),
            "Search your library for an artifact card with mana value 4 or 5 for this triggered ability?" => ("artifact_mv4_or5", false),
            "Search your library for an artifact card with mana value 1 or less for this triggered ability?" => ("artifact_mv1_or_less", false),
            "Search your library for an artifact card with mana value 2 for this triggered ability?" => ("artifact_mv2", false),
            "Search your library for an artifact card with mana value 3 for this triggered ability?" => ("artifact_mv3", false),
            "Search your library for an artifact card with mana value 6 or greater for this triggered ability?" => ("artifact_mv6_plus", false),
            "Choose up to one basic land card from your library for this triggered ability." => ("basic_land", true),
            "Choose up to one Aura card from your library for this triggered ability." => ("aura", true),
            "Choose up to one creature card with mana value 6 or greater from your library for this triggered ability." => ("creature_mv6_plus", true),
            "Choose up to one Myr card from your library for this triggered ability." => ("myr", true),
            "Choose up to one artifact card with mana value 4 or 5 from your library for this triggered ability." => ("artifact_mv4_or5", true),
            "Choose up to one artifact card with mana value 1 or less from your library for this triggered ability." => ("artifact_mv1_or_less", true),
            "Choose up to one artifact card with mana value 2 from your library for this triggered ability." => ("artifact_mv2", true),
            "Choose up to one artifact card with mana value 3 from your library for this triggered ability." => ("artifact_mv3", true),
            "Choose up to one artifact card with mana value 6 or greater from your library for this triggered ability." => ("artifact_mv6_plus", true),
            "Choose up to one creature card with power 2 or less from your library for this triggered ability." => ("creature_power2_or_less", true),
            _ => (string.Empty, false),
        };
        if (subject.Length == 0 || decision.Options is null || decision.RequiresOrdering) return false;
        if (!selecting)
            return IsChooseOneSingleSelection(decision) && decision.Options.SequenceEqual(EntryLibrarySearchOptionalOptions);
        // Recognize only the received protocol shape; eligibility and card characteristics stay server-owned.
        var placing = subject == "split_basic_land_place_spell";
        var maximum = subject == "ten_land_battlefield_tapped_spell" ? 10
            : subject is "three_cards_exile_spell" or "artifacts_graveyard_trigger" ? 3
            : subject == "artifacts_exile_activation" ? int.MaxValue
            : subject is "two_basic_land_battlefield_tapped_spell" or "two_forest_battlefield_spell"
            or "two_forest_battlefield_tapped_spell" or "two_basic_land_or_gate_battlefield_tapped_spell" or "split_basic_land_spell"
            or "two_basic_land_battlefield_tapped_activation" or "two_basic_land_hand_activation" ? 2 : 1;
        var available = decision.Options.Count(option => option.Enabled);
        var minimum = placing ? 1 : subject is "card_hand_spell" or "card_graveyard_spell" or "card_graveyard_activation"
            or "card_top_spell" or "card_third_spell" or "three_cards_exile_spell"
            ? Math.Min(maximum, available) : 0;
        return decision.Kind == DecisionKind.ChooseCard && decision.MinSelections == minimum
            && decision.MaxSelections == (placing ? 1 : Math.Min(maximum, available))
            && (!placing || decision.Options.Count == 2 && decision.Options.All(option => option.Enabled))
            && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count
            && decision.Options.All(IsEntryLibrarySearchCard);
    }

    private static bool IsEntryLibrarySearchCard(DecisionOption option) => option.Card is { IsValid: true } card && option.Amount == 0
        && option.Group is null && !string.IsNullOrWhiteSpace(option.Label)
        && option.Id == "card:" + card.Value.ToString(CultureInfo.InvariantCulture);
}
