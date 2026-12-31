// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SelfFlyingRecipe
{
    private const string Suffix = ":self-flying";
    private const string KillerWhale = "Killer Whale";
    private const string BalloonBrigade = "Goblin Balloon Brigade";
    private const string Alpha = "Limited Edition Alpha";
    private const string LegacyWhaleCost = "{3}{U}";
    internal const string CorrectedWhaleCost = "{3}{U}{U}";
    private static readonly MagicMana.ManaCost WhaleCastCost = new(3, [MagicColors.Blue, MagicColors.Blue]);
    private sealed record Printing(string Name, string Set, string Number, string Mana, string[] Types, int Generic,
        MagicColors[] Colors, int Power, int Toughness, bool CorrectLegacyCost = false, MagicColors FlightColor = MagicColors.Blue,
        string? Rarity = null)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string FlightText(string source) => $"{{{FlightColor.Letter()}}}: {source} gains flying until end of turn.";
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new("Manta Riders", "Battle Royale Box Set", "43", "{U}", [MagicCardTypes.Creature, "Merfolk"], 0, [MagicColors.Blue], 1, 1),
        new("Manta Riders", "Tempest", "74", "{U}", [MagicCardTypes.Creature, "Merfolk"], 0, [MagicColors.Blue], 1, 1),
        new(KillerWhale, "Beatdown Box Set", "11", CorrectedWhaleCost, [MagicCardTypes.Creature, "Whale"], 3, [MagicColors.Blue, MagicColors.Blue], 3, 5, CorrectLegacyCost: true),
        new(KillerWhale, "Exodus", "37", CorrectedWhaleCost, [MagicCardTypes.Creature, "Whale"], 3, [MagicColors.Blue, MagicColors.Blue], 3, 5, CorrectLegacyCost: true),
        new(KillerWhale, "Tempest Remastered", "55", CorrectedWhaleCost, [MagicCardTypes.Creature, "Whale"], 3, [MagicColors.Blue, MagicColors.Blue], 3, 5),
        new(KillerWhale, "Vintage Masters", "76", CorrectedWhaleCost, [MagicCardTypes.Creature, "Whale"], 3, [MagicColors.Blue, MagicColors.Blue], 3, 5),
        new("Whiptongue Frog", "Exodus", "52", "{2}{U}", [MagicCardTypes.Creature, "Frog"], 2, [MagicColors.Blue], 1, 3),
        new("Gust-Skimmer", "Mirrodin Besieged", "108", "{2}", [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Insect"], 2, [], 2, 1),
        new("Gust-Skimmer", "Modern Masters 2015", "217", "{2}", [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Insect"], 2, [], 2, 1),
        new("Dukhara Peafowl", "Kaladesh", "207", "{4}", [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Bird"], 4, [], 2, 4),
        // Physical lea:153 keeps legacy collector slot 154 in the bundled catalogue.
        Balloon(Alpha, "154"),
        Balloon("Limited Edition Beta", "155"),
        Balloon("Unlimited Edition", "154"),
        Balloon("Revised Edition", "153"),
        Balloon("Fourth Edition", "215"),
        Balloon("Ninth Edition", "189"),
        Balloon("Magic 2011", "140", "C"),
        Balloon("Conspiracy: Take the Crown", "159", "C"),
    }.ToDictionary(print => print.Id, StringComparer.Ordinal);

    private static Printing Balloon(string set, string slot, string rarity = "U") =>
        new(BalloonBrigade, set, slot, "{R}", [MagicCardTypes.Creature, "Goblin Warrior"], 0, [MagicColors.Red], 1, 1,
            FlightColor: MagicColors.Red, Rarity: rarity);

    internal static bool Knows(string name, string? set) =>
        Printings.Values.Any(print => print.Name == name && (name != BalloonBrigade || print.Set == set));

    private static Printing? Match(string name, string id, string? set, string? number, string? cost, string rarity,
        IReadOnlyList<string> types, string text, bool imported = false) =>
        Printings.TryGetValue(id, out var print) && print.Name == name && print.Set == set && print.Number == number
        && (print.Rarity is null || print.Rarity == rarity)
        && (imported && print.CorrectLegacyCost ? LegacyWhaleCost : print.Mana) == cost && types.SequenceEqual(print.Types)
        && (text == print.FlightText(name) || !print.CorrectLegacyCost && (name != BalloonBrigade || set == Alpha)
            && text == print.FlightText("This creature"))
        ? print : null;

    private static Printing? MatchImported(XmageCard card) =>
        Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Rarity, card.Types, card.OracleText, imported: true) is { } print
        && card.Loyalty is null && card.Power == print.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == print.Toughness.ToString(CultureInfo.InvariantCulture)
        && (!print.CorrectLegacyCost || card.ManaValue == print.Generic && card.ManaColors is ["U"])
        ? print : null;

    // The imported Beatdown and Exodus rows each omit the second blue symbol. Match
    // the full printing before overriding the runtime cost; never mutate the parsed row or ID.
    internal static MagicMana.ManaCost? CorrectImportedCastCost(XmageCard card) =>
        MatchImported(card) is { CorrectLegacyCost: true } ? WhaleCastCost : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        MatchImported(card) is { } print
        ? new([new ActivatedAbility(card.Id + Suffix, card.OracleText, [new MagicManaCost(new(0, [print.FlightColor]))], [],
            [new GrantSelfFlyingEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility ability) => ability is ActivatedAbility && ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        ? ability.Id[..^Suffix.Length] : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Rarity, card.Types, card.OracleText) is { } print
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.ManaValue == print.Generic
        && card.Stats.Power == print.Power && card.Stats.Toughness == print.Toughness && card.Stats.Extra.Count == 0
        && pool.GetManaCost(card) is { } cost && cost.Value == print.Generic && cost.Colors.SequenceEqual(print.Colors)
        && pool.SpellEntryOf(card.Id) is null && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetAbilities(card) is [var activation] && Supports(card, activation);

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Printings.TryGetValue(card.Id, out var print)
        && Source(ability) == card.Id
        && ability.Text == card.OracleText
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [var flightColor] } }], Effects: [GrantSelfFlyingEffect] }
        && flightColor == print.FlightColor;
}

internal sealed class GrantSelfFlyingEffect : EffectComponent
{
    public override string Id => "magic:self-flying-until-end-of-turn";
    public override string Describe() => "This creature gains flying until end of turn";

    public override void Resolve(EffectContext context)
    {
        // The rules module already checked that this is the original battlefield incarnation.
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && GrantKeywordUntilEndOfTurnEffect.TryGrant(source, MagicKeywords.Flying, context.State.TurnNumber))
            context.Log($"{MagicCardNames.Name(context, source)} gains flying until end of turn.");
    }
}
