// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5.
//   Mage/src/main/java/mage/abilities/dynamicvalue/DynamicValue.java
//   Mage/src/main/java/mage/abilities/dynamicvalue/common/StaticValue.java
// See docs/XMAGE_PORT.md.

/// <summary>
/// A number a card computes at the moment it resolves, not a number written on the card.
/// </summary>
/// <remarks>
/// <para>
/// This is the second thing a text reader cannot reach, and it is what most of xmage's effect
/// constructors take instead of an <c>int</c>. <c>new DamageTargetEffect(3)</c> is a static value;
/// <c>new DamageTargetEffect(new CountMTimes(...))</c> is a number that depends on the board when the
/// effect resolves. Without this, every card whose amount is written as an expression has to be
/// reduced to a constant at import time — which means a card that counted creatures would count
/// whatever creatures existed when the catalogue was read.
/// </para>
/// <para>
/// The value is computed during resolution, from the same state the effect is about to change.
/// That ordering is the rule: "damage equal to the number of creatures you control" is evaluated
/// before the damage, or the answer is off by whatever the damage did.
/// </para>
/// </remarks>
public interface IDynamicValue
{
    /// <summary>The value right now, for the ability that is resolving.</summary>
    /// <param name="resolution">
    /// The resolution running the effect. Its targets are the answer to "its", and it is the only
    /// thing that can say which spell a value belongs to - a card id cannot, because a spell's
    /// targets are not the spell's own card and are not findable from it once it has left the stack.
    /// </param>
    int Amount(MatchState state, AbilityResolution resolution);

    /// <summary>How the card shows it while it is on the stack, e.g. "X" or "the number of Spirits".</summary>
    string Describe();
}

/// <summary>A fixed number, printed on the card: <c>StaticValue</c>.</summary>
public sealed record StaticValue(int Value) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => Value;

    public string Describe() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// A number the card leaves open, printed as X.
/// </summary>
/// <remarks>
/// Distinct from <see cref="StaticValue"/>, and the distinction is the whole point: a card with "{X}"
/// is cast for however much the player paid, and the amount of an effect that scales with X depends
/// on that choice. Reading X as zero would make such a card do nothing, and reading it as one would
/// make it a card that quietly works wrong.
/// </remarks>
public sealed record XValue : IDynamicValue
{
    private const string Prefix = "x:";

    internal static string Choice(int value) => FormattableString.Invariant($"{Prefix}{value}");

    internal static string StackLabel(string name, int x) => FormattableString.Invariant($"Cast {name} (X = {x})");

    internal static bool TryRead(IReadOnlyList<string>? choices, out int value)
    {
        // The x: mode may ride beside other cast modes (a multikicker count); the first one wins.
        value = 0;
        return choices?.FirstOrDefault(choice => choice.StartsWith(Prefix, StringComparison.Ordinal)) is { } chosen
            && int.TryParse(chosen.AsSpan(Prefix.Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out value) && chosen == Choice(value);
    }

    public int Amount(MatchState state, AbilityResolution resolution) =>
        TryRead(resolution.ChosenModes, out var value) ? value
            : throw new InvalidOperationException("An X effect requires a bound casting announcement.");

    public string Describe() => "X";
}

/// <summary>
/// The greatest current power among creatures the resolution's controller controls
/// ("where X is the greatest power among creatures you control"), floored at zero.</summary>
public sealed record GreatestPowerAmongControlledCreatures : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields
            .Where(permanent => permanent.Controller == resolution.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature))
            .Select(permanent => Math.Max(0, MagicRules.PowerOf(state, permanent))).DefaultIfEmpty(0).Max();

    public string Describe() => "the greatest power among creatures you control";
}

/// <summary>
/// The greatest current power among non-Human creatures the resolution's controller controls
/// ("draw cards equal to the greatest power among non-Human creatures you control", Return of the Wildspeaker),
/// floored at zero.
/// </summary>
public sealed record GreatestPowerAmongNonHumanControlledCreatures : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields
            .Where(permanent => permanent.Controller == resolution.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentSubtype(state, permanent.Id, "Human"))
            .Select(permanent => Math.Max(0, MagicRules.PowerOf(state, permanent))).DefaultIfEmpty(0).Max();

    public string Describe() => "the greatest power among non-Human creatures you control";
}

/// <summary>The number of creatures the resolution's controller controls ("where X is the number
/// of creatures you control", Craterhoof Behemoth).</summary>
public sealed record NumberOfCreaturesYouControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(permanent => permanent.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature));

    public string Describe() => "the number of creatures you control";
}

/// <summary>The number of creatures the resolution's target player controls.</summary>
public sealed record NumberOfCreaturesTargetPlayerControls : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (resolution.PlayerTargets is not [var target, ..] || !state.TryGetPlayer(target, out var player) || player.HasLost)
            return 0;
        return state.Battlefields.Count(permanent => permanent.Controller == target
            && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature));
    }

    public string Describe() => "the number of creatures target player controls";
}

