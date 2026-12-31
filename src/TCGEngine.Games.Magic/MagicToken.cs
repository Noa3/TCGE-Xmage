// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5:
//   Mage/src/main/java/mage/game/permanent/token/Token.java
//   Mage/src/main/java/mage/game/permanent/token/TokenImpl.java
//   Mage/src/main/java/mage/game/permanent/token/ZombieToken.java
// See docs/XMAGE_PORT.md.

/// <summary>
/// A card that exists because an effect made it, rather than because somebody's deck did.
/// </summary>
/// <remarks>
/// <para>
/// xmage has 808 of these. The shape is the same for all of them and it is a card definition plus
/// one fact the rules need: the Zombie token is a "2/2 black Zombie creature token", which is a name,
/// a type, a colour, a subtype and two numbers - and nothing else. So a token here is a
/// <see cref="CardDefinition"/> the registry already knows how to hold, plus the flags the
/// battlefield needs.
/// </para>
/// <para>
/// The one rule a token has that a card does not: it vanishes when it leaves the battlefield
/// (CR 111.2). That is why a token is not a card in a deck - it cannot be fetched, and it is not in
/// any graveyard, so "destroy target creature" and "put a creature card from a graveyard onto the
/// battlefield" disagree about the same object, exactly as the rules say they should.
/// </para>
/// </remarks>
public sealed record MagicToken
{
    /// <summary>The id the registry knows this token by. Stable, so a replay names it the same way.</summary>
    public required string Id { get; init; }

    /// <summary>What the card reads, e.g. "Zombie Token".</summary>
    public required string Name { get; init; }

    /// <summary>What the rules text says, e.g. "2/2 black Zombie creature token".</summary>
    public required string Description { get; init; }

    /// <summary>Power, or null for something that is not a creature.</summary>
    public int? Power { get; init; }

    /// <summary>Toughness, or null for something that is not a creature.</summary>
    public int? Toughness { get; init; }

    /// <summary>The colour the token is, which is also the colour a mana ability produces.</summary>
    public required MagicColors Color { get; init; }

    /// <summary>The card types, as they would be printed on a type line.</summary>
    public required IReadOnlyList<string> Types { get; init; }

    /// <summary>The creature or land subtype, e.g. "Zombie".</summary>
    public string Subtype { get; init; } = string.Empty;

    /// <summary>Keywords the token has, e.g. flying on an Angel token.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The card definition a token is put onto the battlefield as.
    /// </summary>
    /// <remarks>
    /// Built on demand rather than held, so there is exactly one definition per token no matter how
    /// many were created. A token created twice is still the same card as far as the rules are
    /// concerned, and two definitions would make a card query that lists tokens return four entries
    /// for two objects.
    /// </remarks>
    public CardDefinition ToDefinition(string rulesVersion) => new()
    {
        Id = Id,
        Name = Name,
        OracleText = Description,
        RulesText = Description,
        // The shared type-line reader needs the declared subtype, not just Creature/Artifact.
        Types = string.IsNullOrWhiteSpace(Subtype) ? Types : Types.Append(Subtype).ToArray(),
        Keywords = Keywords,
        Stats = new CardStats(Power ?? 0, Toughness ?? 0),
        ManaValue = 0,
        // Explicitly no mana cost; ManaColors describes token color, not payment symbols.
        PrintedManaCost = string.Empty,
        ManaColors = Color == MagicColors.Colorless
            ? Array.Empty<string>()
            : new[] { Color.ToString() },
        RulesVersion = rulesVersion,
        Extra = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
        {
            ["token"] = Str("true"),
            ["printedPower"] = Str((Power ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ["printedToughness"] = Str((Toughness ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        },
    };

    private static System.Text.Json.JsonElement Str(string value)
    {
        using var document = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(value));
        return document.RootElement.Clone();
    }

    /// <summary>The tokens xmage prints most often, so an effect has something to create.</summary>
    /// <remarks>
    /// A starter set, not a catalogue. The 808 real token classes are read from the repository by
    /// the card importer; these are the ones a hand-written card needs, and they are here so the
    /// create-token effect has something to name before that importer lands. Each is a real xmage
    /// token, transcribed from its class.
    /// </remarks>
    public static IReadOnlyList<MagicToken> Common { get; } = new[]
    {
        new MagicToken
        {
            Id = "token/zombie",
            Name = "Zombie Token",
            Description = "2/2 black Zombie creature token",
            Power = 2,
            Toughness = 2,
            Color = MagicColors.Black,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Zombie",
        },
        new MagicToken
        {
            Id = "token/angel",
            Name = "Angel Token",
            Description = "4/4 white Angel creature token with flying",
            Power = 4,
            Toughness = 4,
            Color = MagicColors.White,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Angel",
            Keywords = new[] { MagicKeywords.Flying },
        },
        new MagicToken
        {
            Id = "token/goblin",
            Name = "Goblin Token",
            Description = "1/1 red Goblin creature token",
            Power = 1,
            Toughness = 1,
            Color = MagicColors.Red,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Goblin",
        },
        new MagicToken
        {
            Id = "token/elf",
            Name = "Elf Token",
            Description = "1/1 green Elf creature token",
            Power = 1,
            Toughness = 1,
            Color = MagicColors.Green,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Elf",
        },
        new MagicToken
        {
            Id = "token/soldier",
            Name = "Soldier Token",
            Description = "1/1 white Soldier creature token",
            Power = 1,
            Toughness = 1,
            Color = MagicColors.White,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Soldier",
        },
        new MagicToken
        {
            Id = "token/slime",
            Name = "Slime Token",
            Description = "1/1 green Slime creature token",
            Power = 1,
            Toughness = 1,
            Color = MagicColors.Green,
            Types = new[] { MagicCardTypes.Creature },
            Subtype = "Slime",
        },
        new MagicToken
        {
            Id = "token/treasure",
            Name = "Treasure Token",
            Description = "Treasure token",
            Color = MagicColors.Colorless,
            Types = new[] { MagicCardTypes.Artifact },
            Subtype = "Treasure",
        },
    };

    /// <summary>Registers the common tokens into a pool so a create-token effect can name one.</summary>
    public static int RegisterAll(MagicCardPool pool, string rulesVersion)
    {
        ArgumentNullException.ThrowIfNull(pool);

        var count = 0;

        foreach (var token in Common)
        {
            var definition = token.ToDefinition(rulesVersion);
            pool.RegisterOrReplace(definition, TimingOf(token));

            // The table is this module's, so the definition is a module recipe: admission may admit it
            // without an import record, and a caller cannot say the same about a definition of its own.
            pool.MarkModuleRecipes(new[] { definition.Id });
            count++;
        }

        return count;
    }

    private static CardTiming TimingOf(MagicToken token) =>
        token.Types.Contains(MagicCardTypes.Instant) ? CardTiming.Instant : CardTiming.MainPhase;
}
