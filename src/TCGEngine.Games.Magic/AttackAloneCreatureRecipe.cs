// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Exact whole printings admitted by this recipe. The combat rule reads the self-restriction
// independently of this list, just as the printed blocking restrictions do.
internal static class AttackAloneCreatureRecipe
{
    private const string Rallier = "Militia Rallier";
    private const string RallierTrigger = "Whenever Militia Rallier attacks, untap target creature.";

    private sealed record Printing(string Set, string Number, string Cost, int Power, int Toughness,
        string TypeLine, int Generic, MagicColors[] Colors, bool Vigilance = false, bool CounterException = false,
        string? AttackUntapText = null);

    private static readonly IReadOnlyDictionary<string, Printing[]> Printings = new Dictionary<string, Printing[]>(StringComparer.Ordinal)
    {
        ["Pet Sehlat"] = [new("Star Trek", "28", "{2}{W}", 4, 3, "Creature - Bear", 2, [MagicColors.White])],
        ["Raging Kronch"] = [new("War of the Spark", "141", "{2}{R}", 4, 3, "Creature - Beast", 2, [MagicColors.Red])],
        [Rallier] = [new("Innistrad: Crimson Vow", "24", "{2}{W}", 3, 3, "Creature - Human Soldier", 2,
            [MagicColors.White], AttackUntapText: RallierTrigger)],
        ["Bonded Construct"] = [new("Magic Origins", "223", "{1}", 2, 1, "Artifact Creature - Construct", 1, []),
            new("Jumpstart: Historic Horizons", "738", "{1}", 2, 1, "Artifact Creature - Construct", 1, [])],
        ["Trusty Companion"] = [new("Kaladesh", "33", "{1}{W}", 3, 2, "Creature - Hyena", 1, [MagicColors.White], Vigilance: true)],
        ["Pipsqueak, Rebel Strongarm"] = [new("Avatar: The Last Airbender Eternal", "82", "{2}{W}", 4, 4,
            "Legendary Creature - Human Rebel Ally", 2, [MagicColors.White], CounterException: true)],
    };

    internal static bool Knows(string name, string set, string number) =>
        Printings.TryGetValue(name, out var printings) && printings.Any(p => (p.Set, p.Number) == (set, number));

    private static Printing? Match(string name, string set, string number, string? cost, string text)
    {
        if (!Printings.TryGetValue(name, out var printings)) return null;
        var printing = printings.FirstOrDefault(p => (p.Set, p.Number, p.Cost) == (set, number, cost));
        if (printing is null) return null;
        var lines = text.Split('$', StringSplitOptions.TrimEntries);
        var restriction = (printing.Vigilance, printing.AttackUntapText, lines) switch
        {
            (true, null, ["Vigilance", var vigilantLine]) => vigilantLine,
            (false, { } triggerText, [var restrictedLine, var rider]) when rider == triggerText => restrictedLine,
            (false, null, [var onlyLine]) => onlyLine,
            _ => null,
        };
        return restriction is not null && (printing.CounterException
            ? PrintedRestrictions.IsCannotAttackAloneWithoutCounterLine(restriction, name)
            : PrintedRestrictions.IsCannotAttackAloneLine(restriction, name)) ? printing : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Match(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText) is { } printing
        && card.Power == printing.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Toughness == printing.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Loyalty is null && card.Types.SequenceEqual(XmageCardText.SplitTypes(printing.TypeLine))
        ? new(printing.AttackUntapText is { } text ? [AttackCreatureUntapTrigger.Create(card.Id, card.Name, text)] : [],
            [], printing.Vigilance ? [MagicKeywords.Vigilance] : [])
        : new([], [card.OracleText], []);

    private static Printing? Match(CardDefinition card) =>
        Match(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText) is { } printing
        && card.RulesText == card.OracleText && card.Stats.Power == printing.Power && card.Stats.Toughness == printing.Toughness
        && card.Stats.Extra.Count == 0 && card.Types.SequenceEqual(XmageCardText.SplitTypes(printing.TypeLine))
        && card.Keywords.SequenceEqual(printing.Vigilance ? [MagicKeywords.Vigilance] : Array.Empty<string>())
        ? printing : null;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) => Match(card) is { } p
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(price ?? new MagicMana.ManaCost(p.Generic, p.Colors))], [], [], card.OracleText) : null;

    internal static bool TryGetPrice(CardDefinition card, out int generic, out IReadOnlyList<MagicColors> colors)
    {
        var printing = Match(card);
        generic = printing?.Generic ?? 0;
        colors = printing?.Colors ?? [];
        return printing is not null;
    }

    internal static bool HasAttackUntap(CardDefinition card) => Match(card)?.AttackUntapText is not null;

    internal static bool SupportsAttackUntap(CardDefinition card, TriggeredAbility ability) =>
        Match(card)?.AttackUntapText is { } text && AttackCreatureUntapTrigger.Matches(card, ability, text);

    internal static bool MatchesAbilities(CardDefinition card, IReadOnlyList<ICardAbility> abilities) =>
        HasAttackUntap(card) ? abilities is [TriggeredAbility trigger] && SupportsAttackUntap(card, trigger) : abilities.Count == 0;
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptAttackAloneCreature(MagicCardPool pool, CardDefinition card) =>
        AttackAloneCreatureRecipe.TryGetPrice(card, out var generic, out var colors)
        && card.ManaValue == generic && card.Abilities.Count == 0
        && AttackAloneCreatureRecipe.MatchesAbilities(card, pool.GetAbilities(card))
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && PriceMatches(pool, card, spell, generic, colors);
}
