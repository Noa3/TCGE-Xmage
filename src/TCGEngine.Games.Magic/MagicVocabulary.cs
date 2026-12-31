// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// Magic-specific phase names. The core stores phases as strings; this enum documents the
/// canonical turn structure this module implements and keeps the names typo-proof.
/// </summary>
public enum MagicPhase
{
    Untap,
    Upkeep,
    Draw,
    PrecombatMain,
    Combat,
    PostcombatMain,
    End,
    Cleanup,
}

/// <summary>Magic-specific resource types. "mana" is the unspent pool; each colour pools separately.</summary>
public static class MagicResources
{
    public const string Mana = "mana";

    /// <summary>Mana produced by a colourless source, usable for any cost.</summary>
    public const string Colorless = "mana:Colorless";

    /// <summary>Prefix for per-colour pools, e.g. "mana:Green".</summary>
    public const string ManaPrefix = "mana:";
}

/// <summary>Magic colours. Mana is tracked as a total pool plus per-colour commitments.</summary>
public enum MagicColors
{
    White,
    Blue,
    Black,
    Red,
    Green,
    Colorless,
}

public static class MagicColorExtensions
{
    /// <summary>The colour's mana symbol letter, as printed on a land ({G}, {U}, ...).</summary>
    public static char Letter(this MagicColors color) => color switch
    {
        MagicColors.White => 'W',
        MagicColors.Blue => 'U',
        MagicColors.Black => 'B',
        MagicColors.Red => 'R',
        MagicColors.Green => 'G',
        _ => 'C',
    };

    /// <summary>Resource key under which this colour's mana is pooled.</summary>
    public static string ResourceKey(this MagicColors color) =>
        color == MagicColors.Colorless ? MagicResources.Colorless : $"mana:{color}";

    /// <summary>
    /// The colour a mana resource key names, or null when it names no mana at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The other half of <see cref="ResourceKey"/>, and the boundary where a wire value
    /// becomes a game concept.</b> An action travels as resource keys so the core can carry it;
    /// this is where the module turns one back into a colour, and null is the honest answer for
    /// a key that is a life counter or a turn flag.
    /// </para>
    /// <para>
    /// <b>Null, not a default colour.</b> A key that resolves to "white" because nothing matched
    /// would let a client pay a {1}{W} out of a counter it should not have been able to name.
    /// </para>
    /// </remarks>
    public static MagicColors? FromResourceKey(string key)
    {
        if (key == MagicResources.Colorless)
            return MagicColors.Colorless;

        if (!key.StartsWith(MagicResources.ManaPrefix, StringComparison.Ordinal))
            return null;

        var name = key[MagicResources.ManaPrefix.Length..];

        return Enum.TryParse<MagicColors>(name, ignoreCase: true, out var color) ? color : null;
    }
}

/// <summary>
/// The supertypes, which are not types (CR 205.4) and therefore are not answers to "is a …".
/// </summary>
/// <remarks>
/// <para>
/// xmage keeps these in their own enum (<c>mage/constants/SuperType.java</c>, pinned at
/// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5) with exactly these six members, and hands each
/// one a predicate of its own (<c>SuperType.SuperTypePredicate</c>) instead of folding them into
/// <c>CardType</c>. That separation is the rule, not a modelling preference: CR 205.4 says a
/// supertype is not a type, so "Legendary" and "legendary creature" are two questions with different
/// answers - a Legendary Land is the first and not the second.
/// </para>
/// <para>
/// Elite, Ongoing and World are on the list because xmage carries them (Un-Sets and the Planechase
/// plane "World" supertype). A word the rules never printed is cheap to know; a word the engine has
/// never heard of is a manifest that gets refused, and a refused manifest falls back to the
/// interpreter instead of quietly matching everything.
/// </para>
/// </remarks>
public static class MagicSupertypes
{
    public static readonly IReadOnlyList<string> All = Array.AsReadOnly(new[]
    {
        "Basic", "Elite", "Legendary", "Ongoing", "Snow", "World",
    });

    /// <summary>The canonical spelling of a supertype word, or null when the word is not one.</summary>
    public static string? Canonical(string word)
    {
        foreach (var name in All)
        {
            if (string.Equals(name, word, StringComparison.OrdinalIgnoreCase))
                return name;
        }

        return null;
    }

    /// <summary>Whether a word names a supertype, in any casing the catalogue prints.</summary>
    public static bool IsSupertype(string word) => Canonical(word) is not null;
}

