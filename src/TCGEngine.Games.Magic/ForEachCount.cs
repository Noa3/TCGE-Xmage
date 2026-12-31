// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The count after "for each" / "where X is the number of", read as a function of the current game seen from the source
/// (CR 107.3, 608.2h): permanents of any <see cref="PermanentSubject"/> description ("other attacking Goblin", "land you
/// control", "Elf on the battlefield"), cards in a hand or graveyard, counters on the source, Auras or Equipment attached
/// to it and basic land types among lands you control (domain). Anything else is null, never a guessed number.
/// </summary>
public static partial class ForEachCount
{
    public delegate int Count(MatchState state, CardInstance source);

    [GeneratedRegex(@"\A(?<kind>\+1/\+1|-1/-1|[a-z]+) counter on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterOn();

    [GeneratedRegex(@"\A(?<kind>(?:[a-z]+ (?:and/or|or|and) )?[a-z]+ )?card in (?<where>your hand|your graveyard|all graveyards|your opponents' graveyards|each graveyard|target player's graveyard)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex CardIn();

    [GeneratedRegex(@"\A(?<kind>Aura|Equipment|Aura and Equipment) attached to (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachedTo();

    [GeneratedRegex(@"\A(?<subtype>[A-Za-z][A-Za-z'’\-]*(?: [A-Za-z][A-Za-z'’\-]*)?) that died this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeThatDied();

    private static readonly string[] BasicTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    /// <param name="onBattlefield">Whether the source is certainly still on the battlefield when counting. A leave or death
    /// trigger's source has become a new object without its counters or attachments (CR 400.7), so those counts are refused.</param>
    public static Count? Read(string clause, string cardName, bool onBattlefield = true)
    {
        var text = clause.Trim().TrimEnd('.');
        // "land you control and each land card in your graveyard" (Multani): the sum of two counts.
        if (text.IndexOf(" and each ", StringComparison.Ordinal) is var both and > 0
            && Read(text[..both], cardName, onBattlefield) is { } firstCount && Read(text[(both + " and each ".Length)..], cardName, onBattlefield) is { } secondCount)
            return (state, source) => firstCount(state, source) + secondCount(state, source);
        bool Self(string who) => who == cardName || who is "it" or "~" or "this creature" or "this artifact" or "this enchantment"
            || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')];
        if (CounterOn().Match(text) is { Success: true } counter && Self(counter.Groups["who"].Value))
        {
            if (!onBattlefield) return null;
            var kind = counter.Groups["kind"].Value;
            return (_, source) => source.CounterTotal(kind);
        }
        if (AttachedTo().Match(text) is { Success: true } attached && Self(attached.Groups["who"].Value))
        {
            if (!onBattlefield) return null;
            var kinds = attached.Groups["kind"].Value.Split(" and ");
            return (state, source) => state.Battlefields.Count(permanent => permanent.AttachedTo == source.Id
                && kinds.Any(kind => MagicRules.HasCurrentSubtype(state, permanent.Id, kind)));
        }
        // Death counts of this turn ("for each creature that died this turn", "for each Zubera that died this turn"),
        // mirrored on every player's resources and snapshotted with them.
        if (text is "creature that died this turn" or "creatures that died this turn")
            return (state, source) => state.Player(source.Controller).Resources[InterveningIfGate.CreatureDeathCountKey];
        if (text is "nontoken creature that died this turn" or "nontoken creatures that died this turn")
            return (state, source) => state.Player(source.Controller).Resources[InterveningIfGate.NontokenCreatureDeathCountKey];
        if (SubtypeThatDied().Match(text) is { Success: true } diedSubtype
            && CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(diedSubtype.Groups["subtype"].Value), out var canonicalSubtype))
            return (state, source) => state.Player(source.Controller).Resources[MagicRules.DeathSubtypeKey(canonicalSubtype)];
        // Multikicker: the number of times the source was kicked (its tag, set as it was cast).
        if (text is "time it was kicked" or "time this spell was kicked" || Self(text.StartsWith("time ", StringComparison.Ordinal) && text.EndsWith(" was kicked", StringComparison.Ordinal)
                ? text["time ".Length..^" was kicked".Length] : "-"))
            return (_, source) => Multikicker.TimesOf(source);
        // "for each creature blocking it" / "... blocking it beyond the first" (Elvish Berserker, Johtull Wurm):
        // counted from the attacking creature's current blockers as the trigger resolves.
        if (text is "creature blocking it" or "creature blocking this creature" or "creature blocking ~")
        {
            if (!onBattlefield) return null;
            return (state, source) => source.BlockedBy.Count(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield });
        }
        if (text is "creature it's blocking" or "creature it is blocking" or "creature this creature is blocking" or "creature ~ is blocking")
        {
            if (!onBattlefield) return null;
            return (state, source) => source.BlockedBy.Count(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield });
        }
        if (text is "creature blocking it beyond the first" or "creature blocking this creature beyond the first"
            or "creature blocking ~ beyond the first")
        {
            if (!onBattlefield) return null;
            return (state, source) => Math.Max(0, source.BlockedBy.Count(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }) - 1);
        }
        // "for each color among permanents you control" (Faeburrow Elder): the five colors (CR 105.1) that at least one
        // permanent you control currently has (layer 5, CR 613.1e); colorless is not a color (CR 105.2c).
        if (text == "color among permanents you control")
            return (state, source) => ColorsAmongPermanents(state, source.Controller);
        if (text == "basic land type among lands you control")
            return (state, source) => BasicTypes.Count(type => state.Battlefields.Any(permanent => permanent.Controller == source.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Land) && MagicRules.HasCurrentSubtype(state, permanent.Id, type)));
        // "noncreature, nonland card(s) in your graveyard" (The Lord Master of Hell's Starfall).
        if (text is "noncreature, nonland card in your graveyard" or "noncreature, nonland cards in your graveyard")
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order.Count(id =>
                state.Cards.TryGet(id) is not null && !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)
                && !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land));
        if (CardIn().Match(text) is { Success: true } cards)
        {
            if (CardKind(cards.Groups["kind"].Value.Trim()) is not { } matches) return null;
            var where = cards.Groups["where"].Value;
            if (where == "target player's graveyard") return null;
            return (state, source) => state.Cards.All().Count(card => matches(state.Cards.GetDefinition(card.Id)) && where switch
            {
                "your hand" => card.Zone == ZoneId.Of(ZoneKind.Hand, source.Controller),
                "your graveyard" => card.Zone == ZoneId.Of(ZoneKind.Graveyard, source.Controller),
                "your opponents' graveyards" => card.Zone.Kind == ZoneKind.Graveyard && card.Zone.Owner is { } owner && owner != source.Controller,
                _ => card.Zone.Kind == ZoneKind.Graveyard,
            });
        }
        if (ReadNamed(text, cardName) is { } namedCount) return namedCount;
        // Permanents: "[other] <description> [on the battlefield]".
        var other = text.StartsWith("other ", StringComparison.Ordinal);
        if (other) text = text["other ".Length..];
        if (text.EndsWith(" on the battlefield", StringComparison.Ordinal)) text = text[..^" on the battlefield".Length];
        // "other attacking ~" counts other permanents named like the source (Aurochs): its name is not a description.
        var named = text == cardName || text.EndsWith(" " + cardName, StringComparison.Ordinal);
        var subjectText = named ? text[..^cardName.Length].Trim() : text;
        if (named && subjectText.Length > 0 && subjectText != "attacking") return null;
        var test = named ? (PermanentSubject.Test)((state, card, _) => !card.IsFaceDown && state.Cards.GetDefinition(card.Id).Name == cardName)
            : PermanentSubject.Read(CapitalizedTypes(subjectText));
        if (test is null) return null;
        var attacking = named && subjectText == "attacking";
        return (state, source) => state.Battlefields.Count(permanent => (!other || permanent.Id != source.Id)
            && (!attacking || PermanentSubject.Read("attacking creature")!(state, permanent, source.Controller))
            && test(state, permanent, source.Controller));
    }

    internal static int ColorsAmongPermanents(MatchState state, PlayerId controller)
    {
        var colors = state.Battlefields.Where(card => card.Controller == controller)
            .SelectMany(card => MagicRules.CurrentColorSymbols(state, card.Id))
            .Select(MagicKeywords.ProtectionColors.SymbolToName).ToHashSet(StringComparer.Ordinal);
        return AddAnyManaEffect.AllColours.Count(color => colors.Contains(
            MagicKeywords.ProtectionColors.SymbolToName(color.Letter().ToString())));
    }

    private static readonly string[] Qualifiers = [" you control", " you don't control", " your opponents control", " an opponent controls",
        " on the battlefield", " in ", " on ", " attached ", " with ", " without "];

    [GeneratedRegex(@"\A(?<base>.+) (?<sign>plus|minus) (?<n>\d{1,3})\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberOffset();

    /// <summary>"where X is the number of Elves on the battlefield": the plural count read as its "for each" singular.
    /// A trailing "plus N" / "minus N" offsets the count (Ivory Tower: hand size minus 4).</summary>
    public static Count? ReadNumberOf(string plural, string cardName, bool onBattlefield = true)
    {
        var text = plural.Trim().TrimEnd('.');
        if (NumberOffset().Match(text) is { Success: true } offset
            && ReadNumberOf(offset.Groups["base"].Value, cardName, onBattlefield) is { } counted
            && int.TryParse(offset.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var shift))
        {
            var minus = offset.Groups["sign"].Value == "minus";
            return (state, source) => minus
                ? Math.Max(0, counted(state, source) - shift)
                : counted(state, source) + shift;
        }
        if (text.StartsWith("times ", StringComparison.Ordinal) && text.EndsWith(" was kicked", StringComparison.Ordinal))
            return Read("time" + text["times".Length..], cardName, onBattlefield);
        return SingularSubject(text) is { } singular ? Read(singular, cardName, onBattlefield) : null;
    }

    /// <summary>The singular noun phrase of a counted plural ("creatures you control" -&gt; "creature you control").</summary>
    internal static string? SingularSubject(string plural)
    {
        var text = plural.Trim().TrimEnd('.');
        var end = Qualifiers.Select(qualifier => text.IndexOf(qualifier, StringComparison.Ordinal)).Where(at => at > 0).DefaultIfEmpty(text.Length).Min();
        var head = text[..end];
        var space = head.LastIndexOf(' ');
        var noun = head[(space + 1)..];
        var singular = noun.EndsWith("ves", StringComparison.Ordinal) ? noun[..^3] + "f"
            // "Zombies" is "Zombie" + s, not a consonant-y plural: the ies rule below would give "Zomby".
            : noun.EndsWith("bies", StringComparison.Ordinal) ? noun[..^1]
            : noun.EndsWith("ies", StringComparison.Ordinal) ? noun[..^3] + "y"
            : noun is "Plains" ? noun
            : noun.EndsWith("ss", StringComparison.Ordinal) ? null
            : noun.EndsWith('s') ? noun[..^1] : null;
        return singular is null ? null : head[..(space + 1)] + singular + text[end..];
    }

    // "goblin" in older printings is the Goblin type.
    private static string CapitalizedTypes(string text) =>
        string.Join(' ', text.Split(' ').Select(word => word.Length > 0 && char.IsLower(word[0])
            && PermanentSubject.CreatureTypeNoun(char.ToUpperInvariant(word[0]) + word[1..]) is not null
            && PermanentSubject.CreatureTypeNoun(word) is null ? char.ToUpperInvariant(word[0]) + word[1..] : word));

    internal static Func<CardDefinition, bool>? CardKind(string kind) => kind switch
    {
        "" or "card" => _ => true,
        "noncreature" => definition => !definition.HasType(MagicCardTypes.Creature),
        "nonland" => definition => !definition.HasType(MagicCardTypes.Land),
        "creature" or "land" or "artifact" or "enchantment" or "instant" or "sorcery" or "planeswalker" or "permanent"
            => definition => kind == "permanent" ? MagicCardTypes.IsPermanent(definition.Types)
                : definition.HasType(char.ToUpperInvariant(kind[0]) + kind[1..]),
        "instant and sorcery" or "instant or sorcery" or "instant and/or sorcery"
            => definition => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        "artifact and/or creature" or "artifact or creature"
            => definition => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Creature),
        _ => null,
    };
}

/// <summary>"it gets +1/+1 until end of turn for each other attacking Goblin": the source's pump, counted on resolution.</summary>
internal sealed class CountedSelfPumpEffect(int power, int toughness, string counted, ForEachCount.Count count) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string Counted { get; } = counted;
    public override string Id => FormattableString.Invariant($"magic:counted-self-pump{Power:+#;-#;0}/{Toughness:+#;-#;0}:{Counted}");
    public override string Describe() => FormattableString.Invariant($"this creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn for each {Counted}");

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var times = count(context.State, source);
        if (times <= 0) return;
        var origin = context.Resolution.Source.ToString();
        if (Power != 0) context.Runtime.AddCounterModifier(source.Id, new StatModifier("power", Power * times, origin, context.State.TurnNumber));
        if (Toughness != 0) context.Runtime.AddCounterModifier(source.Id, new StatModifier("toughness", Toughness * times, origin, context.State.TurnNumber));
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, source)} gets {Power * times:+#;-#;0}/{Toughness * times:+#;-#;0} until end of turn."));
    }
}

