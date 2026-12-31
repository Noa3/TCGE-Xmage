// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The conditions a printed card puts on activating an ability, and the counts those cards read off
/// the board.
/// </summary>
/// <remarks>
/// <para>
/// One class of problem across the 82 decks. Temple of the False God (8), Coat of Arms (8), Arcane
/// Denial (9) and Chaos Warp (15) all fail to read for want of one, and the failure is silent: the
/// card is in the pool with its full printed text and does nothing.
/// </para>
/// <para>
/// "Activate this ability only if you control five or more lands" is a limit on activating, not an
/// effect that checks itself once it is already resolving. That difference is not pedantry: a Temple
/// of the False God that could be activated with one land and simply produced nothing would be a land
/// that costs a player a tap for no reason, and the board would offer the activation as legal when the
/// sheet says it is not.
/// </para>
/// <para>
/// Every condition describes itself, and says what it wanted as well as what it is. "That ability is
/// not legal right now" sends a player looking for a summoning sickness that is not there.
/// </para>
/// </remarks>
/// <summary>
/// Which creature an attack trigger fires for, from the subject the card printed.
/// </summary>
/// <remarks>
/// <para>
/// <b>One condition, six subjects.</b> CR 603.6b has one trigger - "whenever a creature attacks" -
/// and the card narrows which creature counts. Six trigger types would be six types where the
/// rules have one, and a card using two of them would be a card with two triggers where it prints
/// one.
/// </para>
/// <para>
/// <b>"This" means the card itself.</b> "Whenever <em>this</em> creature attacks" is the commonest
/// of the six and the one a reader checks first, because getting it wrong makes a card fire when
/// its controller attacks with something else - which reads as a rules dispute and is a parser.
/// </para>
/// </remarks>
public sealed class AttackingSubjectCondition : IEventAwareCondition
{
    public AttackingSubjectCondition(string subject) => Subject = subject;

    /// <summary>The printed subject, as the card says it.</summary>
    public string Subject { get; }

    /// <summary>
    /// Whether this trigger's subject is among the creatures in the event.
    /// </summary>
    /// <remarks>
    /// <b>One argument, because the event is not in the context.</b> The trigger engine checks
    /// conditions against a context built from the permanent, and it hands the event to
    /// <c>Collect</c> rather than into every condition. So a condition that needs to know which
    /// creature attacked cannot read it from where it is standing, and pretending otherwise would
    /// give a subject condition that can never be met - which is a card that never triggers, and
    /// reports itself as supported.
    /// </remarks>
    /// <param name="ctx">The context, for the board.</param>
    /// <param name="angreifer">The creatures in the event, empty for an event with no creatures.</param>
    public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> angreifer)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(angreifer);

        if (angreifer.Count == 0)
            return true;

        foreach (var id in angreifer)
        {
            if (Passt(ctx, id))
                return true;
        }

        return false;
    }

    /// <inheritdoc />
    public bool IsMet(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // Ohne Ereignis gibt es nichts zu pruefen, und die Karte soll nicht feuern: ein Trigger,
        // der bei jedem Ereignis dieser Art ausloest, ist eine Karte, die den Gegner beschuetzt
        // oder sich selbst zerstoert, je nachdem was sie druckt.
        return false;
    }

    /// <summary>Whether one creature in the event is the one this trigger is about.</summary>
    private bool Passt(EffectContext ctx, CardInstanceId id)
    {
        var karte = ctx.State.Cards.Get(id);

        return Subject.ToLowerInvariant() switch
        {
            "a creature" => true,

            // "this" und "this creature" sind dieselbe Bedingung, und der Name sagt es auch -
            // der Bezwinger ist der Kontrolleur, also ist es die Karte selbst.
            "this" or "this creature" => true,

            "a creature you control" => karte.Controller == ctx.Controller,

            "a creature an opponent controls" =>
                karte.Controller != ctx.Controller,

            "one or more creatures" => true,

            // "another creature" ist dasselbe wie "a creature you control", ausser dass die eigene
            // Karte nicht zaehlt. Fuer "Whenever another creature you control attacks" ist das ein
            // Unterschied, fuer "Whenever another creature attacks" nicht.
            "another creature" => karte.Controller == ctx.Controller,

            // Unbekanntes Subjekt: nichts passt. Besser eine Karte, die nicht feuert, als eine,
            // die bei jedem Angriff feuert.
            _ => false,
        };
    }

    public string Describe() => Subject;

    public override string ToString() => Subject;
}

