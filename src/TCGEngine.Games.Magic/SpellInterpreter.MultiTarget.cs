// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy two target nonblack creatures.", "Exile two target artifacts.", "Return three target creatures to their owners'
/// hands.": one instance of the word "target" with a fixed number of targets (CR 115.1d, 601.2c). The sentence is read as its
/// single-target form; the spell gets that many slots of one target spec (each object at most once, CR 115.3) and the
/// instructions run once per target (EachTargetEffect).
/// </summary>
internal static partial class MultiTargetGroup
{
    private static readonly ConditionalWeakTable<ITargetSpec, object> Groups = new();

    /// <summary>Whether two slots of this spec belong to one "N target" word and so must name different objects.</summary>
    internal static bool IsGroup(ITargetSpec spec) => Groups.TryGetValue(spec, out _);

    internal static TargetSpec Group(TargetSpec single)
    {
        var group = new TargetSpec(single.Describe(), (state, chooser, id) => single.IsLegalTarget(state, id, chooser));
        Groups.AddOrUpdate(group, new object());
        return group;
    }

    [GeneratedRegex(@"\A(?<verb>Destroy|Exile|Tap|Untap|Return|Detain) (?<up>up to )?(?<n>two|three|four|five|six) target (?<subject>[^.]+?)(?<hands> to their owners' hands)?\.(?<rest>(?: [^.]+\.){0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    // "Up to two target creatures each get +2/+0 until end of turn." / "... can't block this turn." / "... each gain flying until
    // end of turn." / "One or two target creatures can't block this turn.": the subject comes first and the predicate is plural.
    [GeneratedRegex(@"\A(?<upto>Up to|One or) (?<n>two|three|four|five) target (?<subject>creatures(?: you control| your opponents control| you don't control)?) (?<pred>each get [+-]\d+/[+-]\d+(?: and gain [a-z ]+)? until end of turn|each gain [a-z ]+ until end of turn|can't block this turn|can't block this turn and can't be regenerated this turn|gain [a-z ]+ until end of turn)\.(?<rest>(?: [^.]+\.){0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex SubjectFirst();

    // "Put a +1/+1 counter on each of up to two target creatures." / "~ deals 2 damage to each of up to two target creatures."
    [GeneratedRegex(@"\A(?<verb>Put (?:a|two|three) [+-]\d+/[+-]\d+ counters? on|[^.]+? deals \d+ damage to) each of (?<up>up to )?(?<n>two|three|four|five) (?<other>other )?target (?<noun>[A-Za-z]+?)(?<qual> you control| your opponents control| you don't control| without flying| with flying)?\.(?<rest>(?: [^.]+\.){0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachOf();

    // "Put a +1/+1 counter on each of up to two target Mounts and/or Vehicles." (Lagorin): a union subject.
    [GeneratedRegex(@"\A(?<verb>Put (?:a|two|three) [+-]\d+/[+-]\d+ counters? on) each of (?<up>up to )?(?<n>two|three|four|five) (?<other>other )?target (?<noun1>[A-Za-z]+) and/or (?<noun2>[A-Za-z]+)(?<qual> you control| your opponents control| you don't control)?\.(?<rest>(?: [^.]+\.){0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachOfUnion();

    // "creatures" -> "creature", "Elves" -> "Elf", "Merfolk" -> "Merfolk".
    private static string? SingularNoun(string noun) =>
        noun.EndsWith("ves", StringComparison.Ordinal) ? noun[..^3] + "f"
        : noun.EndsWith("ss", StringComparison.Ordinal) ? null
        : noun.EndsWith('s') ? noun[..^1]
        : noun is "Merfolk" or "Sheep" or "Fish" or "Kithkin" ? noun : null;

    /// <summary>
    /// A closing sentence about the group ("Those creatures can't block this turn.", "Untap those creatures.", "They each get +1/+1
    /// until end of turn.") as the same instruction about one of them, or null.
    /// </summary>
    internal static string? Singular(string sentence) => sentence switch
    {
        "Those creatures can't block this turn." => "That creature can't block this turn.",
        "Those creatures don't untap during their controller's next untap step."
            or "Those creatures don't untap during their controllers' next untap steps."
            or "Those creatures don't untap during their controllers' next untap step." => "That creature doesn't untap during its controller's next untap step.",
        "Untap those creatures." => "Untap that creature.",
        "Those creatures gain haste until end of turn." or "They gain haste until end of turn." => "It gains haste until end of turn.",
        _ when sentence.StartsWith("They each get ", StringComparison.Ordinal) && sentence.EndsWith(" until end of turn.", StringComparison.Ordinal)
            => "It gets " + sentence["They each get ".Length..],
        _ when sentence.StartsWith("Those creatures get ", StringComparison.Ordinal) && sentence.EndsWith(" until end of turn.", StringComparison.Ordinal)
            => "That creature gets " + sentence["Those creatures get ".Length..],
        _ => null,
    };

    [GeneratedRegex(@"\ASupport (?<n>two|three|four|five|[2-5])\.(?: \(Put a \+1/\+1 counter on each of up to \w+ target creatures\.\))?(?<rest>(?: [^.]+\.){0,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex SupportWord();

    private static int CountOf(string word) => word switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, _ => 6 };

    /// <summary>The single-target sentence, the target count, the closing sentences and the fewest targets that may be chosen, or null.</summary>
    internal static (string Single, int Count, string Closing, int Min)? ReadAny(string text)
    {
        // Support N (CR 701.41a): "Put a +1/+1 counter on each of up to N [other] target creatures." ("other" on a permanent).
        if (SupportWord().Match(text.Trim()) is { Success: true } support)
            text = $"Put a +1/+1 counter on each of up to {(support.Groups["n"].Value switch { "2" => "two", "3" => "three", "4" => "four", "5" => "five", var word => word })} target creatures."
                + support.Groups["rest"].Value;
        if (SubjectFirst().Match(text.Trim()) is { Success: true } first)
        {
            var pred = first.Groups["pred"].Value;
            pred = pred.StartsWith("each get ", StringComparison.Ordinal) ? "gets " + pred["each get ".Length..].Replace(" and gain ", " and gains ", StringComparison.Ordinal)
                : pred.StartsWith("each gain ", StringComparison.Ordinal) ? "gains " + pred["each gain ".Length..]
                : pred.StartsWith("gain ", StringComparison.Ordinal) ? "gains " + pred["gain ".Length..]
                : pred;
            var subject = "creature" + first.Groups["subject"].Value["creatures".Length..];
            return ($"Target {subject} {pred}.", CountOf(first.Groups["n"].Value), first.Groups["rest"].Value.Trim(),
                first.Groups["upto"].Value == "Up to" ? 0 : 1);
        }
        if (EachOfUnion().Match(text.Trim()) is { Success: true } union)
        {
            static string StripS(string noun) => noun.EndsWith('s') ? noun[..^1] : noun;
            var subject = $"{StripS(union.Groups["noun1"].Value)} or {StripS(union.Groups["noun2"].Value)}{union.Groups["qual"].Value}";
            return ($"{union.Groups["verb"].Value} {(union.Groups["other"].Success ? "another target" : "target")} {subject}.", CountOf(union.Groups["n"].Value),
                union.Groups["rest"].Value.Trim(), union.Groups["up"].Success ? 0 : CountOf(union.Groups["n"].Value));
        }
        if (EachOf().Match(text.Trim()) is { Success: true } each && SingularNoun(each.Groups["noun"].Value) is { } noun)
        {
            var subject = noun + each.Groups["qual"].Value;
            return ($"{each.Groups["verb"].Value} {(each.Groups["other"].Success ? "another target" : "target")} {subject}.", CountOf(each.Groups["n"].Value),
                each.Groups["rest"].Value.Trim(), each.Groups["up"].Success ? 0 : CountOf(each.Groups["n"].Value));
        }
        return Read(text) is { } fixedCount ? (fixedCount.Single, fixedCount.Count, fixedCount.Closing,
            Sentence().Match(text.Trim()).Groups["up"].Success ? 0 : fixedCount.Count) : null;
    }

    private static readonly HashSet<string> UnionNouns = new(StringComparer.Ordinal)
        { "artifacts", "creatures", "enchantments", "lands", "planeswalkers", "battles" };

    private static readonly string[] Qualifiers = [" you control", " you don't control", " your opponents control", " an opponent controls",
        " with ", " without ", " from ", " in ", " that "];

    /// <summary>The single-target sentence and the count, or null.</summary>
    internal static (string Single, int Count, string Closing)? Read(string text)
    {
        if (Sentence().Match(text.Trim()) is not { Success: true } match) return null;
        var subject = match.Groups["subject"].Value;
        var end = Qualifiers.Select(qualifier => subject.IndexOf(qualifier, StringComparison.Ordinal)).Where(at => at > 0).DefaultIfEmpty(subject.Length).Min();
        var head = subject[..end];
        var space = head.LastIndexOf(' ');
        var noun = head[(space + 1)..];
        string? singular = noun.EndsWith("ies", StringComparison.Ordinal) ? noun[..^3] + "y"
            : noun.EndsWith("ves", StringComparison.Ordinal) ? noun[..^3] + "f"
            : noun.EndsWith("ss", StringComparison.Ordinal) ? null
            : noun.EndsWith('s') ? noun[..^1] : null;
        // "artifacts and/or enchantments", "artifacts, creatures, and/or lands": a union of plural card types, each singular.
        if (head.Contains(',') || head.Contains(" and/or ", StringComparison.Ordinal) || head.Contains(" or ", StringComparison.Ordinal))
        {
            var parts = System.Text.RegularExpressions.Regex.Split(head, @",? and/or |,? or |, ");
            // One printing spells the union with a singular middle noun ("artifacts, creature, and/or lands").
            if (parts.Length < 2 || parts.Any(part => !UnionNouns.Contains(part) && !UnionNouns.Contains(part + 's'))) return null;
            var nouns = parts.Select(part => part.EndsWith('s') ? part[..^1] : part).ToArray();
            var union = nouns.Length == 2 ? $"{nouns[0]} or {nouns[1]}" : string.Join(", ", nouns[..^1]) + ", or " + nouns[^1];
            return ($"{match.Groups["verb"].Value} target {union}{subject[end..]}" + (match.Groups["hands"].Success ? " to its owner's hand" : "") + ".",
                CountOf(match.Groups["n"].Value), match.Groups["rest"].Value.Trim());
        }
        if (singular is null) return null;
        var single = $"{match.Groups["verb"].Value} target {head[..(space + 1)]}{singular}{subject[end..]}"
            + (match.Groups["hands"].Success ? " to its owner's hand" : "") + ".";
        return (single, CountOf(match.Groups["n"].Value), match.Groups["rest"].Value.Trim());
    }
}

/// <summary>
/// "up to N target ..." (CR 601.2c, 115.3): zero to <see cref="Max"/> different objects, each legal for the single-target spec.
/// </summary>
public sealed class UpToTargetsSpec(TargetSpec single, int max, int min = 0) : ITargetSpec
{
    internal TargetSpec Single { get; } = single;
    internal int Max { get; } = max;
    /// <summary>The fewest objects: zero for "up to N", N for a trigger's fixed "N target" word.</summary>
    internal int Min { get; } = min;
    /// <summary>"another target ...": the trigger's source is not offered.</summary>
    internal bool ExcludesSource { get; init; }
    /// <summary>Gate on choosing more than <see cref="Min"/> targets (Return to Dust's main-phase second exile).</summary>
    internal Func<MatchState, PlayerId, bool>? AdditionalChoicesAllowed { get; init; }
    /// <summary>Gift instead-counts (Wear Down, Dewdrop Cure, Peerless Recycling): the promised cast
    /// chooses this many targets (exactly, or up to it); the plain cast fewer than this.</summary>
    internal int? GiftPromisedCount { get; init; }
    /// <summary>Whether the promised count is exact ("instead destroy two") rather than a ceiling
    /// ("instead return up to three").</summary>
    internal bool GiftPromisedExact { get; init; }
    public string Describe() => Min == Max ? $"{Max} different: {Single.Describe()}" : $"up to {Max} of: {Single.Describe()}";
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => Single.GetLegalTargets(state, chooser);
}

/// <summary>The instructions of one "N target" sentence, once for each of its targets in slot order.</summary>
internal sealed class EachTargetEffect(int count, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal int Count { get; } = count;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => FormattableString.Invariant($"each-target:{Count}:") + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => string.Join(" and ", Inner.Select(effect => effect.Describe())) + FormattableString.Invariant($" (each of {Count} targets)");

    public override void Resolve(EffectContext context)
    {
        var resolution = context.Resolution;
        for (var slot = 0; slot < Count && slot < context.Targets.Count; slot++)
        {
            var target = context.Targets[slot];
            if (!target.IsValid || resolution.IsLostTarget(target) || context.State.Cards.TryGet(target) is null) continue;
            var one = new AbilityResolution(resolution.Id, resolution.Ability, resolution.Source, resolution.Controller, [target],
                resolution.ChosenModes, resolution.StackTargets, resolution.PlayerTargets)
            {
                TriggerObject = resolution.TriggerObject, EventController = resolution.EventController,
            };
            var each = new EffectContext(context.State, context.Controller, one, context.Runtime);
            foreach (var effect in Inner) EffectExecutor.Execute(effect, each);
            foreach (var line in one.Log) context.Log(line);
        }
    }
}

public static partial class SpellInterpreter
{
    // "Destroy two target nonblack creatures. You lose 5 life.": the single-target program, its slots repeated, then the
    // untargeted closing sentences once.
    private static ICardAbility? WithMultiTarget(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own)
            || !IsPrintedRowOrMode(own) || ProgramText(own) is not { } programText
            || MultiTargetGroup.ReadAny(programText) is not { } group) return null;
        // Closing sentences about the group are read as part of the single-target program ("Tap target creature. That creature
        // doesn't untap ..."); the others stay untargeted closings.
        var closingSentences = group.Closing.Length == 0 ? [] : Regex.Split(group.Closing, @"(?<=\.) (?=[A-Z])");
        var singleText = group.Single;
        var rest = new List<string>();
        foreach (var sentence in closingSentences)
            if (MultiTargetGroup.Singular(sentence) is { } one) singleText += " " + one;
            else rest.Add(sentence);
        group = group with { Closing = string.Join(" ", rest) };
        if (Composed(Derived(own, singleText), cost) is not ActivatedAbility { Effects.Count: > 0 } program) return null;
        // The generic permanent target (EntryPermanentTargetSpec) as a plain single target with the same legality.
        TargetSpec? single = program.Targets switch
        {
            [TargetSpec { Count: 1 } plain] => plain,
            [EntryPermanentTargetSpec { UpToOne: false } permanent] => new TargetSpec(permanent.Describe(),
                (state, chooser, id) => permanent.IsLegalTarget(state, id, chooser)),
            _ => null,
        };
        if (single is null) return null;
        if (program.Effects.Any(effect => effect is OptionalTriggerEffect or ResolutionChoiceEffect or TargetedBody)) return null;
        IReadOnlyList<IEffect> closing = [];
        if (group.Closing.Length > 0)
        {
            if (group.Closing.Contains("target", StringComparison.Ordinal) || group.Closing.Contains("those", StringComparison.Ordinal)
                || group.Closing.Contains(" it", StringComparison.Ordinal) || group.Closing.Contains("they", StringComparison.Ordinal)
                || ExactTriggerBody.Read(char.ToLowerInvariant(group.Closing[0]) + group.Closing[1..], own.Name) is not { Count: > 0 } read
                || read.Any(effect => effect is OptionalTriggerEffect or ResolutionChoiceEffect or EntryScryEffect or TargetedBody)) return null;
            closing = read;
        }
        // "up to N target ..." / "one or two target ...": one spec for Min to N different objects (UpToTargetsSpec).
        if (group.Min < group.Count)
            return new ActivatedAbility(program.Id, program.Name, program.Costs, [new UpToTargetsSpec(single, group.Count, group.Min)],
                [new EachTargetEffect(group.Count, program.Effects), .. closing], own.OracleText);
        var slot = MultiTargetGroup.Group(single);
        return new ActivatedAbility(program.Id, program.Name, program.Costs, Enumerable.Repeat<ITargetSpec>(slot, group.Count).ToArray(),
            [new EachTargetEffect(group.Count, program.Effects), .. closing], own.OracleText);
    }

    [GeneratedRegex(@"\A(?<verb>Destroy|Exile) target (?<list>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SeparateTargetsSentence();

    // "Destroy target artifact and target enchantment." / Decimate's four: one instruction over several
    // differently-described targets, each slot with its own printed description.
    private static ICardAbility? WithSeparateTargets(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own)
            || !IsPrintedRowOrMode(own) || ProgramText(own) is not { } text) return null;
        if (SeparateTargetsSentence().Match(text.Trim()) is not { Success: true } match) return null;
        var list = match.Groups["list"].Value
            .Replace(", and target ", ", target ", StringComparison.Ordinal)
            .Replace(" and target ", ", target ", StringComparison.Ordinal);
        var subjects = list.Split(", target ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (subjects.Length is < 2 or > 4 || subjects.Any(subject => PermanentSubject.Read(subject) is null)) return null;
        var specs = subjects.Select(subject => (ITargetSpec)new EntryPermanentTargetSpec(subject)).ToArray();
        IEffect inner = match.Groups["verb"].Value.Equals("Destroy", StringComparison.OrdinalIgnoreCase)
            ? new DestroyEffect() : new ExileEffect();
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            specs, [new EachTargetEffect(subjects.Length, [inner])], own.OracleText);
    }

    /// <summary>The spell with a rewritten program text that the composed readers may read as printed (StrippedClosingKey).</summary>
    private static CardDefinition Derived(CardDefinition own, string text)
    {
        var derived = WithOracleText(own, text);
        return new CardDefinition
        {
            Id = derived.Id, Name = derived.Name, OracleText = derived.OracleText, RulesText = derived.RulesText, Types = derived.Types,
            Keywords = derived.Keywords, Tags = derived.Tags, Stats = derived.Stats, Costs = derived.Costs,
            Abilities = derived.Abilities, ManaValue = derived.ManaValue, ManaColors = derived.ManaColors,
            PrintedManaCost = derived.PrintedManaCost, SetCode = derived.SetCode, CollectorNumber = derived.CollectorNumber,
            Rarity = derived.Rarity, RulesVersion = derived.RulesVersion, LocalizedNames = derived.LocalizedNames,
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(derived.Extra)
            {
                [StrippedClosingKey] = System.Text.Json.JsonSerializer.SerializeToElement(true),
            },
        };
    }

    [GeneratedRegex(@"\b(?<up>[Uu])p to one (?<other>other )?target ", RegexOptions.CultureInvariant)]
    private static partial Regex UpToOne();

    /// <summary>
    /// "Put a +1/+1 counter on up to one target creature. Draw a card.", "Return up to one target creature card from your
    /// graveyard to your hand.": the program read with a plain single target, whose slot may also be left empty (CR 601.2c,
    /// <see cref="UpToOneTarget"/>). Only instructions that do nothing without their target, beside untargeted ones.
    /// </summary>
    private static ICardAbility? WithUpToOneTarget(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own)
            || !IsPrintedRowOrMode(own) || UpToOne().Matches(own.OracleText).Count != 1) return null;
        var plain = UpToOne().Replace(own.OracleText, match => (match.Groups["up"].Value == "U" ? "T" : "t") is var t
            && match.Groups["other"].Success ? (t == "T" ? "Another target " : "another target ") : t + "arget ", 1);
        if (Composed(Derived(own, plain), cost) is not ActivatedAbility { Effects.Count: > 0 } program
            || !program.Effects.All(effect => effect is ModifyStatsEffect or GrantKeywordUntilEndOfTurnEffect or DestroyEffect or ExileEffect
                or TapTargetEffect or UntapTargetEffect or AddCounterEffect or ReturnToHandEffect or CannotBlockUntilEndOfTurnEffect
                or CannotBeBlockedThisTurnEffect or RegenerateTargetEffect or GainControlUntilEndOfTurnEffect or DamageTargetEffect
                or ReanimateTargetEffect or GraveyardTargetToLibraryTopEffect or SourceFightEffect or FlickerEffect or ExileUntilSourceLeavesEffect
                or DrawCardsEffect or ChangeLifeEffect or CreateTokenEffect or ScryOneEffect or ScryTwoEffect or MillSelfEffect)) return null;
        ITargetSpec? slot = program.Targets switch
        {
            [EntryPermanentTargetSpec { UpToOne: false } permanent] => permanent.AsUpToOne(),
            [TargetSpec { Count: 1 } single] when !MultiTargetGroup.IsGroup(single) => UpToOneTarget.Mark(single),
            _ => null,
        };
        return slot is null ? null
            : new ActivatedAbility(program.Id, program.Name, program.Costs, [slot], program.Effects, own.OracleText,
                program.CanActivateOnSelf, program.Activation, program.IsManaAbility);
    }
}
