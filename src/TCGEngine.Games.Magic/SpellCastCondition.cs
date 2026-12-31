// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whose spell a trigger is listening for.</summary>
public enum SpellCastWatcher
{
    /// <summary>"Whenever you cast a spell" - the controller's own spells.</summary>
    You = 0,

    /// <summary>"Whenever an opponent casts a spell" - a player on the opposing side.</summary>
    Opponent = 1,
}

/// <summary>What kind of spell a trigger is listening for.</summary>
/// <remarks>
/// None first, because a filter that does not apply must not be the same object as one that
/// applies - a "creature" filter on a card that watches every spell is a different card.
/// </remarks>
public enum SpellCastFilter
{
    /// <summary>Any spell.</summary>
    Any = 0,

    /// <summary>Only noncreature spells: instants, sorceries, artifacts, enchantments, planeswalkers.</summary>
    Noncreature = 1,
}

/// <summary>
/// "Whenever an opponent casts their first noncreature spell each turn, ..." - CR 603.2.
/// </summary>
/// <remarks>
/// <para>
/// The largest remaining block of unimplemented cards in the test collection: 59 cards, 115
/// occurrences. Esper Sentinel alone is 19 of them, Mystic Remora 7, Trouble in Pairs 5. The engine
/// declared a <c>TriggerType.OnSpellCast</c> and nothing ever raised it, so every card that listens
/// for a spell being cast was a card that did nothing.
/// </para>
/// <para>
/// <b>Why a condition and not a new trigger type.</b> The event is the same for all of them - a
/// spell went onto the stack. Who cast it, what kind it was, and whether it was the first this turn
/// are filters on one event, and three trigger types for one event would be three places to keep in
/// step for no gain. The count is per player and per turn, so "their first" means the first *this
/// player* cast, not the first at the table - four players cast four first spells on turn one.
/// </para>
/// <para>
/// The count lives in <see cref="MatchState"/> and not in the trigger, because a rollback has to
/// restore it: a match rewound past a first spell has to see the next one as the first again, and a
/// counter that lived in the trigger would be reset or not depending on how the rewind happened.
/// </para>
/// </remarks>
public sealed class SpellCastCondition : ICondition
{
    public SpellCastCondition(
        SpellCastWatcher watcher = SpellCastWatcher.Opponent,
        SpellCastFilter filter = SpellCastFilter.Any,
        int ordinal = 0)
    {
        Watcher = watcher;
        Filter = filter;
        Ordinal = ordinal;
    }

    /// <summary>Whose spells count.</summary>
    public SpellCastWatcher Watcher { get; }

    /// <summary>Which kind of spell counts.</summary>
    public SpellCastFilter Filter { get; }

    /// <summary>
    /// Which spell of the ones that count, 0-based: 0 is the first, 1 the second.
    /// </summary>
    /// <remarks>
    /// Printed as "their first", "their second", and occasionally "their first spell each turn"
    /// without a number. A number and not a boolean, because Monologue Tax counts the second and
    /// Esper Sentinel the first, and two booleans for one number is a number wearing a disguise.
    /// </remarks>
    public int Ordinal { get; }

    public bool IsMet(EffectContext ctx) => SpellCastCounts.Matches(ctx, this);

    public string Describe()
    {
        var wann = Ordinal switch
        {
            0 => "their first",
            1 => "their second",
            2 => "their third",
            _ => $"their {Ordinal + 1}th",
        };

        var was = Filter == SpellCastFilter.Noncreature ? "noncreature spell" : "spell";
        var wer = Watcher == SpellCastWatcher.Opponent ? "an opponent casts" : "you cast";

        return $"{wer} {wann} {was} each turn";
    }
}

/// <summary>
/// How many spells of which kind a player has cast this turn, and whether the next one is the one a
/// trigger is waiting for.
/// </summary>
/// <remarks>
/// <para>
/// The counting is done here rather than in the trigger so that the number is one number with one
/// home. Three cards counting for themselves is three counters that drift apart, and the game that
/// shows it is a game where Esper Sentinel triggers on the third spell and Monologue Tax never
/// triggers at all.
/// </para>
/// <para>
/// The count is a turn counter keyed by player and by turn, stored in the match state, and it is
/// part of the snapshot for the same reason every other piece of state is.
/// </para>
/// </remarks>
public static class SpellCastCounts
{
    /// <summary>The key a count is filed under: watcher, filter, and turn.</summary>
    private static string Key(SpellCastWatcher watcher, SpellCastFilter filter, int turn) =>
        $"{(int)watcher}/{(int)filter}/{turn}";

