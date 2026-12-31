// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EntryDestructionRecipe
{
    private sealed record Program(string Cost, string TypeLine, int Power, int Toughness, string Subject, bool Optional,
        bool Flying = false, bool Deathtouch = false, bool FirstStrike = false, bool NoRegeneration = false);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [AcidicSlimePrintings.Name] = new("{3}{G}{G}", "Creature - Ooze", 2, 2, AcidicSlimePrintings.Subject, false, Deathtouch: true),
        ["Angel of Despair"] = new("{3}{W}{W}{B}{B}", "Creature - Angel", 5, 5, "permanent", false, true),
        ["Aven Cloudchaser"] = new("{3}{W}", "Creature - Bird Soldier", 2, 2, "enchantment", false, true),
        ["Batterhorn"] = new("{4}{R}", "Creature - Beast", 4, 3, "artifact", true),
        ["Cloudchaser Eagle"] = new("{3}{W}", "Creature - Bird", 2, 2, "enchantment", false, true),
        ["Conclave Naturalists"] = new("{4}{G}", "Creature - Dryad", 4, 4, "artifact or enchantment", true),
        ["Enlightened Ascetic"] = new("{1}{W}", "Creature - Cat Monk", 1, 1, "enchantment", true),
        ["Goblin Settler"] = new("{3}{R}", "Creature - Goblin", 1, 1, "land", false),
        ["Indrik Stomphowler"] = new("{4}{G}", "Creature - Beast", 4, 4, "artifact or enchantment", false),
        ["Manic Vandal"] = new("{2}{R}", "Creature - Human Warrior", 2, 2, "artifact", false),
        ["Meteor Golem"] = new("{7}", "Artifact Creature - Golem", 3, 3, "nonland permanent an opponent controls", false),
        ["Monk Realist"] = new("{1}{W}", "Creature - Human Monk Cleric", 1, 1, "enchantment", false),
        [NekrataalPrintings.Name] = new("{2}{B}{B}", "Creature - Human Assassin", 2, 1, NekrataalPrintings.Subject, false,
            FirstStrike: true, NoRegeneration: true),
        ["Ogre Arsonist"] = new("{4}{R}", "Creature - Ogre", 3, 3, "land", false),
        ["Oxidda Scrapmelter"] = new("{3}{R}", "Creature - Beast", 3, 3, "artifact", false),
        ["Rambunctious Mutt"] = new("{3}{W}{W}", "Creature - Dog", 3, 4, "artifact or enchantment an opponent controls", false),
        ["Ravaging Horde"] = new("{3}{R}{R}", "Creature - Human Soldier", 3, 3, "land", false),
        ["Ravenous Chupacabra"] = new("{2}{B}{B}", "Creature - Beast Horror", 2, 2, "creature an opponent controls", false),
        ["Reclamation Sage"] = new("{2}{G}", "Creature - Elf Shaman", 2, 1, "artifact or enchantment", true),
        ["Uktabi Orangutan"] = new("{2}{G}", "Creature - Ape", 2, 2, "artifact", false),
        ["Viridian Shaman"] = new("{2}{G}", "Creature - Elf Shaman", 2, 2, "artifact", false),
        ["Vithian Renegades"] = new("{1}{R}{G}", "Creature - Human Shaman", 3, 2, "artifact", false),
        ["War Priest of Thune"] = new("{1}{W}", "Creature - Human Cleric", 2, 2, "enchantment", true),
        ["Wild Celebrants"] = new("{3}{R}{R}", "Creature - Satyr", 5, 3, "artifact", true),
    };
    private static readonly IReadOnlyDictionary<string, EntryPermanentTargetSpec> Targets = Programs.Values.Select(program => program.Subject)
        .Distinct(StringComparer.Ordinal).ToDictionary(subject => subject, subject => new EntryPermanentTargetSpec(subject), StringComparer.Ordinal);
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsCandidate(CardDefinition definition) => definition.OracleText
        .Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(field => new[] { $"When {definition.Name} enters the battlefield, ", $"When {definition.Name} enters, ", "When this creature enters, " }
            .Any(header => field.StartsWith(header + "destroy target ", StringComparison.Ordinal)
                || field.StartsWith(header + "you may destroy target ", StringComparison.Ordinal)));
    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed entry-destruction price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var parts = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); entry = string.Empty;
        if (parts.Length != (program.Flying || program.Deathtouch || program.FirstStrike ? 2 : 1)) return false;
        if (program.Flying && parts[0] != (name == "Aven Cloudchaser"
            ? "Flying (This creature can't be blocked except by creatures with flying or reach.)" : "Flying")) return false;
        if (program.Deathtouch && parts[0] is not ("Deathtouch" or AcidicSlimePrintings.Reminder)) return false;
        if (program.FirstStrike && parts[0] is not ("First strike" or NekrataalPrintings.FirstStrikeReminder)) return false;
        entry = parts[^1]; var instruction = $", {(program.Optional ? "you may " : "")}destroy target {program.Subject}.";
        if (program.NoRegeneration) instruction += NekrataalPrintings.NoRegeneration;
        return entry == $"When {name} enters the battlefield{instruction}" || entry == $"When {name} enters{instruction}"
            || entry == $"When this creature enters{instruction}";
    }
    private static string[] KeywordsOf(Program program) => program.Flying ? [MagicKeywords.Flying]
        : program.Deathtouch ? [MagicKeywords.Deathtouch] : program.FirstStrike ? [MagicKeywords.FirstStrike] : [];

    private static bool RequiresExactPrinting(string name) => name is AcidicSlimePrintings.Name or NekrataalPrintings.Name;

    private static bool MatchesPrinting(string name, string id, string? edition, string? collector, string? rarity, string text) => name switch
    {
        AcidicSlimePrintings.Name => AcidicSlimePrintings.Matches(id, edition, collector, rarity, text),
        NekrataalPrintings.Name => NekrataalPrintings.Matches(id, edition, collector, rarity, text),
        _ => false,
    };

    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.Cost
            && definition.Types.SequenceEqual(Types(program)) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(KeywordsOf(program))
            && (!RequiresExactPrinting(definition.Name) || definition.RulesText == definition.OracleText
                && MatchesPrinting(definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber, definition.Rarity, definition.OracleText))
            && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || !card.Types.SequenceEqual(Types(program))
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || RequiresExactPrinting(card.Name) && (card.Loyalty is not null
                || !MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.OracleText))
            || !MatchesText(card.Name, card.OracleText, program, out var text)) return null;
        IEffect effect = program.Optional ? new OptionalEntryDestructionEffect() : new DestroyEffect(program.NoRegeneration);
        var ability = new TriggeredAbility(card.Id + ":entry_destruction", "Destroy a permanent", TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), new ITargetSpec[] { Targets[program.Subject] }, [effect], text);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), KeywordsOf(program));
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? PriceOf(definition.Name))],
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var program, out var text)
        && ability.Id == definition.Id + ":entry_destruction" && ability.Text == text && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets.Count == 1 && ReferenceEquals(ability.Targets[0], Targets[program.Subject])
        && (program.Optional ? ability.Effects is [OptionalEntryDestructionEffect]
            : ability.Effects is [DestroyEffect destroy] && destroy.NoRegeneration == program.NoRegeneration);
    internal static bool IsTargetedDestruction(TriggeredAbility ability) => ability.Targets is [EntryPermanentTargetSpec target]
        && Targets.Values.Any(spec => ReferenceEquals(spec, target))
        && (target.Subject == NekrataalPrintings.Subject
            ? ability.Effects is [DestroyEffect { NoRegeneration: true }]
            : ability.Effects is [OptionalEntryDestructionEffect] or [DestroyEffect { NoRegeneration: false }]);
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptEntryDestruction(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EntryDestructionRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, EntryDestructionRecipe.PriceOf(definition.Name).Value, EntryDestructionRecipe.PriceOf(definition.Name).Colors);
}
