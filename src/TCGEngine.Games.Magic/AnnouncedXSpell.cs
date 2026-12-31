// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An instant or sorcery with one {X} in its mana cost whose text uses X only as the announced number (\"deals X damage to
/// any target\", \"draw X cards\", \"put X +1/+1 counters on target creature\"). X is announced while casting (CR 601.2b,
/// <see cref="XValue"/> in the cast's choices) and is fixed from then on (CR 107.3a), so the spell is the printed program
/// with that number in place of X: the text is read once per announced value by the ordinary spell reader. A card is read
/// only when the text reads for several values of X with the same targets and the same instructions, so the number is
/// the only thing X changes.
/// </summary>
internal static partial class AnnouncedXSpell
{
    private static readonly int[] Probes = [0, 1, 2, 3, 7];
    private static readonly ConcurrentDictionary<(string Id, string Text, int X), ActivatedAbility?> Programs = new();
    private static readonly ConcurrentDictionary<(string Id, string Text), bool> Readable = new();

    [GeneratedRegex(@"\{X\}", RegexOptions.CultureInvariant)]
    private static partial Regex XSymbol();

    [GeneratedRegex(@"(?<![{\w])X(?![}\w])", RegexOptions.CultureInvariant)]
    private static partial Regex XWord();

    // \"X +1/+1 counters\" / \"X cards\" / \"X 1/1 white Soldier creature tokens\" in the singular, for X = 1.
    [GeneratedRegex(@"(?<![{\w])X(?<mid> [^.,;]*?)\b(?<noun>card|token|counter|creature|permanent|land|Treasure|Clue|Food)s\b", RegexOptions.CultureInvariant)]
    private static partial Regex PluralX();

    [GeneratedRegex(@"\bX (?:is|was|can't|equal|be)\b|\bwhere X\b|\bX, where\b|\bhalf X\b|\btwice X\b|\bX times\b|\bX plus\b|\bX minus\b|\bX or more\b|\bX target\b|\bX other target\b|\bup to X\b|\bX costs?\b", RegexOptions.CultureInvariant)]
    private static partial Regex NotTheNumber();

    [GeneratedRegex(@",? where X is (?<clause>[^.$]+)", RegexOptions.CultureInvariant)]
    private static partial Regex WhereXIs();

    /// <summary>The text the programs are read from: without its "where X is ..." clause for a counted X, and with X for the
    /// amount of a one-sentence "... for each ..." spell (CountedAmount).</summary>
    private static string ProgramText(CardDefinition definition) =>
        ForEachOf(definition) is var (template, _, _) ? template : WithoutWhereX(definition.OracleText);

    internal static string WithoutWhereX(string text) => WhereXIs().Replace(text, string.Empty);

    private static (string Template, int Per, ForEachCount.Count Count)? ForEachOf(CardDefinition definition)
    {
        var text = (Flashback.HasOtherZoneFields(definition.OracleText, definition.Name)
            ? Flashback.SpellText(definition.OracleText, definition.Name) : definition.OracleText).Trim();
        if (text.Contains('$') || text.Contains("X", StringComparison.Ordinal) || text.TrimEnd('.').Contains(". ", StringComparison.Ordinal)
            || definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true
            || CountedAmount.Split(text) is not var (template, per, each)
            || ForEachCount.Read(each, definition.Name) is not { } count) return null;
        return (template, per, count);
    }


    private static bool IsAnnounced(CardDefinition definition) =>
        definition.PrintedManaCost is { } printed && XSymbol().Matches(printed).Count == 1;

    /// <summary>The value a "where X is ..." clause names, computed as the spell resolves (CR 107.3, 608.2h), or null.</summary>
    internal static Func<EffectContext, int>? CountedValue(CardDefinition definition)
    {
        if (definition.PrintedManaCost is { } printed && printed.Contains("{X}", StringComparison.Ordinal)) return null;
        if (ForEachOf(definition) is var (_, per, each))
            return context => context.State.Cards.TryGet(context.Resolution.Source) is { } spell ? per * each(context.State, spell) : 0;
        var matches = WhereXIs().Matches(definition.OracleText);
        if (matches.Count != 1) return null;
        var clause = matches[0].Groups["clause"].Value.Trim();
        var plus = 0;
        if (Regex.Match(clause, @"\A(?<n>\d+|one|two|three) plus (?<rest>.+)\z") is { Success: true } sum)
        {
            plus = SpellInterpreter.Number(sum.Groups["n"].Value);
            clause = sum.Groups["rest"].Value;
        }
        Func<EffectContext, int>? value = clause switch
        {
            "your life total" => context => context.State.Player(context.Resolution.Controller).Life is var life && life > 0 ? (int)life : 0,
            "the greatest power among creatures you control" => context => context.State.Battlefields
                .Where(permanent => permanent.Controller == context.Resolution.Controller
                    && MagicRules.HasCurrentType(context.State, permanent.Id, MagicCardTypes.Creature))
                .Select(permanent => Math.Max(0, MagicRules.PowerOf(context.State, permanent))).DefaultIfEmpty(0).Max(),
            _ when clause.StartsWith("the number of ", StringComparison.Ordinal)
                && ForEachCount.ReadNumberOf(clause["the number of ".Length..], definition.Name) is { } count =>
                context => context.State.Cards.TryGet(context.Resolution.Source) is { } source ? count(context.State, source) : 0,
            _ => null,
        };
        return value is null ? null : plus == 0 ? value : context => plus + value(context);
    }

