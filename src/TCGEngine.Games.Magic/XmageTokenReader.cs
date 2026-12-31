// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

// Reads the token classes from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com),
// pinned at master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5:
//   Mage/src/main/java/mage/game/permanent/token/*.java
// See docs/XMAGE_PORT.md.

/// <summary>
/// Reads a token class into the fields that are data rather than code.
/// </summary>
/// <remarks>
/// <para>
/// A token class is short and almost entirely data. ZombieToken is the whole of it:
///
/// <code>
/// super("Zombie Token", "2/2 black Zombie creature token");
/// cardType.add(CardType.CREATURE);
/// color.setBlack(true);
/// subtype.add(SubType.ZOMBIE);
/// power = new MageInt(2);
/// toughness = new MageInt(2);
/// </code>
///
/// Six statements, and five of them are facts about a card. So reading them is an import, not a port.
/// </para>
/// <para>
/// <b>What this cannot read, stated plainly:</b> 58% of the token classes in the repository add an
/// ability, and a few set their power from something other than a number. Tarmogoyf's token is
/// "0/1" plus a static ability that makes its power equal to the number of card types in all
/// graveyards. Reading the fields gives a 0/1 token that is wrong in a way nothing would notice,
/// because it looks complete.
/// </para>
/// <para>
/// So a token that carries code is reported as <see cref="NeedsPort"/>, not imported as a partial
/// card. A token that is imported wrong is a card that quietly misbehaves; a token that is not
/// imported is a card that is absent, and you can see the second one.
/// </para>
/// </remarks>
public static partial class XmageTokenReader
{
    /// <summary>The name and the printed line, e.g. "Zombie Token", "2/2 black Zombie creature token".</summary>
    [GeneratedRegex(@"super\(\s*""(?<name>[^""]*)""\s*,\s*""(?<description>[^""]*)""", RegexOptions.None)]
    private static partial Regex Super();

    [GeneratedRegex(@"cardType\.add\(CardType\.(?<type>[A-Z_]+)\)", RegexOptions.None)]
    private static partial Regex CardType();

    [GeneratedRegex(@"color\.set(?<colour>White|Blue|Black|Red|Green)\(\s*true\s*\)", RegexOptions.None)]
    private static partial Regex Colour();

    [GeneratedRegex(@"subtype\.add\(SubType\.(?<subtype>[A-Z0-9_]+)\)", RegexOptions.None)]
    private static partial Regex SubType();

    /// <summary>Power or toughness assigned a plain number.</summary>
    [GeneratedRegex(@"(?:this\.)?(?<field>power|toughness) = new MageInt\(\s*(?<value>-?\d+)\s*\)", RegexOptions.None)]
    private static partial Regex LiteralStat();

    /// <summary>Power or toughness assigned from anything else - a parameter, an effect, a sum.</summary>
    [GeneratedRegex(@"(?:this\.)?(?<field>power|toughness) = new (?!MageInt\(\s*-?\d+\s*\))MageInt\((?<value>[^)]*)\)", RegexOptions.None)]
    private static partial Regex ComputedStat();

    [GeneratedRegex(@"this\.addAbility\(", RegexOptions.None)]
    private static partial Regex HasAbility();

    /// <summary>What one token class yielded.</summary>
    /// <param name="Token">The token, when the class was pure data.</param>
    /// <param name="NeedsPort">
    /// True when the class carries code - an ability, or a power that is computed. The token is then
    /// null and the class has to be ported by hand.
    /// </param>
    /// <param name="Why">What the class carries, so the gap is named rather than counted.</param>
    public readonly record struct Result(MagicToken? Token, bool NeedsPort, string Why);