/// <summary>Card types in Magic's type line.</summary>
public static class MagicCardTypes
{
    public const string Creature = "Creature";
    public const string Instant = "Instant";
    public const string Sorcery = "Sorcery";
    public const string Artifact = "Artifact";
    public const string Enchantment = "Enchantment";
    public const string Planeswalker = "Planeswalker";
    public const string Land = "Land";
    public const string Battle = "Battle";
    public const string Tribal = "Tribal";

    /// <summary>
    /// Whether a card of these types is a permanent, and so enters the battlefield when cast.
    /// </summary>
    /// <remarks>
    /// CR 110.1: a permanent is a card or token that represents an artifact, battle, creature,
    /// enchantment, land or planeswalker. An instant and a sorcery are not permanents, and their
    /// cards go to the graveyard as they resolve (CR 608.2c).
    ///
    /// The list was previously "land or creature", which sent every artifact, enchantment and
    /// planeswalker to the graveyard when it was cast. That is not a rare card: artifacts are in most
    /// Commander decks, and one that vanishes the moment it is cast is a card that reads as a game
    /// that has thrown it away.
    /// </remarks>
    public static bool IsPermanentType(string type) =>
        type is Artifact or Battle or Creature or Enchantment or Land or Planeswalker;

    /// <summary>Whether a card is a permanent, by its type line.</summary>
    public static bool IsPermanent(IReadOnlyList<string> types) =>
        types.Any(IsPermanentType);
}

/// <summary>Keywords this module implements in the first playable slice.</summary>
public static class MagicKeywords
{
    public const string Flying = "flying";
    public const string FirstStrike = "first strike";
    public const string DoubleStrike = "double strike";
    public const string Deathtouch = "deathtouch";
    public const string Lifelink = "lifelink";
    public const string Trample = "trample";
    public const string Vigilance = "vigilance";
    public const string Haste = "haste";
    public const string Defender = "defender";
    public const string Tap = "tap";
    public const string Indestructible = "indestructible";
    public const string Hexproof = "hexproof";
    public const string Shroud = "shroud";
    public const string Menace = "menace";
    /// <summary>Prowess (CR 702.108): whenever its controller casts a noncreature spell, this creature gets +1/+1 until end of turn.</summary>
    public const string Prowess = "prowess";
    /// <summary>Soulbond (CR 702.96): paired on entry by the Soulbond entry choice; paired grants are read live from the definitions.</summary>
    public const string Soulbond = "soulbond";
    /// <summary>Enlist (CR 702.148): as this creature attacks, tap another creature you control with greater or equal power; this creature gets a +1/+1 counter (Enlist).</summary>
    public const string Enlist = "enlist";
    public const string Banding = "banding";
    // Day and night (CR 726): a daybound permanent shows its front by day and its nightbound back by night (DayNight).
    public const string Flanking = "flanking";
    public const string Daybound = "daybound";
    public const string Nightbound = "nightbound";
    public const string Intimidate = "intimidate";
    public const string Fear = "fear";
    public const string Shadow = "shadow";
    public const string Horsemanship = "horsemanship";
    public const string Skulk = "skulk";
    public const string Plainswalk = "plainswalk";
    public const string Islandwalk = "islandwalk";
    public const string Swampwalk = "swampwalk";
    public const string Mountainwalk = "mountainwalk";
    /// <summary>Phasing (CR 702.26): phases out before untap on its controller's untap steps.</summary>
    public const string Phasing = "phasing";
    public const string Forestwalk = "forestwalk";

    /// <summary>Damage to creatures as -1/-1 counters, to players as poison counters (CR 702.90).</summary>
    public const string Infect = "infect";

    /// <summary>Damage to creatures as -1/-1 counters (CR 702.80).</summary>
    public const string Wither = "wither";

    /// <summary>A creature attacking alone gets this much larger until end of turn (CR 702.83a).</summary>
    /// <remarks>
    /// The only printed keyword in the game that names a number and lasts one turn, and that
    /// combination is why it needed a rule and not a pattern. Flying and trample are read off the
    /// card and consulted wherever the answer matters; Exalted is read off the card and applied
    /// once, when the attack is declared, because "attacks alone" is a fact about that declaration
    /// and nothing about the creature afterwards.
    /// </remarks>
    public const string Exalted = "exalted";
    public const string BattleCry = "battle cry";

    /// <summary>This card has no color, whatever its casting cost said (CR 702.2).</summary>
    /// <remarks>
    /// <b>The only keyword that takes a property away rather than adding one.</b> Flying makes a
    /// creature harder to block; Devoid makes it invisible to every colour filter in the game and
    /// untouchable by anything that names a colour. It is why "a card with blue" does not find a
    /// {3}{B}{G} creature, and why a white spell cannot blink one.
    /// </remarks>
    public const string Devoid = "devoid";