    private static bool IsCandidate(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (IsAnnounced(definition) || CountedValue(definition) is not null)
        && ProgramText(definition) is { Length: > 0 } text && !text.Contains("{X}", StringComparison.Ordinal)
        && XWord().IsMatch(text) && !NotTheNumber().IsMatch(text)
        // A modal spell announces its modes beside X; the X announcement is the cast's only choice here.
        && !text.Contains("Choose one", StringComparison.OrdinalIgnoreCase) && !text.Contains("Choose two", StringComparison.OrdinalIgnoreCase)
        && !text.Contains('•')
        && !VariableDamageSpellRecipe.Matches(definition) && !VariableEntryCreatureRecipe.Matches(definition) && !CometStormRecipe.Matches(definition) && !DividedXRecipe.Matches(definition) && !GazeOfGraniteRecipe.Matches(definition) && !XManaValueSpells.Matches(definition) && !DetonateRecipe.Matches(definition) && !BlackSunsZenithRecipe.Matches(definition) && !ConflagrateRecipe.Matches(definition)
        && !BraingeyserRecipe.Matches(definition) && !StreamOfLifeRecipe.Matches(definition)
        && !HowlFromBeyondRecipe.Matches(definition) && !SpellBlastRecipe.Matches(definition);

    /// <summary>Whether the spell is read as an X program (announced or counted).</summary>
    internal static bool Reads(CardDefinition definition) =>
        IsCandidate(definition) && Readable.GetOrAdd((definition.Id, definition.OracleText), _ => Check(definition));

    /// <summary>Whether the spell is read as an announced-X program: X is chosen and paid while casting.</summary>
    internal static bool Matches(CardDefinition definition) => IsAnnounced(definition) && Reads(definition);

    private static bool Check(CardDefinition definition)
    {
        var programs = Probes.Where(x => x is 1 or 2 or 3).Select(x => ProgramFor(definition, x)).ToArray();
        if (programs.Any(program => program is null || program.Effects.Count == 0)) return false;
        var first = programs[0]!;
        bool Same(ActivatedAbility program) =>
            program.Targets.Count == first.Targets.Count
            && program.Targets.Select(target => target.Describe()).SequenceEqual(first.Targets.Select(target => target.Describe()))
            && program.Effects.Select(effect => effect.GetType()).SequenceEqual(first.Effects.Select(effect => effect.GetType()))
            && !program.Effects.Any(effect => ExactTriggerBody.IsQuestion(effect) || effect is ModalSpellAnnouncement);
        return programs.All(program => Same(program!))
            && (ProgramFor(definition, 0) is { } zero ? Same(zero) : ZeroDoesNothing(definition));
    }

    // X = 0 where the text does not read: a single instruction that X scales does nothing ("draw X cards", "deals X damage
    // to any target"; no damage is dealt, CR 120.8), so the spell resolves with no effect.
    private static bool ZeroDoesNothing(CardDefinition definition) =>
        ProgramFor(definition, 2) is { Effects.Count: 1 }
        // The spell's own fields only: a Shoal's pitch line is a cost sentence, not an instruction.
        && Flashback.SpellText(ProgramText(definition), definition.Name).Trim().TrimEnd('.') is var text
        && !text.Contains(". ", StringComparison.Ordinal) && !text.Contains('$') && !text.Contains(" and ", StringComparison.Ordinal)
        && !text.Contains(", ", StringComparison.Ordinal) && !text.Contains(" then ", StringComparison.Ordinal);

    /// <summary>Whether a cast may announce this X: its program reads, or X = 0 does nothing.</summary>
    internal static bool Supports(CardDefinition definition, int x) =>
        ProgramFor(definition, x) is not null || x == 0 && ZeroDoesNothing(definition);

    private static readonly string[] Words =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
         "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty"];

    // Oracle text prints damage, life and power/toughness as numerals and other counts as words ("draw three cards"); the
    // readers differ in which they take, so both spellings are tried.
    internal static IEnumerable<string> TextsFor(string text, int x) => WithX(text, x);