/// <summary>The number of lands the resolution's controller controls ("equal to the number of
/// lands you control", Bumi Bash).</summary>
public sealed record NumberOfLandsYouControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(permanent => permanent.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Land));

    public string Describe() => "the number of lands you control";
}

/// <summary>Tapped lands controlled by the resolution controller's opponents ("for each tapped
/// land your opponents control", Mana Geyser).</summary>
public sealed record TappedLandsOpponentsControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var opponents = state.OpponentsOf(resolution.Controller).Select(opponent => opponent.Id).ToHashSet();
        return state.Battlefields.Count(card => card.IsTapped && opponents.Contains(card.Controller)
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land));
    }

    public string Describe() => "tapped land your opponents control";
}

/// <summary>
/// A target's printed power, for "life equal to its power" and "damage equal to its power".
/// </summary>
/// <remarks>
/// Swords to Plowshares is in 27 of the 82 real Commander decks and is the reason this exists.
/// Without it the printed text has no expression: "life equal to its power" is not a number a
/// reader can pull out of the sentence, and a card that would only work if the reader guessed a
/// number is a card that would be wrong on some board and right on another.
/// </remarks>
public sealed record TargetPower(int Slot) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        // "its" is the target of the spell that is running - not of whatever else is on the stack.
        // Searching the stack for any resolution this controller owns picked the wrong card as soon
        // as a second spell was cast, and found nothing once the item had left the stack, which is
        // exactly when this has to work: the exile has already moved the card by then.
        //
        // The card is read by id, so it still resolves after the exile: the instance is the same
        // object, only its zone has changed, and a creature's power does not depend on its zone.
        var target = Resolving(state, resolution, Slot);

        if (target is null)
            return 0;

        // MagicRules.PowerOf, not the definition's printed number: "equal to its power" is the
        // creature's power right now (CR 208.1), and a creature carrying a +3/+3 counter has a
        // different power than the card prints.
        return MagicRules.PowerOf(state, target);
    }

    /// <summary>"its power" — how the card reads while the spell is on the stack.</summary>
    public string Describe() => "its power";

    /// <summary>
    /// The target at a slot, from the spell that is resolving right now.
    /// </summary>
    /// <remarks>
    /// Keyed on the resolving spell's own card, not on "the controller's spell". Two problems with
    /// the looser lookup, both of which showed up as a payout of zero: it picked the wrong card when
    /// a second spell of the same controller was on the stack, and it picked nothing once the target
    /// had left the zone it was chosen in - which is precisely when a "life equal to its power" is
    /// read, because the exile has already happened.
    ///
    /// The card instance is read through the registry by id, so it still resolves after the exile
    /// moved it: the instance object is the same one, only its zone changed.
    /// </remarks>
    /// <summary>The target at a slot, or null when the slot is empty or nothing is there.</summary>
    /// <remarks>
    /// The id is not checked for validity. A target that has left every zone is still the same card
    /// instance, and "life equal to its power" is read after the exile has already moved it - so a
    /// validity check here is a check that fails exactly when the number is needed. The registry is
    /// asked instead, and a card that was never there comes back as null.
    /// </remarks>
    private static CardInstance? Resolving(MatchState state, AbilityResolution resolution, int slot)
    {
        if (resolution.Targets.Count <= slot)
            return null;

        return state.Cards.TryGet(resolution.Targets[slot]);
    }
}

/// <summary>How many creatures a player controls — the most common scaling in the game.</summary>
public sealed record CountCreaturesYouControl(MagicFilter.PermanentKind Kind = MagicFilter.PermanentKind.Creature)
    : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(c =>
            c.Controller == resolution.Controller
            && (c.IsFaceDown ? Kind == MagicFilter.PermanentKind.Creature
                : state.Cards.GetDefinition(c.Id).HasType(TypeName(Kind))));

    public string Describe() => "the number of " + (Kind == MagicFilter.PermanentKind.Creature ? "creatures" : "permanents") + " you control";

    private static string TypeName(MagicFilter.PermanentKind kind) => kind switch
    {
        MagicFilter.PermanentKind.Creature => MagicCardTypes.Creature,
        MagicFilter.PermanentKind.Artifact => MagicCardTypes.Artifact,
        MagicFilter.PermanentKind.Enchantment => MagicCardTypes.Enchantment,
        _ => MagicCardTypes.Land,
    };
}

/// <summary>The number of permanents the controller controls that are creatures and/or Vehicles
/// (Collision Course's counted X).</summary>
internal sealed record CreatureOrVehicleCount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => card.Controller == resolution.Controller
            && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, card.Id, "Vehicle")));

    public string Describe() => "the number of creatures and/or Vehicles you control";
}

