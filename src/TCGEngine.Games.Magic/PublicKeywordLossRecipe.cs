// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PublicKeywordLossRecipe
{
    private const string Set = "Prophecy", Suffix = ":public-keyword-loss";
    private sealed record Printing(string Number, string Subtype, string Mana, int Generic, MagicColors[] Colors,
        int Power, string Keyword, string PrintedKeyword, int Price);

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Dictionary<string, Printing>(StringComparer.Ordinal)
    {
        ["Ribbon Snake"] = new("46", "Snake", "{1}{U}{U}", 1, [MagicColors.Blue, MagicColors.Blue], 2, MagicKeywords.Flying, "Flying", 2),
        ["Zerapa Minotaur"] = new("108", "Minotaur", "{2}{R}{R}", 2, [MagicColors.Red, MagicColors.Red], 3, MagicKeywords.FirstStrike, "First strike", 2),
        ["Vintara Elephant"] = new("131", "Elephant", "{4}{G}", 4, [MagicColors.Green], 4, MagicKeywords.Trample, "Trample", 3),
    };

    internal static bool Knows(string name) => Printings.ContainsKey(name);
    private static string ActivationText(string subject, Printing printing) =>
        $"{{{printing.Price}}}: {subject} loses {printing.PrintedKeyword.ToLowerInvariant()} until end of turn. Any player may activate this ability.";

    private static Printing? Match(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        Printings.TryGetValue(name, out var printing) && set == Set && number == printing.Number && cost == printing.Mana
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(Set)
        && types.SequenceEqual([MagicCardTypes.Creature, printing.Subtype])
        && (text == printing.PrintedKeyword + "$" + ActivationText(name, printing)
            || text == printing.PrintedKeyword + "$" + ActivationText("This creature", printing)) ? printing : null;

    private static Printing? Match(CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) is { } printing
        && card.OracleText == card.RulesText && card.Stats.Power == printing.Power && card.Stats.Toughness == 3
        && card.Stats.Extra.Count == 0 && card.ManaValue == printing.Generic && card.Keywords.SequenceEqual([printing.Keyword])
        && card.ManaColors.Count == printing.Colors.Length && card.ManaColors.All(color => color == printing.Colors[0].ToString()
            || color == (printing.Colors[0] == MagicColors.Blue ? "U" : printing.Colors[0] == MagicColors.Red ? "R" : "G")) ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is not { } printing
            || card.Power != printing.Power.ToString(CultureInfo.InvariantCulture) || card.Toughness != "3" || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        var activation = new ActivatedAbility(card.Id + Suffix, "Lose " + printing.Keyword,
            [new MagicManaCost(new(printing.Price, []))], [], [new LoseSourceKeywordEffect(printing.Keyword)], card.OracleText[(printing.PrintedKeyword.Length + 1)..]);
        return new([activation], [], [printing.Keyword]);
    }

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2 or 3, Colors.Count: 0 } }], Effects: [LoseSourceKeywordEffect],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => ActivationSource(ability) == card.Id && Match(card) is { } printing
        && ability.Effects is [LoseSourceKeywordEffect effect] && effect.Keyword == printing.Keyword
        && ability.Costs is [MagicManaCost price] && price.Cost.Value == printing.Price
        && ability.Text == card.OracleText[(printing.PrintedKeyword.Length + 1)..];

    private static bool MatchesCost(MagicMana.ManaCost cost, Printing printing) =>
        cost.Value == printing.Generic && cost.Colors.SequenceEqual(printing.Colors);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } printing
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new(printing.Generic, printing.Colors))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && MatchesCost(pool.GetManaCost(card), printing)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, printing)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}