/// <summary>"~ gets +X/+X until end of turn, where X is its power" (Chameleon Colossus): the
/// source pumps itself by its current power.</summary>
internal sealed class SelfPowerPumpEffect : EffectComponent
{
    public override string Id => "magic:self-power-pump";
    public override string Describe() => "this creature gets +X/+X until end of turn, where X is its power";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var power = MagicRules.PowerOf(context.State, source);
        if (power <= 0) return;
        var origin = context.Resolution.Source.ToString();
        context.Runtime.AddCounterModifier(source.Id, new StatModifier("power", power, origin, context.State.TurnNumber));
        context.Runtime.AddCounterModifier(source.Id, new StatModifier("toughness", power, origin, context.State.TurnNumber));
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, source)} gets +{power}/+{power} until end of turn."));
    }
}

/// <summary>
/// "you gain 1 life for each Elf you control" / "draw a card for each ..." / "you draw X cards and you lose X life, where X
/// is ...": a player instruction for the controller, counted on resolution from the source.
/// </summary>
internal sealed class CountedGainOrDrawEffect(bool draw, int each, string counted, ForEachCount.Count count, bool lose = false) : EffectComponent
{
    internal bool Draw { get; } = draw;
    internal bool Lose { get; } = lose;
    internal int Each { get; } = each;
    internal string Counted { get; } = counted;
    public override string Id => FormattableString.Invariant($"magic:counted-{(Draw ? "draw" : Lose ? "lose" : "gain")}:{Each}:{Counted}");
    public override string Describe() => Draw ? $"draw a card for each {Counted}"
        : FormattableString.Invariant($"you {(Lose ? "lose" : "gain")} {Each} life for each {Counted}");