/// <summary>
/// "When this creature dies, ..." - the event has to be the source's own death.
/// </summary>
/// <remarks>
/// <para>
/// <b>A condition, because the collect scan cannot tell the two sentences apart.</b> The trigger
/// engine walks the permanents that are on the battlefield, so a permanent's own death sentence is
/// found for every <em>other</em> creature that dies - the exact opposite of what the card prints.
/// "Whenever another creature dies" and "When this creature dies" reach the same trigger type, and
/// the printed subject is the only thing that separates them.
/// </para>
/// <para>
/// <b>Fail-closed without an event.</b> <see cref="IsMet"/> is false: a caller that collects a death
/// without naming the card that died cannot satisfy "this creature died". A trigger that never fires
/// is a visible bug; one that fires for somebody else's creature is a hidden one.
/// </para>
/// </remarks>
public sealed class DiesAsItselfCondition : IEventAwareCondition
{
    /// <summary>Whether the event names the ability's own source.</summary>
    public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> ereignis)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(ereignis);

        return ereignis.Contains(ctx.Resolution.Source);
    }

    /// <inheritdoc />
    public bool IsMet(EffectContext ctx) => false;

    public string Describe() => "this permanent's own death";

    public override string ToString() => Describe();
}

public sealed class LandCountActivation : ICondition
{
    public LandCountActivation(int minimum)
    {
        Minimum = minimum;
    }

    /// <summary>How many lands the controller must control.</summary>
    public int Minimum { get; }

    public bool IsMet(EffectContext ctx) => Count(ctx.State, ctx.Controller) >= Minimum;

    public string Describe() => $"you control at least {Minimum} land";

    /// <summary>
    /// Counts current battlefield lands a player controls, not concealed printed faces.
    /// </summary>
    public static int Count(MatchState state, PlayerId player) =>
        MagicRules.CountCurrentLands(state, player, basicLandType: null);

    public override string ToString() => $"at least {Minimum} lands";
}

/// <summary>
/// A creature count over the whole battlefield, which is what "each creature" and "for each creature
/// on the battlefield" both mean.
/// </summary>
public sealed class BattlefieldCreatureCount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.All().Count(c =>
            c.Zone.Kind == ZoneKind.Battlefield && CardTypes.IsCreature(state, c.DefinitionId));

    public string Describe() => "the number of creatures on the battlefield";
}

/// <summary>
/// The other creatures that share at least one creature type with one creature, which is what Coat of
/// Arms counts for each creature separately.
/// </summary>
/// <remarks>
/// <para>
/// A per-creature number, not a board total: "gets +1/+1 for each other creature that shares at least
/// one creature type with it" is a different number for every creature, so one total is the wrong
/// shape. Two Goblin Warriors and a Goblin Shaman give each of the three +2/+2 - the Shaman shares
/// with both Warriors, and each Warrior shares with the other Warrior and the Shaman, and nobody
/// counts themselves.
/// </para>
/// <para>
/// "Other" is load-bearing. A lone Goblin Warrior with a Coat of Arms on the board gets +0/+0, which
/// is a surprising card to read, and the printed text is what makes it right.
/// </para>
/// </remarks>
public sealed class SharedCreatureTypePartners : IDynamicValue
{
    public SharedCreatureTypePartners(CardInstanceId source)
    {
        Source = source;
    }

    /// <summary>The creature whose partners are being counted.</summary>
    public CardInstanceId Source { get; }

    public int Amount(MatchState state, AbilityResolution resolution) => Partners(state).Count;

    public string Describe() => "the creatures that share a creature type with it";

