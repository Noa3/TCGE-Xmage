// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Turns manifest data into the engine's own ability objects.
/// </summary>
/// <remarks>
/// <para>
/// This is the "names executors, never code" half of the manifest design (architecture plan §1.2).
/// Every name here is one library executor or one predicate leaf; the manifest composes, the
/// registry binds. A name that is not bound makes the WHOLE manifest a gap rather than the one
/// ability half-built: a filter that failed open because its leaf was missing is a card that
/// targets things its own text forbids, which is the worst direction an error can go.
/// </para>
/// <para>
/// The filter half is deliberately NOT a second filter system. A manifest node compiles to the
/// engine's xmage-aligned predicate library (<c>MagicFilter</c> + <c>ICardPredicate</c>, ported
/// from <c>Predicates.java</c>), so Terror-as-data and any hand-written card that uses the same
/// library answer target legality through the same code. That is the reason the manifest exists:
/// two readings of "nonartifact, nonblack creature" is the bug class recorded in
/// <c>docs/XMAGE_PORT.md</c>, and a parallel predicate implementation inside the registry would
/// recreate it with a third answer.
/// </para>
/// <para>
/// A leaf the library does not have yet is a gap, not an approximation. Listed here so the
/// telemetry says why: subtypes and supertypes (no subtype predicate in the library - M2), counter
/// tests (M2), <c>is-blocked</c> / <c>is-blocking</c> (combat-context leaves - M3), every
/// non-battlefield target zone, and <c>upTo</c> / <c>may</c> counts (the engine's
/// <c>TargetSpec</c> carries a required count with no floor, CR 118.4).
/// </para>
/// <para>
/// Two semantic deltas against the hand-written destruction family are accepted for this slice and
/// must not be read as equality: <see cref="ColorPredicate"/> reads a card's PRINTED colours, which
/// is the same answer as its current colour until a colour-changing layer exists (M5); and the
/// library has no face-down leaf, so a manifested card judges a concealed creature by its printed
/// characteristics while <c>SpellInterpreter.TypeRestrictedDestruction</c> admits it under
/// CR 707.7. Closing both belongs to M2/M5, not to a private reading hidden in the registry.
/// </para>
/// </remarks>
public sealed class CardManifestRegistry
{
    /// <summary>A manifest that will not be applied, and the name that stopped it.</summary>
    public sealed record Gap(string Identity, string Missing);

    /// <summary>
    /// Builds the abilities of one card from its manifest.
    /// </summary>
    /// <returns>Null when the manifest references anything unbound; <paramref name="gap"/> then says which.</returns>
    public IReadOnlyList<ICardAbility>? Build(
        CardManifest manifest,
        CardDefinition definition,
        out string? gap)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(definition);

        var abilities = new List<ICardAbility>(manifest.Abilities.Count);
        foreach (var ability in manifest.Abilities)
        {
            var built = BuildAbility(ability, definition, out gap);
            if (built is null)
                return null;
            abilities.Add(built);
        }

