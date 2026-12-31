// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole creatures whose only printed ability pumps themselves whenever they attack.</summary>
/// <remarks>
/// <para>
/// The family is one sentence and nothing else: "Whenever &lt;this&gt; attacks, it gets +X/+Y until end
/// of turn." Sharing the recipe keeps the printed body, the cost, the type line and every credited
/// printing in one table, so a card with an extra clause can never be read as this one.
/// </para>
/// <para>
/// The trigger is a real <see cref="TriggerType.OnAttacks"/> ability rather than a combat shortcut:
/// it uses the ordinary attack-event collection, the ordinary waiting queue and the ordinary stack,
/// so a response, a counter or a departed attacker behave as they do for every other trigger.
/// </para>
/// </remarks>
internal static class AttackSelfPumpRecipe
{
    private const string Suffix = ":attack-pump";
    private const string AttackLabel = " — attacks";

    private sealed record Printing(string Set, string Number);

    private sealed record Program(string TypeLine, string Cost, int Power, int Toughness, int BonusPower, int BonusToughness,
        Printing[] Printings)
    {
        internal string Text(string name) =>
            $"Whenever {name} attacks, it gets +{BonusPower.ToString(CultureInfo.InvariantCulture)}/+{BonusToughness.ToString(CultureInfo.InvariantCulture)} until end of turn.";
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        // White.
        ["Benalish Veteran"] = new("Creature - Human Soldier", "{2}{W}", 2, 2, 1, 1, [new("Magic 2012", "10")]),
        ["Charging Paladin"] = new("Creature - Human Knight", "{2}{W}", 2, 2, 0, 3,
        [
            new("Duel Decks Anthology: Divine vs. Demonic", "4"), new("Duel Decks: Divine vs. Demonic", "4"),
            new("Exodus", "4"), new("Portal", "173"), new("Starter 1999", "12"), new("Tempest Remastered", "9"),
        ]),
        ["Graceful Cat"] = new("Creature - Cat", "{2}{W}", 2, 2, 1, 1, [new("Amonkhet", "273")]),
        ["Steadfast Cathar"] = new("Creature - Human Soldier", "{1}{W}", 2, 1, 0, 2, [new("Eldritch Moon", "44")]),
        // Blue has no member of this family in the pinned catalogue.
        // Black.
        ["Charging Bandits"] = new("Creature - Human Rogue", "{4}{B}", 3, 3, 2, 0, [new("Portal", "6")]),
        ["Hollow Dogs"] = new("Creature - Zombie Hound", "{4}{B}", 3, 3, 2, 0,
        [
            new("Beatdown Box Set", "28"), new("Ninth Edition", "139"), new("Seventh Edition", "141"),
            new("Starter 1999", "81"), new("Urza's Saga", "137"),
        ]),
        ["Lurking Nightstalker"] = new("Creature - Nightstalker", "{B}{B}", 1, 1, 2, 0, [new("Portal Second Age", "17")]),
        ["Wei Ambush Force"] = new("Creature - Human Soldier", "{1}{B}", 1, 1, 2, 0, [new("Portal Three Kingdoms", "85")]),
        // Red.
        ["Borderland Marauder"] = new("Creature - Human Warrior", "{1}{R}", 1, 2, 2, 0,
        [
            new("Magic 2015", "131"), new("Eternal Masters", "120"), new("Welcome Deck 2016", "11"),
            new("Battlebond", "170"), new("Jumpstart", "300"), new("Jumpstart 2022", "505"),
        ]),
        ["Brazen Wolves"] = new("Creature - Wolf", "{2}{R}", 2, 3, 2, 0,
            [new("Eldritch Moon", "122"), new("Jumpstart 2022", "507")]),
        // Green.
        ["Bramble Creeper"] = new("Creature - Elemental", "{4}{G}", 0, 3, 5, 0, [new("Magic 2010", "171")]),
        ["Reckless Pangolin"] = new("Creature - Pangolin", "{2}{G}", 2, 2, 1, 1,
            [new("Global Series Jiang Yanggu & Mu Yanling", "26")]),
        // Multicolour.
        ["Vicious Kavu"] = new("Creature - Kavu", "{1}{B}{R}", 2, 2, 2, 0, [new("Invasion", "284")]),
        // Colourless.
        ["Kiln Walker"] = new("Artifact Creature - Construct", "{3}", 0, 3, 3, 0, [new("New Phyrexia", "142")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static bool IsCandidate(string name, string text) =>
        text.StartsWith($"Whenever {name} attacks, it gets ", StringComparison.Ordinal);

    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }

    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) generic += amount;
            else colors.Add(symbol switch
            {
                "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green,
                _ => throw new InvalidOperationException("Invalid attack-pump price."),
            });
        return new MagicMana.ManaCost(generic, colors);
    }

    private static bool MatchesText(string name, string text, Program program) => text == program.Text(name);

    private static bool Matches(CardDefinition definition, out Program program)
    {
        if (!Programs.TryGetValue(definition.Name, out program!)) return false;
        return definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(Types(program))
            && definition.Stats.Power == program.Power && definition.Stats.Toughness == program.Toughness
            && definition.Stats.Extra.Count == 0 && definition.Keywords.Count == 0
            && definition.RulesText == definition.OracleText
            && program.Printings.Any(printing => printing.Set == definition.SetCode && printing.Number == definition.CollectorNumber)
            && MatchesText(definition.Name, definition.OracleText, program);
    }

    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || card.Loyalty is not null
            || !card.Types.SequenceEqual(Types(program))
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Printings.Any(printing => printing.Set == card.SetName && printing.Number == card.CollectorNumber)
            || !MatchesText(card.Name, card.OracleText, program)) return null;
        var ability = new TriggeredAbility(card.Id + Suffix, card.Name + AttackLabel, TriggerType.OnAttacks,
            Array.Empty<ICost>(), Array.Empty<ITargetSpec>(),
            [new AttackSelfPumpEffect(program.BonusPower, program.BonusToughness)], program.Text(card.Name),
            [new BattleCryRecipe.SelfDeclaredAttackCondition()]);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), Array.Empty<string>());
    }

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? PriceOf(definition.Name))], Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(),
            definition.OracleText) : null;

    /// <summary>The whole printed program: one attack trigger that pumps its own source.</summary>
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (!Matches(definition, out var program)) return false;
        return ability.Id == definition.Id + Suffix && ability.Name == definition.Name + AttackLabel
            && ability.Text == program.Text(definition.Name)
            && ability.Trigger == TriggerType.OnAttacks && ability.NeedsOnBattlefield && ability.Step.Length == 0
            && ability.Costs.Count == 0 && ability.Targets.Count == 0
            // "Whenever <this> attacks" is the printed subject: without it the pump fired for every
            // creature in the game.
            && ability.Conditions is [BattleCryRecipe.SelfDeclaredAttackCondition]
            && ability.Effects is [AttackSelfPumpEffect effect]
            && effect.Power == program.BonusPower && effect.Toughness == program.BonusToughness;
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition, out _)
        && pool.GetManaCost(definition) is { } cost && cost.Value == PriceOf(definition.Name).Value
        && cost.Colors.SequenceEqual(PriceOf(definition.Name).Colors)
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.GetAbilities(definition) is [TriggeredAbility trigger] && Supports(definition, trigger)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.CanActivateOnSelf
        && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptAttackSelfPump(MagicCardPool pool, CardDefinition definition) =>
        definition.OracleText == definition.RulesText && AttackSelfPumpRecipe.Accept(pool, definition);
}