/// <summary>How many cards are in the targeted player's hand (Jeska's Will's "for each card in
/// target opponent's hand").</summary>
internal sealed record TargetHandCardCount(int Slot = 0) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets.Count > Slot
            ? state.Zone(ZoneId.Of(ZoneKind.Hand, resolution.PlayerTargets[Slot])).Count
            : 0;

    public string Describe() => "the number of cards in target player's hand";
}

/// <summary>How many cards are in a player's hand — the other common scaling.</summary>
public sealed record CountCardsInHand(bool Yours = true) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var player = Yours
            ? resolution.Controller
            : state.OpponentOf(resolution.Controller).Id;

        return state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Count;
    }

    public string Describe() => (Yours ? "the number of cards in your hand" : "the number of cards in an opponent's hand");
}

/// <summary>
/// A fixed number times a scaling one — "damage equal to twice the number of Goblins you control".
/// </summary>
/// <remarks>
/// The composition is a class rather than a lambda so a replay can rebuild it: an effect that closed
/// over a delegate would not survive being written to a file and read back, and a card whose amount
/// depends on the board is exactly the card that must replay identically.
/// </remarks>
public sealed record ScaledValue(IDynamicValue Base, int Factor) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        Base.Amount(state, resolution) * Factor;

    public string Describe() => Factor == 1 ? Base.Describe() : $"{Factor} times ({Base.Describe()})";
}

/// <summary>
/// "where X is <i>Esper Sentinel</i>'s power" - the power of the card that owns the sentence.
/// </summary>
/// <remarks>
/// <para>
/// Not the target's power, and not the printed power. A trigger reads its own source's power at the
/// moment the question is asked, and Esper Sentinel's is 4 with a counter and 6 with two - a card
/// that charges its printed number would be a card whose cost never moves, in a game where the
/// whole point of the card is that it does.
/// </para>
/// <para>
/// It reads <c>resolution.Source</c> and not the definition, because a trigger's resolution is the
/// only thing that says which permanent is speaking. Two Esper Sentinels on the board produce two
/// triggers, and they are two different permanents with two different powers.
/// </para>
/// <para>
/// The source may be invalid - a trigger whose permanent has left the game. CR 603.6d: a trigger
/// that would do something has to still have something to do it with, and 0 is the honest answer
/// for a permanent that is not there. It is not an exception, because a card that throws when its
/// own creature dies is a card that breaks the game it is in.
/// </para>
/// </remarks>
public sealed record SourcePower : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (!resolution.Source.IsValid)
            return 0;

        var source = state.Cards.Get(resolution.Source);

        return source is null ? 0 : MagicRules.PowerOf(state, source);
    }

    public string Describe() => "this permanent's power";
}

/// <summary>
/// "for each Equipment attached to Kemba, Kha Regent" - how many of a card type sit on the source.
/// </summary>
/// <remarks>
/// <para>
/// Counts what is attached, not what is on the board. A Kemba with three Equipment on it makes
/// three Cats, and a Kemba with three Equipment on the *opponent's* side is not a thing: the printed
/// word is "attached to", and counting "Equipment you control" instead would include an Equipment
/// that is simply lying on the battlefield and produce a token nobody printed.
/// </para>
/// <para>
/// The card type is named on the card, so it is data and not a branch. An Equipment that later
/// becomes a creature through a continuous effect counts as an Equipment still, because
/// <c>AttachedTo</c> is a fact about where the card is and not about what it currently is.
/// </para>
/// </remarks>
/// <param name="AttachedCardType">The printed card type to count, as the card names it.</param>
public sealed record AttachedCountOf(string AttachedCardType) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var quelle = resolution.Source;

        if (!quelle.IsValid)
            return 0;

        return state.Cards.All().Count(c => c.IsAttached
            && c.AttachedTo == quelle
            && HasType(state, c, AttachedCardType));
    }

    /// <summary>Whether a card carries a named type, across the whole type line.</summary>
    /// <remarks>
    /// The card's own type list and not a name match, because "Equipment" and "Equipped creature"
    /// are different things on different cards and a name test would count an Aura that happens to
    /// have Equipment in its rules text.
    /// </remarks>
    private static bool HasType(MatchState state, CardInstance card, string type) =>
        state.Cards.TryGetDefinition(card.DefinitionId, out var definition)
        && definition.Types.Any(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase));

    public string Describe() => $"each {AttachedCardType} attached to this permanent";
}

/// <summary>"damage equal to its power": the source's power as the instruction resolves (its last known power once it has left).</summary>
public sealed record SourcePowerValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        resolution.Source.IsValid && state.Cards.TryGet(resolution.Source) is { } source ? Math.Max(0, MagicRules.PowerOf(state, source)) : 0;

    public string Describe() => "its power";
}
