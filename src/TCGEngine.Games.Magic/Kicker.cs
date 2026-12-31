// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Kicker {mana} (CR 702.33): an optional additional cost announced while casting. The kicked cast is its own offer
/// (<c>ChosenModes</c> contains <see cref="Choice"/>), the spell's resolution sees the choice, and the permanent it becomes
/// carries the card tag <see cref="Tag"/> ("if it was kicked") until it leaves the battlefield.
/// </summary>
internal static partial class Kicker
{
    internal const string Choice = "magic.kicked";
    internal const string Tag = "magic.kicked";

    // Offspring {cost} (CR 702.175) is the same optional additional cost, paid at most once; its entry trigger is Offspring's.
    [GeneratedRegex(@"\A(?:Kicker|Offspring) (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"(?:\A|(?<=\.)\s+)If (?<who>this spell|[^,]+) was (?:kicked|bargained), (?<body>[^.]+\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex KickedSentence();

    [GeneratedRegex(@"\AIf (?<who>[^,]+) was (?:kicked|bargained), it enters(?: the battlefield)? with (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) \+1/\+1 counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex EntryCounterLine();

    [GeneratedRegex(@"\A(?<head>When (?<who>.+?) enters(?: the battlefield)?), if (?:it|that creature|\k<who>) was (?:kicked|bargained), (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex KickedEntryTrigger();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsKicked(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static int OtherChoices(IReadOnlyList<string> choices) => choices.Count(choice => choice != Choice && choice != Adventure.Choice && choice != Evoke.Choice && choice != Dash.Choice && choice != Escape.Choice && choice != Morph.Choice
        && !HybridMana.IsChoice(choice) && choice != Buyback.Choice && choice != Overload.Choice && !Convoke.IsChoice(choice) && choice != Cascade.FreeCastChoice && choice != Madness.Choice
        && !Multikicker.IsChoice(choice) && choice != Plot.Choice && choice != Warp.Choice && choice != Blitz.Choice && choice != Foretell.Choice && choice != JumpStart.Choice && choice != Retrace.Choice && choice != ConditionalAlternativeCost.Spectacle && choice != ConditionalAlternativeCost.Surge && choice != Casualty.Choice && choice != Conspire.Choice && choice != Bargain.Choice && choice != Mayhem.Choice && choice != GraveyardConditionCast.Choice && choice != Sneak.Choice && !Emerge.IsChoice(choice) && choice != WebSlinging.Choice && choice != BorderpostAltCost.Choice && choice != Disturb.Choice && choice != Impending.Choice
        && !choice.StartsWith("magic.split.face:", StringComparison.Ordinal) && choice != MagicCardPool.SplitFuseChoice
        && choice != Teamwork.Choice && choice != GiftCost.Choice && !choice.StartsWith(Splice.ChoicePrefix, StringComparison.Ordinal)
        && !choice.StartsWith(DiscardOrPay.ModePrefix, StringComparison.Ordinal)
        && choice != CastSacrifice.SacrificeMode && choice != CastSacrifice.PayMode && choice != CastSacrifice.DiscardMode && choice != CastReturn.ReturnMode && choice != Flare.Choice && choice != FoilCast.Choice
        && choice != CastTapOrPay.TapMode && choice != CastTapOrPay.BlightMode && choice != CastTapOrPay.PayMode && choice != RevealCastCost.Choice
        && choice != LifeInsteadCost.Choice && choice != RaidAltCast.Choice && choice != CommanderFreeCast.Choice && choice != ModalSpells.EntwineChoice && choice != ImpulsePermission.FreeChoice
        && !choice.StartsWith(ModalSpells.ChoicePrefix, StringComparison.Ordinal)
        && !choice.StartsWith(PhyrexianMana.ChoicePrefix, StringComparison.Ordinal) && !MuldrothaPermission.IsChoice(choice));

    private static bool IsSelf(string who, string name) =>
        who == name || who is "this spell" or "this creature" or "this permanent" or "this artifact" or "this enchantment"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    /// <summary>The kicker mana cost the card prints, or null (also for multikicker, "and/or" and non-mana kickers).</summary>
    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            var generic = 0;
            var colors = new List<MagicColors>();
            foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
            {
                var text = symbol.Groups[1].Value;
                if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                else colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                });
            }
            return new MagicMana.ManaCost(generic, colors);
        }
        return null;
    }

    /// <summary>
    /// An instant or sorcery "&lt;instructions&gt;. If this spell was kicked, &lt;more instructions&gt;.": the base program plus an
    /// untargeted kicked part that only runs for a kicked cast. Null when either part does not read completely.
    /// </summary>
    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, Func<CardDefinition, ICardAbility?> read)
    {
        var text = own.OracleText.Trim();
        if (KickedSentence().Match(text) is not { Success: true } kicked || !IsSelf(kicked.Groups["who"].Value, own.Name)) return null;
        var baseText = text[..kicked.Index].Trim();
        var body = kicked.Groups["body"].Value;
        if (baseText.Length == 0) return null;
        if (body.EndsWith(" instead.", StringComparison.Ordinal) || body.StartsWith("instead ", StringComparison.Ordinal))
            return ReadInstead(own, baseText, body, read);
        if (read(With(own, baseText)) is not ActivatedAbility { Effects.Count: > 0 } program) return null;
        if (read(With(own, char.ToUpperInvariant(body[0]) + body[1..])) is not { Targets.Count: 0, Effects.Count: > 0 } extra
            || !extra.Effects.All(IsPlain)) return null;
        return new ActivatedAbility(program.Id, program.Name, program.Costs, program.Targets,
            [.. program.Effects, new KickedEffect(extra.Effects.Cast<EffectComponent>().ToArray())], own.OracleText);
    }

    /// <summary>
    /// "~ deals 3 damage to any target. If this spell was kicked, it deals 5 damage instead." / "Target creature gets -2/-2 until
    /// end of turn. If this spell was kicked, that creature gets -5/-5 until end of turn instead.": the kicked program is the
    /// base program with the kicked numbers, read only when the kicked sentence repeats the base wording (or a leading part of
    /// it) with "that" for "target". The base runs unkicked, the kicked copy kicked, on the same targets.
    /// </summary>
    private static ICardAbility? ReadInstead(CardDefinition own, string baseText, string body, Func<CardDefinition, ICardAbility?> read)
    {
        var core = body.StartsWith("instead ", StringComparison.Ordinal) ? body["instead ".Length..] : body[..^" instead.".Length] + ".";
        // Only the instruction field's numbers pair up: a generic kicker line ("Kicker {2}")
        // in front of it carries a digit of its own that is not part of the swap.
        var fieldStart = baseText.LastIndexOf('$') + 1;
        var baseNumbers = Regex.Matches(baseText[fieldStart..], @"\d+");
        var kickedNumbers = Regex.Matches(core, @"\d+");
        if (baseNumbers.Count == 0 || baseNumbers.Count != kickedNumbers.Count
            || baseNumbers.Select(match => match.Value).SequenceEqual(kickedNumbers.Select(match => match.Value))) return null;
        static string Shape(string text) => Regex.Replace(text, @"\d+", "N").Replace(" cards", " card", StringComparison.Ordinal).TrimEnd('.');
        var baseTail = Shape(baseText[(fieldStart + baseNumbers[0].Index)..]);
        var kickedTail = Shape(core[kickedNumbers[0].Index..]).Replace("that ", "target ", StringComparison.Ordinal)
            .Replace("those creatures", "creatures", StringComparison.Ordinal)
            // "it deals 4 damage to that creature or player instead" repeats "any target" (Burst Lightning).
            .Replace("target creature or player", "any target", StringComparison.Ordinal)
            .Replace("target permanent or player", "any target", StringComparison.Ordinal);
        if (kickedTail != baseTail && !baseTail.StartsWith(kickedTail + " ", StringComparison.Ordinal)) return null;
        var kickedText = baseText;
        for (var i = baseNumbers.Count - 1; i >= 0; i--)
        {
            var at = fieldStart + baseNumbers[i].Index;
            kickedText = kickedText[..at] + kickedNumbers[i].Value + kickedText[(at + baseNumbers[i].Length)..];
        }
        if (read(With(own, baseText)) is not ActivatedAbility { Effects.Count: > 0 } plain
            || read(With(own, kickedText)) is not ActivatedAbility { Effects.Count: > 0 } kicked
            || !plain.Targets.Select(target => target.Describe()).SequenceEqual(kicked.Targets.Select(target => target.Describe()))
            || !plain.Effects.All(effect => effect is EffectComponent) || !kicked.Effects.All(IsPlain)) return null;
        return new ActivatedAbility(plain.Id, plain.Name, plain.Costs, plain.Targets,
            [new UnkickedEffect(plain.Effects.Cast<EffectComponent>().ToArray()), new KickedEffect(kicked.Effects.Cast<EffectComponent>().ToArray())],
            own.OracleText);
    }

    private static bool IsPlain(IEffect effect) => effect is EffectComponent
        and not (ResolutionChoiceEffect or OptionalPaymentEffect or OptionalTriggerEffect or ChooseOneEffect or EntryScryEffect
            or SurveilEffect or ProliferateEffect or KickedEffect);

    private static CardDefinition With(CardDefinition definition, string text) => new()
    {
        Id = definition.Id, Name = definition.Name, OracleText = text, RulesText = text, Types = definition.Types,
        Keywords = definition.Keywords, Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
        Abilities = definition.Abilities, ManaValue = definition.ManaValue, ManaColors = definition.ManaColors,
        PrintedManaCost = definition.PrintedManaCost, SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
        Rarity = definition.Rarity, RulesVersion = definition.RulesVersion, LocalizedNames = definition.LocalizedNames, Extra = definition.Extra,
    };

    /// <summary>"If ~ was kicked, it enters the battlefield with N +1/+1 counters on it."</summary>
    internal static int? EntryCounters(string name, string line)
    {
        if (EntryCounterLine().Match(line.Trim()) is not { Success: true } match || !IsSelf(match.Groups["who"].Value, name)) return null;
        return match.Groups["n"].Value switch
        {
            "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
            "nine" => 9, "ten" => 10,
            var digits => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : null,
        };
    }

    internal static int EntryCountersOf(CardDefinition definition) =>
        CostOf(definition) is null ? 0 : definition.OracleText.Split('$').Select(line => EntryCounters(definition.Name, line)).FirstOrDefault(n => n is not null) ?? 0;

    /// <summary>"When ~ enters the battlefield, if it was kicked, &lt;body&gt;": the head and body as an ordinary trigger line.</summary>
    internal static string? EntryTriggerTwinText(string line) =>
        KickedEntryTrigger().Match(line.Trim()) is { Success: true } match ? match.Groups["head"].Value + ", " + match.Groups["body"].Value : null;
}

/// <summary>Instructions that only run when the spell was kicked (its resolution's choices hold <see cref="Kicker.Choice"/>).</summary>
internal sealed class KickedEffect(IReadOnlyList<EffectComponent> inner) : EffectComponent
{
    internal IReadOnlyList<EffectComponent> Inner { get; } = inner;
    public override string Id => "kicked:" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => "if this spell was kicked, " + string.Join(", ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (!Kicker.IsKicked(context.Resolution.ChosenModes)) return;
        foreach (var effect in Inner) effect.Resolve(context);
    }
}

/// <summary>Instructions that run only when the spell was not kicked (the base of a "... instead" kicker).</summary>
internal sealed class UnkickedEffect(IReadOnlyList<EffectComponent> inner) : EffectComponent
{
    internal IReadOnlyList<EffectComponent> Inner { get; } = inner;
    public override string Id => "unkicked:" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => "unless this spell was kicked, " + string.Join(", ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (Kicker.IsKicked(context.Resolution.ChosenModes)) return;
        foreach (var effect in Inner) effect.Resolve(context);
    }
}

/// <summary>Intervening "if it was kicked": the source permanent was cast with its kicker paid.</summary>
internal sealed class KickedCondition : ICondition
{
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && source.Tags.Contains(Kicker.Tag);
    public string Describe() => "it was kicked";
}

public sealed partial class MagicRules
{
    // A kicked variant beside every plain cast offer of a card with a mana kicker.
    private IEnumerable<LegalAction> WithKickedOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0 } play || state.Cards.TryGet(play.Card) is null) continue;
            var definition = state.Cards.GetDefinition(play.Card);
            if (IsLand(definition)) continue;
            // Vicious Offering's kicker is a sacrificed permanent, not mana: one kicked offer per eligible permanent.
            if (Kicker.CostOf(definition) is null && ViciousOffering.Of(definition))
            {
                foreach (var victim in ViciousOffering.Eligible(state, play.Player, play.Card, definition))
                {
                    var kickedOffer = play with { ChosenModes = [Kicker.Choice], ChosenCostCards = [victim] };
                    if (Validate(state, kickedOffer).Accepted)
                        yield return offer with { Action = kickedOffer, Label = offer.Label + " (kicked)" };
                }
                continue;
            }
            if (Kicker.CostOf(definition) is null) continue;
            var kicked = play with { ChosenModes = [Kicker.Choice] };
            if (Validate(state, kicked).Accepted) yield return offer with { Action = kicked, Label = offer.Label + " (kicked)" };
        }
    }

    private static void RecordKicked(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } entry
            && Kicker.IsKicked(entry.Resolution.ChosenModes))
            spell.Tags.Add(Kicker.Tag);
    }

    private static void ForgetKicked(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        if (to.Kind is ZoneKind.Battlefield or ZoneKind.Stack) return;
        if (state.Cards.TryGet(card) is { } moved)
        {
            moved.Tags.Remove(Kicker.Tag);
            moved.Tags.RemoveWhere(tag => tag.StartsWith(Multikicker.TagPrefix, StringComparison.Ordinal));
        }
    }
}
