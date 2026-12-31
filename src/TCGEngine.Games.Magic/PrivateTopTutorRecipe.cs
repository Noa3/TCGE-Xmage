// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact private, unrestricted top tutors with a mandatory life-loss tail.</summary>
internal static class PrivateTopTutorRecipe
{
    private const string LongText = "Search your library for a card, then shuffle your library and put that card on top of it. You lose 2 life.";
    private const string ShortText = "Search your library for a card, then shuffle and put that card on top. You lose 2 life.";
    private static readonly PrivateTopTutorSearchEffect Search = new();

    private static string? PrintingText(string id, string? edition, string? slot, string name) => (name, id, edition, slot) switch
    {
        ("Vampiric Tutor", "vampiric-tutor|visions", "Visions", "72") or
        ("Cruel Tutor", "cruel-tutor|avatar-the-last-airbender-eternal", "Avatar: The Last Airbender Eternal", "24") => ShortText,
        ("Vampiric Tutor", "vampiric-tutor|classic-sixth-edition", "Classic Sixth Edition", "161") or
        ("Vampiric Tutor", "vampiric-tutor|judge-promo", "Judge Promo", "6") or
        ("Vampiric Tutor", "vampiric-tutor|vintage-masters", "Vintage Masters", "145") or
        ("Vampiric Tutor", "vampiric-tutor|eternal-masters", "Eternal Masters", "112") or
        ("Vampiric Tutor", "vampiric-tutor|commander-legends", "Commander Legends", "156") or
        ("Vampiric Tutor", "vampiric-tutor|commander-legends#1", "Commander Legends", "656") or
        ("Imperial Seal", "imperial-seal|judge-promo", "Judge Promo", "109") or
        ("Imperial Seal", "imperial-seal|masters-edition-ii", "Masters Edition II", "96") or
        ("Imperial Seal", "imperial-seal|portal-three-kingdoms", "Portal Three Kingdoms", "78") or
        ("Cruel Tutor", "cruel-tutor|portal", "Portal", "9") => LongText,
        _ => null,
    };

    private static int GenericCost(string name) => name == "Cruel Tutor" ? 2 : 0;

    private static bool Matches(string id, string? edition, string? slot, string name, string? cost, string text, IReadOnlyList<string> types) =>
        PrintingText(id, edition, slot, name) == text && cost == (GenericCost(name) == 2 ? "{2}{B}" : "{B}")
        && types is [var type] && type == (name == "Vampiric Tutor" ? MagicCardTypes.Instant : MagicCardTypes.Sorcery);

    internal static bool Matches(CardDefinition card) => Matches(card.Id, card.SetCode, card.CollectorNumber, card.Name, card.PrintedManaCost, card.OracleText, card.Types)
        && card.ManaValue == GenericCost(card.Name) && card.ManaColors is ["Black"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) =>
        Matches(card.Id, card.SetName, card.CollectorNumber, card.Name, card.ManaCost, card.OracleText, card.Types)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null ? new([], [], []) : null;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(price ?? new(GenericCost(card.Name), [MagicColors.Black]))], [], [Search], card.OracleText) : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0, Costs: [MagicManaCost price], Effects: [var effect] }
        && ability.Id == card.Id + ":spell" && ability.Text == card.OracleText
        && price.Cost is { Colors: [MagicColors.Black] } && price.Cost.Value == GenericCost(card.Name)
        && ReferenceEquals(effect, Search);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is { } spell && Supports(card, spell);
}

internal sealed class PrivateTopTutorSearchEffect() : EntryLibrarySearchEffect("card", optionalSearch: false,
    forSpell: true, revealSelected: false, toLibraryTop: true)
{
    public override string Id => base.Id + ":shuffle-with-top:lose2";
    public override string Describe() => "search your library, shuffle and put the selected card on top, then lose 2 life";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Zone(ZoneId.Of(ZoneKind.Library, context.Controller)).Order.Count == 0)
            Finish(context.Runtime, context.Controller, null);
        else
            base.Resolve(context);
    }

    internal static void Finish(IEffectRuntime runtime, PlayerId player, CardInstanceId? selected)
    {
        // CR 701.24b: exclude the found card from randomization and include placement in the shuffle instruction.
        if (selected is { } card) runtime.ShuffleLibraryWithCardOnTop(player, card);
        else runtime.Shuffle(ZoneId.Of(ZoneKind.Library, player));
        runtime.LoseLife(player, 2);
    }
}
