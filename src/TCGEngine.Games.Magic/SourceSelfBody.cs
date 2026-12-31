// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The body of an activated ability whose object is its own source: "Regenerate Drudge Skeletons.", "Untap Vigilant Drake.",
/// "Return Blinking Spirit to its owner's hand.", "Moorland Inquisitor gains first strike until end of turn.". No target is
/// chosen (the source is not targeted), and each instruction does nothing once the source has left the battlefield.
/// </summary>
internal static partial class SourceSelfBody
{
    [GeneratedRegex(@"\ARegenerate (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Regenerate();
    [GeneratedRegex(@"\A[Tt]ap (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Tap();
    [GeneratedRegex(@"\AUntap (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Untap();
    [GeneratedRegex(@"\AReturn (?<who>[^.]+) to its owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Bounce();
    [GeneratedRegex(@"\AExile (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Exile();
    [GeneratedRegex(@"\A(?<who>[^.]+?) gains (?<keyword>[a-z ]+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Gains();
    [GeneratedRegex(@"\A(?<who>[^.]+?) loses (?<keyword>[a-z ]+?)(?<until> until end of turn)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Loses();
    [GeneratedRegex(@"\A[Pp]ut (?<n>a|an|one|two|three|four|five) (?<kind>[a-z]+|-1/-1) counters? on (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamedCounter();
    [GeneratedRegex(@"\A(?<who>[^.]+?) can't (?<what>be blocked|block) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TurnRestriction();
    [GeneratedRegex(@"\A(?<who>[^.]+?) has base power and toughness (?<p>\d{1,2})/(?<t>\d{1,2}) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BasePowerToughness();
    [GeneratedRegex(@"\A(?<who>[^.]+?) becomes (?<p>\d{1,2})/(?<t>\d{1,2}) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BecomesBasePowerToughness();
    [GeneratedRegex(@"\A(?<who>[^.]+?) can attack this turn as though it didn't have defender\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CanAttackIgnoringDefender();

    // The keywords a turn-bound grant is honoured for by combat, targeting and destruction.
    private static readonly HashSet<string> Grantable = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.DoubleStrike, MagicKeywords.Deathtouch,
        MagicKeywords.Lifelink, MagicKeywords.Trample, MagicKeywords.Vigilance, MagicKeywords.Haste,
        MagicKeywords.Hexproof, MagicKeywords.Indestructible, MagicKeywords.Shroud, MagicKeywords.Menace, MagicKeywords.Reach,
        // Evasion that blocking reads through HasBlockingKeyword, which sees a turn-bound grant.
        MagicKeywords.Fear, MagicKeywords.Intimidate, MagicKeywords.Shadow, MagicKeywords.Horsemanship, MagicKeywords.Skulk,
        MagicKeywords.Plainswalk, MagicKeywords.Islandwalk, MagicKeywords.Swampwalk, MagicKeywords.Mountainwalk, MagicKeywords.Forestwalk,
        // Banding is honoured by attack-band validation and band damage division (CR 702.22).
        MagicKeywords.Banding,
    };

    internal static bool IsGrantable(string keyword) => Grantable.Contains(keyword);

    private static bool IsSelf(string who, string name) =>
        who == name || who is "this creature" or "this permanent" or "this artifact" or "this land" or "this Vehicle"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static IEffect? Read(string name, string body)
    {
        if (Regenerate().Match(body) is { Success: true } regenerate && IsSelf(regenerate.Groups["who"].Value, name))
            return new RegenerateSourceEffect();
        if (Tap().Match(body) is { Success: true } tap && IsSelf(tap.Groups["who"].Value, name))
            return new TapSourceEffect();
        if (Untap().Match(body) is { Success: true } untap && IsSelf(untap.Groups["who"].Value, name))
            return new UntapSourceEffect();
        if (Bounce().Match(body) is { Success: true } bounce && IsSelf(bounce.Groups["who"].Value, name))
            return new ReturnSourceToOwnersHandEffect();
        if (Exile().Match(body) is { Success: true } exile && IsSelf(exile.Groups["who"].Value, name))
            return new ExileSourceEffect();
        if (Gains().Match(body) is { Success: true } gains && IsSelf(gains.Groups["who"].Value, name)
            && Grantable.Contains(gains.Groups["keyword"].Value))
            return new GrantSourceKeywordEffect(gains.Groups["keyword"].Value);
        if (Loses().Match(body) is { Success: true } loses && IsSelf(loses.Groups["who"].Value, name)
            && LoseSourceKeywordEffect.RemovableKeywords.Contains(loses.Groups["keyword"].Value, StringComparer.OrdinalIgnoreCase))
            return new LoseSourceKeywordEffect(loses.Groups["keyword"].Value, persistent: !loses.Groups["until"].Success);
        // "Put a charge counter on ~." / "put a spore counter on ~.": a named counter on the source (CR 122.1).
        if (NamedCounter().Match(body) is { Success: true } counter && IsSelf(counter.Groups["who"].Value, name)
            && counter.Groups["kind"].Value is not ("+1/+1" or "a" or "an"))
            return new NamedCounterOnSourceEffect(counter.Groups["kind"].Value, counter.Groups["n"].Value switch
            {
                "two" => 2, "three" => 3, "four" => 4, "five" => 5, _ => 1,
            });
        // "~ can't be blocked this turn." / "~ can't block this turn.": the same turn-bound marks combat reads for a target.
        if (TurnRestriction().Match(body) is { Success: true } restricted && IsSelf(restricted.Groups["who"].Value, name))
            return restricted.Groups["what"].Value == "block"
                ? new SourceTurnRestrictionEffect(CannotBlockUntilEndOfTurnEffect.Kind, "this permanent can't block this turn")
                : new SourceTurnRestrictionEffect(CannotBeBlockedThisTurnEffect.Kind, "this permanent can't be blocked this turn");
        if (BasePowerToughness().Match(body) is { Success: true } basePt && IsSelf(basePt.Groups["who"].Value, name)
            && int.TryParse(basePt.Groups["p"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var basePower)
            && int.TryParse(basePt.Groups["t"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var baseToughness))
            return new BasePowerToughnessEffect(basePower, baseToughness);
        if (BecomesBasePowerToughness().Match(body) is { Success: true } becomesBase && IsSelf(becomesBase.Groups["who"].Value, name)
            && int.TryParse(becomesBase.Groups["p"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var becomesPower)
            && int.TryParse(becomesBase.Groups["t"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var becomesToughness))
            return new BasePowerToughnessEffect(becomesPower, becomesToughness);
        if (CanAttackIgnoringDefender().Match(body) is { Success: true } canAttack && IsSelf(canAttack.Groups["who"].Value, name))
            return new SourceCanAttackIgnoringDefenderEffect();
        return null;
    }
}

/// <summary>"Regenerate this creature" (CR 701.19a): a shield on the source, used by the next destruction this turn.</summary>
public sealed class RegenerateSourceEffect : EffectComponent
{
    public override string Id => "regenerate-source";
    public override string Describe() => "regenerate this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            RegenerateTargetEffect.GrantShield(context.State, source);
    }
}

internal sealed class UntapSourceEffect : EffectComponent
{
    public override string Id => "untap-source";
    public override string Describe() => "untap this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true } source)
            context.Runtime.Untap(source.Id);
    }
}

internal sealed class GrantSourceKeywordEffect(string keyword) : EffectComponent
{
    internal string Keyword { get; } = keyword;
    public override string Id => $"source-gains:{Keyword}";
    public override string Describe() => $"this permanent gains {Keyword} until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && GrantKeywordUntilEndOfTurnEffect.TryGrant(source, Keyword, context.State.TurnNumber))
            context.Log($"{MagicCardNames.Name(context, source)} gains {Keyword} until end of turn.");
    }
}

/// <summary>A turn-bound combat restriction on the ability's own source ("~ can't be blocked this turn").</summary>
internal sealed class SourceTurnRestrictionEffect(string kind, string description) : EffectComponent
{
    internal string Kind { get; } = kind;
    public override string Id => $"source-restriction:{Kind}";
    public override string Describe() => description;

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var entry = new TurnBoundEffect(Kind, null, context.State.TurnNumber);
        if (!source.TurnBound.Contains(entry)) source.TurnBound.Add(entry);
        context.Log("This permanent " + (Kind == CannotBlockUntilEndOfTurnEffect.Kind ? "can't block" : "can't be blocked") + " this turn.");
    }
}

/// <summary>"Put a charge counter on ~": counters of a named kind on the ability's own source.</summary>
internal sealed class NamedCounterOnSourceEffect(string kind, int count) : EffectComponent
{
    internal string Kind { get; } = kind;
    internal int Count { get; } = count;
    public override string Id => $"counter-source:{Kind}:{Count}";
    public override string Describe() => $"put {Count} {Kind} counter(s) on this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.AddCounter(source.Id, Kind, Count);
    }
}

/// <summary>"Put a loyalty counter on each planeswalker you control" (Mila, Crafty Companion).</summary>
internal sealed class LoyaltyOnEachPlaneswalkerEffect : EffectComponent
{
    public override string Id => "counter-loyalty-each-planeswalker";
    public override string Describe() => "put a loyalty counter on each planeswalker you control";

    public override void Resolve(EffectContext context)
    {
        var planeswalkers = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Planeswalker))
            .Select(card => card.Id)
            .ToArray();
        foreach (var planeswalker in planeswalkers)
            context.Runtime.AddCounter(planeswalker, MagicCounters.Loyalty, 1);
        if (planeswalkers.Length > 0)
            context.Log(FormattableString.Invariant($"Each planeswalker you control gets a loyalty counter."));
    }
}

/// <summary>"Put a corpse counter on Scavenging Ghoul for each creature that died this turn":
/// counters of a named kind on the source, counted from this turn's deaths (mirrored on the
/// controller's resources by MagicRules.RecordCreatureDeath).</summary>
internal sealed class DeathsThisTurnCountersEffect(string kind) : EffectComponent
{
    internal string Kind { get; } = kind;
    public override string Id => $"counter-source-by-deaths:{Kind}";
    public override string Describe() => $"put a {Kind} counter on this permanent for each creature that died this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var deaths = context.State.Player(context.Controller).Resources[InterveningIfGate.CreatureDeathCountKey];
        var count = (int)Math.Clamp(deaths, 0, int.MaxValue);
        if (count > 0) context.Runtime.AddCounter(source.Id, Kind, count);
    }
}
