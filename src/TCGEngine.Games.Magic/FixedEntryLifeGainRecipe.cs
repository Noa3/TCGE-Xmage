// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete independently checked normal-layout, fixed self-entry life-gain programs.</summary>
internal static class FixedEntryLifeGainRecipe
{
    private sealed record Program(string Cost, string TypeLine, int Power, int Toughness, int Gain, string KeywordField);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Amateur Hero"] = new("{2}{W}", "Creature - Human Hero", 3, 3, 2, ""),
        ["Angel of Mercy"] = new("{4}{W}", "Creature - Angel", 3, 3, 3, "Flying"),
        ["Aven of Enduring Hope"] = new("{4}{W}", "Creature - Bird Cleric", 3, 3, 3, "Flying"),
        ["Cathedral Sanctifier"] = new("{W}", "Creature - Human Cleric", 1, 1, 3, ""),
        ["Healer of the Glade"] = new("{G}", "Creature - Elemental", 1, 2, 3, ""),
        ["Hill Giant Herdgorger"] = new("{4}{G}{G}", "Creature - Giant", 7, 6, 3, ""),
        ["Koala-Sheep"] = new("{2}{W}", "Creature - Bear Sheep", 3, 2, 3, ""),
        ["Mandroid Squadron"] = new("{1}{W}", "Artifact Creature - Human Soldier", 0, 4, 2, ""),
        ["Primordial Pachyderm"] = new("{3}{G}", "Creature - Elephant Avatar", 4, 4, 2, "Reach, trample"),
        ["Shu Soldier-Farmers"] = new("{4}{W}", "Creature - Human Soldier", 2, 4, 4, ""),
        ["Sylvan Brushstrider"] = new("{2}{G}", "Creature - Beast", 3, 2, 2, ""),
        ["Tireless Missionaries"] = new("{4}{W}", "Creature - Human Cleric", 2, 3, 3, ""),
        ["Valkyrior Skyrider"] = new("{4}{W}", "Creature - God Warrior Hero", 3, 4, 4, "Flying"),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsCandidate(string name, string text) => new[] {
        $"When {name} enters the battlefield, ", $"When {name} enters, ", "When this creature enters, " }
        .Any(header => text.StartsWith(header + "you gain ", StringComparison.Ordinal)
            || text.StartsWith(header + "you may gain ", StringComparison.Ordinal));
    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }
    private static string[] Keywords(Program program) => program.KeywordField switch
    {
        "Flying" => [MagicKeywords.Flying],
        "Reach, trample" => [MagicKeywords.Reach, MagicKeywords.Trample],
        _ => [],
    };
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed entry-life price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var fields = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); entry = string.Empty;
        if (fields.Length != (program.KeywordField.Length == 0 ? 1 : 2)
            || program.KeywordField.Length != 0 && fields[0] != program.KeywordField) return false;
        entry = fields[^1]; var instruction = $", you gain {program.Gain} life.";
        return entry == $"When {name} enters the battlefield{instruction}" || entry == $"When {name} enters{instruction}"
            || entry == $"When this creature enters{instruction}";
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.Cost
            && definition.Types.SequenceEqual(Types(program)) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(Keywords(program))
            && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || !card.Types.SequenceEqual(Types(program))
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, card.OracleText, program, out var entry)) return null;
        // Preserve the existing registered ID/name/text for already-supported legacy Angel printings.
        var ability = new TriggeredAbility(card.Id + ":event0", entry[..entry.IndexOf(',')], TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), Array.Empty<ITargetSpec>(), [new ChangeLifeEffect(program.Gain)], entry);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), Keywords(program));
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? PriceOf(definition.Name))],
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var program, out var entry)
        && ability.Id == definition.Id + ":event0" && ability.Text == entry && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [ChangeLifeEffect { Value: StaticValue { Value: var gain }, Who: null }] && gain == program.Gain;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptFixedEntryLifeGain(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && FixedEntryLifeGainRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, FixedEntryLifeGainRecipe.PriceOf(definition.Name).Value, FixedEntryLifeGainRecipe.PriceOf(definition.Name).Colors);
}