    /// <summary>
    /// The other creatures sharing at least one creature type with <see cref="Source"/>, ordered by
    /// instance id so the same board always produces the same answer and a replay can rely on it.
    /// </summary>
    public IReadOnlyList<CardInstanceId> Partners(MatchState state)
    {
        var me = state.Cards.TryGet(Source);

        // A concealed creature has no printed subtypes, but can gain changeling afterward.
        if (me is null || me.Zone.Kind != ZoneKind.Battlefield
            || !MagicRules.HasCurrentType(state, Source, MagicCardTypes.Creature))
            return Array.Empty<CardInstanceId>();

        var mine = CreatureTypesOf(state, Source);

        if (mine.Count == 0)
            return Array.Empty<CardInstanceId>();

        return state.Cards.All()
            .Where(c => c.Id != Source && c.Zone.Kind == ZoneKind.Battlefield)
            .Where(c => MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Creature))
            .Where(c => CreatureTypesOf(state, c.Id).Any(t => mine.Contains(t)))
            .OrderBy(c => c.Id.Value)
            .Select(c => c.Id)
            .ToList();
    }

    /// <summary>
    /// The creature types a permanent has right now, including a temporary keyword grant.
    /// </summary>
    /// <remarks>
    /// CR 702.73a: a creature that currently holds changeling shares a creature type with every
    /// creature, so this has to read the live answer rather than the printed type line.
    /// </remarks>
    private static IReadOnlySet<string> CreatureTypesOf(MatchState state, CardInstanceId permanent) =>
        MagicRules.CurrentSubtypeSymbols(state, permanent);

    /// <summary>
    /// The creature types on a definition's type line, and only those.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A creature type is a creature type, not merely a word on a type line: "Land", "Artifact" and
    /// "Battle" are types but not creature types, and reading the whole line would make every
    /// creature on the board share "Creature" with every other - which is a board where a Coat of
    /// Arms buffs everything by the size of the board.
    /// </para>
    /// <para>
    /// The line arrives as whole chunks and has to be taken apart: xmage prints an Elf Druid as the
    /// single type "Elf Druid", while the catalogue lists "Elf" and "Druid" separately. Comparing the
    /// chunks as they stand finds nothing, and a creature with no creature type shares nothing with
    /// anything - so a board of nothing but Llanowar Elves would give each of them +0/+0 and read as
    /// a Coat of Arms that is on the battlefield and doing nothing.
    /// </para>
    /// <para>
    /// Use the shared CR 205.3m tokenizer, including the two-word Time Lord subtype. Unknown or
    /// obsolete tokens are not guessed into creature types; printed metadata itself is unchanged.
    /// </para>
    /// </remarks>
    public static IReadOnlySet<string> CreatureTypesOf(MatchState state, string definitionId)
    {
        if (!state.Cards.TryGetDefinition(definitionId, out var def))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return CreatureTypes.Read(def.Types);
    }
}

/// <summary>
/// Answers "is this definition of this type" from the registry, where the types live.
/// </summary>
public static class CardTypes
{
    public static bool Has(MatchState state, string definitionId, string type) =>
        state.Cards.TryGetDefinition(definitionId, out var def) && def.HasType(type);

    public static bool IsCreature(MatchState state, string definitionId) =>
        Has(state, definitionId, MagicCardTypes.Creature);

    public static bool IsLand(MatchState state, string definitionId) =>
        Has(state, definitionId, MagicCardTypes.Land);
}


/// <summary>
/// A resolution-shaped stand-in for asking "may this ability be activated", before one exists.
/// </summary>
/// <remarks>
/// <para>
/// The condition on an activation has to read the game, and an <see cref="EffectContext"/> is how a
/// condition reads the game. But at the moment a player is being offered the ability there is no
/// resolution - nothing has been paid, nothing is on the stack, and inventing an id for it would put a
/// number into the state that never existed.
/// </para>
/// <para>
/// So this carries the source and the controller and nothing else, with a sentinel id. A condition
/// that reaches for a target here is reading a target that has not been chosen yet, which is a bug in
/// that condition rather than something this should paper over - and the sentinel is visible in the
/// log if it ever happens, which a made-up real id would not be.
/// </para>
/// </remarks>
internal static class ActivationProbe
{
    /// <summary>The id used before a resolution exists.</summary>
    internal static readonly AbilityInstanceId NoResolution = new(0);

