// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you cast a spell, &lt;exact body&gt;." and "Whenever you cast a/an &lt;noncreature | creature | artifact |
/// enchantment | instant or sorcery&gt; spell, &lt;exact body&gt;." The caster (you) and the printed kind are event conditions,
/// the same ones the shared reader gives its kinded cast triggers; the body is the strict clause list, with the card's own name.
/// </summary>
internal static partial class ExactCastTrigger
{
    private const string Bare = "Whenever you cast a spell, ";
    private const string Opponent = "Whenever an opponent casts a spell, ";
    private const string AnyPlayer = "Whenever a player casts a spell, ";

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) an? (?<color>white|blue|black|red|green) spell, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ColoredHead();

    /// <summary>A colored or otherwise filtered cast head, which the shared trigger reader reads without its filter.</summary>
    internal static bool IsColored(string text) => ColoredHead().IsMatch(text) || FilteredHead(text) is not null;

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?<filter>[A-Za-z ]+?) spell(?<during> during an opponent's turn| during your turn| during your main phase)?, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex AnyFilteredHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) a spell with (?:mana value|converted mana cost) (?<n>\d+) or (?<dir>greater|less), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ManaValueHead();

    // "Whenever you cast a noncreature spell with mana value 3 or greater, ..." (Y'shtola):
    // a kind word and a mana-value bound on the same head.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) an? (?<filter>[A-Za-z ]+?) spell with (?:mana value|converted mana cost) (?<n>\d+) or (?<dir>greater|less)(?<from> from your hand)?, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex KindManaValueHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) a spell during (?<whose>an opponent's|your) turn, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex OpponentTurnHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell from (?<zone>your graveyard|a graveyard|exile|your hand|their hand|your library|anywhere other than (?:your|their) hand), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex FromHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell that's (?<attr>both [a-z]+ and [a-z]+|one or more colors|white|blue|black|red|green), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ThatsHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell that has an Adventure, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex HasAdventureHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) Adventure (?:instant or sorcery )?spell, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex AdventureHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:(?:a|an) spell with (?<property>cascade|convoke|flash)|another spell that has (?<property2>convoke|flash)), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PropertyHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell with (?:\{X\} in its mana cost|a mana cost that contains \{X\}), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex XCostHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell with power (?<n>-?\d+)(?: or (?<dir>greater|less))?, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PowerHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>a player casts|an opponent casts|you cast) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell of the chosen color, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ChosenColorHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>you cast|a player casts|an opponent casts) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell (?<owner>you|they) don't own, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex NotOwnedHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever you cast a spell while (?<subject>.+?) is attacking, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex WhileAttackingHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>you cast|a player casts|an opponent casts) (?:a|an) (?:(?<filter>[A-Za-z ]+?) )?spell (?:that has|with) the same name as a card in (?<whose>their|your) graveyard, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SameGraveyardNameHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>you cast|an opponent casts|a player casts) a spell that targets you or a creature you control, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TargetsMeOrCreatureHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever you cast (?:a|an) (?:(?<kind>[A-Za-z ]+?) )?spell that targets only (?<subject>.+?), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TargetsOnlyHead();

    private static ICondition? Caster(string who) => who switch
    {
        "you cast" => new SpellCasterCondition(SpellCastWatcher.You),
        "an opponent casts" => new SpellCasterCondition(SpellCastWatcher.Opponent),
        _ => null,
    };

    /// <summary>
    /// "Whenever you cast a Spirit or Arcane spell", "... an opponent casts an instant or sorcery spell", "... a multicolored
    /// spell", "... a spell with mana value 5 or greater", "... a spell during an opponent's turn": the caster, the spell's
    /// characteristics and the turn are event conditions (CR 601.2, 603.2).
    /// </summary>
    private static IReadOnlyList<ICondition>? SpellPhraseConditions(string phrase)
    {
        var normalized = System.Text.RegularExpressions.Regex.Replace(phrase.Trim(), @"\s+", " ");
        normalized = normalized.Replace(" or a ", " or ", StringComparison.Ordinal).Replace(" and a ", " and ", StringComparison.Ordinal);
        if (CastSpellKindCondition.KindOf($"Whenever you cast a {normalized} spell, x") is { } kind)
            return [new CastSpellKindCondition(kind)];
        if (CastSpellFilterCondition.IsKnown(normalized))
            return [new CastSpellFilterCondition(normalized)];
        return null;
    }

    private static (string Header, IReadOnlyList<ICondition> Conditions)? FilteredHead(string text)
    {
        if (text.StartsWith(Bare, StringComparison.Ordinal) || text.StartsWith(Opponent, StringComparison.Ordinal)) return null;
        if (ManaValueHead().Match(text) is { Success: true } value)
        {
            var filter = new CastSpellFilterCondition($"mana value {value.Groups["n"].Value} or {value.Groups["dir"].Value}");
            return (value.Value, Caster(value.Groups["who"].Value) is { } who ? [who, filter] : [filter]);
        }
        if (KindManaValueHead().Match(text) is { Success: true } kindValue
            && SpellPhraseConditions(kindValue.Groups["filter"].Value) is { } phraseConditions)
        {
            var filter = new CastSpellFilterCondition($"mana value {kindValue.Groups["n"].Value} or {kindValue.Groups["dir"].Value}");
            var kindConditions = new List<ICondition>();
            if (Caster(kindValue.Groups["who"].Value) is { } who) kindConditions.Add(who);
            kindConditions.AddRange(phraseConditions);
            kindConditions.Add(filter);
            if (kindValue.Groups["from"].Success) kindConditions.Add(new CastFromCondition("your hand"));
            return (kindValue.Value, kindConditions);
        }
        if (FromHead().Match(text) is { Success: true } from)
        {
            var fromConditions = new List<ICondition>();
            if (Caster(from.Groups["who"].Value) is { } fromCaster) fromConditions.Add(fromCaster);
            if (from.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(from.Groups["filter"].Value) is not { } fromPhraseConditions) return null;
                fromConditions.AddRange(fromPhraseConditions);
            }
            if (from.Groups["who"].Value == "a player casts" && from.Groups["zone"].Value.Contains("your", StringComparison.Ordinal)) return null;
            fromConditions.Add(new CastFromCondition(from.Groups["zone"].Value));
            return (from.Value, fromConditions);
        }
        if (OpponentTurnHead().Match(text) is { Success: true } turn)
        {
            var conditions = new List<ICondition>();
            if (Caster(turn.Groups["who"].Value) is { } who) conditions.Add(who);
            conditions.Add(turn.Groups["whose"].Value == "your" ? new YourTurnCondition() : new OpponentTurnCondition());
            return (turn.Value, conditions);
        }
        if (ThatsHead().Match(text) is { Success: true } thatIs)
        {
            var conditions = new List<ICondition>();
            if (Caster(thatIs.Groups["who"].Value) is { } who) conditions.Add(who);
            if (thatIs.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(thatIs.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            if (!CastSpellFilterCondition.IsKnown(thatIs.Groups["attr"].Value)) return null;
            conditions.Add(new CastSpellFilterCondition(thatIs.Groups["attr"].Value));
            return (thatIs.Value, conditions);
        }
        if (HasAdventureHead().Match(text) is { Success: true } hasAdventure)
        {
            if (hasAdventure.Groups["filter"].Value is not "creature") return null;
            var conditions = new List<ICondition>();
            if (Caster(hasAdventure.Groups["who"].Value) is { } who) conditions.Add(who);
            conditions.Add(new CastSpellFilterCondition("creature with Adventure"));
            return (hasAdventure.Value, conditions);
        }
        if (AdventureHead().Match(text) is { Success: true } adventure)
        {
            var conditions = new List<ICondition>();
            if (Caster(adventure.Groups["who"].Value) is { } who) conditions.Add(who);
            conditions.Add(new CastSpellFilterCondition("adventure"));
            return (adventure.Value, conditions);
        }
        if (PropertyHead().Match(text) is { Success: true } propertyHead)
        {
            var property = propertyHead.Groups["property"].Success ? propertyHead.Groups["property"].Value : propertyHead.Groups["property2"].Value;
            var conditions = new List<ICondition>();
            if (Caster(propertyHead.Groups["who"].Value) is { } who) conditions.Add(who);
            conditions.Add(new CastSpellFilterCondition(property));
            return (propertyHead.Value, conditions);
        }
        if (XCostHead().Match(text) is { Success: true } xcost)
        {
            var conditions = new List<ICondition>();
            if (Caster(xcost.Groups["who"].Value) is { } who) conditions.Add(who);
            if (xcost.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(xcost.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            conditions.Add(new CastSpellFilterCondition("mana cost contains {X}"));
            return (xcost.Value, conditions);
        }
        if (PowerHead().Match(text) is { Success: true } powerHead)
        {
            var conditions = new List<ICondition>();
            if (Caster(powerHead.Groups["who"].Value) is { } who) conditions.Add(who);
            if (powerHead.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(powerHead.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            var power = $"power {powerHead.Groups["n"].Value}" + (powerHead.Groups["dir"].Success ? $" or {powerHead.Groups["dir"].Value}" : "");
            conditions.Add(new CastSpellFilterCondition(power));
            return (powerHead.Value, conditions);
        }
        if (ChosenColorHead().Match(text) is { Success: true } chosenColor)
        {
            var conditions = new List<ICondition>();
            if (Caster(chosenColor.Groups["who"].Value) is { } who) conditions.Add(who);
            if (chosenColor.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(chosenColor.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            conditions.Add(new CastSpellChosenColorCondition());
            return (chosenColor.Value, conditions);
        }
        if (NotOwnedHead().Match(text) is { Success: true } notOwned)
        {
            var pronoun = notOwned.Groups["owner"].Value;
            if ((notOwned.Groups["who"].Value == "you cast") != (pronoun == "you")) return null;
            var conditions = new List<ICondition>();
            if (Caster(notOwned.Groups["who"].Value) is { } who) conditions.Add(who);
            if (notOwned.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(notOwned.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            conditions.Add(new CastSpellNotOwnedCondition());
            return (notOwned.Value, conditions);
        }
        if (WhileAttackingHead().Match(text) is { Success: true } attacking)
            return (attacking.Value, [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellSourceAttackingCondition(attacking.Groups["subject"].Value)]);
        if (SameGraveyardNameHead().Match(text) is { Success: true } sameName)
        {
            if ((sameName.Groups["who"].Value == "you cast") != (sameName.Groups["whose"].Value == "your")) return null;
            var conditions = new List<ICondition>();
            if (Caster(sameName.Groups["who"].Value) is { } who) conditions.Add(who);
            if (sameName.Groups["filter"].Success)
            {
                if (SpellPhraseConditions(sameName.Groups["filter"].Value) is not { } filterConditions) return null;
                conditions.AddRange(filterConditions);
            }
            conditions.Add(new CastSpellNameInCasterGraveyardCondition());
            return (sameName.Value, conditions);
        }
        if (TargetsMeOrCreatureHead().Match(text) is { Success: true } meOrCreature)
        {
            var conditions = new List<ICondition>();
            if (Caster(meOrCreature.Groups["who"].Value) is { } who) conditions.Add(who);
            conditions.Add(new CastSpellTargetsMeOrMyCreatureCondition());
            return (meOrCreature.Value, conditions);
        }
        if (text.StartsWith("Whenever you cast a spell with one or more targets, ", StringComparison.Ordinal))
            return ("Whenever you cast a spell with one or more targets, ", [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellHasTargetsCondition()]);
        if (text.StartsWith("Whenever you cast your commander, ", StringComparison.Ordinal))
            return ("Whenever you cast your commander, ", [new CastSpellCommanderCondition()]);
        if (text.StartsWith("Whenever you cast a prepared spell, ", StringComparison.Ordinal))
            return ("Whenever you cast a prepared spell, ", [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellFilterCondition("prepared")]);
        if (TargetsOnlyHead().Match(text) is { Success: true } only)
        {
            var subject = only.Groups["subject"].Value.Trim();
            var conditions = new List<ICondition> { new SpellCasterCondition(SpellCastWatcher.You) };
            if (only.Groups["kind"].Success)
            {
                if (SpellPhraseConditions(only.Groups["kind"].Value) is not { } kindConditions) return null;
                conditions.AddRange(kindConditions);
            }
            if (subject is "~" or "this creature" or "this permanent")
                conditions.Add(new CastSpellTargetsOnlySourceCondition());
            else
            {
                if (subject.StartsWith("a single ", StringComparison.Ordinal)) subject = subject["a single ".Length..];
                if (PermanentSubject.Read(subject) is null) return null;
                conditions.Add(new CastSpellTargetsOnlySubjectCondition(subject));
            }
            return (only.Value, conditions);
        }
        if (AnyFilteredHead().Match(text) is not { Success: true } match || ColoredHead().IsMatch(text)) return null;
        if (SpellPhraseConditions(match.Groups["filter"].Value) is not { } phrase) return null;
        var filtered = new List<ICondition>();
        if (Caster(match.Groups["who"].Value) is { } caster) filtered.Add(caster);
        filtered.AddRange(phrase);
        if (match.Groups["during"].Success)
            filtered.Add(match.Groups["during"].Value.Contains("main phase", StringComparison.Ordinal) ? new CastSpellDuringMainPhaseCondition()
                : match.Groups["during"].Value.Contains("your", StringComparison.Ordinal) ? new YourTurnCondition() : new OpponentTurnCondition());
        return (match.Value, filtered);
    }

    internal static (string Header, IReadOnlyList<ICondition> Conditions)? Head(string text)
    {
        // "When you cast a creature spell, sacrifice ~" (Skittering Horror): the same event as "Whenever".
        if (text.StartsWith("When you cast ", StringComparison.Ordinal) || text.StartsWith("When an opponent casts ", StringComparison.Ordinal))
            return HeadOf("Whenever " + text["When ".Length..]) is { } whenever
                ? ("When " + whenever.Header["Whenever ".Length..], whenever.Conditions) : null;
        return HeadOf(text);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?:(?<you>you cast your)|(?<any>a player casts their)|an opponent casts their) (?<n>first|second|third|fourth) (?:(?<filter>[A-Za-z]+(?: or (?:a )?[a-z]+)*(?: [a-z]+)?) )?spell (?:each turn|(?<opp>during each opponent's turn)), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex OrdinalHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?:(?<you>you cast your)|(?<any>a player casts their)|an opponent casts their) (?<n>first|second|third) spell with \{X\} in its mana cost each turn, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex OrdinalXCostHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever (?<who>you cast|an opponent casts|a player casts) a spell (?<during>during your turn )?other than your first spell (?:each turn|that turn), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex OtherThanFirstHead();

    // Heroic: "Whenever you cast a spell that targets Triton Cavalry, ..." (the subject is the card itself; a plain name or
    // "this creature" - "a creature you control" and other groups are different heads).
    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever you cast a spell that targets (?<who>this creature|this permanent|[A-Z][^,]*?), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex HeroicHead();

    // "Whenever you cast an instant or sorcery spell that targets a creature you control, ...": the spell's kind (optional) and
    // one of its chosen targets matching a permanent subject.
    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever you cast (?:a|an) (?:(?<kind>[A-Za-z ]+?) )?spell that targets (?:one or more |an? )(?<subject>[a-z][^,]*?), ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex TargetsSubjectHead();

    private static (string Header, IReadOnlyList<ICondition> Conditions)? TargetsSubject(string text)
    {
        if (TargetsSubjectHead().Match(text) is not { Success: true } match) return null;
        var subject = match.Groups["subject"].Value;
        if (subject.StartsWith("other ", StringComparison.Ordinal)) return null;
        // "one or more creatures you control": the plural subject reads as its singular.
        subject = subject.Replace("creatures", "creature", StringComparison.Ordinal).Replace("permanents", "permanent", StringComparison.Ordinal);
        if (PermanentSubject.Read(subject) is null) return null;
        var conditions = new List<ICondition> { new SpellCasterCondition(SpellCastWatcher.You) };
        if (match.Groups["kind"].Success)
        {
            if (CastSpellKindCondition.KindOf($"Whenever you cast a {match.Groups["kind"].Value} spell, x") is not { } kind) return null;
            conditions.Add(new CastSpellKindCondition(kind));
        }
        conditions.Add(new CastSpellTargetsSubjectCondition(subject));
        return (match.Value, conditions);
    }

    // "Whenever you cast a noncreature spell, if at least four mana was spent to cast it, ..." and
    // "Whenever you cast a spell, if mana from a Treasure was spent to cast it, ...": the cast-spent
    // condition is part of the head and reads the cast spell named by the event.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<base>Whenever (?<who>you cast|an opponent casts|a player casts) (?:a|an) (?:(?<kind>[A-Za-z, ]+?) )?spell, )if (?<cond>.+?), (?<body>.+)\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SpentConditionHead();

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:at least (?<n>\w+)|(?<m>\w+) or more) mana was spent to cast it\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SpentManaAtLeast();

    private static int? CastNumber(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
        "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12,
        _ => int.TryParse(word, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    private static ICondition? CastSpentCondition(string condition)
    {
        if (SpentManaAtLeast().Match(condition) is { Success: true } spent
            && CastNumber(spent.Groups["n"].Success ? spent.Groups["n"].Value : spent.Groups["m"].Value) is { } threshold)
            return new CastSpentManaAtLeastCondition(threshold);
        if (condition == "mana from a Treasure was spent to cast it")
            return new CastWithTreasureManaCondition();
        return null;
    }

    private static (string Header, IReadOnlyList<ICondition> Conditions)? HeadOf(string text)
    {
        if (SpentConditionHead().Match(text) is { Success: true } spentHead
            && CastSpentCondition(spentHead.Groups["cond"].Value) is { } spentCondition
            && HeadOf(spentHead.Groups["base"].Value + "x") is { } baseHead
            && baseHead.Header == spentHead.Groups["base"].Value)
        {
            var header = text[..^spentHead.Groups["body"].Value.Length];
            return (header, [.. baseHead.Conditions, spentCondition]);
        }
        if (TargetsSubject(text) is { } targetsSubject) return targetsSubject;
        if (HeroicHead().Match(text) is { Success: true } heroic)
            return (heroic.Value, [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellTargetsSourceCondition()]);
        // "Whenever you cast a creature spell of the chosen type, ..." (Vanquisher's Banner):
        // the chosen-type condition plus the creature kind the sentence prints.
        if (text.StartsWith("Whenever you cast a creature spell of the chosen type, ", StringComparison.Ordinal))
            return ("Whenever you cast a creature spell of the chosen type, ",
                [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellChosenTypeCondition(requireCreature: true)]);
        // "Whenever you cast a spell of the chosen type, ..." (Reflections of Littjara): the
        // type this permanent chose as it entered (CreatureTypeChoice) is the condition.
        if (text.StartsWith("Whenever you cast a spell of the chosen type, ", StringComparison.Ordinal))
            return ("Whenever you cast a spell of the chosen type, ",
                [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellChosenTypeCondition()]);
        if (text.StartsWith(Bare, StringComparison.Ordinal))
            return (Bare, [new SpellCasterCondition(SpellCastWatcher.You)]);
        if (text.StartsWith(Opponent, StringComparison.Ordinal))
            return (Opponent, [new SpellCasterCondition(SpellCastWatcher.Opponent)]);
        // "Whenever a player casts a spell, ...": every player's spell, no caster condition.
        if (text.StartsWith(AnyPlayer, StringComparison.Ordinal))
            return (AnyPlayer, []);
        // "Whenever you cast your second spell each turn" / "an opponent casts their first noncreature spell each turn": the
        // per-player, per-turn count of SpellCastCondition (CR 603.2).
        // "a player casts their second spell each turn": every caster's own count, no caster condition. "your first spell during each
        // opponent's turn": your count of this turn, on an opponent's turn.
        if (OrdinalHead().Match(text) is { Success: true } ordinal && !(ordinal.Groups["opp"].Success && !ordinal.Groups["you"].Success))
        {
            var nth = ordinal.Groups["n"].Value switch { "first" => 1, "second" => 2, "third" => 3, _ => 4 };
            string? filter = ordinal.Groups["filter"].Success ? CastSpellFilterCondition.Normalize(ordinal.Groups["filter"].Value) : null;
            CastOrdinalCondition count;
            if (filter is null) count = new CastOrdinalCondition(false, nth);
            else if (filter == "noncreature") count = new CastOrdinalCondition(true, nth);
            else if (filter is "instant or sorcery" or "enchantment" or "artifact") count = new CastOrdinalCondition(false, nth, filter);
            else return null;
            List<ICondition> conditions = ordinal.Groups["any"].Success ? [count]
                : [new SpellCasterCondition(ordinal.Groups["you"].Success ? SpellCastWatcher.You : SpellCastWatcher.Opponent), count];
            if (ordinal.Groups["opp"].Success) conditions.Add(new OpponentTurnCondition());
            return (ordinal.Value, conditions);
        }
        if (OrdinalXCostHead().Match(text) is { Success: true } ordinalX)
        {
            var nth = ordinalX.Groups["n"].Value switch { "first" => 1, "second" => 2, _ => 3 };
            var count = new CastOrdinalCondition(false, nth, "mana cost contains {X}");
            List<ICondition> conditions = ordinalX.Groups["any"].Success ? [count]
                : [new SpellCasterCondition(ordinalX.Groups["you"].Success ? SpellCastWatcher.You : SpellCastWatcher.Opponent), count];
            return (ordinalX.Value, conditions);
        }
        if (OtherThanFirstHead().Match(text) is { Success: true } otherFirst)
        {
            var conditions = new List<ICondition>();
            if (Caster(otherFirst.Groups["who"].Value) is { } otherCaster) conditions.Add(otherCaster);
            conditions.Add(new CastSpellOtherThanFirstCondition(otherFirst.Groups["during"].Success));
            return (otherFirst.Value, conditions);
        }
        if (text.StartsWith("Whenever an opponent casts a spell for the first time each turn, ", StringComparison.Ordinal))
            return ("Whenever an opponent casts a spell for the first time each turn, ",
                [new SpellCasterCondition(SpellCastWatcher.Opponent), new CastOrdinalCondition(false, 1)]);
        // "Whenever a player casts a red spell, ..." (Dragon's Claw and its cycle): the spell's current color is the condition.
        if (ColoredHead().Match(text) is { Success: true } colored)
        {
            var color = new CastSpellColorCondition(colored.Groups["color"].Value);
            return colored.Groups["who"].Value switch
            {
                "a player casts" => (colored.Value, [color]),
                "an opponent casts" => (colored.Value, [new SpellCasterCondition(SpellCastWatcher.Opponent), color]),
                _ => (colored.Value, [new SpellCasterCondition(SpellCastWatcher.You), color]),
            };
        }
        if (FilteredHead(text) is { } filtered) return filtered;
        if (CastSpellKindCondition.KindOf(text) is not { } kind) return null;
        var at = text.IndexOf(" spell, ", StringComparison.Ordinal);
        return at < 0 ? null
            : (text[..(at + " spell, ".Length)], [new SpellCasterCondition(SpellCastWatcher.You), new CastSpellKindCondition(kind)]);
    }

    internal static bool IsQualifiedCastCondition(ICondition condition) => condition is CastSpellKindCondition
        or CastSpellColorCondition or CastSpellFilterCondition or OpponentTurnCondition or YourTurnCondition
        or CastFromCondition or CastOrdinalCondition or CastSpellTargetsSourceCondition or CastSpellChosenTypeCondition
        or CastSpellTargetsSubjectCondition or CastSpentManaAtLeastCondition or CastWithTreasureManaCondition
        or CastSpellChosenColorCondition or CastSpellNotOwnedCondition or CastSpellOtherThanFirstCondition
        or CastSpellSourceAttackingCondition or CastSpellHasTargetsCondition or CastSpellTargetsOnlySourceCondition
        or CastSpellTargetsOnlySubjectCondition or CastSpellCommanderCondition
        or CastSpellNameInCasterGraveyardCondition or CastSpellTargetsMeOrMyCreatureCondition or CastSpellDuringMainPhaseCondition;

    internal static bool IsRepresentedCondition(ICondition condition) =>
        condition is SpellCasterCondition || IsQualifiedCastCondition(condition);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnSpellCast, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            || Head(ability.Text) is not { } head) return false;
        var conditionsMatch = head.Conditions.Count == ability.Conditions.Count
            && head.Conditions.Zip(ability.Conditions).All(pair => (pair.First, pair.Second) switch
            {
                (SpellCasterCondition expected, SpellCasterCondition carried) => expected.Watcher == carried.Watcher,
                (CastSpellKindCondition { Kind: var expected }, CastSpellKindCondition { Kind: var carried }) => expected == carried,
                (CastSpellColorCondition expected, CastSpellColorCondition carried) => expected.Color == carried.Color,
                (CastSpellFilterCondition expected, CastSpellFilterCondition carried) => expected.Filter == carried.Filter,
                (OpponentTurnCondition, OpponentTurnCondition) => true,
                (YourTurnCondition, YourTurnCondition) => true,
                (CastFromCondition expected, CastFromCondition carried) => expected.Zone == carried.Zone,
                (CastOrdinalCondition expected, CastOrdinalCondition carried) => expected == carried,
                (CastSpellTargetsSourceCondition, CastSpellTargetsSourceCondition) => true,
                (CastSpellChosenTypeCondition expected, CastSpellChosenTypeCondition carried) => expected.RequireCreature == carried.RequireCreature,
                (CastSpellTargetsSubjectCondition expected, CastSpellTargetsSubjectCondition carried) => expected.Subject == carried.Subject,
                (CastSpentManaAtLeastCondition expected, CastSpentManaAtLeastCondition carried) => expected.Threshold == carried.Threshold,
                (CastWithTreasureManaCondition, CastWithTreasureManaCondition) => true,
                (CastSpellChosenColorCondition, CastSpellChosenColorCondition) => true,
                (CastSpellNotOwnedCondition, CastSpellNotOwnedCondition) => true,
                (CastSpellOtherThanFirstCondition expected, CastSpellOtherThanFirstCondition carried) => expected.OwnTurnOnly == carried.OwnTurnOnly,
                (CastSpellSourceAttackingCondition expected, CastSpellSourceAttackingCondition carried) => expected.Subject == carried.Subject,
                (CastSpellHasTargetsCondition, CastSpellHasTargetsCondition) => true,
                (CastSpellTargetsOnlySourceCondition, CastSpellTargetsOnlySourceCondition) => true,
                (CastSpellTargetsOnlySubjectCondition expected, CastSpellTargetsOnlySubjectCondition carried) => expected.Subject == carried.Subject,
                (CastSpellCommanderCondition, CastSpellCommanderCondition) => true,
                (CastSpellNameInCasterGraveyardCondition, CastSpellNameInCasterGraveyardCondition) => true,
                (CastSpellTargetsMeOrMyCreatureCondition, CastSpellTargetsMeOrMyCreatureCondition) => true,
                (CastSpellDuringMainPhaseCondition, CastSpellDuringMainPhaseCondition) => true,
                _ => false,
            });
        return conditionsMatch && (ability.Targets.Count > 0
            ? TargetedTriggerBody.Supports(definition, ability)
            : ExactTriggerBody.Matches(ability.Text[head.Header.Length..], definition.Name, ability.Effects));
    }
}

/// <summary>One of the cast spell's chosen targets is a permanent matching the printed subject ("that targets a creature you control").</summary>
internal sealed class CastSpellTargetsSubjectCondition(string subject) : IEventAwareCondition
{
    internal string Subject { get; } = subject;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a spell you cast targets a {Subject}";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell, ..] && context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell)
            is { } cast && PermanentSubject.Read(Subject) is { } test
        && cast.Resolution.Targets.Any(target => context.State.Cards.TryGet(target) is { } card && test(context.State, card, context.Controller));
}

/// <summary>
/// Heroic ("Whenever you cast a spell that targets ~"): one of the cast spell's chosen targets is the trigger's source. The
/// spell is on the stack with its targets when cast triggers are collected (CR 601.2c, 603.2).
/// </summary>
internal sealed class CastSpellTargetsSourceCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "a spell you cast targets this permanent";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell, ..] && context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell)
            is { } cast && cast.Resolution.Targets.Contains(context.Resolution.Source);
}

/// <summary>
/// The cast spell matches a printed filter: a card type or union ("artifact or enchantment"),
/// creature/spell subtypes ("Spirit or Arcane", "Vampire creature"), a color or color combination
/// ("blue or black", "nonblack", "both red and white"), "multicolored", "colorless", "monocolored",
/// "historic", "outlaw", "legendary", "kicked", "prepared", "flash", "convoke", "cascade",
/// "Adventure", "power N or greater", "mana value N or greater|less", or "mana cost contains {X}".
/// Every word must be understood; unknown phrases refuse instead of matching everything.
/// </summary>
internal sealed partial class CastSpellFilterCondition(string filter) : IEventAwareCondition
{
    internal string Filter { get; } = Normalize(filter);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a {Filter} spell was cast";

    [System.Text.RegularExpressions.GeneratedRegex(@"\Amana value (?<n>\d+) or (?<dir>greater|less)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ManaValue();

    [System.Text.RegularExpressions.GeneratedRegex(@"\Apower (?<n>-?\d+)(?: or (?<dir>greater|less))?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Power();

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<colors>(?:(?:non)?(?:white|blue|black|red|green))(?: or (?:(?:non)?(?:white|blue|black|red|green)))*) (?<rest>.+)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ColorAndRest();

    [System.Text.RegularExpressions.GeneratedRegex(@"\Aboth (?<a>white|blue|black|red|green) and (?<b>white|blue|black|red|green)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BothColors();

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<colors>(?:(?:white|blue|black|red|green))(?: (?:or|and) (?:white|blue|black|red|green))*)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ColorList();
    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<prefix>multicolored|colorless|monocolored|legendary|nonlegendary|historic|outlaw) (?<rest>.+)\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex PrefixAndRest();

    private static readonly string[] CardTypeNames =
        ["artifact", "battle", "creature", "enchantment", "instant", "land", "planeswalker", "sorcery"];

    private static readonly HashSet<string> KnownSubtypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "Arcane", "Trap", "Lesson", "Aura", "Equipment", "Vehicle", "Adventure", "Outlaw",
        "Artificer", "Assassin", "Mercenary", "Pirate", "Rogue", "Warlock", "Vampire", "Wizard",
        "Faerie", "Human", "Eldrazi", "Spirit", "Dragon", "Beast", "Bird", "Kavu", "Otter", "Doctor",
        "Dwarf", "Elf", "Goblin", "Giant", "Angel", "Demon", "Elemental", "Insect", "Rat", "Warrior",
        "Samurai", "Cleric", "Scout", "Bard", "Mutant", "Hero", "Villain", "Phyrexian", "Zombie",
        "Cat", "Dog", "Wolf", "Werewolf", "Sliver", "Soldier", "Robot", "Construct", "Horror", "Sphinx",
        "Naga", "Moonfolk", "Fox", "Monk", "Kithkin", "Kor", "Ally", "Merfolk", "Crab", "Squirrel",
    };

    internal static string Normalize(string phrase)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(phrase.Trim(), @"\s+", " ");
        text = text.Replace(" or a ", " or ", StringComparison.Ordinal)
            .Replace(" and a ", " and ", StringComparison.Ordinal)
            .Replace(" and/or ", " or ", StringComparison.Ordinal);
        return text;
    }

    private static bool IsColorWord(string word) => word is "white" or "blue" or "black" or "red" or "green" or "colorless"
        or "nonwhite" or "nonblue" or "nonblack" or "nonred" or "nongreen";

    private static bool IsKnownColorList(string phrase) =>
        phrase.Split(" or ", StringSplitOptions.TrimEntries).All(IsColorWord);

    private static bool IsKnownTerm(string term)
    {
        if (term is "multicolored" or "colorless" or "monocolored" or "historic" or "legendary" or "nonlegendary"
            or "kicked" or "outlaw" or "permanent" or "noncreature" or "prepared" or "adventure" or "flash"
            or "convoke" or "cascade" or "one or more colors" or "creature with adventure")
            return true;
        if (CardTypeNames.Contains(term, StringComparer.Ordinal)) return true;
        if (IsColorWord(term) || IsKnownColorList(term)) return true;
        if (term.Length > 0 && char.IsUpper(term[0]) && KnownSubtypes.Contains(term)) return true;
        if (term.Length > 0 && char.IsUpper(term[0]) && PermanentSubject.CreatureTypeNoun(term) is not null) return true;
        return false;
    }

    private static bool IsKnownNormalized(string phrase)
    {
        if (phrase.Length == 0) return false;
        if (IsKnownTerm(phrase)) return true;
        if (ManaValue().IsMatch(phrase) || Power().IsMatch(phrase)) return true;
        if (phrase == "mana cost contains {X}") return true;
        if (BothColors().IsMatch(phrase)) return true;
        if (ColorAndRest().Match(phrase) is { Success: true } colored && IsKnownNormalized(colored.Groups["rest"].Value)) return true;
        if (PrefixAndRest().Match(phrase) is { Success: true } prefixed && IsKnownNormalized(prefixed.Groups["rest"].Value)) return true;
        if (phrase.EndsWith(" permanent", StringComparison.Ordinal) && IsKnownNormalized(phrase[..^" permanent".Length])) return true;
        if (phrase.EndsWith(" creature", StringComparison.Ordinal) && IsKnownNormalized(phrase[..^" creature".Length])) return true;
        if (phrase.Contains(" or ", StringComparison.Ordinal))
            return phrase.Split(" or ", StringSplitOptions.TrimEntries).All(part => IsKnownTerm(part) || part is "a" or "an"
                || IsKnownNormalized(part));
        return false;
    }

    internal static bool IsKnown(string phrase) => IsKnownNormalized(Normalize(phrase));

    internal static int? CountThisTurn(MatchState state, PlayerId caster, string phrase, int turn)
    {
        var normalized = Normalize(phrase);
        return normalized switch
        {
            "instant or sorcery" => SpellCastCounts.InstantOrSorceryOfPlayer(state, caster, turn),
            "enchantment" => SpellCastCounts.CategoryOfPlayer(state, caster, "enchantment", turn),
            "mana cost contains {X}" => SpellCastCounts.CategoryOfPlayer(state, caster, "mana cost contains {X}", turn),
            "artifact" => SpellCastCounts.ArtifactOfPlayer(state, caster, turn),
            _ => null,
        };
    }

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { } card) return false;
        var definition = context.State.Cards.GetDefinition(spell);
        return Matches(context, spell, card, definition, Filter);
    }

    internal static bool Matches(EffectContext context, CardInstanceId spell, CardInstance card,
        CardDefinition definition, string phrase)
    {
        phrase = Normalize(phrase);
        var colors = MagicRules.CurrentColorSymbols(context.State, spell)
            .Select(symbol => MagicKeywords.ProtectionColors.SymbolToName(symbol)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (ManaValue().Match(phrase) is { Success: true } value)
        {
            var threshold = int.Parse(value.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var actual = MagicPermanentManaValue.OfDefinition(definition);
            return value.Groups["dir"].Value == "greater" ? actual >= threshold : actual <= threshold;
        }
        if (Power().Match(phrase) is { Success: true } power)
        {
            var threshold = int.Parse(power.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            return power.Groups["dir"].Value switch
            {
                "greater" => definition.Stats.Power >= threshold,
                "less" => definition.Stats.Power <= threshold,
                _ => definition.Stats.Power == threshold,
            };
        }
        if (phrase == "mana cost contains {X}")
            return definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
        if (BothColors().Match(phrase) is { Success: true } both)
            return colors.Contains(both.Groups["a"].Value, StringComparer.OrdinalIgnoreCase)
                && colors.Contains(both.Groups["b"].Value, StringComparer.OrdinalIgnoreCase);
        if (ColorAndRest().Match(phrase) is { Success: true } colored)
            return MatchesColors(colors, colored.Groups["colors"].Value)
                && Matches(context, spell, card, definition, colored.Groups["rest"].Value);
        if (PrefixAndRest().Match(phrase) is { Success: true } prefixed)
            return Matches(context, spell, card, definition, prefixed.Groups["prefix"].Value)
                && Matches(context, spell, card, definition, prefixed.Groups["rest"].Value);
        if (phrase.EndsWith(" permanent", StringComparison.Ordinal))
            return MagicCardTypes.IsPermanent(definition.Types)
                && Matches(context, spell, card, definition, phrase[..^" permanent".Length]);
        if (phrase.EndsWith(" creature", StringComparison.Ordinal))
            return definition.HasType(MagicCardTypes.Creature)
                && Matches(context, spell, card, definition, phrase[..^" creature".Length]);
        if (phrase.Contains(" or ", StringComparison.Ordinal))
            return phrase.Split(" or ", StringSplitOptions.TrimEntries)
                .Any(part => part is "a" or "an" || Matches(context, spell, card, definition, part));
        var key = phrase.ToLowerInvariant();
        return key switch
        {
            "multicolored" => colors.Length > 1,
            "colorless" => colors.Length == 0,
            "monocolored" => colors.Length == 1,
            "one or more colors" => colors.Length > 0,
            "historic" => definition.HasType(MagicCardTypes.Artifact) || definition.HasType("Legendary") || definition.HasType("Saga"),
            "legendary" => definition.HasType("Legendary"),
            "nonlegendary" => !definition.HasType("Legendary"),
            "outlaw" => PermanentSubject.OutlawTypes.Any(type => definition.HasType(type)),
            "kicked" => context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell) is { } cast
                && Kicker.IsKicked(cast.Resolution.ChosenModes) && !Bargain.IsChosen(cast.Resolution.ChosenModes),
            "prepared" => card.Tags.Any(tag => tag.StartsWith(PrepareSpells.CopyTagPrefix, StringComparison.Ordinal)),
            "adventure" => card.Tags.Contains(Adventure.CastTag),
            "creature with adventure" => definition.HasType(MagicCardTypes.Creature)
                && !card.Tags.Contains(Adventure.CastTag)
                && Adventure.IsAdventurer(definition.Name, definition.Types, definition.SetCode, definition.CollectorNumber),
            "flash" => definition.HasKeyword(MagicKeywords.Flash) || FlashPayCast.IsLine(definition.OracleText, definition.Name)
                || definition.OracleText.Split('$').Any(field => field.TrimStart().StartsWith("Flash ", StringComparison.Ordinal)
                    || field.TrimStart().StartsWith("Flash(", StringComparison.Ordinal)
                    || field.TrimStart().StartsWith("Flash (", StringComparison.Ordinal)
                    || field.Trim() == "Flash"),
            "convoke" => Convoke.KindOf(definition) == Convoke.Kind.Convoke,
            "cascade" => definition.OracleText.Split('$').Any(field => Cascade.IsLine(field.Trim())),
            "permanent" => MagicCardTypes.IsPermanent(definition.Types),
            "noncreature" => !definition.HasType(MagicCardTypes.Creature),
            _ when IsColorWord(phrase) => MatchesColor(colors, phrase),
            _ when IsKnownColorList(phrase) => MatchesColors(colors, phrase),
            _ when CardTypeNames.Contains(phrase, StringComparer.Ordinal) => definition.HasType(phrase[..1].ToUpperInvariant() + phrase[1..]),
            _ => IsSubtypeMatch(definition, phrase),
        };
    }

    private static bool IsSubtypeMatch(CardDefinition definition, string word) =>
        definition.Types.Any(type => type.Split(' ').Contains(word, StringComparer.OrdinalIgnoreCase))
        || CountSubtypePermanents.HasSubtype(definition, word);

    private static bool MatchesColor(IEnumerable<string> colors, string word)
    {
        if (word == "colorless") return !colors.Any();
        if (word.StartsWith("non", StringComparison.Ordinal))
            return !colors.Contains(word[3..], StringComparer.OrdinalIgnoreCase);
        return colors.Contains(word, StringComparer.OrdinalIgnoreCase);
    }

    private static bool MatchesColors(IEnumerable<string> colors, string phrase)
    {
        var list = colors.ToArray();
        var parts = phrase.Split(" or ", StringSplitOptions.TrimEntries);
        if (parts.All(part => !part.StartsWith("non", StringComparison.Ordinal)))
            return parts.Any(part => MatchesColor(list, part));
        if (parts.All(part => part.StartsWith("non", StringComparison.Ordinal)))
            return parts.All(part => MatchesColor(list, part));
        return false;
    }
}

/// <summary>
/// "your second spell each turn" / "their first noncreature spell each turn": the cast spell is the caster's Nth (noncreature)
/// spell this turn, counted per player in <see cref="SpellCastCounts"/> as the cast is recorded (CR 603.2).
/// </summary>
internal sealed record CastOrdinalCondition(bool Noncreature, int Nth, string? Filter = null) : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"the caster's spell number {Nth}{(Noncreature ? " (noncreature)" : "")}{(Filter is { } filter ? $" ({filter})" : "")} this turn";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { } cast) return false;
        if (Filter is not null)
        {
            if (CastSpellFilterCondition.CountThisTurn(context.State, cast.Controller, Filter, context.State.TurnNumber) != Nth) return false;
            var definition = context.State.Cards.GetDefinition(spell);
            return CastSpellFilterCondition.Matches(context, spell, cast, definition, Filter);
        }
        return (!Noncreature || !MagicRules.HasCurrentType(context.State, spell, MagicCardTypes.Creature))
            && SpellCastCounts.OfPlayer(context.State, cast.Controller, Noncreature, context.State.TurnNumber) == Nth;
    }
}

/// <summary>The spell was cast during an opponent's turn.</summary>
internal sealed class OpponentTurnCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "it is an opponent's turn";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) => !context.State.IsActivePlayer(context.Controller);
}

/// <summary>The cast spell has this color now (CR 105.2): "Whenever a player casts a red spell".</summary>
internal sealed class CastSpellColorCondition(string color) : IEventAwareCondition
{
    internal string Color { get; } = color;
    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell, ..] && context.State.Cards.TryGet(spell) is not null
        && MagicRules.CurrentColorSymbols(context.State, spell).Any(symbol =>
            MagicKeywords.ProtectionColors.SymbolToName(symbol).Equals(Color, StringComparison.OrdinalIgnoreCase));

    public string Describe() => $"a {Color} spell was cast";
}

/// <summary>"Whenever &lt;this&gt; blocks": the source is one of the creatures that became blockers (CR 509.1, 603.2).</summary>
/// <summary>"Whenever you cast a spell of the chosen type" (Reflections of Littjara): the cast
/// spell's types include the creature type this permanent chose as it entered (CR 205, 601.2c).
/// <paramref name="requireCreature"/> is the printed "creature spell" kind (Vanquisher's Banner).</summary>
internal sealed class CastSpellChosenTypeCondition(bool requireCreature = false) : IEventAwareCondition
{
    internal bool RequireCreature { get; } = requireCreature;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => RequireCreature ? "a creature spell of the chosen type was cast" : "a spell of the chosen type was cast";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell, ..] && context.State.Cards.TryGet(spell) is not null
        && (!RequireCreature || context.State.Cards.GetDefinition(spell).HasType(MagicCardTypes.Creature))
        && CreatureTypeChoice.Of(context.State, context.Resolution.Source) is { } chosen
        && CountSubtypePermanents.HasSubtype(context.State.Cards.GetDefinition(spell), chosen);
}

internal sealed class SelfBlockCondition : ICondition, IEventAwareCondition
{
    internal SelfBlockCondition(string? partner = null, bool attached = false)
    {
        Partner = partner;
        Attached = attached;
    }

    /// <summary>Normalized description of the blocked creature, or null for any.</summary>
    internal string? Partner { get; }
    internal bool Attached { get; }

    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> blockers)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return false;
        var subject = Attached ? source.AttachedTo : source.Id;
        return subject is { IsValid: true } && blockers.Contains(subject.Value)
            && context.State.Cards.TryGet(subject.Value) is { Zone.Kind: ZoneKind.Battlefield } participant
            && CombatPartnerTriggers.PartnerMatches(context.State, participant, context.Controller, Partner);
    }
    public string Describe() => Attached ? "the equipped or enchanted creature blocks" : "this creature blocked";
}

