// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One printed mode of a modal instant or sorcery, with the characteristics it is cast with.</summary>
/// <param name="Index">The printed position, zero-based.</param>
/// <param name="Label">The printed mode sentence.</param>
/// <param name="Definition">The card's characteristics with this mode selected (same id, name, cost and colours).</param>
/// <param name="Ability">The mode's complete spell program: the card's mana cost, the mode's targets and effects.</param>
internal sealed record ModalSpellMode(int Index, string Label, CardDefinition Definition, ActivatedAbility Ability)
{
    internal string Choice => ModalSpells.ChoicePrefix + Index.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// "Choose one —" instants and sorceries (CR 700.2): the mode is chosen while the spell is cast (CR 601.2b), before its
/// targets, and only the chosen mode's program goes on the stack. A card is modal here only when every printed mode reads
/// as a complete spell on its own; otherwise it stays unread as before.
/// </summary>
/// <remarks>
/// The cast uses the same selected-program contract as split cards: <c>PlayCardAction.ChosenModes</c> names the mode, the
/// rules module swaps in the mode's definition, and target specs and the stacked program come from that mode. The stack
/// entry restores through the mode's ability id (<c>&lt;card&gt;:mode:&lt;n&gt;</c>) and printed sentence.
/// </remarks>
internal static partial class ModalSpells
{
    internal const string SelectedModeKey = "magic.modal.selected-mode";
    internal const string ChoicePrefix = "magic.mode:";
    private const string ModeIdInfix = ":mode:";

