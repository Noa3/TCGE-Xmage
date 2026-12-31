// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed activated land searches; source costs are paid before their independent resolution.</summary>
internal static class LandSearchActivationRecipe
{
    internal const string VibrantCityscape = "Vibrant Cityscape";
    private sealed record Program(string Cost, string[] Types, int Power, int Toughness,
        int Generic = 0, bool Green = false, bool Tap = false, bool Sacrifice = true,
        bool Battlefield = true, int Maximum = 1, string Subject = "basic land", string Suffix = ":ability");
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Evolving Wilds"] = new("", [MagicCardTypes.Land], 0, 0, Tap: true),
        ["Terramorphic Expanse"] = new("", [MagicCardTypes.Land], 0, 0, Tap: true),
        [VibrantCityscape] = new("", [MagicCardTypes.Land], 0, 0, Tap: true, Suffix: ":fetch"),
        ["Sakura-Tribe Elder"] = new("{1}{G}", [MagicCardTypes.Creature, "Snake Shaman"], 1, 1),
        ["Dawntreader Elk"] = new("{1}{G}", [MagicCardTypes.Creature, "Elk"], 2, 2, Green: true),
        ["Burnished Hart"] = new("{3}", [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Elk"], 2, 2, Generic: 3, Maximum: 2),
        ["Traveler's Amulet"] = new("{1}", [MagicCardTypes.Artifact], 0, 0, Generic: 1, Battlefield: false),
        ["Wanderer's Twig"] = new("{1}", [MagicCardTypes.Artifact], 0, 0, Generic: 1, Battlefield: false),
        ["Expedition Map"] = new("{1}", [MagicCardTypes.Artifact], 0, 0, Generic: 2, Tap: true, Battlefield: false, Subject: "land"),
        ["Wayfarer's Bauble"] = new("{1}", [MagicCardTypes.Artifact], 0, 0, Generic: 2, Tap: true),
        ["Armillary Sphere"] = new("{2}", [MagicCardTypes.Artifact], 0, 0, Generic: 2, Tap: true, Battlefield: false, Maximum: 2),
        ["Journeyer's Kite"] = new("{2}", [MagicCardTypes.Artifact], 0, 0, Generic: 3, Tap: true, Sacrifice: false, Battlefield: false),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static bool MatchesTypes(IReadOnlyList<string> types, Program program) => types.SequenceEqual(program.Types)
        // These native Elder rows omit the dash; retain their exact ordered functional tokens.
        || program.Types.SequenceEqual(new[] { MagicCardTypes.Creature, "Snake Shaman" })
            && types.SequenceEqual(new[] { MagicCardTypes.Creature, "Snake", "Shaman" });
    private static string SelfType(Program program) => program.Types.Contains(MagicCardTypes.Creature) ? "creature"
        : program.Types.Contains(MagicCardTypes.Land) ? "land" : "artifact";
    private static string CostBlock(string name, Program program, bool alias, bool legacyTap)
    {
        var parts = new List<string>();
        if (program.Generic > 0) parts.Add("{" + program.Generic + "}");
        if (program.Green) parts.Add("{G}");
        if (program.Tap) parts.Add(legacyTap ? "{tap}" : "{T}");
        if (program.Sacrifice) parts.Add("Sacrifice " + (alias ? "this " + SelfType(program) : name));
        return string.Join(", ", parts);
    }
    private static bool MatchesBody(string name, string body, Program program)
    {
        var subject = program.Maximum == 2 ? "up to two basic land cards" : "a " + program.Subject + " card";
        var search = "Search your library for " + subject;
        var pronoun = program.Maximum == 2 ? "them" : name is "Sakura-Tribe Elder" or "Wayfarer's Bauble" ? "that card" : "it";
        if (program.Battlefield)
        {
            var put = "put " + pronoun + " onto the battlefield tapped";
            return body == search + ", " + put + ", then shuffle."
                || body == search + ", " + put + ", then shuffle your library."
                || body == search + " and " + put + ". Then shuffle your library.";
        }
        var reveal = ", reveal " + (program.Maximum == 2 ? "them" : "it") + ", ";
        var hand = "put " + (program.Maximum == 2 ? "them" : "it") + " into your hand";
        return body == search + reveal + hand + ", then shuffle."
            || body == search + reveal + hand + ", then shuffle your library."
            || body == search + reveal + "and " + hand + ". Then shuffle your library."
            // Preserve this complete observed historical wording, not an arbitrary text correction.
            || name == "Traveler's Amulet" && body == "Search your library for a basic land, reveal it, put it into your hand, then shuffle your library.";
    }
    private static bool MatchesText(string name, string text, Program program)
    {
        if (name == VibrantCityscape)
            return text == "{T}, Sacrifice this land: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.";
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0 || !MatchesBody(name, text[(colon + 2)..], program)) return false;
        var block = text[..colon];
        return block == CostBlock(name, program, false, false) || block == CostBlock(name, program, true, false)
            || block == CostBlock(name, program, false, true) || block == CostBlock(name, program, true, true);
    }
    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && definition.PrintedManaCost == program.Cost && MatchesTypes(definition.Types, program)
        && definition.Stats.Power == program.Power && definition.Stats.Toughness == program.Toughness
        && definition.Stats.Extra.Count == 0 && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText, program);
    private static ICost[] Costs(Program program)
    {
        var costs = new List<ICost>();
        if (program.Generic > 0) costs.Add(new ResourceCost("mana", program.Generic));
        if (program.Green) costs.Add(new MagicManaCost(new MagicMana.ManaCost(0, [MagicColors.Green])));
        if (program.Tap) costs.Add(new TapCost());
        if (program.Sacrifice) costs.Add(new SacrificeCost(1));
        return costs.ToArray();
    }
    private static bool MatchesCosts(IReadOnlyList<ICost> actual, Program program)
    {
        var expected = Costs(program);
        return actual.Count == expected.Length && actual.Zip(expected).All(pair => pair.First switch
        {
            ResourceCost resource => pair.Second is ResourceCost wanted && resource == wanted,
            MagicManaCost mana => pair.Second is MagicManaCost wanted && mana.Cost.Value == wanted.Cost.Value && mana.Cost.Colors.SequenceEqual(wanted.Cost.Colors),
            TapCost => pair.Second is TapCost,
            SacrificeCost { Count: 1 } => pair.Second is SacrificeCost { Count: 1 },
            _ => false,
        });
    }
    internal static MagicMana.ManaCost PriceOf(string name) => Programs[name].Cost switch
    {
        "" => new(0, []), "{1}" => new(1, []), "{2}" => new(2, []), "{3}" => new(3, []), "{1}{G}" => new(1, [MagicColors.Green]),
        _ => throw new InvalidOperationException("Invalid fixed activated-search source price."),
    };
    internal static OracleInterpreter.Result ReadOracle(XmageCard card, string text)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || !MatchesTypes(card.Types, program)
            || card.Power != (program.Power == 0 ? "" : program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture))
            || card.Toughness != (program.Toughness == 0 ? "" : program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture))
            || !MatchesText(card.Name, text, program))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([new ActivatedAbility(card.Id + program.Suffix, "Search your library", Costs(program), [],
            [new EntryLibrarySearchEffect(program.Subject, optionalSearch: false, toBattlefield: program.Battlefield,
                tapOnArrival: program.Battlefield, maximumCards: program.Maximum, forActivation: true)], text)], [], []);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out var program)
        && !program.Types.Contains(MagicCardTypes.Land)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? PriceOf(definition.Name))], [], [], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Matches(definition, out var program)
        && ability is ActivatedAbility activation && activation.Id == definition.Id + program.Suffix && activation.Text == definition.OracleText
        && !activation.IsManaAbility && activation.CanActivateOnSelf && activation.Activation.Count == 0 && activation.Targets.Count == 0 && MatchesCosts(activation.Costs, program)
        && activation.Effects is [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: false, ForSpell: false, ForActivation: true,
            SplitToHand: false, RevealSelected: true, RequiresFind: false, ToLibraryTop: false, ExileTargetController: false,
            MaximumCards: var maximum, ToBattlefield: var battlefield, TapOnArrival: var tapped }]
        && subject == program.Subject && maximum == program.Maximum && battlefield == program.Battlefield && tapped == program.Battlefield;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptLandSearchActivation(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [ActivatedAbility activation] && LandSearchActivationRecipe.Supports(definition, activation)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && (definition.HasType(MagicCardTypes.Land) ? !pool.HasSpell(definition.Id)
            : pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
                && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0
                && PriceMatches(pool, definition, spell, LandSearchActivationRecipe.PriceOf(definition.Name).Value, LandSearchActivationRecipe.PriceOf(definition.Name).Colors));
}
