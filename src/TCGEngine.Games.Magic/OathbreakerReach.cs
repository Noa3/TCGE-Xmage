// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// What an Oathbreaker of one match can be when an instruction or a cost looks for the object it moves (rules page 906.3:
/// "1 Oathbreaker (a Planeswalker card)"; CR 205.1-205.4 and 613.1d: its types are the printed ones unless an effect
/// changes them). An instruction or a cost aimed only at objects no Oathbreaker of the match can be - Path to Exile's
/// "target creature" and "basic land card", Ashnod's Altar's "sacrifice a creature" - cannot move an Oathbreaker,
/// so the Oathbreaker move gate (MagicRules.OathbreakerMoveGate.cs) lets the card in.
/// </summary>
/// <remarks>
/// <para>
/// <b>Cards.</b> Outside the battlefield (hand, library, graveyard, exile, stack) an Oathbreaker has its printed
/// characteristics: no effect this engine runs changes a card's types in those zones. A card filter is read against the
/// Oathbreaker definitions themselves (<see cref="Cards"/>).
/// </para>
/// <para>
/// <b>Permanents.</b> On the battlefield the engine changes a permanent's types in exactly these places
/// (<c>MagicRules.CurrentTypeSymbols</c> / <c>HasCurrentType</c>): a face-down permanent (cast face down with morph or
/// disguise only), a bestowed Aura, a split face, an added creature subtype of a reanimated creature, a self-animation
/// turn-bound effect (<see cref="AnimateSelfEffect"/>: the source itself, or its first target), an animated artifact
/// (<see cref="AnimateArtifactRecipe"/>), a crewed Vehicle and a stationed Spacecraft. None of the printed planeswalkers
/// can be cast face down, bestowed or reanimated as a creature card, so an Oathbreaker can become something else only by
/// an animation: its own (an <see cref="AnimateSelfEffect"/> of its own abilities, a crew cost, a station box), a
/// targeted animation of any card in the match whose target can be that Oathbreaker, or Animate Artifact on an artifact
/// Oathbreaker. <see cref="For"/> reads those from every deck of the match (an opponent's animation can reach a player's
/// Oathbreaker; control-changing effects included, because a target's controller is never assumed), and adds a creature
/// form - with every creature type, and the artifact type when the animation names it - for each Oathbreaker one of them
/// can reach. This list mirrors <c>HasCurrentType</c>; a new type-changing effect there has to be added here as well.
/// </para>
/// <para>
/// <b>Subjects.</b> <see cref="CouldBePermanent"/> and <see cref="CouldBeCard"/> read a printed description ("another
/// nontoken creature", "artifact or creature card", "nonland permanent an opponent controls") word by word and
/// answer whether some form could satisfy it. Only the type, supertype, subtype and token words decide; every other word
/// (colours, "tapped", "attacking", power, control, counters) is assumed satisfiable, and a word this reader does not
/// know makes the answer yes - it never narrows a subject it does not understand.
/// </para>
/// </remarks>
internal sealed partial class OathbreakerReach
{
    /// <summary>One shape an Oathbreaker can have: its card types, subtypes and supertypes as lower-case words.</summary>
    internal sealed record Form(IReadOnlySet<string> Types, IReadOnlySet<string> Subtypes, bool EveryCreatureType, bool Legendary,
        bool Basic, bool Snow)
    {
        internal bool Has(string type) => Types.Contains(type);
    }

    private OathbreakerReach(IReadOnlyList<CardDefinition> cards, IReadOnlyList<Form> permanents)
    {
        Cards = cards;
        CardForms = cards.Select(FormOf).ToArray();
        Permanents = permanents;
    }

    /// <summary>The Oathbreakers as cards (printed characteristics).</summary>
    internal IReadOnlyList<CardDefinition> Cards { get; }

    internal IReadOnlyList<Form> CardForms { get; }

    /// <summary>The shapes an Oathbreaker permanent can have: every printed form and every reachable animated form.</summary>
    internal IReadOnlyList<Form> Permanents { get; }

    /// <summary>Whether an Oathbreaker can be a creature on the battlefield.</summary>
    internal bool CanBeCreature => Permanents.Any(form => form.Has("creature"));

