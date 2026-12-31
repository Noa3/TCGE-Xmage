// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose a creature type" - the choice itself, as a decision the controller answers.
/// </summary>
/// <remarks>
/// <para>
/// Herald's Horn (10 decks), Vanquisher's Banner (6), Haunting Voyage (5) and Patriarch's Bidding (5)
/// all print the same three words, and none of them is a card: it is a decision that another card
/// then reads. The choice is asked once here and stored on the permanent, so the four cards read one
/// thing rather than each asking its own question.
/// </para>
/// <para>
/// The options are the creature types the engine knows, and the list is what a client shows. A
/// fixed list taken from an older card would refuse a newer type, and a card the player cannot
/// choose is a card the engine refuses to read.
/// </para>
/// </remarks>
public sealed class ChooseCreatureTypeEffect : EffectComponent
{
    public override string Id => "choose-creature-type";

    public override string Describe() => "choose a creature type";

    public override void Resolve(EffectContext ctx)
    {
        var source = ctx.Resolution.Source;

        if (!source.IsValid)
            return;

        // The decision is asked on the controller, about their own permanent, and blocks until it is
        // answered: a Herald's Horn that had not chosen yet would be a card whose cost reduction
        // nobody can predict, and a player would be playing against a rule they cannot see.
        ctx.Runtime.CreateDecision(new DecisionRequest(
            ctx.Runtime.NewDecisionId(),
            ctx.Controller,
            DecisionKind.ChooseOne,
            "Choose a creature type.",
            CreatureTypes.All.Select(t => new DecisionOption(t, t)).ToList(),
            abilityId: CreatureTypeChoice.KeyFor(source)));
    }
}

/// <summary>Where a chosen creature type is recorded and how other cards read it.</summary>
/// <remarks>
/// <para>
/// The choice lives on the permanent that asked, in the same list a granted keyword lives in, for
/// three reasons: it belongs to that permanent rather than to the player - a player with two
/// Herald's Horns chose a type for each - it has to survive a snapshot, because a rollback that
/// forgot what a player had chosen would hand them a card that means something else; and the mana
/// and combat rules already look in that list when they ask what a permanent currently has.
/// </para>
/// <para>
/// It is not a resource. The resource pool holds amounts - mana, life, counters - and a creature
/// type is a word; a version that encoded it as a number would need a lookup table and would still
/// be the wrong shape for a snapshot.
/// </para>
/// </remarks>
public static class CreatureTypeChoice
{
    /// <summary>The kind a chosen creature type is stored under.</summary>
    public const string Kind = "creature-type";

    /// <summary>The decision key for a permanent that is choosing a creature type.</summary>
    public static string KeyFor(CardInstanceId permanent) => Kind + ":" + permanent.Value;

    /// <summary>Records the creature type a permanent chose.</summary>
    public static void Choose(MatchState state, CardInstanceId permanent, string creatureType)
    {
        var card = state.Cards.Get(permanent);

        // Re-choosing replaces rather than adding: the text says the choice is made as the card
        // enters, so a second copy entering is a new choice and not two choices stacked.
        card.TurnBound.RemoveAll(e => string.Equals(e.Kind, Kind, StringComparison.Ordinal));
        card.TurnBound.Add(new TurnBoundEffect(Kind, creatureType, int.MaxValue));
    }

    /// <summary>The creature type a permanent chose, or null when it has not chosen one.</summary>
    public static string? Of(MatchState state, CardInstanceId permanent)
    {
        var card = state.Cards.TryGet(permanent);

        if (card is null)
            return null;

        foreach (var effect in card.TurnBound)
        {
            if (string.Equals(effect.Kind, Kind, StringComparison.Ordinal)
                && effect.Keyword is { Length: > 0 } chosen)
            {
                return chosen;
            }
        }

        return null;
    }

    /// <summary>Whether a card's type line contains the creature type a permanent chose.</summary>
    public static bool Matches(MatchState state, CardInstanceId permanent, CardDefinition card)
    {
        var chosen = Of(state, permanent);
        // The chosen type belongs to the source, but the definition is the spell being cast.
        // A temporary keyword on the source must never change that spell's characteristics.
        return chosen is not null && CountSubtypePermanents.HasSubtype(card, chosen);
    }
}

