// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole independently matched normal-layout mandatory self-entry scry programs.</summary>
internal static class EntryScryRecipe
{
    private sealed record Program(string Cost, string TypeLine, int Power, int Toughness, int Count, string KeywordField);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Augury Owl"] = new("{1}{U}", "Creature - Bird", 1, 1, 3, "Flying"),
        ["Automatic Librarian"] = new("{3}", "Artifact Creature - Construct", 3, 2, 2, ""),
        ["Chrome Cat"] = new("{3}", "Artifact Creature - Cat", 3, 2, 1, ""),
        ["Cloudreader Sphinx"] = new("{4}{U}", "Creature - Sphinx", 3, 4, 2, "Flying"),
        ["Faerie Seer"] = new("{U}", "Creature - Faerie Wizard", 1, 1, 2, "Flying"),
        ["Galadhrim Guide"] = new("{3}{G}", "Creature - Elf Scout", 3, 4, 2, ""),
        ["Glider Kids"] = new("{2}{W}", "Creature - Human Pilot Ally", 2, 3, 1, "Flying"),
        ["Horizon Scholar"] = new("{5}{U}", "Creature - Sphinx", 4, 4, 2, "Flying"),
        ["Lost Legion"] = new("{1}{B}{B}", "Creature - Spirit Knight", 2, 3, 2, ""),
        ["Octoprophet"] = new("{3}{U}", "Creature - Octopus", 3, 3, 2, ""),
        ["Omenspeaker"] = new("{1}{U}", "Creature - Human Wizard", 1, 3, 2, ""),
        ["Prophet of the Peak"] = new("{6}", "Artifact Creature - Cat", 5, 5, 2, ""),
        ["Rumbling Sentry"] = new("{3}{W}{W}", "Creature - Giant", 3, 6, 1, ""),
        ["Sage's Row Savant"] = new("{1}{U}", "Creature - Vedalken Wizard", 2, 1, 2, ""),
        ["Silver Raven"] = new("{U}", "Artifact Creature - Bird", 1, 1, 1, "Flying"),
        ["Thaumaturge's Familiar"] = new("{3}", "Artifact Creature - Bird", 1, 3, 1, "Flying"),
        ["Wakandan Drone Flock"] = new("{3}{W}", "Artifact Creature - Robot", 3, 3, 2, "Flying"),
        ["Wall of Runes"] = new("{U}", "Creature - Wall", 0, 4, 1, "Defender"),
        ["Willow-Wind"] = new("{4}{U}", "Creature - Elemental", 3, 4, 2, "Flying"),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsCandidate(string name, string text) => new[] {
        $"When {name} enters the battlefield, scry ", $"When {name} enters, scry ", "When this creature enters, scry " }
        .Any(header => text.StartsWith(header, StringComparison.Ordinal));
    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }
    private static string[] Keywords(Program program) => program.KeywordField switch
    {
        "Flying" => [MagicKeywords.Flying], "Defender" => [MagicKeywords.Defender], _ => [],
    };
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid entry-scry price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries); entry = string.Empty;
        if (fields.Length != (program.KeywordField.Length == 0 ? 1 : 2)
            || program.KeywordField.Length != 0 && fields[0] != program.KeywordField) return false;
        entry = fields[^1];
        var body = entry;
        var reminder = program.Count switch
        {
            2 => " (Look at the top two cards of your library, then put any number of them on the bottom of your library and the rest on top in any order.)",
            3 => " (To scry 3, look at the top three cards of your library, then put any number of them on the bottom of your library and the rest on top in any order.)",
            _ => string.Empty,
        };
        if (reminder.Length != 0 && body.EndsWith(reminder, StringComparison.Ordinal)) body = body[..^reminder.Length];
        var instruction = $", scry {program.Count}.";
        return body == $"When {name} enters the battlefield{instruction}" || body == $"When {name} enters{instruction}"
            || body == $"When this creature enters{instruction}";
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.Cost
            && definition.Types.SequenceEqual(Types(program)) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(Keywords(program)) && definition.RulesText == definition.OracleText
            && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || !card.Types.SequenceEqual(Types(program))
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture) || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, card.OracleText, program, out var entry)) return null;
        var ability = new TriggeredAbility(card.Id + ":event0", entry[..entry.IndexOf(',')], TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), Array.Empty<ITargetSpec>(), [new EntryScryEffect(program.Count)], entry);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), Keywords(program));
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? PriceOf(definition.Name))],
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => EntryScryManaLandRecipe.Supports(definition, ability)
        || SentinelTotemRecipe.SupportsScry(definition, ability)
        || ScrySacrificeArtifactRecipe.SupportsEntry(definition, ability)
        || Matches(definition, out var program, out var entry)
        && ability.Id == definition.Id + ":event0" && ability.Name == entry[..entry.IndexOf(',')] && ability.Text == entry
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [EntryScryEffect { Count: var count }] && count == program.Count;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptEntryScry(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EntryScryRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.CanActivateOnSelf
        && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, EntryScryRecipe.PriceOf(definition.Name).Value, EntryScryRecipe.PriceOf(definition.Name).Colors);
}