/// <summary>
/// "Whenever &lt;this&gt; blocks a creature with flying": the source became a blocker and blocks an attacker that has the
/// keyword (CR 509.1, 603.2).
/// </summary>
internal sealed class SelfBlocksKeywordCondition(string keyword) : IEventAwareCondition
{
    internal string Keyword { get; } = keyword;
    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> blockers) =>
        blockers.Contains(context.Resolution.Source)
        && context.State.Cards.TryGet(context.Resolution.Source) is { } blocker
        && blocker.BlockedBy.Any(attacker => context.State.Cards.TryGet(attacker) is { IsAttacking: true } blocked
            && MagicRules.HasBlockingKeyword(context.State, blocked, Keyword));

    public string Describe() => $"this creature blocked a creature with {Keyword}";
}

/// <summary>"Whenever &lt;this&gt; blocks, &lt;exact body&gt;." and "Whenever &lt;this&gt; blocks a creature with &lt;keyword&gt;, ...".</summary>
internal static class ExactSelfBlockTrigger
{
    private static readonly string[] Subjects = ["this creature"];

    internal static readonly string[] Keywords =
        [MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.Trample, MagicKeywords.Haste, MagicKeywords.Vigilance];

    // The card's name, a legendary creature's short name, and "this creature".
    private static IEnumerable<string> SubjectsOf(string name) =>
        name.Contains(',') ? Subjects.Prepend(name[..name.IndexOf(',')]).Prepend(name) : Subjects.Prepend(name);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnBlocks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true }
        && (ability.Conditions is [SelfBlockCondition { Partner: null, Attached: false }]
                ? SubjectsOf(definition.Name).Select(subject => $"Whenever {subject} blocks, ")
                    .FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal))
                : ability.Conditions is [SelfBlocksKeywordCondition { Keyword: var keyword }]
                    ? SubjectsOf(definition.Name).Select(subject => $"Whenever {subject} blocks a creature with {keyword}, ")
                        .FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal))
                    : null) is { } header
        && ExactTriggerBody.Matches(ability.Text[header.Length..], definition.Name, ability.Effects);
}

/// <summary>
/// The zone the cast spell was cast from (CR 601.2a): "from your graveyard", "from exile", "from your hand", "from anywhere other
/// than your hand". MagicRules.CompleteSpellCast tags the spell with its origin (CastFromTag) as it becomes cast.
/// </summary>
internal sealed class CastFromCondition(string zone) : IEventAwareCondition
{
    internal const string TagPrefix = "magic.cast-from:";
    internal string Zone { get; } = zone;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a spell was cast from {Zone}";

    internal static ZoneKind? Origin(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
        && Enum.TryParse<ZoneKind>(tag[TagPrefix.Length..], out var kind) ? kind : null;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell, ..] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack } card || Origin(card) is not { } origin) return false;
        return Zone switch
        {
            "your graveyard" or "a graveyard" => origin == ZoneKind.Graveyard,
            "exile" => origin == ZoneKind.Exile,
            "your hand" or "their hand" => origin == ZoneKind.Hand,
            "your library" => origin == ZoneKind.Library,
            _ => origin != ZoneKind.Hand,
        };
    }
}