/// <summary>The creature types a "choose a creature type" decision offers.</summary>
/// <remarks>
/// The printed types plus the ones the game has added since. A list taken from an older card would
/// refuse a newer type, and a card the player cannot choose is a card the engine refuses to read.
/// </remarks>
public static class CreatureTypes
{
    // Exact CR 205.3m membership, effective 2026-09-25. See the source-bound research fixture.
    public static readonly IReadOnlyList<string> All = Array.AsReadOnly(new[]
    {
        "Advisor", "Aetherborn", "Alien", "Ally", "Angel", "Antelope", "Ape", "Archer",
        "Archon", "Armadillo", "Army", "Artificer", "Assassin", "Assembly-Worker", "Astartes", "Atog",
        "Aurochs", "Avatar", "Azra", "Badger", "Balloon", "Barbarian", "Bard", "Basilisk",
        "Bat", "Bear", "Beast", "Beaver", "Beeble", "Beholder", "Berserker", "Bird",
        "Bison", "Blinkmoth", "Boar", "Bringer", "Brushwagg", "Camarid", "Camel", "Capybara",
        "Caribou", "Carrier", "Cat", "Centaur", "Child", "Chimera", "Citizen", "Cleric",
        "Clown", "Cockatrice", "Construct", "Coward", "Coyote", "Crab", "Crocodile", "Custodes",
        "Cyberman", "Cyclops", "C’tan", "Dalek", "Dauthi", "Demigod", "Demon", "Deserter",
        "Detective", "Devil", "Dinosaur", "Djinn", "Doctor", "Dog", "Dragon", "Drake",
        "Dreadnought", "Drix", "Drone", "Druid", "Dryad", "Dwarf", "Echidna", "Efreet",
        "Egg", "Elder", "Eldrazi", "Elemental", "Elephant", "Elf", "Elk", "Employee",
        "Eternal", "Eye", "Faerie", "Ferret", "Fish", "Flagbearer", "Fox", "Fractal",
        "Frog", "Fungus", "Gamer", "Gamma", "Gargoyle", "Germ", "Giant", "Giraffe",
        "Gith", "Glimmer", "Gnoll", "Gnome", "Goat", "Goblin", "God", "Golem",
        "Gorgon", "Graveborn", "Gremlin", "Griffin", "Guest", "Hag", "Halfling", "Hamster",
        "Harpy", "Hedgehog", "Hellion", "Hero", "Hippo", "Hippogriff", "Homarid", "Homunculus",
        "Horror", "Horse", "Human", "Hydra", "Hyena", "Illusion", "Imp", "Incarnation",
        "Inhuman", "Inkling", "Inquisitor", "Insect", "Jackal", "Jellyfish", "Juggernaut", "Kangaroo",
        "Kavu", "Kirin", "Kithkin", "Knight", "Kobold", "Kor", "Kraken", "Kree",
        "Lamia", "Lammasu", "Leech", "Lemur", "Leviathan", "Lhurgoyf", "Licid", "Lizard",
        "Llama", "Lobster", "Manticore", "Masticore", "Mercenary", "Merfolk", "Metathran", "Minion",
        "Minotaur", "Mite", "Mole", "Monger", "Mongoose", "Monk", "Monkey", "Moogle",
        "Moonfolk", "Mount", "Mouse", "Mutant", "Myr", "Mystic", "Nautilus", "Necron",
        "Nephilim", "Nightmare", "Nightstalker", "Ninja", "Noble", "Noggle", "Nomad", "Nymph",
        "Octopus", "Ogre", "Ooze", "Orb", "Orc", "Orgg", "Otter", "Ouphe",
        "Ox", "Oyster", "Pangolin", "Peasant", "Pegasus", "Pentavite", "Performer", "Pest",
        "Phelddagrif", "Phoenix", "Phyrexian", "Pilot", "Pincher", "Pirate", "Plant", "Platypus",
        "Porcupine", "Possum", "Praetor", "Primarch", "Prism", "Processor", "Qu", "Rabbit",
        "Raccoon", "Ranger", "Rat", "Rebel", "Reflection", "Rhino", "Rigger", "Robot",
        "Rogue", "Sable", "Salamander", "Samurai", "Sand", "Saproling", "Satyr", "Scarecrow",
        "Scientist", "Scion", "Scorpion", "Scout", "Sculpture", "Seal", "Serf", "Serpent",
        "Servo", "Shade", "Shaman", "Shapeshifter", "Shark", "Sheep", "Shi’ar", "Siren",
        "Skeleton", "Skrull", "Skunk", "Slith", "Sliver", "Sloth", "Slug", "Snail",
        "Snake", "Soldier", "Soltari", "Sorcerer", "Spawn", "Specter", "Spellshaper", "Sphinx",
        "Spider", "Spike", "Spirit", "Splinter", "Sponge", "Spy", "Squid", "Squirrel",
        "Starfish", "Surrakar", "Survivor", "Symbiote", "Synth", "Tentacle", "Tetravite", "Thalakos",
        "Thopter", "Thrull", "Tiefling", "Time Lord", "Toy", "Treefolk", "Trilobite", "Triskelavite",
        "Troll", "Turtle", "Tyranid", "Unicorn", "Utrom", "Vampire", "Varmint", "Vedalken",
        "Villain", "Volver", "Wall", "Walrus", "Warlock", "Warrior", "Weasel", "Weird",
        "Werewolf", "Whale", "Wizard", "Wolf", "Wolverine", "Wombat", "Worm", "Wraith",
        "Wurm", "Yeti", "Zombie", "Zubera",
    });

    internal static readonly IReadOnlyDictionary<string, string> Canonical =
        All.ToDictionary(Normalize, type => type, StringComparer.OrdinalIgnoreCase);

    // Oracle data uses straight apostrophes; the official rules document uses typographic ones.
    internal static string Normalize(string type) => type.Replace("'", "’", StringComparison.Ordinal);

    internal static IReadOnlySet<string> Read(IEnumerable<string> printedTypes)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var words = string.Join(" ", printedTypes).Split((char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < words.Length; i++)
        {
            var token = words[i];
            if (token.Equals("Time", StringComparison.OrdinalIgnoreCase) && i + 1 < words.Length
                && words[i + 1].Equals("Lord", StringComparison.OrdinalIgnoreCase))
            { token = "Time Lord"; i++; }
            if (Canonical.TryGetValue(Normalize(token), out var canonical)) result.Add(canonical);
        }
        return result;
    }
}
