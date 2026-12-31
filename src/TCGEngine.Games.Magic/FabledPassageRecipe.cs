// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FabledPassageRecipe
{
    internal const string Name = "Fabled Passage";
    internal const string SearchSuffix = ":fetch";
    private const string Tail = " Then if you control four or more lands, untap that land.";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];

    private static bool MatchesText(string text)
    {
        foreach (var tap in TapSymbols)
            foreach (var source in new[] { Name, "this land" })
            {
                var start = $"{tap}, Sacrifice {source}: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle";
                if (text == start + "." + Tail || text == start + " your library." + Tail) return true;
            }
        return false;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !MatchesText(card.OracleText)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + SearchSuffix, "Fetch a basic land", [new TapCost(), new SacrificeCost(1)], [],
                [new FabledPassageSearchEffect()], card.OracleText),
        ], [], []);
    }

    internal static bool Supports(CardDefinition card, ICardAbility ability) => card.Name == Name && card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0 && MatchesText(card.OracleText)
        && ability.Id == card.Id + SearchSuffix && ability.Text == card.OracleText
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }], Effects: [FabledPassageSearchEffect] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility search] && Supports(card, search);
}

/// <summary>The single-basic activation with a mandatory, conditional post-shuffle untap.</summary>
internal sealed class FabledPassageSearchEffect()
    : EntryLibrarySearchEffect("basic land", optionalSearch: false, toBattlefield: true, tapOnArrival: true, forActivation: true)
{
    public override string Id => base.Id + ":untap-at-four-lands";

    internal static void UntapFoundLand(MatchState state, PlayerId controller, CardInstanceId found, IEffectRuntime runtime)
    {
        // Count after the move and shuffle: the found land can be the fourth; the paid source is gone.
        if (state.Cards.TryGet(found) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.CountCurrentLands(state, controller, basicLandType: null) >= 4)
            runtime.Untap(found);
    }
}