    public override void Resolve(EffectContext context)
    {
        // The source's last known information counts when it has left (CR 608.2h).
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
        var times = count(context.State, source) * Each;
        if (times <= 0) return;
        if (Draw) context.Runtime.DrawCard(context.Controller, times);
        else if (Lose) context.Runtime.LoseLife(context.Controller, times);
        else context.Runtime.GainLife(context.Controller, times);
    }
}

/// <summary>"Target creature gets +X/+X until end of turn, where X is the number of Elves on the battlefield": counted on resolution.</summary>
internal sealed class CountedTargetPumpEffect(int power, int toughness, string counted, ForEachCount.Count count) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string Counted { get; } = counted;
    public override string Id => FormattableString.Invariant($"magic:counted-target-pump{Power:+#;-#;0}/{Toughness:+#;-#;0}:{Counted}");
    public override string Describe() => FormattableString.Invariant($"target creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn for each {Counted}");

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
        var times = count(context.State, source);
        if (times <= 0) return;
        var origin = context.Resolution.Source.ToString();
        if (Power != 0) context.Runtime.AddCounterModifier(target.Id, new StatModifier("power", Power * times, origin, context.State.TurnNumber));
        if (Toughness != 0) context.Runtime.AddCounterModifier(target.Id, new StatModifier("toughness", Toughness * times, origin, context.State.TurnNumber));
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, target)} gets {Power * times:+#;-#;0}/{Toughness * times:+#;-#;0} until end of turn."));
    }
}