    /// <summary>The size of the Exalted bonus, as printed.</summary>
    public const int ExaltedBonus = 1;

    /// <summary>
    /// CR 702.73a: a creature with changeling is every creature type.
    /// </summary>
    /// <remarks>
    /// The only keyword whose whole content is the creature-type answer, which is why the subtype
    /// readers consult it: printed as its own keyword block, or granted until end of turn, the
    /// permanent answers every creature subtype the same way.
    /// </remarks>
    public const string Changeling = "changeling";

    public const string Reach = "reach";
    public const string Flash = "flash";
    public const string Enchant = "enchant";
    public const string SummoningSickness = "summoning sickness";
    public const string Protection = "protection";
    public const string ProtectionFromMulticolored = Protection + ":multicolored";

    /// <summary>
    /// A keyword that carries a colour, formatted so that it can be read back apart.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>"protection" alone is a stronger rule than every card that prints it.</b> Protection is
    /// always from something - a colour, a choice, a source type - and a keyword list that only
    /// says "protection" makes every protected card protected from everything, which is not what a
    /// single one of them says.
    /// </para>
    /// <para>
    /// The separator is a colon because no Magic keyword contains one, and the colours are checked
    /// on the way back in rather than trusted: <c>ColorOf</c> returns null for anything that is not
    /// one of the five, so a malformed keyword reads as "no protection from a colour" instead of
    /// silently matching the first one.
    /// </para>
    /// </remarks>
    public static class ProtectionColors
    {
        /// <summary>The five colours, in the order the rules list them.</summary>
        public static IReadOnlyList<string> All { get; } = new[] { "red", "white", "blue", "black", "green" };

        /// <summary>The keyword for protection from one colour.</summary>
        public static string From(string color) => $"{Protection}:{color}";

        /// <summary>The colour, or null when the keyword is not protection from a colour.</summary>
        public static string? ColorOf(string keyword)
        {
            var trenn = keyword.IndexOf(':', StringComparison.Ordinal);

            if (trenn <= 0 || !keyword.AsSpan(0, trenn).Equals(Protection, StringComparison.OrdinalIgnoreCase))
                return null;

            var farbe = keyword[(trenn + 1)..];

            return All.Any(f => f == farbe.ToLowerInvariant()) ? farbe.ToLowerInvariant() : null;
        }

        /// <summary>Whether the keyword is protection from a colour, and if so which.</summary>
        public static bool IsProtectionFrom(string keyword, string color) =>
            ColorOf(keyword) == color.ToLowerInvariant();

        /// <summary>
        /// Whether a name is one of the five colours, in any casing xmage prints.
        /// </summary>
        /// <remarks>
        /// The mana colours in a card row are symbols ("W") and the printed words ("White") both
        /// appear in the catalogue, so the check accepts either. Anything else - a land type, an
        /// empty slot, a rules sentence that slipped into the field - is not a colour, and a card
        /// that is protected from "Land" is a card protected from nothing.
        /// </remarks>
        public static bool IsColor(string name) =>
            ColorOfKeyword(name) is not null;

        private static string? ColorOfKeyword(string name) =>
            All.Any(f => f == SymbolToName(name)) ? name.ToLowerInvariant() : null;

        /// <summary>Normalizes a public colour symbol or name without inventing a colour for unknown values.</summary>
        public static string SymbolToName(string name) =>
            name.ToUpperInvariant() switch
            {
                "R" or "RED" => "red",
                "W" or "WHITE" => "white",
                "U" or "BLUE" => "blue",
                "B" or "BLACK" => "black",
                "G" or "GREEN" => "green",
                var other => other.ToLowerInvariant(),
            };
    }
    public const string Ward = "ward";
    public const string Cycling = "cycling";
    public const string Convoke = "convoke";
    public const string StartYourEngines = "start your engines";
}

/// <summary>Counter types Magic uses in the first slice.</summary>
public static class MagicCounters
{
    // Literal legacy token, not an alias for +1/+1. Preserve serialized spelling.
    public const string PlusOneMinusOne = "+1/-1";
    public const string Loyalty = "loyalty";
    public const string Age = "age";
    public const string Experience = "experience";
    public const string Poison = "poison";
    public const string Oil = "oil";
    public const string Fatigue = "fatigue";
    public const string PlusOnePlusOne = "+1/+1";
    public const string MinusOneMinusOne = "-1/-1";
    public const string Burden = "burden";
    public const string Finality = "finality";
}