        gap = null;
        return abilities;
    }

    private ICardAbility? BuildAbility(ManifestAbility ability, CardDefinition definition, out string? gap)
    {
        var isSpell = ability.Kind.Equals("spell", StringComparison.OrdinalIgnoreCase);

        var costs = new List<ICost>(ability.Costs.Count + 1);

        // A spell's printed mana is the catalogue row's fact, not the manifest's: restating {1}{B}
        // in two artifacts is how a reprint with a different cost breaks one of them.
        if (isSpell)
            costs.Add(new MagicManaCost(new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())));

        foreach (var cost in ability.Costs)
        {
            var built = BuildCost(cost);
            if (built is null)
            {
                gap = $"cost kind \"{cost.Kind}\"";
                return null;
            }
            costs.Add(built);
        }

        var targets = new List<ITargetSpec>(ability.Targets.Count);
        foreach (var target in ability.Targets)
        {
            if (BuildTarget(target, definition.Name, out var why) is not { } built)
            {
                gap = why;
                return null;
            }
            targets.Add(built);
        }

        var effects = new List<IEffect>(ability.Effects.Count);
        foreach (var effect in ability.Effects)
        {
            var built = BuildEffect(effect);
            if (built is null)
            {
                gap = $"effect kind \"{effect.Kind}\"";
                return null;
            }
            effects.Add(built);
        }

        var effectArray = isSpell && effects.Count == 1
            ? new[] { effects[0] }
            : effects.Count > 0
                ? new IEffect[] { new CompositeEffect(effects.ToArray()) }
                : Array.Empty<IEffect>();

        switch (ability.Kind.ToLowerInvariant())
        {
            case "spell":
                gap = null;
                return new ActivatedAbility(
                    $"{definition.Id}:spell", $"Cast {definition.Name}",
                    costs, targets, effectArray, definition.OracleText);

            case "activated":
                gap = null;
                return new ActivatedAbility(
                    $"{definition.Id}:activated", definition.Name,
                    costs, targets, effectArray, definition.OracleText);

            case "triggered":
            {
                if (ability.Trigger is null)
                {
                    gap = "triggered ability without a trigger";
                    return null;
                }

                if (!Enum.TryParse<TriggerType>(ability.Trigger.Event, ignoreCase: true, out var trigger))
                {
                    gap = $"trigger event \"{ability.Trigger.Event}\"";
                    return null;
                }

                var conditions = new List<ICondition>();
                if (ability.Trigger.Condition is not null || (ability.Trigger.InterveningIf is not null
                    && ability.Trigger.InterveningIfControllerControlsPermanent is not null))
                {
                    gap = "unsupported or combined trigger conditions";
                    return null;
                }
                if (ability.Trigger.InterveningIfControllerControlsPermanent is { } permanent)
                {
                    if (BuildFilter(permanent, definition.Name, out var why) is not { } filter)
                    {
                        gap = why;
                        return null;
                    }
                    conditions.Add(new ControllerControlsPermanentCondition(filter));
                }
                if (ability.Trigger.InterveningIf is not null)
                {
                    // The "if" asks about the triggering object ("whenever a creature attacks, if
                    // it's black, ..."), so the filter is evaluated over the ability's source.
                    if (BuildFilter(ability.Trigger.InterveningIf, definition.Name, out var why) is not { } filter)
                    {
                        gap = why;
                        return null;
                    }

                    conditions.Add(new PredicateCondition(
                        definition.Name + ": intervening if",
                        ctx => ctx.State.Cards.TryGet(ctx.Resolution.Source) is not null
                            && filter.Matches(ctx.State, ctx.Resolution.Source, ctx.Controller)));
                }

                gap = null;
                return new TriggeredAbility(
                    $"{definition.Id}:trigger:{trigger}",
                    definition.Name, trigger, Array.Empty<ICost>(), targets, effectArray,
                    definition.OracleText, conditions);
            }

            default:
                gap = $"ability kind \"{ability.Kind}\"";
                return null;
        }
    }

    private static ICost? BuildCost(ManifestCost cost) => cost.Kind.ToLowerInvariant() switch
    {
        "tap" => new TapCost(),
        "life" => cost.Amount > 0 ? new LifeCost(cost.Amount) : null,

        // Activation mana, flattened the way OracleInterpreter.ReadCostBlock flattens it: colour
        // pips make a MagicManaCost, a colourless number is the engine's generic-resource shape.
        // Two readings of "{2}" in an activation - one here, one in the cost block reader - would
        // be the same bug class the manifest exists to close.
        "mana" => BuildManaCost(cost),
        "sacrifice-self" => new SacrificeCost(1),
        _ => null,
    };

    private static ICost? BuildManaCost(ManifestCost cost)
    {
        if (cost.Colors is { Count: > 0 } colors)
        {
            var parsed = new List<MagicColors>(colors.Count);
            foreach (var name in colors)
            {
                if (ColorOf(name) is not { } color)
                    return null;
                parsed.Add(color);
            }
            if (cost.Amount < 0)
                return null;
            return new MagicManaCost(new MagicMana.ManaCost(cost.Amount, parsed.ToArray()));
        }

        return cost.Amount > 0 ? new ResourceCost("mana", cost.Amount) : null;
    }

    private ITargetSpec? BuildTarget(ManifestTarget target, string identity, out string? why)
    {
        why = null;

        // "target opponent" / "target player" - a person, not a card in a zone. The engine's own
        // PlayerTargetSpec carries the living-player rule and the team seat; a manifest that
        // approximated opponents with a card filter would be a second, worse answer.
        if (target.Object.Equals("player", StringComparison.OrdinalIgnoreCase))
        {
            if (target.Filter is not null || target.UpTo || target.May || target.Count != 1)
            {
                why = "player target with a filter or count other than one";
                return null;
            }

            return target.Controller.ToLowerInvariant() switch
            {
                "any" => new PlayerTargetSpec(opponentsOnly: false),
                "opponent" => new PlayerTargetSpec(opponentsOnly: true),
                _ => Refuse($"player target controller \"{target.Controller}\"", out why),
            };
        }

        // "Counter target spell" and its two measured narrowing forms. The stack is a zone the
        // engine already has; what the entry must be is decided here, in the target, because the
        // effect runs after the choice (CR 608.2b) - see StackTargetSpec's own remark.
        if (target.Zone.Equals("stack", StringComparison.OrdinalIgnoreCase))
        {
            if (target.UpTo || target.May || target.Count != 1
                || !target.Controller.Equals("any", StringComparison.OrdinalIgnoreCase))
            {
                why = "stack target with a count, may, or controller restriction";
                return null;
            }

            return StackSpellTarget(target.Filter, out why);
        }

        if (target.Filter is null && target.Controller.Equals("any", StringComparison.OrdinalIgnoreCase)
            && target.Zone.Equals("any", StringComparison.OrdinalIgnoreCase) && !target.UpTo && !target.May)
        {
            // "any target" - the zone-free case, which is the plain overload's shape.
            return new TargetSpec("any target", (state, id) => state.Cards.TryGet(id) is not null, target.Count);
        }

        // CR 118.4: "up to one target" is legal with zero targets, and the engine's TargetSpec has a
        // required count and no floor. Building it as required would let the card be cast pointing at
        // something the printed text says it may ignore - a rules error with no explanation on screen.
        if (target.UpTo || target.May)
        {
            why = "\"up to\"/\"may\" target (no zero-legal count in TargetSpec yet)";
            return null;
        }

        if (!target.Zone.Equals("battlefield", StringComparison.OrdinalIgnoreCase))
        {
            why = $"target zone \"{target.Zone}\"";
            return null;
        }

        if (BuildFilter(target.Filter, identity, out why) is not { } filter)
            return null;

        if (ControllerOf(target.Controller) is not { } controller)
        {
            why = $"target controller \"{target.Controller}\"";
            return null;
        }

        // Whose permanent it is, is a predicate of the same filter - exactly how xmage adds it
        // (TargetController.YOU.getControllerPredicate()). "A creature you control" is one filter,
        // not a legality test with an ownership branch bolted beside it.
        var composed = controller == TargetController.Any
            ? filter
            : filter.Plus(new ControlledByPredicate(controller), filter.Message);

        return new TargetSpec(
            "target " + composed.Message,
            (state, chooser, id) => state.Cards.TryGet(id) is not null
                && composed.Matches(state, id, chooser),
            target.Count);
    }

    private static ITargetSpec? Refuse(string why, out string? whyOut)
    {
        whyOut = why;
        return null;
    }

    /// <summary>
    /// The narrowed stack targets the vocabulary carries right now: spell, creature spell,
    /// noncreature spell - the three forms in the measured B3 counter rows. The narrowing reads
    /// the spell's definition off the stack entry (CR 109.2: a spell keeps its characteristics on
    /// the stack), mirroring <c>SpellInterpreter.SpellTypeFilter</c> rather than re-deriving it.
    /// </summary>
    private static ITargetSpec? StackSpellTarget(ManifestPredicate? filter, out string? why)
    {
        why = null;

        if (filter is null)
            return new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell);

        var conjuncts = FlattenConjunction(filter).ToList();
        if (conjuncts.Count == 1)
        {
            var node = conjuncts[0];

            if (node == new ManifestPredicate { IsA = node.IsA }
                && node.IsA is { Count: 1 } kinds && kinds[0].Equals("creature", StringComparison.OrdinalIgnoreCase))
                return new StackTargetSpec("target creature spell", (state, entry) =>
                    entry.Kind == StackItemKind.Spell
                    && SpellDefinition(state, entry) is { } def
                    && def.HasType(MagicCardTypes.Creature));

            if (node == new ManifestPredicate { Not = node.Not }
                && node.Not is { } negatedNode
                && negatedNode == new ManifestPredicate { IsA = negatedNode.IsA }
                && negatedNode.IsA is { Count: 1 } negated
                && negated[0].Equals("creature", StringComparison.OrdinalIgnoreCase))
                return new StackTargetSpec("target noncreature spell", (state, entry) =>
                    entry.Kind == StackItemKind.Spell
                    && (MagicRules.IsCopiedChannel(entry) || SpellDefinition(state, entry) is { } def
                        && !def.HasType(MagicCardTypes.Creature)));
        }

        why = "stack target filter other than spell / creature spell / noncreature spell";
        return null;
    }

    private static CardDefinition? SpellDefinition(MatchState state, StackEntry entry) =>
        state.Cards.TryGet(MagicRules.SpellCardOf(entry)) is { } card ? state.Cards.GetDefinition(card.DefinitionId) : null;

    /// <summary>
    /// Compiles one predicate tree into the filter the engine's library evaluates. Null when a leaf
    /// is unbound; the caller turns that into a gap for the whole manifest.
    /// </summary>
    private static MagicFilter? BuildFilter(ManifestPredicate? predicate, string identity, out string? why)
    {
        why = null;
        var predicates = new List<ICardPredicate>();

        if (predicate is not null)
        {
            // xmage builds one card's filter as one FILTER.add per condition, and a MagicFilter's
            // predicate LIST is that list. A top-level conjunction is therefore hoisted into it
            // instead of being wrapped in AndPredicate: Matches dispatches the seating-aware
            // predicates over its own list only, so a nested "all" could quietly lose its teams.
            foreach (var node in FlattenConjunction(predicate))
            {
                if (BuildPredicate(node, out var leafName) is not { } leaf)
                {
                    why = leafName is null
                        ? $"filter leaf in \"{identity}\""
                        : $"filter leaf {leafName} (in \"{identity}\")";
                    return null;
                }
                predicates.Add(leaf);
            }
        }

        return new MagicFilter
        {
            Predicates = predicates,
            Kind = MagicFilter.PermanentKind.AnyPermanent,

            // The phrase a player reads is the author's prose, not a rendering of the predicates:
            // "nonartifact, nonblack creature" is what is printed, while the conditions say "not
            // artifact" and "not black color". Both are true; only one of them is the card's sentence.
            Message = DescribeFilter(predicate),
            Count = 1,
        };
    }

    /// <summary>The conjuncts of a node: nested conjunctions flatten, because "and" is associative.</summary>
    private static IEnumerable<ManifestPredicate> FlattenConjunction(ManifestPredicate node)
    {
        if (node.All is not { Count: > 0 } all)
        {
            yield return node;
            yield break;
        }

        var remainder = node with { All = null };
        if (remainder != new ManifestPredicate())
            yield return remainder;

        foreach (var inner in all)
            foreach (var leaf in FlattenConjunction(inner))
                yield return leaf;
    }

    /// <summary>
    /// Compiles one predicate node into the library's own condition objects. Null means "a leaf is
    /// unbound", which callers must read as "do not apply this manifest" - never as "no filter".
    /// </summary>
    /// <param name="missing">
    /// The name that stopped the node, so the gap's telemetry says which word to look at. "filter leaf
    /// in Probe" does not tell an author whether they misspelled a subtype or used a key that does not
    /// exist, and both look like a card that silently stopped working.
    /// </param>
    private static ICardPredicate? BuildPredicate(ManifestPredicate predicate, out string? missing)
    {
        // <b>A node is a list of conditions, not a choice between them.</b> xmage builds one card's
        // filter by appending one predicate per condition to one FILTER, so "a Spirit with a +1/+1
        // counter on it" is two leaves in one node. Reading only the key that happens to be checked
        // first would drop the other, and dropping a condition widens the target set - the direction
        // that lets a card destroy something its own printed text forbids. So every key present is
        // compiled and ANDed, and one unbound key makes the whole node a gap.
        var leaves = new List<ICardPredicate>();
        missing = null;
        if (predicate.UnknownLeaves is { Count: > 0 })
        {
            missing = "unknown predicate leaf";
            return null;
        }

        if (predicate.All is { Count: > 0 } all)
        {
            var parts = new List<ICardPredicate>(all.Count);
            foreach (var inner in all)
            {
                if (BuildPredicate(inner, out var innerMissing) is not { } built)
                {
                    missing = innerMissing;
                    return null;
                }

                parts.Add(built);
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new AndPredicate(parts));
        }

        if (predicate.Any is { Count: > 0 } any)
        {
            var parts = new List<ICardPredicate>(any.Count);
            foreach (var inner in any)
            {
                if (BuildPredicate(inner, out var innerMissing) is not { } built)
                {
                    missing = innerMissing;
                    return null;
                }

                parts.Add(built);
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new OrPredicate(parts));
        }

        if (predicate.Not is not null)
        {
            if (BuildPredicate(predicate.Not, out missing) is not { } inner)
                return null;

            // "nonblack" is a negation over the current colour (CR 105.2), so negating the library's
            // leaf is the same act the interpreter performs when it reads the word - not a second
            // reading with its own idea of what "non" applies to.
            leaves.Add(new NotPredicate(inner));
        }

        // "is-a" is the printed subject word: "creature" the noun, "human" the subtype, "legendary"
        // the supertype, "black" the colour, "colorless" the absence of one. One word goes through one
        // function - MagicFilter.SubjectWord, the same one the interpreter's readers call - because
        // three private lists of the same words is the bug class docs/XMAGE_PORT.md records, and
        // because a word that classifies differently in two of them is one rule with two answers.
        //
        // A word outside the vocabulary stays a gap, including types the engine can print but cannot
        // yet answer as a kind ("battle", "kindred"). Guessing "it must be a subtype" would answer
        // every permanent false; guessing "it must be a type" would answer some of them true, and
        // neither is the card's rule.
        if (predicate.IsA is { Count: > 0 } types)
        {
            var parts = new List<ICardPredicate>(types.Count);
            foreach (var type in types)
            {
                if (MagicFilter.SubjectWord(type) is not { } leaf)
                {
                    missing = $"is-a: \"{type}\"";
                    return null;
                }

                parts.Add(leaf);
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new AndPredicate(parts));
        }

        if (predicate.IsColor is { Count: > 0 } colors)
        {
            var parts = new List<ICardPredicate>(colors.Count);
            foreach (var color in colors)
            {
                if (ColorOf(color) is { } parsed)
                    parts.Add(new ColorPredicate(parsed));
                else if (color.Equals("colorless", StringComparison.OrdinalIgnoreCase)
                         || color.Equals("colourless", StringComparison.OrdinalIgnoreCase))

                    // Colourless is not a colour (CR 105.2), so it is its own leaf rather than a sixth
                    // ColorPredicate: a ColorPredicate for MagicColors.Colorless would answer "no" for
                    // every permanent in the game and quietly make every "colourless creature" card in
                    // the catalogue a card that finds nothing.
                    parts.Add(new ColorlessPredicate());
                else
                {
                    missing = $"is-color: \"{color}\"";
                    return null;
                }
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new AndPredicate(parts));
        }

        // A subtype key takes subtype words only. "is-subtype": ["Creature"] and
        // "is-subtype": ["Legendary"] are refused rather than answered: a base type asked as a subtype
        // would be true for every creature in the game, which is a filter that fails open, and a
        // supertype is not a type at all (CR 205.4) - the word belongs under supertype-is.
        if (predicate.IsSubtype is { Count: > 0 } subtypes)
        {
            var parts = new List<ICardPredicate>(subtypes.Count);
            foreach (var subtype in subtypes)
            {
                if (!CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(subtype), out var known))
                {
                    missing = $"is-subtype: \"{subtype}\"";
                    return null;
                }

                parts.Add(new SubtypeIsPredicate(known));
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new AndPredicate(parts));
        }

        if (predicate.SupertypeIs is { Count: > 0 } supertypes)
        {
            var parts = new List<ICardPredicate>(supertypes.Count);
            foreach (var supertype in supertypes)
            {
                if (MagicSupertypes.Canonical(supertype) is not { } known)
                {
                    missing = $"supertype-is: \"{supertype}\"";
                    return null;
                }

                parts.Add(new SupertypeIsPredicate(known));
            }

            leaves.Add(parts.Count == 1 ? parts[0] : new AndPredicate(parts));
        }

        if (predicate.ControlledBy is not null)
        {
            if (ControllerOf(predicate.ControlledBy) is not { } controller)
            {
                missing = $"controlled-by: \"{predicate.ControlledBy}\"";
                return null;
            }

            leaves.Add(new ControlledByPredicate(controller));
        }

        // A counter type is data printed on a card and not a closed vocabulary, so any non-blank name
        // is accepted: the answer to "how many viashino-donation counters" is legitimately zero on a
        // permanent that has none. A blank name is refused, because it would count a type no effect
        // can create and answer "no" for every permanent.
        if (predicate.HasCounter is { } test)
        {
            if (CounterComparisonOf(test.Op) is not { } comparison)
            {
                missing = $"has-counter op: \"{test.Op}\"";
                return null;
            }

            if (string.IsNullOrWhiteSpace(test.Type))
            {
                missing = "has-counter: no counter type";
                return null;
            }

            leaves.Add(new CounterPredicate(test.Type, comparison, test.Value));
        }

        // The three state leaves. Their JSON value is the direction: "is-blocked": false is "an
        // unblocked attacker", which is a different card from "is-blocked": true and not something the
        // registry may choose on the author's behalf.
        if (predicate.IsFaceDown is { } faceDown)
            leaves.Add(new IsFaceDownPredicate(faceDown));

        if (predicate.IsBlocked is { } blocked)
            leaves.Add(new IsBlockedPredicate(blocked));

        if (predicate.IsBlocking is { } blocking)
            leaves.Add(new IsBlockingPredicate(blocking));

        // An empty node is not a filter. MagicFilter's rule is that no predicates means everything,
        // so an empty node could only be read as "true" - which is the fail-open this class refuses.
        if (leaves.Count == 0)
        {
            missing = "empty filter node";
            return null;
        }

        return leaves.Count == 1 ? leaves[0] : new AndPredicate(leaves);
    }

    /// <summary>The five colours (CR 105.2), written as a name or as its mana letter.</summary>
    private static MagicColors? ColorOf(string color) => color.ToLowerInvariant() switch
    {
        "white" or "w" => MagicColors.White,
        "blue" or "u" => MagicColors.Blue,
        "black" or "b" => MagicColors.Black,
        "red" or "r" => MagicColors.Red,
        "green" or "g" => MagicColors.Green,

        // "colorless" is not a colour (CR 105.2) - a card is colourless by having none, which the
        // caller answers with ColorlessPredicate rather than with a sixth colour here.
        _ => null,
    };

    /// <summary>
    /// A counter comparison as the manifest spells it. An operator the grammar does not define is a
    /// gap: "has 5 counters" read as "has at least one" would let a card sacrifice a permanent the
    /// printed text does not allow it to touch.
    /// </summary>
    private static CounterComparison? CounterComparisonOf(string op) => op.Trim() switch
    {
        ">=" or "atleast" => CounterComparison.AtLeast,
        ">" or "morethan" => CounterComparison.MoreThan,
        "==" or "=" or "exactly" => CounterComparison.Exactly,
        "<=" or "atmost" => CounterComparison.AtMost,
        "<" or "lessthan" => CounterComparison.LessThan,
        _ => null,
    };

    private static TargetController? ControllerOf(string controller) => controller.ToLowerInvariant() switch
    {
        "any" => TargetController.Any,
        "self" or "you" => TargetController.You,
        "opponent" => TargetController.Opponent,
        "notyou" or "not-you" => TargetController.NotYou,
        _ => null,
    };

    /// <summary>
    /// Printed-style subject ("nonartifact, nonblack creature"), so a manifest card reads like its
    /// oracle line. Prose only - the behavior comes from the compiled predicates.
    /// </summary>
    private static string DescribeFilter(ManifestPredicate? predicate)
    {
        if (predicate is null)
            return "permanent";

        if (predicate.All is { Count: > 0 } all)
        {
            var noun = all.FirstOrDefault(p => p.IsA is { Count: > 0 })?.IsA?.LastOrDefault() ?? "permanent";
            var negatives = all
                .Where(p => p.Not?.IsA is { Count: > 0 } || p.Not?.IsColor is { Count: > 0 })
                .Select(DescribeLeaf)
                .Where(t => t.Length > 0);
            return string.Join(", ", negatives) is { Length: > 0 } pre ? $"{pre} {noun}" : noun;
        }

        return DescribeLeaf(predicate);
    }

    private static string DescribeLeaf(ManifestPredicate predicate)
    {
        if (predicate.Not?.IsColor is { Count: > 0 } colors)
            return "non" + string.Join("", colors.Select(c => c.ToLowerInvariant()));
        if (predicate.Not?.IsA is { Count: > 0 } types)
            return "non" + string.Join("", types.Select(t => t.ToLowerInvariant()));
        if (predicate.IsColor is { Count: > 0 } have)
            return string.Join("", have.Select(c => c.ToLowerInvariant())) + " color";
        if (predicate.IsA is { Count: > 0 } kinds)
            return kinds.LastOrDefault()?.ToLowerInvariant() ?? string.Empty;
        return string.Empty;
    }

    private static IEffect? BuildEffect(ManifestEffect effect) => effect.Kind.ToLowerInvariant() switch
    {
        // "It can't be regenerated" is the destroy executor's own flag: the engine models
        // regeneration as an absence, and DestroyEffect is where the printed clause lives.
        "destroy-target" => new DestroyEffect(ArgsBool(effect, "no-regenerate")),
        "gain-life" => new ChangeLifeEffect(ArgsInt(effect, "amount", 1)),
        "draw" => new DrawCardsEffect(ArgsInt(effect, "amount", 1)),
        "add-counter-target" => new AddCounterEffect(ArgsString(effect, "counter", "+1/+1"), ArgsInt(effect, "amount", 1)),

        // The rest of the B3 verb set. Each name binds the engine's own executor - the same class
        // the interpreter families construct - because a manifest that carried a second
        // implementation of "exile" would be two rules with one word (D1's rationale, inverted).
        "exile-target" => new ExileEffect(),
        "return-to-hand" => new ReturnToHandEffect { ToController = ArgsBool(effect, "to-controller") },

        // Damage without a number is no card; ArgsInt's fallback would quietly build a 0-damage
        // effect, which is a card that resolves and does nothing - the silent failure this
        // repository refuses. Amount is required, and the validator re-checks it against the text.
        "damage-target" => ArgsIntOrNull(effect, "amount") is > 0 and var amount
            ? new DamageTargetEffect(amount, preventable: !ArgsBool(effect, "cannot-be-prevented"))
            : null,
        "counter-spell" => new CounterTargetSpellEffect(0),

        // "{B}: Nantuko Shade gets +1/+1 until end of turn." - the source is the recipient, so
        // this is the engine's source-stats effect, not the target-based pump. Same class the
        // OracleInterpreter's self-pump branch builds.
        "pump-self" => ArgsInt(effect, "power", 0) is var p && ArgsInt(effect, "toughness", 0) is var t && (p != 0 || t != 0)
            ? new ModifySourceStatsEffect(p, t)
            : null,

        // "Giant Growth: Target creature gets +3/+3 until end of turn." - ModifyStatsEffect on a
        // target. The duration is REQUIRED, not defaulted: the executor expires the modifier only
        // for the exact phrase "until end of turn" and runs a permanent modifier for anything
        // else, so a manifest that omitted the duration would get "permanent" from a default and
        // print a card that never shrinks back. Anything but the one tested expiry is refused.
        "pump-target" => ArgsString(effect, "duration", "") is { Length: > 0 } duration
            && string.Equals(duration, "until end of turn", StringComparison.OrdinalIgnoreCase)
            && (ArgsInt(effect, "power", 0), ArgsInt(effect, "toughness", 0)) is (var pp, var tt)
            && (pp != 0 || tt != 0)
            ? new ModifyStatsEffect(pp, tt, "until end of turn")
            : null,

        // "Tap target creature." - the executor is parameterless and untaps nothing; the sibling
        // effect below is its mirror. "another" is bound here because UntapTargetEffect carries the
        // exclusion inside the effect (its doc explains why the target spec cannot), but the
        // grammar does not emit it yet, and a manifest cannot claim a flag the producer refuses.
        "tap-target" => new TapTargetEffect(),
        "untap-target" => new UntapTargetEffect(ArgsBool(effect, "another")),
        _ => null,
    };

    private static int? ArgsIntOrNull(ManifestEffect effect, string key) =>
        effect.Args is not null && effect.Args.TryGetValue(key, out var value) && value.TryGetInt32(out var n)
            ? n
            : null;

    private static int ArgsInt(ManifestEffect effect, string key, int fallback) =>
        effect.Args is not null && effect.Args.TryGetValue(key, out var value) && value.TryGetInt32(out var n)
            ? n
            : fallback;

    private static bool ArgsBool(ManifestEffect effect, string key) =>
        effect.Args is not null && effect.Args.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.True;

    private static string ArgsString(ManifestEffect effect, string key, string fallback) =>
        effect.Args is not null && effect.Args.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;
}