    [GeneratedRegex(@"\AChoose (?<count>one|two|three|four)(?<or> or both| or more)? ?(?:\u2014|--|-|&mdash;?|\ufffd)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex HeadLine();

    [GeneratedRegex(@"\AChoose (?<count>one|two|three|four)(?<or> or both| or more)? ?(?:\u2014|--|-|&mdash;?| {2,}) ?(?<modes>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex InlineHead();

    [GeneratedRegex(@"\AChoose (?<count>one|two|three|four)\. You may choose the same mode more than once\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex RepeatsHead();

    // "Choose one. If you control a commander as you cast this spell, you may choose both (instead)."
    [GeneratedRegex(@"\AChoose one\. If you control a commander as you cast this spell, you may choose both(?: instead)?\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CommanderHead();

    // "Choose one. If this spell was cast using teamwork, choose both instead."
    [GeneratedRegex(@"\AChoose one\. If this spell was cast using teamwork, choose both instead\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TeamworkHead();

    // "Choose one. If you control a Wizard as you cast this spell, you may choose two instead." (Flame of Anor)
    [GeneratedRegex(@"\AChoose one\. If you control a Wizard as you cast this spell, you may choose two instead\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex WizardHead();

    /// <summary>How many modes a modal spell chooses (CR 700.2b): an exact count, a range, or a count with repeats.</summary>
    internal sealed record ModalSpec(int Min, int Max, bool Repeats)
    {
        internal bool IsSingle => Min == 1 && EffectiveBaseMax == 1 && !Repeats;

        /// <summary>Entwine (CR 702.42): paying the entwine cost chooses every mode; Max is widened to the mode count.</summary>
        internal MagicMana.ManaCost? EntwineCost { get; init; }

        /// <summary>Escalate (CR 702.121): each mode beyond the first pays this cost again.</summary>
        internal MagicMana.ManaCost? EscalateCost { get; init; }

        /// <summary>The printed choice maximum before entwine widening (-1: the printed maximum itself).</summary>
        internal int BaseMax { get; init; } = -1;

        /// <summary>"If you control a commander as you cast this spell, you may choose both": choosing past
        /// the printed number needs a commander under the caster's control at casting.</summary>
        internal bool CommanderBoth { get; init; }

        /// <summary>"If this spell was cast using teamwork, choose both instead": choosing past the printed
        /// number needs the teamwork announcement.</summary>
        internal bool TeamworkBoth { get; init; }

        /// <summary>"If you control a Wizard as you cast this spell, you may choose two instead": choosing
        /// past the printed number needs a Wizard under the caster's control at casting.</summary>
        internal bool WizardBoth { get; init; }

        internal int EffectiveBaseMax => BaseMax >= 0 ? BaseMax : Max;

        internal bool Allows(IReadOnlyList<int> indices) =>
            indices.Count >= Min && indices.Count <= Max && (Repeats || indices.Distinct().Count() == indices.Count);
    }

    internal const string EntwineChoice = "magic.entwine";

    [GeneratedRegex(@"\AEntwine (?<cost>(?:\{(?:\d{1,2}|[WUBRGCS])\})+)", RegexOptions.CultureInvariant)]
    private static partial Regex EntwineLine();

    /// <summary>The printed entwine cost of a modal definition, or null.</summary>
    internal static MagicMana.ManaCost? EntwineOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (EntwineLine().Match(field.Trim()) is { Success: true } match)
                return BracedCost(match.Groups["cost"].Value);
        return null;
    }

    [GeneratedRegex(@"\AEscalate (?<cost>(?:\{(?:\d{1,2}|[WUBRGCS])\})+)", RegexOptions.CultureInvariant)]
    private static partial Regex EscalateLine();

    /// <summary>The printed escalate cost of a modal definition, or null.</summary>
    internal static MagicMana.ManaCost? EscalateOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (EscalateLine().Match(field.Trim()) is { Success: true } match)
                return BracedCost(match.Groups["cost"].Value);
        return null;
    }

    private static MagicMana.ManaCost BracedCost(string symbols)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        var snow = 0;
        foreach (Match symbol in Regex.Matches(symbols, @"\{(\d{1,2}|[WUBRGCS])\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
            else if (text == "S") snow++;
            else colors.Add(text[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return new MagicMana.ManaCost(generic, colors, snow);
    }

    private static ModalSpec SpecOf(string count, string or, int modes, bool repeats) =>
        (count, or) switch
        {
            (_, " or both") => new(1, modes, false),
            (_, " or more") => new(1, modes, false),
            ("one", _) => new(1, 1, repeats),
            ("two", _) => new(2, 2, repeats),
            ("three", _) => new(3, 3, repeats),
            ("four", _) => new(4, 4, repeats),
            _ => new(0, 0, false),
        };

    [GeneratedRegex(@"\bX\b", RegexOptions.CultureInvariant)]
    private static partial Regex VariableX();

    [GeneratedRegex(@"\A(?<name>[A-Z][A-Za-z0-9',!-]*(?: [A-Za-z0-9',!-]+){0,5}) (?:\u2014|--) (?<body>[A-Z].+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ModeName();

    // Spree (CR 702.172): "+ {cost} -- " before each mode sentence; the cost is paid for each additional mode beyond the first.
    [GeneratedRegex(@"\A\+ (?<cost>(?:\{[0-9WUBRGCS]+\}\s*)+)--\s*(?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpreeMode();

    // A named mode ("Fight the Current — Return target ...") is its sentence; the name has no rules meaning (CR 700.2i).
    // The older wording "... creature and it can't be regenerated." is the same instruction as "... creature. It can't be
    // regenerated." (CR 701.19c).
    private static string Normalized(string mode)
    {
        if (SpreeMode().Match(mode) is { Success: true } spree) mode = spree.Groups["body"].Value;
        else if (ModeName().Match(mode) is { Success: true } named) mode = named.Groups["body"].Value;
        const string oldRegeneration = " and it can't be regenerated.";
        if (mode.EndsWith(oldRegeneration, StringComparison.Ordinal))
            mode = mode[..^oldRegeneration.Length].TrimEnd(',') + ". It can't be regenerated.";
        return mode;
    }

    // The mode lines of a spree text: the Spree keyword line may print first (this catalogue) or last.
    private static string[] ModeLines(string[] lines) =>
        lines[0].StartsWith("Spree", StringComparison.Ordinal) ? lines[1..]
            : lines[^1].StartsWith("Spree", StringComparison.Ordinal) ? lines[..^1] : lines;

    private static string ModeLine(string line)
    {
        var text = line.TrimStart('\u2022', '*', '-', ' ', '\u00a0', '\ufffd').Trim();
        foreach (var entity in new[] { "&amp;bull;", "&bull;", "&#8226;" })
        {
            if (!text.StartsWith(entity, StringComparison.Ordinal)) continue;
            text = text[entity.Length..].TrimStart();
            break;
        }
        return text;
    }

    /// <summary>The printed mode sentences of a "Choose one" text, or null when the text is not only that.</summary>
    internal static IReadOnlyList<string>? ModeTexts(string oracleText, string name = "") =>
        ModeTextsWithSpec(oracleText, name)?.Modes;

    /// <summary>The printed mode sentences of a modal text with its choice spec, or null when the text is not only that.</summary>
    internal static (IReadOnlyList<string> Modes, ModalSpec Spec)? ModeTextsWithSpec(string oracleText, string name = "")
    {
        var allLines = oracleText.Split('$').Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
        // Entwine is a cost line, not a mode: take it out before the mode parse and widen the spec below.
        var entwineCost = EntwineOf(new CardDefinition { Id = "", Name = "", OracleText = oracleText });
        var lines = entwineCost is null ? allLines : allLines.Where(line => !EntwineLine().IsMatch(line)).ToArray();
        // Escalate is a cost line too, not a mode: take it out before the mode parse (it may print first or last).
        var escalateCost = EscalateOf(new CardDefinition { Id = "", Name = "", OracleText = oracleText });
        if (escalateCost is not null) lines = lines.Where(line => !EscalateLine().IsMatch(line)).ToArray();
        // A keyword or cost line above the choice (Teamwork, Convoke, Split second, "costs {2} less to cast if ...") belongs to
        // the cast, it is no mode. The loader reads such a card without it, so a match that stopped here offered no mode at all.
        while (lines.Length > 1 && (SplitSecond.IsLine(lines[0]) || Flashback.IsOtherZoneField(lines[0], name))) lines = lines[1..];
        // A leading parenthetical rules reminder (e.g. "({C} represents colorless mana.)") is not a mode.
        while (lines.Length > 1 && lines[0].StartsWith('(') && lines[0].EndsWith(')')) lines = lines[1..];
        if (lines.Length == 0) return null;
        var modes = new List<string>();
        ModalSpec? spec = null;
        if (HeadLine().Match(lines[0]) is { Success: true } head)
        {
            if (lines.Length < 3) return null;
            foreach (var line in lines[1..])
            {
                // A trailing keyword field (Cycling, flashback, ...) is the card's own, not a mode.
                if (Flashback.IsOtherZoneField(line)) continue;
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = SpecOf(head.Groups["count"].Value, head.Groups["or"].Value, modes.Count, repeats: false);
        }
        else if (RepeatsHead().Match(lines[0]) is { Success: true } repeats)
        {
            if (lines.Length < 3) return null;
            foreach (var line in lines[1..])
            {
                if (Flashback.IsOtherZoneField(line)) continue;
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = SpecOf(repeats.Groups["count"].Value, "", modes.Count, repeats: true);
        }
        else if (CommanderHead().Match(lines[0]) is { Success: true })
        {
            if (lines.Length < 3) return null;
            foreach (var line in lines[1..])
            {
                if (Flashback.IsOtherZoneField(line)) continue;
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = new ModalSpec(1, modes.Count, false) { BaseMax = 1, CommanderBoth = true };
        }
        else if (TeamworkHead().Match(lines[0]) is { Success: true })
        {
            if (lines.Length < 3) return null;
            foreach (var line in lines[1..])
            {
                if (Flashback.IsOtherZoneField(line)) continue;
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = new ModalSpec(1, modes.Count, false) { BaseMax = 1, TeamworkBoth = true };
        }
        else if (WizardHead().Match(lines[0]) is { Success: true })
        {
            if (lines.Length < 3) return null;
            foreach (var line in lines[1..])
            {
                if (Flashback.IsOtherZoneField(line)) continue;
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = new ModalSpec(1, modes.Count, false) { BaseMax = 1, WizardBoth = true };
        }
        else if (lines.Length >= 3 && (lines[0].StartsWith("Spree", StringComparison.Ordinal) || lines[^1].StartsWith("Spree", StringComparison.Ordinal))
            && ModeLines(lines).All(line => SpreeMode().IsMatch(ModeLine(line))))
        {
            // Spree (CR 702.172): choose one or more modes; each mode beyond the first costs its printed additional cost.
            foreach (var line in ModeLines(lines))
            {
                var text = ModeLine(line);
                if (text.Length == 0) return null;
                modes.Add(text);
            }
            spec = new ModalSpec(1, modes.Count, false);
        }
        else if (lines.Length == 1 && InlineHead().Match(lines[0]) is { Success: true } inline)
        {
            // Semicolons separate the modes in the old inline wording ("Choose one - Destroy target artifact.;
            // Creatures ...", "Choose two - Prevent ...; Target player ...; or Target creature ..."). An
            // "and/or " / "or " joiner belongs to the separator, not to the next mode.
            var parts = Regex.Split(inline.Groups["modes"].Value,
                    @";\s*(?:(?:and/or|or)\s+)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                .Select(part => part.Trim()).ToArray();
            if (parts.Length < 2) return null;
            foreach (var part in parts)
            {
                if (part.Length == 0) return null;
                var text = char.ToUpperInvariant(part[0]) + part[1..];
                modes.Add(text.EndsWith('.') ? text : text + ".");
            }
            spec = SpecOf(inline.Groups["count"].Value, inline.Groups["or"].Value, modes.Count, repeats: false);
        }
        else return null;
        if (spec is null || spec.Max == 0 || spec.Max > modes.Count) return null;
        if (entwineCost is not null)
            spec = spec with { Max = modes.Count, BaseMax = spec.Max, EntwineCost = entwineCost };
        if (escalateCost is not null)
            spec = spec with { Max = modes.Count, BaseMax = spec.Max, EscalateCost = escalateCost };
        modes = modes.Select(Normalized).ToList();
        // An announced X names no counted amount and cannot stand as a plain mode program; a counted X
        // ("where X is the number of ...") computes at resolution and can (Collision Course, Frontline Rush).
        return modes.Any(mode => VariableX().IsMatch(mode)
                && !TargetedTriggerBody.CountedDamage().IsMatch(mode) && !ModalModeBody.CountedCreatureCountPump().IsMatch(mode))
            ? null : (modes, spec);
    }

    /// <summary>The choice spec of a modal definition's text, or null when it is not a modal text.</summary>
    internal static ModalSpec? SpecOf(CardDefinition definition) => ModeTextsWithSpec(definition.OracleText, definition.Name)?.Spec;

    /// <summary>Every legal mode-index combination of a spec over this many modes, in printed order.</summary>
    internal static IReadOnlyList<int[]> Combinations(int modeCount, ModalSpec spec)
    {
        var result = new List<int[]>();
        if (spec.Repeats)
        {
            var current = new int[spec.Max];
            void Fill(int at, int start)
            {
                if (at == spec.Max) { result.Add(current.ToArray()); return; }
                for (var i = start; i < modeCount; i++) { current[at] = i; Fill(at + 1, i); }
            }
            Fill(0, 0);
            return result;
        }
        for (var size = spec.Min; size <= spec.Max; size++)
        {
            var current = new int[size];
            void Fill(int at, int start)
            {
                if (at == size) { result.Add(current.ToArray()); return; }
                for (var i = start; i < modeCount; i++) { current[at] = i; Fill(at + 1, i + 1); }
            }
            Fill(0, 0);
        }
        return result;
    }

    /// <summary>Whether every mode can stand in a combined (multi-mode) program: plain effects and deterministic target channels only.</summary>
    internal static bool CombinationsBuildable(IReadOnlyList<ModalSpellMode> modes) =>
        modes.All(mode => PlainForCombined(mode.Ability));

    private static bool PlainForCombined(ActivatedAbility ability) =>
        ability.Targets.All(spec => spec is TargetSpec or EntryPermanentTargetSpec or PlayerTargetSpec or StackTargetSpec
            || spec is UpToTargetsSpec up && up.Min == up.Max)
        && ability.Effects.All(effect => effect is EffectComponent && ModalModeBody.IsPlainCombinedEffect(effect));

    internal static bool IsModalSpell(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && !definition.Name.Contains(" // ", StringComparison.Ordinal) && !definition.Extra.ContainsKey(SelectedModeKey)
        && !HasOwnProgram(definition.Name, definition.SetCode) && ModeTexts(definition.OracleText, definition.Name) is not null;

    // Exact modal programs that already own their printings keep them.
    private static bool HasOwnProgram(string name, string edition) =>
        ElementalBlastRecipe.Candidate(name, edition) is not null || ModalExileSweepRecipe.Knows(name);

    /// <summary>Every mode as a complete program, or null when one of them does not read completely.</summary>
    internal static IReadOnlyList<ModalSpellMode>? ReadModes(CardDefinition original, MagicMana.ManaCost cost)
    {
        if (!IsModalSpell(original) || ModeTexts(original.OracleText, original.Name) is not { } texts) return null;
        var modes = new List<ModalSpellMode>();
        foreach (var text in texts)
        {
            var definition = ModeDefinition(original, modes.Count, text);
            if ((SpellInterpreter.Read(definition, cost) ?? ModalModeBody.Read(definition, cost)) is not { Effects.Count: > 0 } program
                || program.Targets.Any(target => target is DividedDamageTargetSpec)
                || program.Costs.Any(item => item is not MagicManaCost)) return null;
            var ability = new ActivatedAbility(original.Id + ModeIdInfix + modes.Count.ToString(CultureInfo.InvariantCulture),
                $"Cast {original.Name}", program.Costs, program.Targets, program.Effects, text);
            modes.Add(new ModalSpellMode(modes.Count, text, definition, ability));
        }
        return Array.AsReadOnly(modes.ToArray());
    }

    private static CardDefinition ModeDefinition(CardDefinition original, int index, string text) => new()
    {
        Id = original.Id, Name = original.Name, OracleText = text, RulesText = text, Types = original.Types,
        Keywords = original.Keywords, Tags = original.Tags, Stats = original.Stats, Costs = original.Costs,
        ManaValue = original.ManaValue, ManaColors = original.ManaColors, PrintedManaCost = original.PrintedManaCost,
        SetCode = original.SetCode, CollectorNumber = original.CollectorNumber, Rarity = original.Rarity,
        RulesVersion = original.RulesVersion, LocalizedNames = original.LocalizedNames,
        Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(original.Extra)
        {
            [SelectedModeKey] = JsonSerializer.SerializeToElement(index),
        }),
    };

    /// <summary>The card-level program: announces that a mode must be chosen before payment.</summary>
    internal static ActivatedAbility? ReadAnnouncement(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!IsModalSpell(definition)) return null;
        var price = cost ?? new MagicMana.ManaCost(0, Array.Empty<MagicColors>());
        // Every mode reads as its own program. A combination that is not plain for a combined slice is
        // simply not offered (GetModalCastActions skips its null combined program), so a partly-combinable
        // modal is castable in the combinations that build rather than refused whole.
        return ReadModes(definition, price) is { } modes && modes.Count > 1
            ? new ActivatedAbility(definition.Id + ":spell", $"Cast {definition.Name}", [new MagicManaCost(price)], [],
                [new ModalSpellAnnouncement(definition.Id)], definition.OracleText)
            : null;
    }

    /// <summary>
    /// The combined program of several chosen modes in printed order: one spell whose targets are the modes' targets
    /// concatenated, each mode's plain effects resolving against its own slice of the resolution's target lists.
    /// Null when any chosen mode is not plain for a combined program (see <see cref="CombinationsBuildable"/>).
    /// </summary>
    internal static ModalSpellMode? ReadCombined(CardDefinition original, MagicMana.ManaCost cost,
        IReadOnlyList<ModalSpellMode> modes, IReadOnlyList<int> indices)
    {
        if (indices.Count == 0 || indices.Any(i => i < 0 || i >= modes.Count)) return null;
        if (indices.Count == 1) return modes[indices[0]];
        if (!indices.All(i => PlainForCombined(modes[i].Ability))) return null;
        var targets = new List<ITargetSpec>();
        var effects = new List<IEffect>();
        var (cardOffset, stackOffset, playerOffset) = (0, 0, 0);
        foreach (var index in indices)
        {
            var mode = modes[index];
            targets.AddRange(mode.Ability.Targets);
            var (cards, stacks, players) = ChannelsOf(mode.Ability.Targets);
            effects.Add(new ModalModeSliceEffect(mode.Ability, mode.Ability.Effects,
                cardOffset, cards, stackOffset, stacks, playerOffset, players));
            cardOffset += cards; stackOffset += stacks; playerOffset += players;
        }
        var text = string.Join(" + ", indices.Select(i => modes[i].Label));
        var definition = new CardDefinition
        {
            Id = original.Id, Name = original.Name, OracleText = text, RulesText = text, Types = original.Types,
            Keywords = original.Keywords, Tags = original.Tags, Stats = original.Stats, Costs = original.Costs,
            ManaValue = original.ManaValue, ManaColors = original.ManaColors, PrintedManaCost = original.PrintedManaCost,
            SetCode = original.SetCode, CollectorNumber = original.CollectorNumber, Rarity = original.Rarity,
            RulesVersion = original.RulesVersion, LocalizedNames = original.LocalizedNames,
            Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(original.Extra)
            {
                [SelectedModeKey] = JsonSerializer.SerializeToElement(string.Join("+", indices)),
            }),
        };
        var ability = new ActivatedAbility(
            original.Id + ModeIdInfix + string.Join("+", indices.Select(i => i.ToString(CultureInfo.InvariantCulture))),
            $"Cast {original.Name}", modes[indices[0]].Ability.Costs, targets, effects, text);
        return new ModalSpellMode(indices[0], text, definition, ability);
    }

    private static (int Cards, int Stacks, int Players) ChannelsOf(IReadOnlyList<ITargetSpec> specs)
    {
        var (cards, stacks, players) = (0, 0, 0);
        foreach (var spec in specs)
            if (spec is PlayerTargetSpec) players++;
            else if (spec is StackTargetSpec) stacks++;
            else if (spec is TargetSpec target) cards += target.Count;
            else if (spec is UpToTargetsSpec { Min: var min } up && min == up.Max) cards += up.Max;
            else cards++;
        return (cards, stacks, players);
    }

    /// <summary>The oracle reading for a modal spell: nothing unread when every mode is a complete program.</summary>
    internal static OracleInterpreter.Result? ReadOracle(XmageCard card)
    {
        if (!card.Types.Contains(MagicCardTypes.Instant) && !card.Types.Contains(MagicCardTypes.Sorcery)) return null;
        if (card.Name.Contains(" // ", StringComparison.Ordinal) || HasOwnProgram(card.Name, card.SetName)
            || ModeTextsWithSpec(card.OracleText, card.Name) is not { } parsed) return null;
        var definition = new CardDefinition { Id = card.Id, Name = card.Name, OracleText = card.OracleText, Types = card.Types };
        return ReadModes(definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>())) is { } modes && modes.Count > 1
            ? new([], [], []) : null;
    }

    /// <summary>The card id and mode index of a mode ability id, or null.</summary>
    internal static (string CardId, int Index)? ParseModeId(string id) =>
        ParseModeIds(id) is { Indices: [var single] } parsed ? (parsed.CardId, single) : null;

    /// <summary>The card id and mode indices of a (possibly combined) mode ability id, or null.</summary>
    internal static (string CardId, int[] Indices)? ParseModeIds(string id)
    {
        var split = id.LastIndexOf(ModeIdInfix, StringComparison.Ordinal);
        if (split <= 0) return null;
        var parts = id[(split + ModeIdInfix.Length)..].Split('+');
        var indices = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out indices[i])) return null;
        return (id[..split], indices);
    }

    /// <summary>
    /// The additional mana for a spree cast (CR 702.172b): the printed cost of each chosen mode beyond the
    /// first (in announcement order), or null when the cast is not a multi-mode spree cast.
    /// </summary>
    internal static MagicMana.ManaCost? SpreeAdditionalCost(CardDefinition definition, IReadOnlyList<string>? choices)
    {
        if (choices is null || ChoiceIndices(choices) is not { Length: >= 2 } indices) return null;
        var costs = new List<MagicMana.ManaCost>();
        foreach (var line in definition.OracleText.Split('$').Select(line => line.Trim()))
        {
            if (SpreeMode().Match(line) is not { Success: true } mode) continue;
            var generic = 0;
            var colors = new List<MagicColors>();
            var snow = 0;
            foreach (Match symbol in Regex.Matches(mode.Groups["cost"].Value, @"\{(\d+|[WUBRGCS])\}"))
            {
                var text = symbol.Groups[1].Value;
                if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                else if (text == "S") snow++;
                else colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                });
            }
            costs.Add(new MagicMana.ManaCost(generic, colors, snow));
        }
        if (costs.Count == 0 || indices.Any(index => index < 0 || index >= costs.Count)) return null;
        var additional = indices.Skip(1).Select(index => costs[index]).ToArray();
        return new MagicMana.ManaCost(additional.Sum(cost => cost.Value),
            additional.SelectMany(cost => cost.Colors).ToArray(), additional.Sum(cost => cost.Snow));
    }

    /// <summary>An announcement that rides beside the mode choices and names no mode itself: how the spell is paid for.</summary>
    internal static bool IsBesideModes(string choice) =>
        choice is EntwineChoice or Teamwork.Choice or Sneak.Choice or AskTargets.Mode || Convoke.IsChoice(choice) || HybridMana.IsChoice(choice);

    /// <summary>The mode indices named by cast choices ("magic.mode:n"), or null when any choice is not one.</summary>
    internal static int[]? ChoiceIndices(IReadOnlyList<string> choices)
    {
        var modeChoices = choices.Where(choice => !IsBesideModes(choice)).ToArray();
        var indices = new int[modeChoices.Length];
        for (var i = 0; i < modeChoices.Length; i++)
        {
            if (!modeChoices[i].StartsWith(ChoicePrefix, StringComparison.Ordinal)
                || !int.TryParse(modeChoices[i][ChoicePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out indices[i]))
                return null;
        }
        return indices;
    }
}

/// <summary>
/// One chosen mode of a combined modal program: its plain effects resolve against a sub-resolution holding exactly
/// this mode's slice of the combined target lists, under this mode's own single-mode ability (so slot-0 effects and
/// "single damage target" guards read as printed). Only plain effects stand in a slice (see CombinationsBuildable).
/// </summary>
internal sealed class ModalModeSliceEffect : EffectComponent
{
    private readonly ActivatedAbility _modeAbility;
    private readonly IReadOnlyList<IEffect> _inner;
    private readonly int _cardOffset, _cardCount, _stackOffset, _stackCount, _playerOffset, _playerCount;

    internal ModalModeSliceEffect(ActivatedAbility modeAbility, IReadOnlyList<IEffect> inner,
        int cardOffset, int cardCount, int stackOffset, int stackCount, int playerOffset, int playerCount)
    {
        _modeAbility = modeAbility;
        _inner = inner;
        (_cardOffset, _cardCount, _stackOffset, _stackCount, _playerOffset, _playerCount) =
            (cardOffset, cardCount, stackOffset, stackCount, playerOffset, playerCount);
    }

    public override string Id => $"modal-slice:{_modeAbility.Id}@{_cardOffset}+{_stackOffset}+{_playerOffset}";

    public override string Describe() => _modeAbility.Text;

    public override void Resolve(EffectContext ctx)
    {
        var parent = ctx.Resolution;
        var sub = new AbilityResolution(parent.Id, _modeAbility, parent.Source, parent.Controller,
            Slice(parent.Targets, _cardOffset, _cardCount).Select(id => parent.IsLostTarget(id) ? default : id).ToArray(), parent.ChosenModes,
            Slice(parent.StackTargets, _stackOffset, _stackCount), Slice(parent.PlayerTargets, _playerOffset, _playerCount))
        {
            EventController = parent.EventController,
        };
        var subContext = new EffectContext(ctx.State, ctx.Controller, sub, ctx.Runtime);
        foreach (var effect in _inner)
            ((EffectComponent)effect).Resolve(subContext);
        foreach (var line in sub.Log) ctx.Log(line);
    }

    private static IReadOnlyList<T> Slice<T>(IReadOnlyList<T> values, int offset, int count) =>
        values.Skip(offset).Take(count).ToArray();
}

/// <summary>The modal card's own spell program: it is never resolved, a mode is stacked instead.</summary>
internal sealed class ModalSpellAnnouncement(string cardId) : EffectComponent
{
    public override string Id => cardId + ":choose-one";
    public override string Describe() => "choose one mode";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("A modal spell must announce its mode before payment.");
}

/// <summary>
/// One mode sentence the spell reader does not know but the anchored activation and trigger body readers do ("Target
/// creature gains indestructible until end of turn.", "Return target artifact to its owner's hand."), plus a few
/// common mode-only shapes. Only used for the modes of a modal spell, so the exact single-spell recipes keep their texts.
/// </summary>
internal static partial class ModalModeBody
{
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d{1,2}) damage to target player or planeswalker\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerOrPlaneswalkerDamage();

    [GeneratedRegex(@"\A(?<verb>Destroy|Exile) target creature with (?<stat>power|toughness) (?<n>\d{1,2}) or (?<dir>greater|less)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex StatFilteredRemoval();

    [GeneratedRegex(@"\AEach creature deals (?<n>\d+) damage to its controller\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachCreatureControllerDamage();

    [GeneratedRegex(@"\ASeek a nonland permanent card with mana value (?<n>\d+) or less\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SeekManaValue();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d{1,2}) damage to each creature with flying\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FlyingCreatureDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d{1,2}) damage to each creature and planeswalker(?<opponents> your opponents control)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureAndPlaneswalkerDamage();

    [GeneratedRegex(@"\AGain control of target nonland permanent with (?:converted mana cost|mana value) (?<n>\d{1,2}) or less\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex GainControlLowManaValue();

    [GeneratedRegex(@"\A(?<who>This spell|.+?) deals (?<n>\d{1,2}) damage to target attacking creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttackingCreatureDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to the number of lands you control to target creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LandCountDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to the number of creatures you control to target creature or planeswalker\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureCountDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to the greatest power among creatures you control to target creature an opponent controls\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex GreatestPowerDamage();

    [GeneratedRegex(@"\A(?<who>This spell|.+?) deals (?<n>\d{1,2}) damage to target creature with flying\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex FlyingTargetDamage();

    [GeneratedRegex(@"\ATarget creature gets \+X/\+X until end of turn, where X is the number of creatures you control\.\z", RegexOptions.CultureInvariant)]
    internal static partial Regex CountedCreatureCountPump();

    [GeneratedRegex(@"\A(?<verb>Counter target spell|Destroy target creature) with (?:converted mana cost|mana value) less than or equal to the number of cards in its controller's graveyard\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrownReach();

    private static readonly string[] Colors = ["white", "blue", "black", "red", "green"];

    private static TargetSpec OwnGraveyardTarget(string label) => new($"target {label} card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card && card.Owner == chooser && !card.IsToken
            && (label == "permanent"
                ? state.Cards.GetDefinition(id).Types.Any(t => t is MagicCardTypes.Artifact or MagicCardTypes.Creature
                    or MagicCardTypes.Enchantment or MagicCardTypes.Land or MagicCardTypes.Planeswalker or MagicCardTypes.Battle)
                : state.Cards.GetDefinition(id).HasType(MagicCardTypes.Enchantment)));

    internal static ICardAbility? Read(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        var text = definition.OracleText.Trim();
        if (text.Length < 2 || text.Contains('$')) return null;
        if (Body(definition.Name, text) is not var (targets, effects) || effects.Count == 0 || targets.Count > 2) return null;
        return new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
            targets, effects, definition.OracleText);
    }

    private static (IReadOnlyList<ITargetSpec>, IReadOnlyList<IEffect>)? Body(string name, string text)
    {
        // "Creatures without flying can't block this turn." (Falter's mode shape in Destructive Tampering).
        if (text is "Creatures without flying can't block this turn." or "Creature without flying can't block this turn.")
            return ([], [new GroundBlockRestrictionEffect()]);
        // "Put five charge counters on target Spacecraft or Planet you control." (Drill Too Deep).
        // Spacecraft/Planet are artifact subtypes, outside the creature-subtype vocabulary the
        // subtype reader consults, so the words are read off the current type symbols directly.
        if (text == "Put five charge counters on target Spacecraft or Planet you control.")
            return ([new TargetSpec("target Spacecraft or Planet you control", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
                && MagicRules.CurrentTypeSymbols(state, id).Any(entry => entry.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(word => word.Equals("Spacecraft", StringComparison.OrdinalIgnoreCase)
                        || word.Equals("Planet", StringComparison.OrdinalIgnoreCase))))],
                [new AddCounterEffect("charge", 5)]);
        // "Exile the top three cards of your library. You may play them this turn." (Jeska's Will).
        if (ImpulseExileEffect.Read(text) is { } impulse)
            return ([], [impulse]);
        // "Seek a nonland permanent card with mana value 3 or less." (Sune's Intervention).
        if (SeekManaValue().Match(text) is { Success: true } seek
            && int.TryParse(seek.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seekMax))
            return ([], [new SeekNonlandManaValueEffect(seekMax)]);
        // "Each creature deals 1 damage to its controller." (Rakdos Charm).
        if (EachCreatureControllerDamage().Match(text) is { Success: true } sweep
            && int.TryParse(sweep.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sweepDamage) && sweepDamage > 0)
            return ([], [new EachCreatureDamageToControllerEffect(sweepDamage)]);
        // "Draw cards equal to the greatest power among non-Human creatures you control." (Return of the Wildspeaker).
        if (text == "Draw cards equal to the greatest power among non-Human creatures you control.")
            return ([], [new DrawCardsEffect(new GreatestPowerAmongNonHumanControlledCreatures())]);
        // "Until end of turn, lands you control become 2/2 creatures that are still lands." (Rude Awakening).
        if (text == "Until end of turn, lands you control become 2/2 creatures that are still lands.")
            return ([], [new AnimateLandsYouControlEffect(new SelfAnimation.Animation(2, 2,
                Array.Empty<string>(), Array.Empty<string>(), false, Array.Empty<string>()))]);
        // "Distribute two +1/+1 counters among one or two target creatures." (Abzan Charm).
        if (text == "Distribute two +1/+1 counters among one or two target creatures.")
            return ([new DividedCountersAmongSpec(MagicCounters.PlusOnePlusOne, 2, 2, MagicTargets.Creature)],
                [new DividedCountersAmongEffect(MagicCounters.PlusOnePlusOne, 2)]);
        // "Creatures don't untap during target player's next untap step." (Blinding Beam).
        if (text == "Creatures don't untap during target player's next untap step.")
            return ([new PlayerTargetSpec()], [new SkipTargetPlayerCreaturesUntapEffect()]);
        // "Put up to two creature cards from your hand onto the battlefield." (Tooth and Nail).
        if (text == "Put up to two creature cards from your hand onto the battlefield.")
            return ([], [new PutUpToTwoCreatureCardsFromHandEffect()]);
        // "Return two target creature cards that share a creature type from your graveyard to your hand."
        // (Raise the Draugr, Return from Extinction, Unbury).
        if (text == "Return two target creature cards that share a creature type from your graveyard to your hand.")
            return ([new GraveyardHandReturnTargets(CreaturesOnly: true, MinimumTargets: 2, MaximumTargets: 2, ShareCreatureType: true)],
                [new EachTargetEffect(2, [new ReturnToHandEffect { ToController = true }])]);
        // "The owner of target nonland permanent puts it on the top or bottom of their library." (Run Ashore,
        // Riverwalk Technique: "puts it on their choice of the top or bottom").
        if (text is "The owner of target nonland permanent puts it on the top or bottom of their library."
            or "The owner of target nonland permanent puts it on their choice of the top or bottom of their library.")
            return ([new TargetSpec("target nonland permanent", (state, _, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id))
                && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))],
                [new OwnerPutsOnTopOrBottomEffect()]);
        // "Draw cards equal to the greatest power among creatures you control. You lose life equal to the
        // number of cards drawn this way." (Rise of the Deathbringer).
        if (text == "Draw cards equal to the greatest power among creatures you control. You lose life equal to the number of cards drawn this way.")
            return ([], [new DrawCardsThenLoseLifeEffect(new GreatestPowerAmongControlledCreatures())]);
        // "Each player discards all the cards in their hand, then draws that many cards." (Incendiary Command).
        if (text == "Each player discards all the cards in their hand, then draws that many cards.")
            return ([], [new HandWheelEffect(HandWheelDraw.SameAsOwn)]);
        // "Two target creatures each get +2/+0 and gain trample until end of turn." (Invigorated Rampage).
        if (text == "Two target creatures each get +2/+0 and gain trample until end of turn.")
        {
            var slot = MultiTargetGroup.Group(MagicTargets.Creature);
            return ([slot, slot], [new EachTargetEffect(2,
                [new ModifyStatsEffect(2, 0, "until end of turn"),
                 new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample)])]);
        }
        // "Double target creature's power and toughness until end of turn." (Epic Fight).
        if (text == "Double target creature's power and toughness until end of turn.")
            return ([MagicTargets.Creature], [new DoubleTargetPowerToughnessUntilEndOfTurnEffect()]);
        // "Counter target spell that targets you." (Dawn Charm).
        if (text == "Counter target spell that targets you.")
            return ([new StackTargetSpec("target spell that targets you",
                chooserFilter: (_, chooser, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && entry.Resolution.PlayerTargets.Contains(chooser))],
                [new CounterTargetSpellEffect()]);
        // "Creatures with power 3 or less can't block this turn." (Temur Charm).
        if (text == "Creatures with power 3 or less can't block this turn.")
            return ([], [new LowPowerBlockRestrictionEffect(3)]);
        // "This spell / <name> deals N damage to target attacking creature." (You Hear Something on Watch,
        // Set Phasers to . . .).
        if (AttackingCreatureDamage().Match(text) is { Success: true } attackHit
            && (attackHit.Groups["who"].Value == "This spell" || attackHit.Groups["who"].Value == name)
            && int.TryParse(attackHit.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var attackDamage)
            && attackDamage > 0)
            return ([new TargetSpec("target attacking creature", (state, chooser, id) =>
                MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).IsAttacking)],
                [new DamageTargetEffect(attackDamage)]);
        // "Target Vampire you control deals damage equal to its power to another target creature." (Markov Retribution).
        if (text == "Target Vampire you control deals damage equal to its power to another target creature.")
            return ([new TargetSpec("target Vampire you control", (state, chooser, id) =>
                    MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).Controller == chooser
                    && MagicRules.HasCurrentSubtype(state, id, "Vampire")),
                MagicTargets.Creature], [new CreaturePowerDamageEffect()]);
        // "Creatures target player controls attack this turn if able." (Incite War).
        if (text == "Creatures target player controls attack this turn if able.")
            return ([new PlayerTargetSpec()], [new TargetPlayersCreaturesAttackThisTurnEffect()]);
        // "Return one or two target creature and/or planeswalker cards from your graveyard to your hand."
        // (Archenemy's Charm).
        if (text == "Return one or two target creature and/or planeswalker cards from your graveyard to your hand.")
        {
            var graveyardCard = new TargetSpec("target creature and/or planeswalker card in your graveyard",
                (state, chooser, id) =>
                {
                    if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
                        || card.Owner != chooser) return false;
                    var definition = state.Cards.GetDefinition(id);
                    return definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Planeswalker);
                });
            return ([new UpToTargetsSpec(graveyardCard, 2, 1)],
                [new EachTargetEffect(2, [new ReturnToHandEffect { ToController = true }])]);
        }
        // "Prevent all damage a source of your choice would deal this turn." (Rith's Charm).
        if (text == "Prevent all damage a source of your choice would deal this turn.")
            return ([], [new ChoosePreventAllDamageSourceEffect()]);
        // "Prevent all damage target instant or sorcery spell would deal this turn." (Dromoka's Command).
        if (text == "Prevent all damage target instant or sorcery spell would deal this turn.")
            return ([new StackTargetSpec("target instant or sorcery spell", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && (MagicRules.IsCopiedChannel(entry) || MagicRules.IsSpellCopy(entry)
                    || state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
                        && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Instant)
                            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Sorcery))))],
                [new PreventAllDamageByTargetSpellEffect()]);
        // "Put a +1/+1 counter on target creature you control. Then it fights target creature an
        // opponent controls." (Vigorbloom Charm).
        if (text == "Put a +1/+1 counter on target creature you control. Then it fights target creature an opponent controls.")
        {
            var opponentCreature = new TargetSpec("target creature an opponent controls", (state, chooser, id) =>
                MagicTargets.Creature.IsLegalTarget(state, id, chooser)
                && state.Cards.TryGet(id) is { } card && card.Controller != chooser
                && state.OpponentsOf(chooser).Any(player => player.Id == card.Controller));
            return ([MagicTargets.CreatureYouControl, opponentCreature],
                [new AddCounterEffect(MagicCounters.PlusOnePlusOne), new CreatureFightEffect()]);
        }
        // "~ deals N damage to each creature and planeswalker [your opponents control]." (Splatter
        // Technique, Fulminous Forte).
        if (CreatureAndPlaneswalkerDamage().Match(text) is { Success: true } sweepAll
            && sweepAll.Groups["who"].Value == name
            && int.TryParse(sweepAll.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sweepAmount)
            && sweepAmount > 0)
            return ([], [new DamageEachCreatureAndPlaneswalkerEffect(new StaticValue(sweepAmount),
                sweepAll.Groups["opponents"].Success)]);
        // "Permanents you control are indestructible this turn." (Boros Charm, Gatecrash wording).
        if (text == "Permanents you control are indestructible this turn.")
            return ([], [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledPermanents, 0,
                MagicKeywords.Indestructible)]);
        // "~ deals N damage to each creature with flying." (Take Down, Gruul Charm).
        if (FlyingCreatureDamage().Match(text) is { Success: true } flying
            && flying.Groups["who"].Value == name
            && int.TryParse(flying.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var flyingDamage)
            && flyingDamage > 0)
            return ([], [new DamageEachFlyingCreatureEffect(flyingDamage)]);
        // "Remove two loyalty counters from each planeswalker." (Pestilent Haze).
        if (text == "Remove two loyalty counters from each planeswalker.")
            return ([], [new RemoveLoyaltyCountersFromEachPlaneswalkerEffect(2)]);
        // "Gain control of all permanents you own." (Gruul Charm).
        if (text == "Gain control of all permanents you own.")
            return ([], [new GainControlOfOwnedPermanentsEffect()]);
        // "Destroy / Return target Aura attached to a creature." (Piety Charm, Seedling Charm).
        if (text == "Destroy target Aura attached to a creature.")
            return ([ModalBatch28Targets.AuraAttachedToCreature], [new DestroyEffect()]);
        if (text == "Return target Aura attached to a creature to its owner's hand.")
            return ([ModalBatch28Targets.AuraAttachedToCreature], [new ReturnToHandEffect()]);
        // "Counter target artifact or enchantment spell. If a spell is countered this way, exile it..."
        // (Defabricate).
        if (text == "Counter target artifact or enchantment spell. If a spell is countered this way, exile it instead of putting it into its owner's graveyard.")
            return ([new StackTargetSpec("target artifact or enchantment spell", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && MagicRules.StackSpellTypes(state, entry)?.Any(type =>
                    type is MagicCardTypes.Artifact or MagicCardTypes.Enchantment) == true)],
                [new CounterTargetSpellEffect(0, retireImmediately: false, exileInstead: true)]);
        // "Counter target creature or legendary spell unless its controller pays {3}." (Icy Reception).
        if (text == "Counter target creature or legendary spell unless its controller pays {3}.")
            return ([new StackTargetSpec("target creature or legendary spell", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && (MagicRules.StackSpellTypes(state, entry)?.Contains(MagicCardTypes.Creature,
                        StringComparer.OrdinalIgnoreCase) == true
                    || (MagicRules.IsCopiedChannel(entry) || MagicRules.IsSpellCopy(entry)
                            || state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack })
                        && state.Cards.TryGet(MagicRules.SpellCardOf(entry)) is { } legendaryCard
                        && MagicRules.HasCurrentSupertype(state, legendaryCard.Id, "Legendary")))],
                [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.TargetController,
                        new StaticValue(3)), new CounterTargetSpellEffect(0))]);
        // "Exile all artifacts with mana value 3 or less." (Ruinous Rampage).
        if (text == "Exile all artifacts with mana value 3 or less.")
            return ([], [new ExileArtifactsManaValueOrLessEffect(3)]);
        // "Gain control of target nonland permanent with ... mana value N or less." (Archmage's Charm).
        if (GainControlLowManaValue().Match(text) is { Success: true } controlLow
            && int.TryParse(controlLow.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture,
                out var maxManaValue))
            return ([new TargetSpec($"target nonland permanent with mana value {maxManaValue} or less",
                    (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)
                        && MagicPermanentManaValue.Of(state, card) <= maxManaValue)],
                [new GainControlOfTargetPermanentEffect()]);
        // "Mill five cards, then you may put a land card from your graveyard onto the battlefield
        // tapped." (Wreck and Rebuild).
        if (text == "Mill five cards, then you may put a land card from your graveyard onto the battlefield tapped.")
            return ([], [new MillSelfEffect(5), new MayPutLandFromGraveyardOntoBattlefieldTappedEffect()]);
        // "Target nonattacking creature gains reach and deathtouch until end of turn. Untap it."
        // (Ruthless Instincts).
        if (text == "Target nonattacking creature gains reach and deathtouch until end of turn. Untap it.")
            return ([ModalBatch28Targets.NonattackingCreature],
                [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0,
                    MagicKeywords.Reach, MagicKeywords.Deathtouch),
                 new UntapTargetEffect()]);
        // "Target player discards all cards in their hand, then draws that many cards."
        // (Collective Defiance).
        if (text == "Target player discards all cards in their hand, then draws that many cards.")
            return ([new PlayerTargetSpec()], [new TargetPlayerDiscardsHandThenDrawsSameEffect()]);
        // "~ deals damage equal to the number of lands you control to target creature." (Bumi Bash).
        if (LandCountDamage().Match(text) is { Success: true } landHit && landHit.Groups["who"].Value == name)
            return ([MagicTargets.Creature], [new DamageTargetEffect(new NumberOfLandsYouControl())]);
        // "~ deals damage equal to the number of creatures you control to target creature or
        // planeswalker." (Cabaretti Charm, Coordinated Maneuver).
        if (CreatureCountDamage().Match(text) is { Success: true } creatureHit && creatureHit.Groups["who"].Value == name)
            return ([ModalBatch28Targets.CreatureOrPlaneswalker],
                [new DamageTargetEffect(new NumberOfCreaturesYouControl())]);
        // "Creatures you control get +1/+1 and gain trample until end of turn." (Cabaretti Charm).
        if (text == "Creatures you control get +1/+1 and gain trample until end of turn.")
            return ([], [new ModifyControlledCreatureStatsEffect(1, 1),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0,
                    MagicKeywords.Trample)]);
        // "Exile target creature you control, then return it to the battlefield under its owner's
        // control." (Go Ninja Go).
        if (text == "Exile target creature you control, then return it to the battlefield under its owner's control.")
            return ([MagicTargets.CreatureYouControl], [new FlickerEffect(yourControl: false, delayed: false)]);
        // "~ deals damage equal to the greatest power among creatures you control to target creature
        // an opponent controls." (Go Ninja Go).
        if (GreatestPowerDamage().Match(text) is { Success: true } greatestHit && greatestHit.Groups["who"].Value == name)
            return ([ModalBatch28Targets.OpponentCreature],
                [new DamageTargetEffect(new GreatestPowerAmongControlledCreatures())]);
        // "Mill three cards. You may put a permanent card from among them into your hand. You gain 3 life."
        // (Scout the City).
        if (text == "Mill three cards. You may put a permanent card from among them into your hand. You gain 3 life.")
            return ([], [new MillSelfEffect(3) { TagPrefix = ScoutTheCityChoiceEffect.TagPrefix },
                new ScoutTheCityChoiceEffect()]);
        // "Remove two time counters from target permanent or suspended card." (Fury Charm).
        if (text == "Remove two time counters from target permanent or suspended card.")
            return ([new TargetSpec("target permanent or suspended card", (state, _, id) =>
                    state.Cards.TryGet(id) is { } card
                    && (card.Zone.Kind == ZoneKind.Battlefield
                        || card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(Suspend.Tag)))],
                [new RemoveTimeCountersEffect(2)]);
        // "Prismari Charm deals 1 damage to each of one or two targets."
        if (text == $"{name} deals 1 damage to each of one or two targets.")
            return ([new OneOrTwoDamageTargetsSpec()], [new OneOrTwoDamageEffect(1)]);
        // "Creatures target opponent controls get -1/-1 until end of turn." (Wail of War).
        if (text == "Creatures target opponent controls get -1/-1 until end of turn.")
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new TargetPlayerTeamPumpEffect(-1, -1, [])]);
        // "Creatures target player controls get -1/-1 until end of turn." (Gnashing of Teeth).
        if (text == "Creatures target player controls get -1/-1 until end of turn.")
            return ([new PlayerTargetSpec()], [new TargetPlayerTeamPumpEffect(-1, -1, [])]);
        // "Discard up to two cards, then draw that many cards." (Cathartic Pyre).
        if (text == "Discard up to two cards, then draw that many cards.")
            return ([], [new DiscardUpToTwoThenDrawThatManyEffect()]);
        // "Each player shuffles their hand and graveyard into their library." (Temporal Cascade).
        if (text == "Each player shuffles their hand and graveyard into their library.")
            return ([], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.EachHandsAndGraveyards)]);
        // "Exile all cards from each opponent's graveyard." (Kaya's Guile).
        if (text == "Exile all cards from each opponent's graveyard.")
            return ([], [new ExileOpponentGraveyardsEffect()]);
        // "Return target Zombie creature card from your graveyard to the battlefield tapped." (Deadly Plot).
        if (text == "Return target Zombie creature card from your graveyard to the battlefield tapped.")
            return ([new TargetSpec("target Zombie creature card in your graveyard", (state, chooser, id) =>
                    MagicTargets.CreatureInGraveyard.IsLegalTarget(state, id, chooser)
                    && CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(id), "Zombie"))],
                [new ReturnGraveyardCreatureToBattlefieldEffect { Tapped = true }]);
        if (text == "Exile target card from a graveyard.")
            return ([MagicTargets.CardInAnyGraveyard], [new ExileEffect()]);
        if (text is "Exile all cards from target player's graveyard." or "Exile target player's graveyard.")
            return ([new PlayerTargetSpec()], [new ExileTargetPlayerGraveyardEffect()]);
        if (text == "Return target card from a graveyard to its owner's hand.")
            return ([MagicTargets.CardInAnyGraveyard], [new ReturnToHandEffect()]);
        if (text == "Return target creature card from your graveyard to your hand.")
            return ([MagicTargets.CreatureInGraveyard], [new ReturnToHandEffect { ToController = true }]);
        if (text is "Return target enchantment card from your graveyard to your hand." or "Return target permanent card from your graveyard to your hand.")
            return ([OwnGraveyardTarget(text.Contains("enchantment", StringComparison.Ordinal) ? "enchantment" : "permanent")],
                [new ReturnToHandEffect { ToController = true }]);
        if (text is FightSpellRecipe.Text || text == FightSpellRecipe.Text + FightSpellRecipe.Reminder)
            return ([FightSpellRecipe.ControlledCreature, FightSpellRecipe.OtherCreature], [new CreatureFightEffect()]);
        if (text == "Destroy target monocolored creature.")
            return ([new TargetSpec("target monocolored creature", (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
                && Colors.Count(color => MagicRules.HasCurrentColor(state, id, color)) == 1)], [new DestroyEffect()]);
        if (PlayerOrPlaneswalkerDamage().Match(text) is { Success: true } hit && hit.Groups["who"].Value == name
            && int.TryParse(hit.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var damage) && damage > 0)
            return ([new DamageTargetSpec { PlaneswalkersOnly = true }], [new DamageTargetEffect(damage)]);
        if (StatFilteredRemoval().Match(text) is { Success: true } removal
            && int.TryParse(removal.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var bound))
        {
            var power = removal.Groups["stat"].Value == "power";
            var greater = removal.Groups["dir"].Value == "greater";
            var spec = new TargetSpec($"target creature with {removal.Groups["stat"].Value} {bound} or {removal.Groups["dir"].Value}",
                (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
                    && (power ? MagicRules.PowerOf(state, state.Cards.Get(id)) : MagicRules.ToughnessOf(state, state.Cards.Get(id))) is var value
                    && (greater ? value >= bound : value <= bound));
            return ([spec], [removal.Groups["verb"].Value == "Destroy" ? new DestroyEffect() : new ExileEffect()]);
        }
        // "Counter target spell if it's blue/red." / "Destroy target permanent if it's blue/red."
        // (Pyroblast, Hydroblast).
        if (text is "Counter target spell if it's blue." or "Counter target spell if it's red.")
        {
            var color = text.Contains("blue", StringComparison.Ordinal) ? "blue" : "red";
            return ([new StackTargetSpec($"target spell if it's {color}", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && MagicRules.StackSpellHasColor(state, entry, color))], [new CounterTargetSpellEffect()]);
        }
        if (text is "Destroy target permanent if it's blue." or "Destroy target permanent if it's red.")
        {
            var color = text.Contains("blue", StringComparison.Ordinal) ? "blue" : "red";
            return ([new TargetSpec($"target permanent if it's {color}", (state, _, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicRules.HasCurrentColor(state, id, color))], [new DestroyEffect()]);
        }
        // "Put target noncreature permanent on top of its owner's library." / "Target player shuffles
        // their graveyard into their library." (Primal Command).
        if (text == "Put target noncreature permanent on top of its owner's library.")
            return ([new TargetSpec("target noncreature permanent", (state, _, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))],
                [new PutPermanentOnOwnersLibraryEffect()]);
        if (text == "Target player shuffles their graveyard into their library.")
            return ([new PlayerTargetSpec()], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.TargetGraveyard)]);
        // "Exile each creature with power greater/less than the number of cards in your hand."
        // (Nightmare Unmaking).
        if (text == "Exile each creature with power greater than the number of cards in your hand.")
            return ([], [new ExileCreaturesByPowerVsHandSizeEffect(greater: true)]);
        if (text == "Exile each creature with power less than the number of cards in your hand.")
            return ([], [new ExileCreaturesByPowerVsHandSizeEffect(greater: false)]);
        // "This spell deals N damage to target creature with flying." (Choose Your Weapon).
        if (FlyingTargetDamage().Match(text) is { Success: true } flyingTarget
            && (flyingTarget.Groups["who"].Value == "This spell" || flyingTarget.Groups["who"].Value == name)
            && int.TryParse(flyingTarget.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture,
                out var flyingTargetDamage) && flyingTargetDamage > 0)
            return ([ModalBatch29Targets.FlyingCreature], [new DamageTargetEffect(flyingTargetDamage)]);
        // "Target creature you control fights target creature an opponent controls." (Clash of the Eikons).
        if (text == "Target creature you control fights target creature an opponent controls.")
            return ([FightSpellRecipe.ControlledCreature, ModalBatch28Targets.OpponentCreature], [new CreatureFightEffect()]);
        // "Remove/Put a lore counter from/on target Saga you control." (Clash of the Eikons).
        if (text == "Remove a lore counter from target Saga you control.")
            return ([ModalBatch29Targets.SagaYouControl], [new RemoveTargetCounterEffect("lore")]);
        if (text == "Put a lore counter on target Saga you control.")
            return ([ModalBatch29Targets.SagaYouControl], [new AddCounterEffect("lore")]);
        // Mob Rule's two power-threshold control sweeps.
        if (text == "Gain control of all creatures with power 4 or greater until end of turn. Untap those creatures. They gain haste until end of turn.")
            return ([], [new GainControlOfCreaturesByPowerEffect(atLeastFour: true)]);
        if (text == "Gain control of all creatures with power 3 or less until end of turn. Untap those creatures. They gain haste until end of turn.")
            return ([], [new GainControlOfCreaturesByPowerEffect(atLeastFour: false)]);
        // "Creatures target player controls gain lifelink until end of turn." /
        // "Tap target creature. Put a stun counter on it." (Sygg's Command).
        if (text == "Creatures target player controls gain lifelink until end of turn.")
            return ([new PlayerTargetSpec()],
                [new TargetPlayerTeamPumpEffect(0, 0, [MagicKeywords.Lifelink])]);
        if (text == "Tap target creature. Put a stun counter on it.")
            return ([MagicTargets.Creature], [new TapTargetEffect(), new AddCounterEffect("stun")]);
        // Verdant Command's token mode and loyalty-ability counter.
        if (text == "Target player creates two tapped 1/1 green Squirrel creature tokens.")
            return ([new PlayerTargetSpec()],
                [new CreateTappedTokensForPlayerEffect(ModalBatch29Tokens.Squirrel.DefinitionId, new StaticValue(2))]);
        if (text == "Counter target loyalty ability of a planeswalker.")
            return ([new StackTargetSpec("target loyalty ability of a planeswalker", (_, entry) =>
                entry is { Kind: StackItemKind.ActivatedAbility, Countered: false }
                && entry.Resolution.Ability is ActivatedAbility { Costs: [LoyaltyCost] })],
                [new CounterTargetSpellEffect()]);
        // "Counter target spell / Destroy target creature with [C]MC <= cards in its controller's
        // graveyard." (Drown in the Loch, both old and current wording).
        if (DrownReach().Match(text) is { Success: true } drownSpell
            && drownSpell.Groups["verb"].Value == "Counter target spell")
            return ([new StackTargetSpec("target spell with mana value less than or equal to the number of cards in its controller's graveyard",
                    (state, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                        && MagicRules.StackSpellManaValue(state, entry) is { } manaValue
                        && manaValue <= state.Zone(ZoneId.Of(ZoneKind.Graveyard, entry.Controller)).Count)],
                [new CounterTargetSpellEffect()]);
        if (DrownReach().Match(text) is { Success: true } drownCreature
            && drownCreature.Groups["verb"].Value == "Destroy target creature")
            return ([new TargetSpec("target creature with mana value less than or equal to the number of cards in its controller's graveyard",
                    (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
                        && state.Cards.TryGet(id) is { } card
                        && MagicPermanentManaValue.Of(state, card)
                            <= state.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Controller)).Count)],
                [new DestroyEffect()]);
        // "Target creature phases out." (Brokers Confluence).
        if (text == "Target creature phases out.")
            return ([MagicTargets.Creature], [new PhaseOutTargetCreatureEffect()]);
        // "Return target monocolored instant or sorcery card from your graveyard to your hand."
        // (Maestros Confluence).
        if (text == "Return target monocolored instant or sorcery card from your graveyard to your hand.")
            return ([ModalBatch29Targets.MonocoloredInstantOrSorceryInYourGraveyard],
                [new ReturnToHandEffect { ToController = true }]);
        // Survivors' Bond's Human/non-Human return modes.
        if (text == "Return target Human creature card from your graveyard to your hand.")
            return ([ModalBatch29Targets.OwnGraveyardCreature(
                    "target Human creature card in your graveyard", human: true)],
                [new ReturnToHandEffect { ToController = true }]);
        if (text == "Return target non-Human creature card from your graveyard to your hand.")
            return ([ModalBatch29Targets.OwnGraveyardCreature(
                    "target non-Human creature card in your graveyard", human: false)],
                [new ReturnToHandEffect { ToController = true }]);
        // Pick Your Poison's three opponent edicts.
        if (text is "Each opponent sacrifices an artifact." or "Each opponent sacrifices an enchantment.")
        {
            var kind = text.Contains("artifact", StringComparison.Ordinal) ? "artifact" : "enchantment";
            return ([], [new EachPlayerSacrificeEffect(1, opponentsOnly: true, kind: kind)]);
        }
        if (text == "Each opponent sacrifices a creature with flying.")
            return ([], [new EachPlayerSacrificeEffect(1, opponentsOnly: true, kind: "creature with flying")]);
        // "Target creature you control gets +1/+0 until end of turn. It deals damage equal to its
        // power to target creature or planeswalker an opponent controls." (Brokers Charm).
        if (text == "Target creature you control gets +1/+0 until end of turn. It deals damage equal to its power to target creature or planeswalker an opponent controls.")
            return ([MagicTargets.CreatureYouControl, ModalBatch29Targets.OpponentCreatureOrPlaneswalker],
                [new ModifyStatsEffect(1, 0, "until end of turn"),
                 new CreaturePowerDamageEffect { AllowsPlaneswalker = true }]);
        // Titania's Command's graveyard exile and team counter modes.
        if (text == "Exile target player's graveyard. You gain 1 life for each card exiled this way.")
            return ([new PlayerTargetSpec()], [new ExileTargetPlayerGraveyardGainLifeEachEffect()]);
        if (text == "Put two +1/+1 counters on each creature you control."
            && SubjectGroup.Read("put two +1/+1 counters on each creature you control") is { } groupCounters)
            return ([], [groupCounters]);
        // Savage Alliance's trample and opponent-creature sweep modes.
        if (text is "Creature target player controls gain trample until end of turn."
            or "Creatures target player controls gain trample until end of turn.")
            return ([new PlayerTargetSpec()],
                [new TargetPlayerTeamPumpEffect(0, 0, [MagicKeywords.Trample])]);
        if (text == "Savage Alliance deals 1 damage to each creature target opponent controls.")
            return ([new PlayerTargetSpec(opponentsOnly: true)],
                [new DamageEachCreatureOfTargetPlayerEffect(1)]);
        // Dust of Moments' two time-counter modes.
        if (text == "Remove two time counters from each permanent and each suspended card.")
            return ([], [new AdjustTimeCountersEverywhereEffect(add: false)]);
        if (text == "Put two time counters on each permanent with a time counter on it and each suspended card.")
            return ([], [new AdjustTimeCountersEverywhereEffect(add: true)]);
        // "Until end of turn, target creature becomes an artifact in addition to its other types and
        // gains indestructible." (Stone by Sunlight).
        if (text == "Until end of turn, target creature becomes an artifact in addition to its other types and gains indestructible.")
            return ([MagicTargets.Creature], [new AddArtifactTypeAndIndestructibleTargetEffect()]);
        // Heartless Act's two counter-based removal modes.
        if (text == "Destroy target creature with no counters on it.")
            return ([ModalBatch30Targets.CreatureWithNoCounters], [new DestroyEffect()]);
        if (text == "Remove up to three counters from target creature.")
            return ([MagicTargets.Creature], [new RemoveUpToThreeCountersChoiceEffect()]);
        // Ashling's Command's sweep and Treasure modes.
        if (text == $"{name} deals 2 damage to each creature target player controls.")
            return ([new PlayerTargetSpec()], [new DamageEachCreatureOfTargetPlayerEffect(2)]);
        if (text == "Target player creates two Treasure tokens.")
            return ([new PlayerTargetSpec()],
                [new CreateTokenForPlayerEffect(TreasureSpellRecipe.Treasure.DefinitionId, new StaticValue(2))]);
        // Grub's Command's team pump and Goblin mill mode.
        if (text == "Creatures target player controls get +1/+1 and gain haste until end of turn.")
            return ([new PlayerTargetSpec()], [new TargetPlayerTeamPumpEffect(1, 1, [MagicKeywords.Haste])]);
        if (text == "Target player mills five cards, then puts each Goblin card milled this way into their hand.")
            return ([new PlayerTargetSpec()], [new TargetPlayerMillsFiveTakeGoblinsEffect()]);
        // Will of the Mardu's token count and creature-count damage modes.
        if (text == "Create a number of 1/1 red Warrior creature tokens equal to the number of creatures target player controls.")
            return ([new PlayerTargetSpec()],
                [new CreateTokenForPlayerEffect(ModalBatch30Tokens.Warrior.DefinitionId, new NumberOfCreaturesTargetPlayerControls())]);
        if (text == $"{name} deals damage to target creature equal to the number of creatures you control.")
            return ([MagicTargets.Creature], [new DamageTargetEffect(new NumberOfCreaturesYouControl())]);
        // Change the Equation's two mana-value-limited counters.
        if (text == "Counter target spell with mana value 2 or less.")
            return ([new StackTargetSpec("target spell with mana value 2 or less", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && MagicRules.StackSpellManaValue(state, entry) is { } mv && mv <= 2)],
                [new CounterTargetSpellEffect()]);
        if (text == "Counter target red or green spell with mana value 6 or less.")
            return ([new StackTargetSpec("target red or green spell with mana value 6 or less", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && (MagicRules.StackSpellHasColor(state, entry, "red") || MagicRules.StackSpellHasColor(state, entry, "green"))
                && MagicRules.StackSpellManaValue(state, entry) is { } mv && mv <= 6)],
                [new CounterTargetSpellEffect()]);
        // Brotherhood's End's damage-and-artifact sweep modes.
        if (text == $"{name} deals 3 damage to each creature and each planeswalker.")
            return ([], [new DamageEachCreatureAndPlaneswalkerEffect(new StaticValue(3))]);
        if (text == "Destroy all artifacts with mana value 3 or less.")
            return ([], [new DestroyArtifactsManaValueOrLessEffect(3)]);
        // Compel Brutality's creature-power and loyalty-damage modes.
        if (text == "Target creature you control deals damage equal to its power to target creature or planeswalker an opponent controls.")
            return ([MagicTargets.CreatureYouControl, ModalBatch29Targets.OpponentCreatureOrPlaneswalker],
                [new CreaturePowerDamageEffect { AllowsPlaneswalker = true }]);
        if (text == "Target planeswalker you control deals damage equal to its loyalty to target creature or planeswalker an opponent controls.")
            return ([ModalBatch30Targets.PlaneswalkerYouControl, ModalBatch29Targets.OpponentCreatureOrPlaneswalker],
                [new PlaneswalkerLoyaltyDamageEffect()]);
        // Borrowed Knowledge's hand-discard draw modes.
        if (text == "Discard your hand, then draw cards equal to the number of cards in target opponent's hand.")
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new DiscardHandDrawTargetOpponentHandEffect()]);
        if (text == "Discard your hand, then draw cards equal to the number of cards discarded this way.")
            return ([], [new DiscardHandDrawDiscardedCountEffect()]);
        // Eldrazi Confluence's pump, blink-tapped and Eldrazi Scion modes.
        if (text == "Target creature gets +3/-3 until end of turn.")
            return ([MagicTargets.Creature], [new ModifyStatsEffect(3, -3, "until end of turn")]);
        if (text == "Exile target nonland permanent, then return it to the battlefield tapped under its owner's control.")
            return ([ModalBatch30Targets.NonlandPermanent], [new ExileAndReturnTappedEffect()]);
        if (text == "Create a 1/1 colorless Eldrazi Scion creature token with \"Sacrifice this creature: Add {C}.\""
            || text == "Create a 1/1 colorless Eldrazi Scion creature token. It has \"Sacrifice this creature: Add {C}.\"")
            return ([], [new CreateTokenEffect(ModalBatch30Tokens.Scion.DefinitionId)]);
        // Warping Wail's small-creature exile and Scion token modes.
        if (text == "Exile target creature with power or toughness 1 or less.")
            return ([new TargetSpec("target creature with power or toughness 1 or less", (state, chooser, id) =>
                MagicTargets.Creature.IsLegalTarget(state, id, chooser)
                && state.Cards.TryGet(id) is { } card
                && (MagicRules.PowerOf(state, card) <= 1 || MagicRules.ToughnessOf(state, card) <= 1))],
                [new ExileEffect()]);
        if (text == "Put a 1/1 colorless Eldrazi Scion creature token onto the battlefield. It has \"Sacrifice this creature: Add {C}.\"")
            return ([], [new CreateTokenEffect(ModalBatch30Tokens.Scion.DefinitionId)]);
        // Oddly Uneven's name-word parity sweeps.
        if (text.StartsWith("Destroy each creature with an odd number of words in its name.", StringComparison.Ordinal))
            return ([], [new DestroyCreaturesByNameWordParityEffect(odd: true)]);
        if (text.StartsWith("Destroy each creature with an even number of words in its name.", StringComparison.Ordinal))
            return ([], [new DestroyCreaturesByNameWordParityEffect(odd: false)]);
        // "Fiery Intervention deals 5 damage to target creature." (leading dash is normalized by ModeLine).
        if (text == $"{name} deals 5 damage to target creature.")
            return ([MagicTargets.Creature], [new DamageTargetEffect(5)]);
        // "Return two target Pirate cards from your graveyard to your hand." (March of the Drowned).
        if (text == "Return two target Pirate cards from your graveyard to your hand.")
        {
            var slot = MultiTargetGroup.Group(ModalBatch30Targets.PirateCardInYourGraveyard);
            return ([slot, slot], [new EachTargetEffect(2, [new ReturnToHandEffect { ToController = true }])]);
        }
        // Debt to the Kami / Early Winter: target opponent exiles a permanent they control.
        if (text is "Target opponent exiles a creature they control." or "Target opponent exiles an enchantment they control."
            or "Target player exiles a creature they control.")
        {
            var kind = text.Contains("creature", StringComparison.Ordinal) ? "creature" : "enchantment";
            var opponents = !text.Contains("target player", StringComparison.Ordinal);
            return ([new PlayerTargetSpec(opponentsOnly: opponents)], [new TargetOpponentExilesPermanentEffect(kind, opponents)]);
        }
        // Sapphire Charm's delayed draw and opponent-creature phase out.
        if (text == "Target player draws a card at the beginning of the next turn's upkeep.")
            return ([new PlayerTargetSpec()], [new TargetPlayerDelayedDrawEffect()]);
        if (text.StartsWith("Target creature an opponent controls phases out.", StringComparison.Ordinal))
            return ([ModalBatch28Targets.OpponentCreature], [new PhaseOutTargetCreatureEffect()]);
        var cleanedMode = ExactActivationBody.WithoutReminder(text);
        // Batch 31 modal modes.
        if (text == "Destroy all battles.")
            return ([], [new DestroyAllBattlesEffect()]);
        if (text == "Each opponent loses all counters.")
            return ([], [new EachOpponentLosesAllCountersEffect()]);
        if (text == "Return target Cave card from your graveyard to the battlefield tapped.")
            return ([ModalBatch31Targets.CaveCardInYourGraveyard],
                [new ReturnGraveyardCardToBattlefieldEffect(ModalBatch31Targets.CaveCardInYourGraveyard, tapped: true)]);
        if (text == "Return target multicolored permanent card with mana value 3 or less from your graveyard to the battlefield tapped.")
            return ([ModalBatch31Targets.MulticoloredPermanentManaValueThreeOrLessInYourGraveyard],
                [new ReturnGraveyardCardToBattlefieldEffect(ModalBatch31Targets.MulticoloredPermanentManaValueThreeOrLessInYourGraveyard, tapped: true)]);
        if (text == "Destroy target creature if no other creature has greater power.")
            return ([MagicTargets.Creature], [new DestroyTargetIfNoGreaterPowerEffect()]);
        if (text == "Target opponent exiles two cards from their hand.")
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new TargetOpponentExilesTwoFromHandEffect()]);
        if (text is "Target opponent reveals their hand and discards all colorless nonland cards."
            or "Target opponent reveals their hand and discards all multicolored cards.")
            return ([new PlayerTargetSpec(opponentsOnly: true)],
                [new TargetOpponentDiscardsMatchingHandEffect(text.Contains("colorless", StringComparison.Ordinal)
                    ? HandDiscardMatch.ColorlessNonland : HandDiscardMatch.Multicolored)]);
        if (text.StartsWith("Exchange control of two target ", StringComparison.Ordinal))
        {
            var kind = text["Exchange control of two target ".Length..].TrimEnd('.');
            TargetSpec? single = kind switch
            {
                "creatures" => MagicTargets.Creature,
                "artifacts" => new TargetSpec("target artifact", (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)),
                "enchantments" => new TargetSpec("target enchantment", (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)),
                _ => null,
            };
            if (single is not null)
            {
                var slot = MultiTargetGroup.Group(single);
                return ([slot, slot], [new ExchangeControlOfTwoTargetsEffect()]);
            }
        }
        if (text == "Destroy all artifacts and creatures.")
            return ([], [new DestroyAllArtifactsAndCreaturesEffect()]);
        if (text == "Return target historic permanent card from your graveyard to the battlefield. It enters with two additional +1/+1 counters on it if it's a creature.")
            return ([ModalBatch31Targets.HistoricPermanentInYourGraveyard],
                [new ReturnGraveyardCardToBattlefieldEffect(ModalBatch31Targets.HistoricPermanentInYourGraveyard, plusOneCountersIfCreature: 2)]);
        if (text == "Exile up to three target cards from a single graveyard.")
            return ([new CardsInSingleGraveyardTargetSpec()], [new EachTargetEffect(3, [new ExileEffect()])]);
        if (text.StartsWith("Target creature gains fear until end of turn.", StringComparison.Ordinal))
            return ([MagicTargets.Creature], [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Fear)]);
        if (text == "Look at the top three cards of target player's library, then put one back and the rest into that player's graveyard.")
            return ([new PlayerTargetSpec()], [new DimirCharmKeepOneTopRestGraveyardEffect()]);
        if (text == "Target creature becomes the creature type of your choice until end of turn.")
            return ([MagicTargets.Creature], [new TrickeryCharmCreatureTypeChoiceEffect()]);
        if (text == "Return target creature you control and all Auras you control attached to it to their owner's hand.")
            return ([MagicTargets.CreatureYouControl], [new ReturnTargetCreatureAndControlledAurasToHandEffect()]);
        if (text == "Destroy target creature and you lose life equal to its toughness.")
            return ([MagicTargets.Creature], [new DestroyTargetAndLoseToughnessEffect()]);
        if (text == "Search your library for a creature or land card and reveal it. Put it onto the battlefield tapped if it's a land card. Otherwise, put it into your hand. Then shuffle.")
            return ([], [new ArchdruidCharmSearchEffect()]);
        if (text == "Put a +1/+1 counter on target creature you control. It deals damage equal to its power to target creature you don't control.")
            return ([MagicTargets.CreatureYouControl, ModalBatch31Targets.CreatureYouDontControl],
                [new ArchdruidCharmCounterThenDamageEffect()]);
        if (text == "Create a token that's a copy of target creature you control. It gains haste. Sacrifice it at the beginning of the next end step.")
            return ([MagicTargets.CreatureYouControl], [new CreateTokenCopyWithHasteSacrificeEffect()]);
        if (text == "Creatures target player controls gets +1/+1 and gain first strike until end of turn.")
            return ([new PlayerTargetSpec()], [new TargetPlayerTeamPumpEffect(1, 1, [MagicKeywords.FirstStrike])]);
        if (text == "Counter all other spells.")
            return ([], [new CounterAllOtherSpellsEffect()]);
        if (text == "Switch each creature's power and toughness until end of turn.")
            return ([], [new SwitchAllCreaturesPowerToughnessEffect()]);
        if (text == "Creatures can't be blocked this turn.")
            return ([], [new AllCreaturesCantBeBlockedThisTurnEffect()]);
        if (cleanedMode.TrimEnd('.') == "Until end of turn, creatures you control gain \"Whenever this creature deals damage, you gain that much life.\"")
            return ([], [new GrantTriggerUntilEndOfTurnEffect("Whenever this creature deals damage, you gain that much life.")]);
        if (cleanedMode.TrimEnd('.') == "Until end of turn, target creature gains \"Whenever this creature deals combat damage to a player, draw two cards.\"")
            return ([MagicTargets.Creature], [new GrantTriggerUntilEndOfTurnEffect(
                "Whenever this creature deals combat damage to a player, draw two cards.", targetOnly: true)]);
        if (text == "Incubate 2, then transform an Incubator token you control.")
            return ([], [new IncubateEffect(2), new TransformIncubatorTokenEffect()]);
        if (text == "Counter target creature or enchantment spell.")
            return ([new StackTargetSpec("target creature or enchantment spell", (state, entry) =>
                    entry is { Kind: StackItemKind.Spell, Countered: false }
                    && MagicRules.StackSpellTypes(state, entry)?.Any(type =>
                        type.Equals(MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase)
                        || type.Equals(MagicCardTypes.Enchantment, StringComparison.OrdinalIgnoreCase)) == true)],
                [new CounterTargetSpellEffect()]);
        if (text == "Return one or two target creatures and/or enchantments you own to your hand.")
            return ([new UpToTargetsSpec(ModalBatch31Targets.CreatureOrEnchantmentYouOwn, 2, 1)],
                [new EachTargetEffect(2, [new ReturnToHandEffect()])]);
        if (text == "Return target creature card from your graveyard to the battlefield with an additional +1/+1 counter on it.")
            return ([MagicTargets.CreatureInGraveyard],
                [new ReturnGraveyardCardToBattlefieldEffect(MagicTargets.CreatureInGraveyard, plusOneCountersIfCreature: 1)]);
        if (text == "Return up to two target creature cards with power 2 or less from your graveyard to the battlefield.")
            return ([new UpToTargetsSpec(ModalBatch31Targets.OwnCreatureCardPowerAtMostTwoInGraveyard, 2, 0)],
                [new EachTargetEffect(2,
                    [new ReturnGraveyardCardToBattlefieldEffect(ModalBatch31Targets.OwnCreatureCardPowerAtMostTwoInGraveyard)])]);
        if (text == "Create two 1/1 colorless Phyrexian Mite artifact creature tokens with toxic 1 and \"This creature can't block.\"")
            return ([], [new CreateTokenEffect(ModalBatch31Tokens.PhyrexianMite.DefinitionId, 2)]);
        if (text == $"{name} deals 5 damage to each creature and each planeswalker.")
            return ([], [new DamageEachCreatureAndPlaneswalkerEffect(new StaticValue(5))]);
        if (text == "Create three 1/1 red Devil creature tokens with \"When this creature dies, it deals 1 damage to any target.\" They gain haste until end of turn.")
            return ([], [new CreateDevilTokensWithHasteEffect()]);
        if (text == "Permanents you control can't be the targets of blue or black spells your opponents control this turn.")
            return ([], [new PermanentsCantBeTargetedByOpponentSpellColorsEffect(["blue", "black"])]);
        // Batch 32 modal modes.
        if (text == "Target creature get -3/-3 until end of turn.")
            return ([MagicTargets.Creature], [new ModifyStatsEffect(-3, -3, "until end of turn")]);
        if (text == "Remove three loyalty counters from target planeswalker.")
            return ([ModalBatch32Targets.Planeswalker], [new RemoveTargetCounterEffect(MagicCounters.Loyalty, 3)]);
        if (text == "Target opponent sacrifices a creature or planeswalker they control with the highest mana value among creatures and planeswalkers they control.")
            return ([new PlayerTargetSpec(opponentsOnly: true)],
                [new TargetOpponentSacrificesHighestManaValueCreatureOrPlaneswalkerEffect()]);
        if (text == "Put two 1/1 white Warrior creature tokens onto the battlefield. They gain first strike until end of turn.")
            return ([], [new CreateWhiteWarriorTokensWithFirstStrikeEffect()]);
        if (text == "Target opponent reveals their hand. You may choose a creature, enchantment, or planeswalker card from it. That player discards that card.")
            return ([new PlayerTargetSpec(opponentsOnly: true)],
                [new OptionalHandPickDiscardEffect(HandPickFilter.CreatureEnchantmentOrPlaneswalker)]);
        if (text == "Target player reveals their hand, you choose a card from it, then that player discards that card.")
            return ([new PlayerTargetSpec()], [new HandPickDiscardEffect(HandPickFilter.Any, opponentsOnly: false)]);
        if (text == $"{name} deals 2 damage to each creature, planeswalker, and battle.")
            return ([], [new DamageEachCreatureAndPlaneswalkerEffect(new StaticValue(2), includeBattles: true)]);
        if (text == "Put any number of cards from your hand on the bottom of your library, then draw that many cards plus one.")
            return ([], [new PutAnyNumberFromHandOnBottomThenDrawPlusOneEffect()]);
        if (text == "Tap up to three target creatures. Put a stun counter on one of them.")
            return ([new UpToTargetsSpec(MagicTargets.Creature, 3, 0)],
                [new EachTargetEffect(3, [new TapTargetEffect()]), new PutStunCounterOnOneOfTargetsEffect()]);
        if (text == $"{name} deals damage equal to twice the number of creatures you control to target creature.")
            return ([MagicTargets.Creature],
                [new DamageTargetEffect(new ScaledValue(new NumberOfCreaturesYouControl(), 2))]);
        if (text == "Exile any number of target players' graveyards.")
            return ([new AnyNumberPlayerTargetsSpec()], [new ExileTargetPlayersGraveyardsEffect()]);
        if (text == "Target opponent reveals their hand. You choose a nonland card from it. Exile that card.")
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new HandPickExileEffect(HandPickFilter.Nonland)]);
        // Batch 33 modal modes.
        if (text == "Create two 1/1 red Goblin creature tokens.")
            return ([], [new CreateTokenEffect(ModalBatch33Tokens.Goblin.DefinitionId, 2)]);
        if (text == "Add two mana of any one color and two mana of any other color. Spend this mana only to cast creature or enchantment spells.")
            return ([], [new OpenTheOmenpathsManaEffect()]);
        if (text == "Exile the top two cards of your library. Choose one of them. Until the end of your next turn, you may play that card.")
            return ([], [new ExileTopTwoChooseOnePlayableEffect()]);
        if (text == "Each creature blocks this turn if able.")
            return ([], [new AllCreaturesMustBlockThisTurnEffect()]);
        if (text == "You create a Treasure token for each opponent who was dealt damage this turn.")
            return ([], [new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId,
                new NumberOfOpponentsDealtDamageThisTurn())]);
        if (text == "Prevent all combat damage that would be dealt to you and creatures you control this turn.")
            return ([], [new PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect()]);
        if (text == "Target creature gets +5/+5 and gains indestructible until end of turn. All creatures your opponents control able to block that creature this turn do so.")
            return ([MagicTargets.Creature],
                [new ModifyStatsEffect(5, 5, "until end of turn"),
                 new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Indestructible),
                 new LureUntilEndOfTurnEffect()]);
        var body = ExactActivationBody.WithoutReminder(text);
        if (ExactActivationBody.Read(name, body) is { } activation && activation.Effects.All(IsModeEffect))
            return activation;
        if (body.Length > 1 && !body.StartsWith("You may", StringComparison.Ordinal)
            && TargetedTriggerBody.Read(char.ToLowerInvariant(body[0]) + body[1..], name, allowSpellBody: false) is { } targeted && targeted.Effects.All(IsModeEffect))
            return ([targeted.Spec], targeted.Effects);
        return null;
    }

    // Plain for a combined multi-mode program: a mode effect that acts synchronously on its own slice of targets
    // (never a resolution question, a source-bound instruction or a sub-choice). Board sweeps, token creation and a
    // plain counter resolve in place; a draw, discard, mill, unless-payment or damage-any-target mode never stands
    // in a slice, because its question would park the sub-resolution instead of the spell's.
    internal static bool IsPlainCombinedEffect(IEffect effect) => effect is GrantKeywordUntilEndOfTurnEffect
        or EachTargetEffect or DamageTargetEffect or ProliferateEffect or AddCounterEffect or ModifyControlledCreatureStatsEffect
        or CounterEachCreatureOfTargetPlayerEffect or UntapAllCreaturesOfPlayerEffect or TapAllCreaturesOfPlayerEffect
        or CannotBeBlockedThisTurnEffect or CannotBlockUntilEndOfTurnEffect or RegenerateTargetEffect
        or ModifyStatsEffect or TapTargetEffect or UntapTargetEffect or DestroyEffect or ReturnToHandEffect
        or SkipTargetsNextUntapEffect or LoseLifeTargetPlayerEffect or GainLifeTargetPlayerEffect
        or ExileEffect or ChangeLifeEffect or CounterTargetSpellEffect
        or SweepCreaturesEffect or FilteredPermanentSweepEffect or SweepTypedPermanentsEffect
        or SweepSubtypePermanentsEffect or CreateTokenEffect
        // Sweeps act on the battlefield, never on the slice's targets: they stand in a slice as they stand alone.
        or DamageEachCreatureEffect or DamagePlayerEffect or EachCreatureDamageToControllerEffect
        or GroundBlockRestrictionEffect or CreateTokenForPlayerEffect or SeekNonlandManaValueEffect or SeekSubtypeEffect
        or ImpulseExileEffect or ScaledManaEffect or GoadEffect
        // Batch 25 modal mode effects: group effects, land animation, target-player untap freeze and token copies.
        or SubjectGroupEffect or AnimateLandsYouControlEffect or SkipTargetPlayerCreaturesUntapEffect
        or UntapAllLandsYouControlEffect or SubjectDamageSweepEffect or SourceDamageSweepEffect or CreateTokenCopyEffect
        // Batch 26 modal mode effects: library/graveyard shuffles, wheels, mass stats, fights and global block rules.
        or HandWheelEffect or TargetPlayerTeamPumpEffect or LowPowerBlockRestrictionEffect
        or TargetPlayersCreaturesAttackThisTurnEffect or DoubleTargetPowerToughnessUntilEndOfTurnEffect
        or CreaturePowerDamageEffect or CreatureFightEffect or ExileOpponentGraveyardsEffect
        or ShuffleIntoLibraryEffect or DrawEachPlayerEffect
        // Batch 27 modal mode effects: prevention markers and sweeps.
        or PreventAllDamageByTargetSpellEffect or DamageEachCreatureAndPlaneswalkerEffect
        // Batch 28 modal mode effects: filtered sweeps, control changes, targeted wheels and flicker.
        or DamageEachFlyingCreatureEffect or RemoveLoyaltyCountersFromEachPlaneswalkerEffect
        or GainControlOfOwnedPermanentsEffect or GainControlOfTargetPermanentEffect
        or ExileArtifactsManaValueOrLessEffect or TargetPlayerDiscardsHandThenDrawsSameEffect
        or FlickerEffect
        // Batch 29 modal mode effects: threshold sweeps, phase-out, graveyard purge, time counters.
        or PutPermanentOnOwnersLibraryEffect or DamageEachCreatureOfTargetPlayerEffect
        or ExileCreaturesByPowerVsHandSizeEffect or GainControlOfCreaturesByPowerEffect
        or RemoveTargetCounterEffect or ExileTargetPlayerGraveyardGainLifeEachEffect
        or CreateTappedTokensForPlayerEffect or PhaseOutTargetCreatureEffect
        or AdjustTimeCountersEverywhereEffect or AddArtifactTypeAndIndestructibleTargetEffect
        // Batch 30 modal mode effects: removal choices, counterspell thresholds, blinks and delays.
        or DestroyArtifactsManaValueOrLessEffect or PlaneswalkerLoyaltyDamageEffect
        or TargetPlayerMillsFiveTakeGoblinsEffect or DiscardHandDrawTargetOpponentHandEffect
        or DiscardHandDrawDiscardedCountEffect or ExileAndReturnTappedEffect
        or DestroyCreaturesByNameWordParityEffect
        // Batch 31 modal mode effects: sweeps, control exchange, reanimation, token copies and temporary grants.
        or DestroyAllBattlesEffect or EachOpponentLosesAllCountersEffect
        or DestroyAllArtifactsAndCreaturesEffect or ExchangeControlOfTwoTargetsEffect
        or ReturnGraveyardCardToBattlefieldEffect or ReturnTargetCreatureAndControlledAurasToHandEffect
        or DestroyTargetAndLoseToughnessEffect or TargetOpponentDiscardsMatchingHandEffect
        or CreateTokenCopyWithHasteSacrificeEffect or CounterAllOtherSpellsEffect
        or SwitchAllCreaturesPowerToughnessEffect or AllCreaturesCantBeBlockedThisTurnEffect
        or GrantTriggerUntilEndOfTurnEffect
        or DestroyTargetIfNoGreaterPowerEffect or PermanentsCantBeTargetedByOpponentSpellColorsEffect
        or TransformIncubatorTokenEffect or ArchdruidCharmCounterThenDamageEffect
        or CreateDevilTokensWithHasteEffect
        // Batch 32 modal mode effects: token grants and synchronous sweeps.
        or CreateWhiteWarriorTokensWithFirstStrikeEffect or ExileTargetPlayersGraveyardsEffect
        // Batch 33 modal mode effects: counted pump, global block requirement and token count.
        or AllCreaturesMustBlockThisTurnEffect
        // Batch 34 modal mode effects.
        or PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect or LureUntilEndOfTurnEffect
        // Batch 35 modal mode effects: a target player draws, a target creature card returns, a target player sacrifices (Silverquill Command).
        or DrawTargetPlayerEffect or ReanimateTargetEffect or EachPlayerSacrificeEffect { Targeted: true };

    // Effects that act on the spell's targets or its controller, never on a permanent source.
    private static bool IsModeEffect(IEffect effect) => effect is GrantKeywordUntilEndOfTurnEffect
        or DamageTargetEffect or ProliferateEffect or SurveilEffect or AddCounterEffect or ModifyControlledCreatureStatsEffect
        or CannotBeBlockedThisTurnEffect or CannotBlockUntilEndOfTurnEffect or RegenerateTargetEffect or DrawCardsEffect
        or DiscardEffect or ModifyStatsEffect or TapTargetEffect or UntapTargetEffect or DestroyEffect or ReturnToHandEffect
        or SkipTargetsNextUntapEffect or DrawTargetPlayerEffect or MillTargetPlayerEffect or LoseLifeTargetPlayerEffect
        or GainLifeTargetPlayerEffect or CounterEachCreatureOfTargetPlayerEffect or UntapAllCreaturesOfPlayerEffect
        or TapAllCreaturesOfPlayerEffect or CreateTokenForPlayerEffect or GroundBlockRestrictionEffect
        or EachCreatureDamageToControllerEffect or SeekNonlandManaValueEffect or SeekSubtypeEffect
        or ImpulseExileEffect or ScaledManaEffect or GoadEffect
        or SubjectGroupEffect or AnimateLandsYouControlEffect or SkipTargetPlayerCreaturesUntapEffect
        or PutUpToTwoCreatureCardsFromHandEffect or DrawCardsThenLoseLifeEffect or DividedCountersAmongEffect
        or UntapAllLandsYouControlEffect or SourceDamageSweepEffect or CreateTokenCopyEffect
        or EachTargetEffect
        or HandWheelEffect or TargetPlayerTeamPumpEffect or LowPowerBlockRestrictionEffect
        or TargetPlayersCreaturesAttackThisTurnEffect or DoubleTargetPowerToughnessUntilEndOfTurnEffect
        or CreaturePowerDamageEffect or CreatureFightEffect or ExileOpponentGraveyardsEffect
        or ShuffleIntoLibraryEffect or DrawEachPlayerEffect or DiscardUpToTwoThenDrawThatManyEffect
        or ReturnGraveyardCreatureToBattlefieldEffect or CounterTargetSpellEffect
        or ChoosePreventAllDamageSourceEffect or PreventAllDamageByTargetSpellEffect or OneOrTwoDamageEffect
        or DamageEachCreatureAndPlaneswalkerEffect or ScoutTheCityChoiceEffect or RemoveTimeCountersEffect
        or DamageEachFlyingCreatureEffect or RemoveLoyaltyCountersFromEachPlaneswalkerEffect
        or GainControlOfOwnedPermanentsEffect or GainControlOfTargetPermanentEffect
        or ExileArtifactsManaValueOrLessEffect or TargetPlayerDiscardsHandThenDrawsSameEffect
        or FlickerEffect or PutPermanentOnOwnersLibraryEffect or DamageEachCreatureOfTargetPlayerEffect
        or ExileCreaturesByPowerVsHandSizeEffect or GainControlOfCreaturesByPowerEffect
        or RemoveTargetCounterEffect or ExileTargetPlayerGraveyardGainLifeEachEffect
        or CreateTappedTokensForPlayerEffect or PhaseOutTargetCreatureEffect
        or AdjustTimeCountersEverywhereEffect or AddArtifactTypeAndIndestructibleTargetEffect
        or DestroyArtifactsManaValueOrLessEffect or PlaneswalkerLoyaltyDamageEffect
        or TargetPlayerMillsFiveTakeGoblinsEffect or DiscardHandDrawTargetOpponentHandEffect
        or DiscardHandDrawDiscardedCountEffect or ExileAndReturnTappedEffect
        or DestroyCreaturesByNameWordParityEffect
        or DestroyAllBattlesEffect or EachOpponentLosesAllCountersEffect
        or DestroyAllArtifactsAndCreaturesEffect or ExchangeControlOfTwoTargetsEffect
        or ReturnGraveyardCardToBattlefieldEffect or ReturnTargetCreatureAndControlledAurasToHandEffect
        or DestroyTargetAndLoseToughnessEffect or TargetOpponentDiscardsMatchingHandEffect
        or CreateTokenCopyWithHasteSacrificeEffect or CounterAllOtherSpellsEffect
        or SwitchAllCreaturesPowerToughnessEffect or AllCreaturesCantBeBlockedThisTurnEffect
        or GrantTriggerUntilEndOfTurnEffect
        or DestroyTargetIfNoGreaterPowerEffect or PermanentsCantBeTargetedByOpponentSpellColorsEffect
        or TransformIncubatorTokenEffect or ArchdruidCharmCounterThenDamageEffect
        or CreateDevilTokensWithHasteEffect
        or CreateWhiteWarriorTokensWithFirstStrikeEffect or ExileTargetPlayersGraveyardsEffect
        or PutStunCounterOnOneOfTargetsEffect or PutAnyNumberFromHandOnBottomThenDrawPlusOneEffect
        or TargetOpponentSacrificesHighestManaValueCreatureOrPlaneswalkerEffect
        or OptionalHandPickDiscardEffect or HandPickDiscardEffect or HandPickExileEffect
        // Batch 33 modal mode effects.
        or AllCreaturesMustBlockThisTurnEffect
        or OpenTheOmenpathsManaEffect or ExileTopTwoChooseOnePlayableEffect
        // Batch 34 modal mode effects.
        or PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect or LureUntilEndOfTurnEffect
        // Batch 35 modal mode effects: a target player draws, a target creature card returns, a target player sacrifices (Silverquill Command).
        or DrawTargetPlayerEffect or ReanimateTargetEffect or EachPlayerSacrificeEffect { Targeted: true };
}