    internal bool IsNamed(string name) => Cards.Any(card => string.Equals(card.Name, name, StringComparison.OrdinalIgnoreCase)
        || card.Name.Split(" // ").Any(face => string.Equals(face, name, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether an Oathbreaker card satisfies an engine card filter.</summary>
    internal bool AnyCard(Func<CardDefinition, bool> accepts) => Cards.Any(accepts);

    /// <summary>Whether a permanent description ("creature you control", "nonland permanent") could describe an Oathbreaker permanent.</summary>
    internal bool CouldBePermanent(string subject) => Permanents.Any(form => CouldDescribe(subject, form));

    /// <summary>Whether a card description ("creature card", "card", "instant or sorcery spell") could describe an Oathbreaker card.</summary>
    internal bool CouldBeCard(string subject) => CardForms.Any(form => CouldDescribe(subject, form));

    // ------------------------------------------------------------------ building

    /// <summary>
    /// The reach of a match: its Oathbreakers and every card of every deck at the table (the decks hold every object the
    /// match can have; tokens and copies come from their cards' own text).
    /// </summary>
    internal static OathbreakerReach For(MagicCardPool pool, IReadOnlyList<CardDefinition> oathbreakers, IEnumerable<CardDefinition> matchCards)
    {
        var printed = oathbreakers.Select(card => (Card: card, Form: FormOf(card))).ToArray();
        var cards = matchCards.Distinct().ToArray();
        // The targeted animations of the match: "target land you control becomes ..." and the forms its target can have.
        var targeted = new List<(string Subject, bool Artifact)>();
        var animateArtifact = false;
        foreach (var card in cards)
        {
            animateArtifact |= AnimateArtifactRecipe.Matches(card);
            foreach (var ability in Abilities(pool, card))
                foreach (var animation in AnimationsIn(ability.Effects))
                    if (animation.Target)
                        targeted.Add((TargetSubject(ability), animation.Animation.Artifact));
        }
        var forms = new List<Form>();
        foreach (var (card, form) in printed)
        {
            forms.Add(form);
            var own = Abilities(pool, card).SelectMany(ability => AnimationsIn(ability.Effects)).Where(animation => !animation.Target).ToArray();
            var animated = own.Length > 0 || Abilities(pool, card).Any(ability => ability.Costs.Any(cost => cost is CrewCost))
                || Station.Of(card.OracleText) is { Creature: not null };
            var artifact = own.Any(animation => animation.Animation.Artifact);
            // Animate Artifact and the targeted animations reach this Oathbreaker when their target can be one of its forms
            // (a fixpoint: one animation can make it the target of another).
            for (var changed = true; changed;)
            {
                changed = false;
                var current = Animated(form, animated, artifact);
                if (!animated && animateArtifact && form.Has("artifact"))
                    (animated, changed) = (true, true);
                foreach (var (subject, addsArtifact) in targeted)
                    if ((!animated || addsArtifact && !artifact)
                        && (subject.Length == 0 || CouldDescribe(subject, form) || current is not null && CouldDescribe(subject, current)))
                    {
                        animated = true;
                        artifact |= addsArtifact;
                        changed = true;
                    }
            }
            if (Animated(form, animated, artifact) is { } creature) forms.Add(creature);
        }
        return new OathbreakerReach(printed.Select(entry => entry.Card).ToArray(), forms);
    }

    /// <summary>
    /// The reach when no match is known (the census and <see cref="MagicRules.OathbreakerUnaskedMove(CardDefinition, bool)"/>):
    /// any planeswalker of the pool that has no other card type, in a match where nothing can animate it.
    /// </summary>
    internal static OathbreakerReach Plain(IEnumerable<CardDefinition> definitions)
    {
        var plain = definitions.Where(card => FormOf(card) is { } form && form.Has("planeswalker")
            && form.Types.All(type => type == "planeswalker")).ToArray();
        if (plain.Length == 0)
            plain = [new CardDefinition { Id = "oathbreaker-reach:planeswalker", Name = "", Types = ["Legendary", "Planeswalker"] }];
        return new OathbreakerReach(plain, plain.Select(FormOf).ToArray());
    }

    private static Form? Animated(Form form, bool animated, bool artifact)
    {
        if (!animated) return null;
        var types = new HashSet<string>(form.Types, StringComparer.Ordinal) { "creature" };
        if (artifact) types.Add("artifact");
        return form with { Types = types, EveryCreatureType = true };
    }

    private static IEnumerable<ICardAbility> Abilities(MagicCardPool pool, CardDefinition card) =>
        new[] { pool.SpellProgramFor(card) }.Concat(pool.GetActivatedAbilities(card)).Concat(pool.GetTriggeredAbilities(card));

    private static IEnumerable<AnimateSelfEffect> AnimationsIn(IEnumerable<IEffect> program) =>
        MagicRules.EveryInstruction(program).OfType<AnimateSelfEffect>();

    /// <summary>The subject of an ability's first card target (empty when it cannot be read: then every Oathbreaker is reachable).</summary>
    private static string TargetSubject(ICardAbility ability) =>
        ability.Targets.FirstOrDefault() is EntryPermanentTargetSpec spec ? spec.Subject : string.Empty;

    private static readonly HashSet<string> CardTypeWords = new(StringComparer.Ordinal)
    {
        "artifact", "battle", "creature", "enchantment", "instant", "kindred", "land", "planeswalker", "sorcery", "tribal",
    };

    private static readonly HashSet<string> SupertypeWords = new(StringComparer.Ordinal) { "legendary", "basic", "snow", "world", "ongoing", "elite", "host" };

    /// <summary>The printed form of a card: its type line read as card types, supertypes and subtypes.</summary>
    internal static Form FormOf(CardDefinition card)
    {
        var types = new HashSet<string>(StringComparer.Ordinal);
        var subtypes = new HashSet<string>(StringComparer.Ordinal);
        bool legendary = false, basic = false, snow = false;
        foreach (var word in card.Types.SelectMany(type => type.Split([' ', '-', '—', '\u2014'], StringSplitOptions.RemoveEmptyEntries)))
        {
            var lower = word.ToLowerInvariant();
            if (CardTypeWords.Contains(lower)) types.Add(lower == "tribal" ? "kindred" : lower);
            else if (lower == "legendary") legendary = true;
            else if (lower == "basic") basic = true;
            else if (lower == "snow") snow = true;
            else if (!SupertypeWords.Contains(lower)) subtypes.Add(lower);
        }
        return new Form(types, subtypes, card.HasKeyword(MagicKeywords.Changeling), legendary, basic, snow);
    }

    // ------------------------------------------------------------------ reading a description

    // Subtypes of the non-creature card types (CR 205.3g-j, 205.3m for creature types).
    private static readonly HashSet<string> ArtifactSubtypes = new(StringComparer.Ordinal)
    {
        "attraction", "blood", "bobblehead", "clue", "contraption", "equipment", "food", "fortification", "gold", "incubator",
        "infinity", "junk", "lander", "map", "powerstone", "spacecraft", "stone", "treasure", "vehicle",
    };

    private static readonly HashSet<string> EnchantmentSubtypes = new(StringComparer.Ordinal)
    {
        "aura", "background", "cartouche", "case", "class", "curse", "role", "room", "rune", "saga", "shard", "shrine",
    };

    private static readonly HashSet<string> LandSubtypes = new(StringComparer.Ordinal)
    {
        "plains", "island", "swamp", "mountain", "forest", "desert", "gate", "lair", "locus", "cave", "sphere", "mine",
        "tower", "power-plant", "urza's", "town", "planet",
    };

    private static readonly HashSet<string> CreatureTypeWords = new(CreatureTypes.All.Select(type => type.ToLowerInvariant()), StringComparer.Ordinal);

    // "creatures" -> "creature", "elves" -> "elf", "plains" stays.
    private static string Singular(string word)
    {
        if (CardTypeWords.Contains(word) || LandSubtypes.Contains(word) || ArtifactSubtypes.Contains(word)
            || EnchantmentSubtypes.Contains(word) || CreatureTypeWords.Contains(word) || word is "permanent" or "card" or "spell" or "token")
            return word;
        foreach (var (plural, single) in new[] { ("ies", "y"), ("ves", "f"), ("es", ""), ("s", "") })
            if (word.EndsWith(plural, StringComparison.Ordinal) && word[..^plural.Length] + single is var candidate
                && (CardTypeWords.Contains(candidate) || LandSubtypes.Contains(candidate) || ArtifactSubtypes.Contains(candidate)
                    || EnchantmentSubtypes.Contains(candidate) || CreatureTypeWords.Contains(candidate)
                    || candidate is "permanent" or "card" or "spell" or "token" or "sorcery"))
                return candidate;
        return word == "sorceries" ? "sorcery" : word;
    }

    // Where the type words end: control, qualities and places are read as satisfiable.
    [GeneratedRegex(@"\b(?:you control|you don't control|you own|an opponent controls|your opponents control|defending player controls|that player controls|target player controls|target opponent controls|each opponent controls|with|without|that|named|other than|of the chosen type|from|in|on|attached to|among|you cast|this turn)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Qualities();

    private static bool IsNoun(string word) => word is "permanent" or "card" or "spell" or "token" or "object"
        || CardTypeWords.Contains(word) || CreatureTypeWords.Contains(word) || ArtifactSubtypes.Contains(word)
        || EnchantmentSubtypes.Contains(word) || LandSubtypes.Contains(word);

    /// <summary>Whether a printed description could describe an object of this form (see the remarks).</summary>
    internal static bool CouldDescribe(string description, Form form)
    {
        var text = description.Trim().ToLowerInvariant();
        if (text.Length == 0) return true;
        if (Qualities().Match(text) is { Success: true } quality) text = text[..quality.Index];
        var words = text.Replace(",", " , ", StringComparison.Ordinal).Replace("/", " / ", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Singular).ToList();
        if (words.Count == 0 || !IsNoun(words[^1])) return true;
        // The head: the last noun and the nouns joined to it by "or", "and/or" or commas ("artifact, creature, or land").
        var heads = new List<string> { words[^1] };
        var at = words.Count - 2;
        while (at >= 1)
        {
            var joined = at;
            while (joined >= 0 && words[joined] is "or" or "and" or "," or "/") joined--;
            if (joined == at || joined < 0 || !IsNoun(words[joined]) || words[joined] is "card" or "permanent" or "spell") break;
            heads.Add(words[joined]);
            at = joined - 1;
        }
        var adjectives = words.Take(at + 1).ToArray();
        if (!heads.Any(head => HeadFits(head, form))) return false;
        if (adjectives.Any(word => word is "or" or "and" or "/"))
        {
            // "instant or sorcery card": one of the listed card types. Any other alternative ("black or artifact creature")
            // is not narrowed.
            var listed = adjectives.Where(word => word is not ("or" or "and" or "/" or "," or "a" or "an" or "one")).ToArray();
            return !listed.All(CardTypeWords.Contains) || listed.Any(word => AdjectiveFits(word, form));
        }
        return adjectives.All(word => AdjectiveFits(word, form));
    }

    private static bool HeadFits(string head, Form form) => head switch
    {
        "permanent" or "card" or "spell" or "object" => true,
        "token" => false,
        _ when CardTypeWords.Contains(head) => form.Has(head == "tribal" ? "kindred" : head),
        _ => SubtypeFits(head, form),
    };

    private static bool SubtypeFits(string word, Form form)
    {
        if (CreatureTypeWords.Contains(word))
            return (form.Has("creature") || form.Has("kindred")) && (form.EveryCreatureType || form.Subtypes.Contains(word));
        if (ArtifactSubtypes.Contains(word)) return form.Has("artifact") && form.Subtypes.Contains(word);
        if (EnchantmentSubtypes.Contains(word)) return form.Has("enchantment") && form.Subtypes.Contains(word);
        if (LandSubtypes.Contains(word)) return form.Has("land") && form.Subtypes.Contains(word);
        return true;
    }

    private static bool AdjectiveFits(string word, Form form)
    {
        if (word is "token") return false;
        if (word is "legendary") return form.Legendary;
        if (word is "nonlegendary") return !form.Legendary;
        if (word is "basic") return form.Basic;
        if (word is "snow") return form.Snow;
        if (CardTypeWords.Contains(word)) return form.Has(word == "tribal" ? "kindred" : word);
        if (word.StartsWith("non", StringComparison.Ordinal) && word.Length > 3 && !word.StartsWith("non-", StringComparison.Ordinal)
            && CardTypeWords.Contains(word[3..]))
            return !form.Has(word[3..]);
        if (CreatureTypeWords.Contains(word) || ArtifactSubtypes.Contains(word) || EnchantmentSubtypes.Contains(word) || LandSubtypes.Contains(word))
            return SubtypeFits(word, form);
        return true;
    }
}
