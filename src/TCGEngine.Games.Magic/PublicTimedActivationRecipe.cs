// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PublicTimedActivationRecipe
{
    internal const string Well = "Well of Knowledge", Monger = "Scandalmonger", Scepter = "Disrupting Scepter";
    private const string WellId = "well-of-knowledge|weatherlight", MongerId = "scandalmonger|mercadian-masques";

    private const string Suffix = ":public-timed";
    private const string WellText = "{2}: Draw a card. Any player may activate this ability but only during their draw step.";
    private const string MongerText = "{2}: Target player discards a card. Any player may activate this ability but only any time they could cast a sorcery.";
    private const string ScepterText = "{3}, {tap}: Target player discards a card. Activate this ability only during your turn.";
    private const string SixthScepterText = "{3}, {T}: Target player discards a card. Activate this ability only during your turn.";
    private static readonly MagicManaCost Price = new(new(2, []));
    private static readonly MagicManaCost ScepterPrice = new(new(3, []));
    private static readonly PlayerTargetSpec AnyPlayer = new();
    private static readonly IReadOnlyDictionary<string, string> ScepterSlots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "242", ["Limited Edition Beta"] = "244", ["Unlimited Edition"] = "243",
        ["Revised Edition"] = "245", ["Fourth Edition"] = "334", ["Fifth Edition"] = "365", ["Classic Sixth Edition"] = "281",
        ["Seventh Edition"] = "293", ["Eighth Edition"] = "298", ["Ninth Edition"] = "295",
    };
    private static readonly IReadOnlyDictionary<string, string> ScepterActivationTexts = ScepterSlots.Keys.ToDictionary(
        edition => ScepterIdFor(edition) + Suffix, ScepterTextFor, StringComparer.Ordinal);

    private static string ScepterIdFor(string edition) => "disrupting-scepter|" + XmageCard.Slug(edition);
    private static string ScepterTextFor(string edition) => edition == "Classic Sixth Edition" ? SixthScepterText : ScepterText;

    internal static bool AllowsPublicActivation(string name) => name is Well or Monger;
    internal static bool Knows(string name, string set) => AllowsPublicActivation(name) || name == Scepter && ScepterSlots.ContainsKey(set);
    private static bool Matches(string name, string id, string set, string number, string rarity, string? cost, IReadOnlyList<string> types, string text) => name switch
    {
        Well => id == WellId && set == "Weatherlight" && number == "162" && cost == "{3}"
            && types.SequenceEqual([MagicCardTypes.Artifact]) && text == WellText,
        Monger => id == MongerId && set == "Mercadian Masques" && number == "158" && cost == "{3}{B}"
            && types.SequenceEqual([MagicCardTypes.Creature, "Boar Monger"]) && text == MongerText,
        Scepter => ScepterSlots.TryGetValue(set, out var slot) && number == slot && id == ScepterIdFor(set)
            && rarity == "R" && cost == "{3}" && types.SequenceEqual([MagicCardTypes.Artifact]) && text == ScepterTextFor(set),
        _ => false,
    };

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == card.OracleText && card.ManaValue == 3
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0 && (card.Name == Monger
            ? card.ManaColors is ["Black" or "B"] && card.Stats is { Power: 3, Toughness: 3 }
            : card.ManaColors.Count == 0 && card.Stats is { Power: 0, Toughness: 0 });

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText) || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        if (card.Name == Well && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness))
            return new([new ActivatedAbility(WellId + Suffix, "Draw a card", [Price], [], [new DrawCardsEffect(1)], WellText)], [], []);
        if (card.Name == Monger && card.Power == "3" && card.Toughness == "3")
            return new([new ActivatedAbility(MongerId + Suffix, "Target player discards a card", [Price], [AnyPlayer],
                [new DiscardEffect(1, "target player")], MongerText)], [], []);
        if (card.Name == Scepter && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness))
            return new([new ActivatedAbility(card.Id + Suffix, "Target player discards a card", [ScepterPrice, new TapCost()], [AnyPlayer],
                [new DiscardEffect(1, "target player")], card.OracleText)], [], []);
        return new([], [card.OracleText], []);
    }

    private static bool PrintedCost(ICardAbility? ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }],
    };

    internal static bool IsWell(ICardAbility? ability) => ability is
        { Id: WellId + Suffix, Text: WellText, Targets.Count: 0, Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] }
        && PrintedCost(ability);

    internal static bool IsMonger(ICardAbility? ability) => ability is
        { Id: MongerId + Suffix, Text: MongerText, Targets: [var target], Effects: [DiscardEffect { Count: 1, Whom: "target player" }] }
        && ReferenceEquals(target, AnyPlayer) && PrintedCost(ability);

    internal static string? ScepterSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: var text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 3, Colors.Count: 0 } }, TapCost],
        Targets: [var target], Effects: [DiscardEffect { Count: 1, Whom: "target player" }],
    } && ReferenceEquals(target, AnyPlayer) && ScepterActivationTexts.TryGetValue(id, out var expected) && text == expected
        ? id[..^Suffix.Length] : null;

    internal static bool IsScepter(ICardAbility? ability) => ScepterSource(ability) is not null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && (card.Name switch { Well => IsWell(ability), Monger => IsMonger(ability), Scepter => ScepterSource(ability) == card.Id, _ => false });

    private static bool MatchesCost(MagicMana.ManaCost cost, CardDefinition card) => cost.Value == 3
        && (card.Name == Monger ? cost.Colors is [MagicColors.Black] : cost.Colors.Count == 0);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(new(3, card.Name == Monger ? [MagicColors.Black] : []))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), card)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}