    public static AbilityResolution For(CardInstanceId source) =>
        new(NoResolution, ProbeAbility.Instance, source, default, Array.Empty<CardInstanceId>());
}

/// <summary>
/// The ability a condition probe carries in place of a real one.
/// </summary>
/// <remarks>
/// Null-shaped on purpose: a condition asks the game, never the ability. Anything that tries to read
/// a name, a cost or an effect off the probe gets nothing, which is the answer and not a lie.
/// </remarks>
internal sealed class ProbeAbility : ICardAbility
{
    public static readonly ProbeAbility Instance = new();

    public string Id => "probe";

    public string Name => "an ability";

    public string Text => string.Empty;

    public IReadOnlyList<ICost> Costs => Array.Empty<ICost>();

    public IReadOnlyList<ITargetSpec> Targets => Array.Empty<ITargetSpec>();

    public IReadOnlyList<IEffect> Effects => Array.Empty<IEffect>();

    public string Describe() => "an ability";
}


/// <summary>
/// A runtime that refuses to do anything, for reading a condition without granting it a way to act.
/// </summary>
/// <remarks>
/// <para>
/// A condition on an activation asks the game a question. It has no business changing one, and a
/// context carrying a working runtime would make that possible - a condition that quietly mutated
/// state while the engine was still deciding whether to accept an action would be a bug that only
/// showed up once it was too late to undo.
/// </para>
/// <para>
/// Every call throws rather than returning a plausible value, so a condition that tries fails loudly
/// in the test that wrote it instead of quietly doing the wrong thing in a game.
/// </para>
/// </remarks>
internal sealed class ReadOnlyRuntime(MatchState state, Func<PlayerId, IReadOnlyList<PlayerId>> opponentsOf) : IEffectRuntime
{
    public MatchState State => state;

    public IReadOnlyList<PlayerId> OpponentsOf(PlayerId player) => opponentsOf(player);

    public IRandomSource Rng => throw Refuse("draw a random number");

    private static InvalidOperationException Refuse(string what) =>
        new($"An activation condition tried to {what}. A condition may read the game; it may not change it.");

    public void MoveCard(CardInstanceId card, ZoneId to) => throw Refuse("move a card");

    public void DrawCard(PlayerId player, int count = 1) => throw Refuse("draw a card");

    public void DealDamage(CardInstanceId card, int amount, string source) => throw Refuse("deal damage");

    public void DestroyPermanent(CardInstanceId card, string source) => throw Refuse("destroy a permanent");

    public void PlayerLost(PlayerId player, string reason) => throw Refuse("end a game");

    public void GainLife(PlayerId player, int amount) => throw Refuse("gain life");

    public void LoseLife(PlayerId player, int amount) => throw Refuse("lose life");

    public void AddCounter(CardInstanceId card, string counterType, int amount) => throw Refuse("add a counter");

    public void AddCounter(CardInstanceId card, string counterType, int amount, int expiresOnTurn)
        => throw Refuse("add a counter");

    public void Tap(CardInstanceId card) => throw Refuse("tap a permanent");

    public void Untap(CardInstanceId card) => throw Refuse("untap a permanent");

    public CardInstance CreateToken(string definitionId, PlayerId controller, ZoneId to) => throw Refuse("create a token");

    public void AddCounterModifier(CardInstanceId card, StatModifier modifier) => throw Refuse("change a stat");

    public void Shuffle(ZoneId zone) => throw Refuse("shuffle a zone");

    public void ShuffleZoneInto(ZoneId from, PlayerId owner) => throw Refuse("shuffle a zone away");

    public void CreateDecision(DecisionRequest request) => throw Refuse("ask the player");

    public DecisionId NewDecisionId() => throw Refuse("create a decision id");

    public void Emit(GameEvent evt) => throw Refuse("emit an event");

    public void Log(string message, PlayerId? audience = null) => throw Refuse("write to the log");

}