/// <summary>
/// The names the registry actually binds, as data. This is the contract face for the tooling: the
/// producer refuses to emit a name outside it, and <c>tools/check_card_manifests.py</c> re-checks
/// every shipped manifest against it, so a manifest can never claim an executor that fails open.
/// The lists live here rather than in a JSON the tools both read, because the switch arms above are
/// the truth and a duplicated list drifts the moment one of them changes.
/// </summary>
public static class CardManifestVocabulary
{
    public static IReadOnlySet<string> AbilityKinds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "spell", "activated", "triggered" };

    public static IReadOnlySet<string> CostKinds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "tap", "life", "mana", "sacrifice-self" };

    public static IReadOnlySet<string> EffectKinds { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "destroy-target", "gain-life", "draw", "add-counter-target",
            "exile-target", "return-to-hand", "damage-target", "counter-spell", "pump-self",
            "pump-target", "tap-target", "untap-target",
        };

    /// <summary>Effect name -> the argument keys its builder reads. An unknown arg is a typo that
    /// the old code would have answered with the argument's default - the fail-open this map exists
    /// to make a build error instead.</summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> EffectArgs { get; } =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["destroy-target"] = Args("no-regenerate"),
            ["gain-life"] = Args("amount"),
            ["draw"] = Args("amount"),
            ["add-counter-target"] = Args("counter", "amount"),
            ["exile-target"] = Args(),
            ["return-to-hand"] = Args("to-controller"),
            ["damage-target"] = Args("amount", "cannot-be-prevented"),
            ["counter-spell"] = Args(),
            ["pump-self"] = Args("power", "toughness"),
            ["pump-target"] = Args("power", "toughness", "duration"),
            ["tap-target"] = Args(),
            ["untap-target"] = Args("another"),
        };

    /// <summary>Combinators and leaves. A leaf absent here is refused by the registry AND by the
    /// producer, so the word only ever reaches a manifest once the library answers it.</summary>
    public static IReadOnlySet<string> PredicateLeaves { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "all", "any", "not", "is-a", "is-color", "is-subtype", "controlled-by",
        };

    public static IReadOnlySet<string> TargetZones { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "battlefield", "stack", "any" };

    public static IReadOnlySet<string> TargetControllers { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "any", "self", "you", "opponent", "notyou", "not-you" };

    public static IReadOnlySet<string> TargetObjects { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "permanent", "player" };

    public static IReadOnlySet<string> TriggerEvents { get; } =
        new HashSet<string>(Enum.GetNames<TriggerType>(), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlySet<string> Producers { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manual", "interpreter", "xmage" };

    public static IReadOnlySet<string> Certifications { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "telemetry", "golden", "match" };

    /// <summary>The predicate keys the JSON model carries but the registry does not bind yet -
    /// known gaps, listed so the validator reports "not bound yet" instead of "unknown word".</summary>
    public static IReadOnlySet<string> KnownUnboundLeaves { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "has-counter", "is-blocked", "is-blocking" };

    private static IReadOnlySet<string> Args(params string[] names) =>
        new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
}