    /// <summary>Reads one token class.</summary>
    /// <param name="java">The source of the class, as text.</param>
    /// <param name="id">The id the registry will know it by; usually derived from the file name.</param>
    public static Result Read(string java, string id)
    {
        ArgumentNullException.ThrowIfNull(java);
        ArgumentNullException.ThrowIfNull(id);

        // Only the constructor counts. The copy constructor repeats the fields, and reading it
        // twice would give a token two subtypes or a doubled description.
        var body = ConstructorBody(java);

        if (body.Length == 0)
            return new Result(null, true, "no constructor found");

        // The class name, not the description, is the id: a file may hold two tokens and both must
        // be addressable by what a card says ("create a Zombie token").
        var name = NameOf(java) ?? "Token";

        if (HasAbility().IsMatch(body))
            return new Result(null, true, "the token carries an ability");

        if (ComputedStat().IsMatch(body))
            return new Result(null, true, "its power or toughness is computed, not printed");

        var super = Super().Match(body);
        var description = super.Success ? super.Groups["description"].Value : string.Empty;

        var types = new List<string>();
        foreach (Match m in CardType().Matches(body))
        {
            var type = m.Groups["type"].Value.Replace('_', ' ').ToLowerInvariant();
            types.Add(type switch
            {
                "creature" => MagicCardTypes.Creature,
                "artifact" => MagicCardTypes.Artifact,
                "enchantment" => MagicCardTypes.Enchantment,
                "land" => MagicCardTypes.Land,
                "instant" => MagicCardTypes.Instant,
                "sorcery" => MagicCardTypes.Sorcery,
                "planeswalker" => MagicCardTypes.Planeswalker,
                "battle" => MagicCardTypes.Creature,
                _ => type,
            });
        }

        var colour = MagicColors.Colorless;
        foreach (Match m in Colour().Matches(body))
        {
            colour = m.Groups["colour"].Value switch
            {
                "White" => MagicColors.White,
                "Blue" => MagicColors.Blue,
                "Black" => MagicColors.Black,
                "Red" => MagicColors.Red,
                _ => MagicColors.Green,
            };
        }

        // SubType.ZOMBIE is an enum constant, not a printed word. Left as the constant the card
        // would print "ZOMBIE" on its type line, and a type-line check against "Zombie" would miss
        // every token in the game.
        var subtype = string.Empty;
        foreach (Match m in SubType().Matches(body))
        {
            subtype = Printed(m.Groups["subtype"].Value);
            break;
        }

        // The keywords live in the printed line rather than in a field, because xmage prints them
        // there and takes them from the description: "Bird creature token with flying and vigilance".
        // A token read without them is a 1/1 that cannot be blocked by anything - a card that looks
        // right and behaves like a vanilla creature.
        var keywords = KeywordsIn(description);

        int? power = null, toughness = null;
        foreach (Match m in LiteralStat().Matches(body))
        {
            var value = int.Parse(m.Groups["value"].Value, System.Globalization.CultureInfo.InvariantCulture);

            if (m.Groups["field"].Value == "power")
                power = value;
            else
                toughness = value;
        }

        if (types.Count == 0 && power is null)
            return new Result(null, true, "no type line and no power: not a card this importer can read");

        return new Result(
            new MagicToken
            {
                Id = id,
                Name = super.Success && super.Groups["name"].Value.Length > 0 ? super.Groups["name"].Value : name,
                Description = description.Length > 0 ? description : NameOf(java) ?? name,
                Power = power,
                Toughness = toughness,
                Color = colour,
                Types = types,
                Subtype = subtype,
                Keywords = keywords,
            },
            false,
            string.Empty);
    }

    /// <summary>Reads every token class in a set of Java sources.</summary>
    /// <param name="sources">File name to source text.</param>
    /// <returns>What was read, and what has to be ported by hand.</returns>
    public static (List<MagicToken> Tokens, List<(string Id, string Why)> NeedsPort) ReadAll(
        IEnumerable<KeyValuePair<string, string>> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var tokens = new List<MagicToken>();
        var needsPort = new List<(string, string)>();

        foreach (var (file, java) in sources)
        {
            var id = "token/" + Path.GetFileNameWithoutExtension(file).Replace("Token", string.Empty).ToLowerInvariant();
            var result = Read(java, id);

            if (result.Token is not null)
                tokens.Add(result.Token);
            else
                needsPort.Add((id, result.Why));
        }

        return (tokens, needsPort);
    }