    private static IEnumerable<string> WithX(string text, int x)
    {
        var singular = x == 1 ? PluralX().Replace(text, match => "a" + match.Groups["mid"].Value + match.Groups["noun"].Value) : text;
        var digits = x.ToString(CultureInfo.InvariantCulture);
        yield return XWord().Replace(singular, match =>
        {
            var after = singular[(match.Index + 1)..];
            var before = match.Index > 0 ? singular[match.Index - 1] : ' ';
            var numeral = before is '+' or '-' or '/' || after.StartsWith('/') || after.StartsWith(" damage", StringComparison.Ordinal)
                || after.StartsWith(" life", StringComparison.Ordinal) || x >= Words.Length;
            return numeral ? digits : Words[x];
        });
        yield return XWord().Replace(singular, digits);
        if (x == 1) yield return XWord().Replace(text, digits);
    }


    /// <summary>The spell's program for one announced X.</summary>
    internal static ActivatedAbility? ProgramFor(CardDefinition definition, int x) =>
        Programs.GetOrAdd((definition.Id, definition.OracleText, x), _ =>
            WithX(ProgramText(definition), x).Distinct().Select(text => ReadText(definition, text))
                .FirstOrDefault(program => program is { Effects.Count: > 0 }));

    private static ActivatedAbility? ReadText(CardDefinition definition, string text)
    {
            var numbered = new CardDefinition
            {
                Id = definition.Id, Name = definition.Name, OracleText = text, RulesText = text, Types = definition.Types,
                Keywords = definition.Keywords, Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
                Abilities = definition.Abilities, ManaValue = definition.ManaValue, ManaColors = definition.ManaColors,
                PrintedManaCost = definition.PrintedManaCost, SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
                Rarity = definition.Rarity, RulesVersion = definition.RulesVersion, LocalizedNames = definition.LocalizedNames,
                Extra = definition.Extra,
            };
            // A reader that rejects a value outright (an amount of zero) leaves this X unread.
            try { return SpellInterpreter.Read(numbered, new MagicMana.ManaCost(0, Array.Empty<MagicColors>())) as ActivatedAbility; }
            catch (ArgumentException) { return null; }
    }

    /// <summary>
    /// The spell program in reader order: an announced X first (the plain readers do not know the X in its cost), the plain
    /// spell readers next, a counted X ("where X is", "for each") as the fallback.
    /// </summary>
    internal static ICardAbility? ReadInOrder(CardDefinition definition, MagicMana.ManaCost cost) =>
        IsAnnounced(definition)
            ? Read(definition, cost) ?? SpellInterpreter.Read(definition, cost)
            : SpellInterpreter.Read(definition, cost) ?? Read(definition, cost);

    /// <summary>The registered spell: the targets every X shares, and one instruction that runs the announced X's program.</summary>
    internal static ActivatedAbility? Read(CardDefinition definition, MagicMana.ManaCost cost)
    {
        // Like the other whole-program fallbacks, only a printed row (its number, cost, rarity and timing) is read.
        if (!Reads(definition) || !SpellInterpreter.IsPrintedRowOrMode(definition)
            || definition.Types.Any(type => type.Contains("Adventure", StringComparison.Ordinal) || type.Contains("Omen", StringComparison.Ordinal))
            || ProgramFor(definition, 2) is not { } sample) return null;
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}", [new MagicManaCost(cost)], sample.Targets,
            [new AnnouncedXProgramEffect(definition)], definition.OracleText);
    }
}

/// <summary>Runs the spell's program for the X its cast announced.</summary>
internal sealed class AnnouncedXProgramEffect(CardDefinition definition) : EffectComponent
{
    public override string Id => "announced-x:" + definition.Id;

    internal CardDefinition Definition => definition;

    /// <summary>The program for one X: every X runs the same instructions (AnnouncedXSpell.Check).</summary>
    internal IReadOnlyList<IEffect> Sample => AnnouncedXSpell.ProgramFor(definition, 2)?.Effects ?? [];

    public override string Describe() => AnnouncedXSpell.ProgramFor(definition, 2) is { } sample
        ? string.Join(", ", sample.Effects.Select(effect => effect.Describe())).Replace("2", "X", StringComparison.Ordinal)
        : definition.OracleText;

    public override void Resolve(EffectContext context)
    {
        var x = 0;
        if (AnnouncedXSpell.CountedValue(definition) is { } counted) x = Math.Max(0, counted(context));
        // A Shoal pitch cast announces X beside the pitch mode; the strict single-choice read misses it.
        else if (!XValue.TryRead(context.Resolution.ChosenModes, out x) && !XCostActivation.TryRead(context.Resolution.ChosenModes, out x)) x = -1;
        if (x < 0 || AnnouncedXSpell.ProgramFor(definition, x) is not { } program)
        {
            context.Runtime.Log(x == 0 ? $"{definition.Name} does nothing for X = 0." : $"{definition.Name} has no announced X.");
            return;
        }
        foreach (var effect in program.Effects) EffectExecutor.Execute(effect, context);
    }
}