    /// <summary>Records that this player cast a spell of this kind on this turn.</summary>
    /// <remarks>
    /// <para>
    /// <paramref name="filter"/> says what was cast, not what should be counted. A creature spell
    /// advances "any spell" and does not advance "noncreature spell" - getting that wrong is the
    /// bug this method was written with, and it is invisible until a player casts a creature first
    /// and a sorcery second and Esper Sentinel triggers on the sorcery as the second spell.
    /// </para>
    /// <para>
    /// Every watcher moves, because the count is "how many have the others cast", and whether a
    /// spell counts for one watcher depends on the filter, not on who is watching. A card that says
    /// "their first noncreature spell" and one that says "their first spell" watch the same caster
    /// and count differently.
    /// </para>
    /// </remarks>
    public static void Record(MatchState state, PlayerId caster, SpellCastFilter filter, int turn)
    {
        // "Beliebig" zaehlt immer mit: ein Nicht-Kreatur-Zauber ist auch ein Zauber.
        if (filter == SpellCastFilter.Noncreature)
            state.BumpSpellCastCount(Key(SpellCastWatcher.Opponent, SpellCastFilter.Any, turn));

        foreach (var watcher in new[] { SpellCastWatcher.You, SpellCastWatcher.Opponent })
            state.BumpSpellCastCount(Key(watcher, filter, turn));
        // Per caster: "your second spell each turn" counts this player's spells only (CastOrdinalCondition).
        state.BumpSpellCastCount(PlayerKey(caster, false, turn));
        // Every spell by every player (Storm: "for each spell cast before it this turn").
        state.BumpSpellCastCount(AllKey(turn));
        if (filter == SpellCastFilter.Noncreature) state.BumpSpellCastCount(PlayerKey(caster, true, turn));
    }

    private static string PlayerKey(PlayerId caster, bool noncreature, int turn) =>
        $"player/{caster.Value}/{(noncreature ? "noncreature" : "any")}/{turn}";

    private static string AllKey(int turn) => FormattableString.Invariant($"all/{turn}");

    internal static int AllThisTurn(MatchState state, int turn) => state.SpellCastCount(AllKey(turn));

    internal static int OfPlayer(MatchState state, PlayerId caster, bool noncreature, int turn) =>
        state.SpellCastCount(PlayerKey(caster, noncreature, turn));

    private static string InstantOrSorceryKey(PlayerId caster, int turn) =>
        $"player/{caster.Value}/instantorsorcery/{turn}";

    /// <summary>Records an instant or sorcery cast by this player this turn (Sorcerer Class counts these).</summary>
    public static void RecordInstantOrSorcery(MatchState state, PlayerId caster, int turn) =>
        state.BumpSpellCastCount(InstantOrSorceryKey(caster, turn));

    /// <summary>How many instant or sorcery spells this player has cast this turn.</summary>
    public static int InstantOrSorceryOfPlayer(MatchState state, PlayerId caster, int turn) =>
        state.SpellCastCount(InstantOrSorceryKey(caster, turn));

    private static string ArtifactKey(PlayerId caster, int turn) =>
        $"player/{caster.Value}/artifact/{turn}";

    /// <summary>Records an artifact spell cast by this player this turn (Artificer Class counts the first).</summary>
    public static void RecordArtifactSpell(MatchState state, PlayerId caster, int turn) =>
        state.BumpSpellCastCount(ArtifactKey(caster, turn));

    /// <summary>How many artifact spells this player has cast this turn.</summary>
    public static int ArtifactOfPlayer(MatchState state, PlayerId caster, int turn) =>
        state.SpellCastCount(ArtifactKey(caster, turn));

    private static string CategoryKey(PlayerId caster, string category, int turn) =>
        $"player/{caster.Value}/category/{category}/{turn}";

    /// <summary>Records that this player cast a spell matching a named category this turn.</summary>
    public static void RecordCategory(MatchState state, PlayerId caster, string category, int turn) =>
        state.BumpSpellCastCount(CategoryKey(caster, category, turn));

    /// <summary>How many spells matching a named category this player has cast this turn.</summary>
    internal static int CategoryOfPlayer(MatchState state, PlayerId caster, string category, int turn) =>
        state.SpellCastCount(CategoryKey(caster, category, turn));

    /// <summary>How many have been counted so far this turn.</summary>
    public static int Count(MatchState state, SpellCastWatcher watcher, SpellCastFilter filter, int turn) =>
        state.SpellCastCount(Key(watcher, filter, turn));

    /// <summary>Whether the spell just cast is the one a condition is waiting for.</summary>
    /// <remarks>
    /// "Has this happened" and not "is this about to happen": the trigger is evaluated when the
    /// trigger fires, which is after the cast, so the question is whether the spell that was just
    /// cast is the right one in the sequence. A condition that asked whether the count was still 0
    /// would never be met, because the cast already happened.
    /// </remarks>
    public static bool Matches(EffectContext ctx, SpellCastCondition condition) =>
        Matches(ctx.State, condition, ctx.Controller);

    private static bool Matches(MatchState state, SpellCastCondition condition, PlayerId observer)
    {
        var turn = state.TurnNumber;
        var count = Count(state, condition.Watcher, condition.Filter, turn);

        // Der Condition kennt keine Cast-Seite: der Trigger-Text entscheidet, ob ueberhaupt die
        // Bedingung getragen wird, und diese Klasse zaehlt nur. Eine Bedingung ohne Watcher-Angabe
        // zaehlt alle Beobachteten gleich, weil der Aufrufer sie sonst gar nicht bekommen hat.
        return count == condition.Ordinal + 1;
    }
}