    /// <summary>The first constructor's body: from its opening brace to the one that closes it.</summary>
    private static string ConstructorBody(string java)
    {
        // A token class has a no-argument constructor and sometimes parameterised ones. The first
        // one is the plain description; a parameterised one is a family a card chooses from, and its
        // fields are defaults rather than the token.
        // Aetherborn's no-argument constructor only delegates - "this(0, 0)" - and the fields are in
        // the parameterised one, so the first is the wrong one to read.
        //
        // The last is not right either: every class ends with a *private* copy constructor that has
        // no fields, and reading it gives a token with no type line and no power. The two are told
        // apart by visibility, which is the one thing that actually differs between them: take the
        // last *public* constructor.
        // Every class ends with a *private* copy constructor that has no fields, and reading it gives
        // a token with no type line and no power. Aetherborn's no-argument constructor is the other
        // trap: it only delegates ("this(0, 0)"), so the fields are in a later one.
        //
        // Visibility is the one thing that actually differs, so the last *public* constructor is the
        // one to read. The check looks at the whole line the constructor starts on rather than the
        // seven characters before "Token(" - those are the class name, not the modifier.
        var start = -1;
        var search = 0;

        while (true)
        {
            var at = java.IndexOf("Token(", search, StringComparison.Ordinal);

            if (at < 0)
                break;

            var lineStart = java.LastIndexOf('\n', Math.Max(0, at - 1));
            lineStart = lineStart < 0 ? 0 : lineStart + 1;
            var line = java[lineStart..at].Trim();

            if (line.StartsWith("public", StringComparison.Ordinal))
                start = at;

            search = at + 1;
        }

        if (start < 0)
            return string.Empty;

        var open = java.IndexOf('{', start);
        if (open < 0)
            return string.Empty;

        var depth = 0;
        for (var i = open; i < java.Length; i++)
        {
            if (java[i] == '{')
                depth++;
            else if (java[i] == '}' && --depth == 0)
                return java[open..(i + 1)];
        }

        return string.Empty;
    }

    /// <summary>
    /// The keywords a token's printed line gives it, in the engine's spelling.
    /// </summary>
    /// <remarks>
    /// Read from the description, which is where xmage puts them, and only the keywords the rules
    /// module already honours. A keyword it has no behaviour for is left off rather than read into
    /// something nothing reads - the same rule the card interpreter follows.
    /// </remarks>
    private static IReadOnlyList<string> KeywordsIn(string description)
    {
        var found = new List<string>();
        var with = description.IndexOf("with ", StringComparison.OrdinalIgnoreCase);

        if (with < 0)
            return found;

        var tail = description[(with + 5)..];

        foreach (var part in tail.Split(new[] { " and ", ", " }, StringSplitOptions.RemoveEmptyEntries))
        {
            var keyword = part.Trim().TrimEnd('.').Trim();

            if (OracleInterpreter.ReadKeywords.Add(keyword))
                found.Add(keyword.ToLowerInvariant());
        }

        return found;
    }

    /// <summary>
    /// An enum constant as the card prints it: LHURGOYF is "Tarmogoyf", GOBLIN is "Goblin".
    /// </summary>
    /// <remarks>
    /// All caps with underscores, and lower-casing it would give "lhungoyf", which is on no card at
    /// all. The rule that works for the whole of xmage's enum vocabulary is title case on the
    /// underscore-separated words, and a hand-written table for the few that are not would be a
    /// table that has to be maintained against every new set.
    /// </remarks>
    private static string Printed(string constant)
    {
        var words = constant.Replace('_', ' ').ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", words.Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    /// <summary>The class's own name, without the "Token" suffix xmage appends.</summary>
    private static string? NameOf(string java)
    {
        var match = Regex.Match(java, @"class\s+(?<name>\w+Token)\b");
        return match.Success ? match.Groups["name"].Value[..^"Token".Length] : null;
    }
}
