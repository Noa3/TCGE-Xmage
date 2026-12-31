// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// What a printed token line says: "a 2/2 white Cat creature token".
/// </summary>
/// <remarks>
/// <para>
/// A token is a card the rules manufacture, and it needs a definition like any other card - power,
/// toughness, a type line, a colour. Reading the line is what produces that definition, and getting
/// it wrong is not a cosmetic error: a token that comes in as a 1/1 instead of a 2/2 changes which
/// attacks survive, and a token with the wrong colour cannot be produced by the effect that was
/// supposed to produce it.
/// </para>
/// <para>
/// <b>Power and toughness are optional, and that is not a smaller card.</b> "create a Food token"
/// and "create a 0/1 green Plant creature token" are both printed, and the first has no power at
/// all - Food is an artifact, not a creature, and giving it a power would be a card nobody printed.
/// Null is therefore a real answer and 0 is not a substitute for it.
/// </para>
/// <para>
/// <b>Colours are a set, not a flag.</b> "1/1 white and black Inkling creature" prints two, and
/// "gold" prints a colour that is not in Magic's five. Both exist in the catalogue, and a parser that
/// knows only white-through-black reads the first one wrong and refuses the second - which is the
/// right behaviour for a card it cannot name, and the wrong one for a card it could.
/// </para>
/// </remarks>
/// <param name="Power">Printed power, or null when the token is not a creature.</param>
/// <param name="Toughness">Printed toughness, or null when there is none.</param>
/// <param name="Colours">Every colour printed on the line, gold included.</param>
/// <param name="Types">The whole type line, in printed order: "Creature - Cat" and friends.</param>
public sealed record TokenDefinitionSpec(
    int? Power,
    int? Toughness,
    IReadOnlyList<string> Colours,
    IReadOnlyList<string> Types,
    string PrintedName)
{
    /// <summary>Validated permanent keywords printed on this token, not temporary grants.</summary>
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();

    /// <summary>The toxic value printed on the token, or null when it does not have toxic.</summary>
    public int? Toxic { get; init; }

    /// <summary>
    /// The token's quoted abilities ("with \"This creature can't block.\""), joined with xmage's \"$\"; empty for none. They are
    /// the token definition's rules text and are read like any card's (TokenRegistry.DefinitionOf).
    /// </summary>
    public string QuotedText { get; init; } = string.Empty;

    /// <summary>
    /// A plain creature-token instruction supplied subtypes, not an explicit name (CR111.4).
    /// Keep the descriptor noun separate from the runtime name and from the subtype list.
    /// Hand-authored named descriptors retain their literal name by default.
    /// </summary>
    public bool UseDefaultCreatureName { get; init; }

    /// <summary>The printed equip cost of an Equipment token ("and equip {2}"), or null.</summary>
    public string? EquipCost { get; init; }

    // Only the bare predefined instruction supplies the rules ability, not an arbitrary token name.
    internal bool IsPredefinedClue { get; init; }
    internal bool IsPredefinedTreasure { get; init; }
    internal bool IsPredefinedLander { get; init; }
    internal bool IsPredefinedMap { get; init; }
    internal bool IsPredefinedFood { get; init; }
    internal bool IsPredefinedBlood { get; init; }

    /// <summary>Whether this token is a creature, which is what decides if it has power at all.</summary>
    public bool IsCreature => Types.Any(t => string.Equals(t, "Creature", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The definition id this token is registered under.
    /// </summary>
    /// <remarks>
    /// Built from what the line says and not from a running counter, because a definition has to be
    /// the same on two different cards: two cards that both say "a 2/2 white Cat creature token" make
    /// the same token, and a name that differed per card would make them different permanents for
    /// every rule that compares them.
    /// <para>
    /// The id is derived rather than assigned, so a replay does not have to carry a mapping from card
    /// to token name: the same line always produces the same id.
    /// </para>
    /// </remarks>
    public string DefinitionId
    {
        get
        {
            var p = Power is { } pz ? pz.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
            var t = Toughness is { } tz ? tz.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
            var c = Colours.Count == 0
                ? "keine-farbe"
                : string.Join("-", Colours.OrderBy(x => x, StringComparer.Ordinal));
            var k = string.Join(" ", Types);
            var name = Types.Contains(PrintedName, StringComparer.Ordinal) && (!IsCreature || UseDefaultCreatureName)
                ? string.Empty : ":name-" + PrintedName;

            var abilities = Keywords.Count == 0 ? string.Empty
                : ":keywords-" + string.Join("-", Keywords.Distinct(StringComparer.Ordinal).OrderBy(word => word, StringComparer.Ordinal));
            var toxic = Toxic is { } toxicValue ? ":toxic-" + toxicValue.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            var quoted = QuotedText.Length == 0 ? string.Empty : ":text-" + StableHash(QuotedText);
            var equip = EquipCost is null ? string.Empty : ":equip-" + EquipCost.ToLowerInvariant().Replace(' ', '-');
            var predefined = IsPredefinedClue ? ":predefined-clue"
                : IsPredefinedTreasure ? ":predefined-treasure"
                : IsPredefinedLander ? ":predefined-lander" : IsPredefinedMap ? ":predefined-map"
                : IsPredefinedFood ? ":predefined-food" : IsPredefinedBlood ? ":predefined-blood" : string.Empty;
            return ($"token:{(IsCreature ? "creature" : "noncreature")}:{p}/{t}:{c}:{k}" + name + abilities + toxic + quoted + equip + predefined)
                .ToLowerInvariant().Replace(' ', '-');
        }
    }

    // FNV-1a over the text: the same quoted abilities always give the same id (replays re-read the line).
    private static string StableHash(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var character in text)
        {
            hash ^= character;
            hash *= 1099511628211UL;
        }
        return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The name the token shows on the battlefield.</summary>
    /// <remarks>
    /// "Treasure", "Food", "Cat" - the printed noun, and for a creature the part after the dash.
    /// Not invented: a token with a name nobody printed is a permanent the player cannot identify,
    /// and it is the name the card says, not a description of it.
    /// </remarks>
    public string Name => PrintedName;

    public string Describe()
    {
        var stat = Power is { } p ? $"{p}/{Toughness}" : "no power";
        var farbe = Colours.Count == 0 ? "ohne Farbangabe" : string.Join(" and ", Colours);
        var typ = string.Join(" ", Types);

        return $"{stat} {farbe} {typ}".Trim();
    }
}

/// <summary>
/// Reads a printed token line into the definition it describes.
/// </summary>
/// <remarks>
/// <para>
/// The line is "create a 2/2 white Cat creature token", and what has to come out of it is a
/// definition the rules can use: 2/2, white, Creature, Cat. Everything between "a" and "token" is
/// printed data, in a fixed order - power, colours, then the type line - and the order is the rules
/// (CR 111.2), not a convention this parser invented.
/// </para>
/// <para>
/// <b>Refuses rather than guesses.</b> "create a token that's a copy of enchanted artifact" and
/// "create a 2/2 green Wolf Warrior creature token with vigilance" both parse or both fail, as a
/// whole. A token that arrives with a third of its line read is a permanent the player sees on the
/// battlefield and the engine does not know what it is.
/// </para>
/// </remarks>
public static partial class TokenDefinitionReader
{
    // "token named Sword with ..." / "token named Cadet onto the battlefield": the printed name override.
    [System.Text.RegularExpressions.GeneratedRegex(@"\A\s*named (?<name>.+?)(?=\s+(?:with|onto|that's|that is)\b|\s*$)", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex NamedToken();

    // "token named Everywhere that is every basic land type" (Overlord of the Hauntwoods): the type
    // clause is the whole type line, not a keyword suffix.
    [System.Text.RegularExpressions.GeneratedRegex(@"\Athat(?:'s| is) every basic land type\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex EveryBasicLandType();

    // "... and equip {2}" at the end of the suffix: an Equipment token's equip cost (Blacksmith's Talent).
    [System.Text.RegularExpressions.GeneratedRegex(@"\s+and equip (?<cost>(?:\{[0-9WUBRG]+\})+)\s*\.?\z", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex EquipSuffix();

    /// <summary>The type words a printed type line may use, in the order they are printed.</summary>
    private static readonly string[] KnownTypes =
    {
        "Creature", "Artifact", "Enchantment", "Land", "Aura", "Planeswalker", "Battle",
    };

    /// <summary>
    /// The colours, in the spelling the definition id uses.
    /// </summary>
    /// <remarks>
    /// "colorless" and not "colourless", because the catalogue prints both and the id has to be the
    /// same for both. "create two 1/1 colorless Servo artifact creature tokens" and "create a 1/1
    /// Servo artifact creature token" are the same token, and a definition id that differed by the
    /// spelling of a colour would make them two permanents - and a replay that re-read the same line
    /// would create a token the original game never had.
    /// </remarks>
    private static readonly string[] KnownColours =
    {
        "white", "blue", "black", "red", "green", "gold", "colorless",
    };

    /// <summary>The spellings a printed line may use, and the canonical one each maps to.</summary>
    private static readonly Dictionary<string, string> ColourSpellings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = "white", ["blue"] = "blue", ["black"] = "black",
        ["red"] = "red", ["green"] = "green", ["gold"] = "gold",
        ["colorless"] = "colorless", ["colourless"] = "colorless",
    };

    /// <summary>
    /// Reads the token a "create a ... token" sentence describes, or null when it cannot.
    /// </summary>
    /// <param name="sentence">The whole instruction, starting at "create".</param>
    /// <summary>
    /// Every token definition this reader has produced, by id: a program that creates a token names only its id, and the
    /// registry completes its dependencies from here (TokenRegistry.RegisterAll). The reading is a pure function of the text, so
    /// one id always stands for one definition.
    /// </summary>
    /// <remarks>
    /// One id can still be printed in two wordings ("white and black", "black and white"). Which one is kept here is decided
    /// by the wording and not by who read first, because the catalogue is read on several threads.
    /// </remarks>
    internal static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TokenDefinitionSpec> Seen = new(StringComparer.Ordinal);

    public static TokenDefinitionSpec? Read(string sentence)
    {
        if (ReadUncached(sentence) is not { } spec) return null;
        var kept = Seen.GetOrAdd(spec.DefinitionId, spec);
        if (ReferenceEquals(kept, spec)) return spec;
        var order = string.CompareOrdinal(WordingOf(spec), WordingOf(kept));
        if (order == 0) return kept;
        if (order < 0) Seen.AddOrUpdate(spec.DefinitionId, spec, (_, other) => string.CompareOrdinal(WordingOf(spec), WordingOf(other)) < 0 ? spec : other);
        return spec;
    }

    /// <summary>What the id leaves out: the printed order of colours and keywords, and the spelling of the names.</summary>
    private static string WordingOf(TokenDefinitionSpec spec) => string.Join('\u0001', string.Join(' ', spec.Colours), string.Join(' ', spec.Types),
        spec.PrintedName, string.Join(' ', spec.Keywords), spec.QuotedText, spec.EquipCost, spec.UseDefaultCreatureName);

    private static TokenDefinitionSpec? ReadUncached(string sentence)
    {
        // "... token onto the battlefield. It has \"...\"": the older wording of the token's quoted abilities.
        sentence = WithQuotedAbilities(sentence);
        var rest = SentenceBody(sentence);

        if (rest is null)
            return null;

        // "tapped" ist eine Eigenschaft der Ankunft (CR 111.5) und gehoert nicht in die Typzeile.
        // Als Teil des Namens gelesen wird aus "create a tapped 2/2 black Zombie creature token"
        // ein Zombie namens "tapped" - ein Token-Typ, den keine Regel ueber Typen finden kann.
        rest = string.Join(" ",
            rest.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.TrimEnd(',').Equals("tapped", StringComparison.OrdinalIgnoreCase)));
        // Alles zwischen "token" und dem Satzende ist Zusatz: "with flying", "that gains haste",
        // "onto the battlefield".
        //
        // "onto the battlefield" ist dabei besonders wichtig: "put a 2/2 white Cat creature token
        // onto the battlefield for each Equipment attached to Kemba" steht so im Katalog, und ohne
        // diesen Zusatz waere der Rest "onto the battlefield for each Equipment attached to Kemba"
        // - eine Zone als Teil des Namens und eine Menge, die nicht gelesen wird.
        var tokenEnde = rest.IndexOf("token", StringComparison.OrdinalIgnoreCase) + 5;
        var nach = rest[tokenEnde..].Trim().TrimEnd('.').Trim();
        // Quoted abilities ("with \"This creature can't block.\"", "with flying and \"{R}: ...\"") are the token's rules text:
        // taken out of the suffix here and kept only when every one of them reads completely.
        var quotes = QuotedAbility().Matches(nach).Select(match => match.Groups["text"].Value.Trim()).ToArray();
        if (quotes.Length > 0)
        {
            nach = QuotedAbility().Replace(nach, string.Empty).Trim();
            if (nach == "with") nach = string.Empty;
        }

        // A second sentence behind the token ("onto the battlefield. It has flying") is not part of it; read whole or not at all.
        if (nach.Contains(". ", StringComparison.Ordinal))
            return null;

        // "named Sword" overrides the token's name and a trailing "and equip {2}" is an Equipment
        // token's equip cost: both are carried on the spec, neither is part of the type line.
        string? named = null;
        string? equipCost = null;
        if (EquipSuffix().Match(nach) is { Success: true } equipMatch)
        {
            equipCost = equipMatch.Groups["cost"].Value;
            nach = nach[..equipMatch.Index].Trim();
        }
        if (NamedToken().Match(nach) is { Success: true } namedMatch)
        {
            named = namedMatch.Groups["name"].Value.Trim();
            nach = (nach[..namedMatch.Index] + nach[(namedMatch.Index + namedMatch.Length)..]).Trim();
            nach = System.Text.RegularExpressions.Regex.Replace(nach, @"\s+", " ");
            if (nach == "with") nach = string.Empty;
        }

        // "tokens" ist die Mehrzahl: das "s" danach ist kein Wort.
        if (nach.Length > 0 && nach[0] is 's' or 'S' && (nach.Length == 1 || !char.IsLetter(nach[1])))
            nach = nach[1..].Trim();

        // "create a tapped colorless land token named Everywhere that is every basic land type"
        // (Overlord of the Hauntwoods): the printed name is Everywhere and the type line is the five
        // basic land types, which also supplies each intrinsic mana ability (CR 305.6). The generic
        // reader below would take "Everywhere" plus the clause for a name and refuse the sentence.
        if (named is not null && EveryBasicLandType().IsMatch(nach))
        {
            var landBody = rest[..rest.IndexOf("token", StringComparison.OrdinalIgnoreCase)].Trim();
            if (string.Equals(landBody, "colorless land", StringComparison.OrdinalIgnoreCase)
                || string.Equals(landBody, "land", StringComparison.OrdinalIgnoreCase))
                return new TokenDefinitionSpec(null, null, ["colorless"],
                    [MagicCardTypes.Land, MagicBasicLands.Plains, MagicBasicLands.Island, MagicBasicLands.Swamp,
                        MagicBasicLands.Mountain, MagicBasicLands.Forest], named);
        }

        var keywordSuffix = nach;

        // Alles, was vor "for each" steht, gehoert zum Ziel und nicht zum Token.
        var forEach = nach.IndexOf("for each", StringComparison.OrdinalIgnoreCase);

        if (forEach >= 0)
        {
            if (!ZielIstZulaessig(nach[..forEach].Trim()))
                return null;

            // Keywords describing the counted permanents are not properties of this token.
            keywordSuffix = nach[..forEach].Trim();
            nach = nach[forEach..].Trim();
        }
        else if (nach.Length > 0 && !ZielIstZulaessig(nach) && !ZusatzIstZulaessig(nach))
        {
            // "onto the battlefield" und "with flying" sind zwei verschiedene Zusatzformen, und
            // "onto the battlefield with flying" kommt in beiden vor - es ist die haeufigste
            // Tokenzeile im Katalog. Vorher stand hier nur die "with "-Form, wodurch jedes
            // "put a 1/1 ... token onto the battlefield" abgelehnt wurde: 1329 Saetze, die eine
            // Aura erzeugen sollen und keine erzeugen.
            return null;
        }

        var body = rest[..rest.IndexOf("token", StringComparison.OrdinalIgnoreCase)].Trim();

        var spec = FromBody(body);
        if (spec is null) return null;
        var toxicMatch = System.Text.RegularExpressions.Regex.Match(keywordSuffix,
            @"\btoxic\s+(?<n>[1-9])\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        spec = spec with
        {
            Keywords = KeywordsFromSuffix(keywordSuffix),
            Toxic = toxicMatch.Success && int.TryParse(toxicMatch.Groups["n"].Value,
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var toxic) ? toxic : null,
        };
        if (named is not null) spec = spec with { PrintedName = named, UseDefaultCreatureName = false };
        if (equipCost is not null) spec = spec with { EquipCost = equipCost };
        if (quotes.Length == 0) return spec;
        if (spec.IsPredefinedClue || spec.IsPredefinedTreasure || spec.IsPredefinedFood || spec.IsPredefinedBlood
            || spec.IsPredefinedLander || spec.IsPredefinedMap) return null;
        // Older printings lower-case the instruction after the cost ("Sacrifice this creature: add {C}.").
        quotes = quotes.Select(quote => System.Text.RegularExpressions.Regex.Replace(quote, @": ([a-z])", match => ": " + char.ToUpperInvariant(match.Groups[1].Value[0]))).ToArray();
        spec = spec with { QuotedText = string.Join("$", quotes) };
        return QuotedTextReads(spec) ? spec : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?:,? and|\bwith)\s+""(?<text>[^""]+)""", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex QuotedAbility();

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<tok>\btokens?(?: named [A-Z][^.""]*?)?)(?<dest> onto the battlefield)?\. (?:It has|They have|It gains) (?<kw>[a-z ,]+? and )?""(?<q>[^""]+?)\.?""\.?", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ItHas();

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<tok>\btokens?) onto the battlefield (?<with>with [^""]*?)""", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex DestinationFirst();

    /// <summary>
    /// The older wordings "put a ... token onto the battlefield. It has [flying and] \"...\"" and "... token onto the battlefield
    /// with \"...\"" as the current "token with [flying and] \"...\"" form.
    /// </summary>
    public static string WithQuotedAbilities(string text)
    {
        if (!text.Contains('"')) return text;
        text = ItHas().Replace(text, match => $"{match.Groups["tok"].Value} with {match.Groups["kw"].Value}\"{match.Groups["q"].Value}.\"{match.Groups["dest"].Value}.");
        return DestinationFirst().Replace(text, match => $"{match.Groups["tok"].Value} {match.Groups["with"].Value}\"");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, OracleInterpreter.Result?> QuotedReads = new(StringComparer.Ordinal);

    /// <summary>The token's quoted abilities read as the rules text of a card with the token's characteristics, or null.</summary>
    internal static OracleInterpreter.Result? ReadQuoted(TokenDefinitionSpec spec) => spec.QuotedText.Length == 0 ? null
        : QuotedReads.GetOrAdd(spec.DefinitionId, _ =>
        {
            var name = spec.IsCreature && spec.UseDefaultCreatureName ? spec.Name + " Token" : spec.Name;
            var card = new XmageCard
            {
                Name = name, SetName = spec.DefinitionId, Types = spec.Types.ToArray(), OracleText = spec.QuotedText,
                Power = spec.Power?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                Toughness = spec.Toughness?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
            };
            try
            {
                var read = OracleInterpreter.Read(card);
                return read.Unreadable.Count == 0 ? read : null;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                return null;
            }
        });

    private static bool QuotedTextReads(TokenDefinitionSpec spec) => ReadQuoted(spec) is not null || EquipmentReads(spec);

    // An Equipment token's quoted stat line ("Equipped creature gets +1/+1") is not generic card text:
    // it reads through the equipment program once the printed equip cost rides along.
    private static bool EquipmentReads(TokenDefinitionSpec spec)
    {
        if (spec.EquipCost is null) return false;
        var interim = new CardDefinition
        {
            Id = spec.DefinitionId, Name = spec.Name,
            OracleText = spec.QuotedText + (spec.QuotedText.EndsWith('.') ? "" : ".") + "$Equip " + spec.EquipCost,
            Types = spec.Types.ToArray(),
        };
        return EquipmentAttachment.Read(interim) is not null;
    }

    private static IReadOnlyList<string> KeywordsFromSuffix(string suffix)
    {
        var start = suffix.IndexOf("with ", StringComparison.OrdinalIgnoreCase);
        if (start < 0) return Array.Empty<string>();
        var text = suffix[(start + "with ".Length)..];
        foreach (var tail in new[] { " onto the battlefield", " for each" })
        {
            var end = text.IndexOf(tail, StringComparison.OrdinalIgnoreCase);
            if (end >= 0) text = text[..end];
        }
        // The whole suffix has already passed the existing keyword/destination validation.
        return text.Split(new[] { " and ", ", " }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => OracleInterpreter.ReadKeywords.KeywordFor(part.Trim()))
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Whether the trailing "with ..." or "that ..." is something this engine honours.
    /// </summary>
    /// <remarks>
    /// A keyword is fine - the token's keywords go on the definition and the rules already read
    /// them. Anything else ("that's a copy of", "that gains control") is a different effect wearing
    /// the same words, and reading the token while dropping the clause is a token that is not the
    /// one the card says.
    /// </remarks>
    /// <summary>
    /// Whether what stands between "token" and "for each" is a printed destination.
    /// </summary>
    /// <remarks>
    /// "onto the battlefield" is the only one in the catalogue, and it is not decoration: a token
    /// that goes somewhere else is a token in the wrong zone, and the zone is a rule (CR 111.5),
    /// not a wording.
    /// </remarks>
    private static bool ZielIstZulaessig(string ziel)
    {
        if (ziel.Length == 0)
            return true;

        // Der Zusatz besteht aus ZWEI Teilen, die in BEIDEN Reihenfolgen gedruckt werden:
        //
        //   "with banding onto the battlefield"    - Eigenschaft zuerst
        //   "onto the battlefield with flying"    - Zone zuerst
        //
        // Und die Zone kann einen Besitz haben: "onto the battlefield under an opponent's control".
        // Deshalb wird in Stuecken gelesen - jedes Stueck muss zulaessig sein, und die Reihenfolge
        // ist egal, weil jedes Stueck fuer sich geprueft wird.
        var rest = ziel.Trim();
        var zoneGesehen = false;

        while (rest.Length > 0)
        {
            if (rest.StartsWith("onto the battlefield", StringComparison.OrdinalIgnoreCase))
            {
                rest = rest["onto the battlefield".Length..].TrimStart();

                if (rest.StartsWith("tapped", StringComparison.OrdinalIgnoreCase))
                    rest = rest["tapped".Length..].TrimStart();

                zoneGesehen = true;
                continue;
            }

            if (rest.StartsWith("under ", StringComparison.OrdinalIgnoreCase))
            {
                // Ein Besitz ist eine Zone-Aussage, kein Zusatz. Ein Token, das ohne Besitz erzeugt
                // wird, geht auf das Battlefield des ERZEUGERS - das ist CR 111.5 und der
                // Unterschied zwischen "Cumulative upkeep", das dem Gegner hilft, und demselben
                // Satz, der ihm schadet.
                //
                // Bis zum naechsten Komma oder Satzende, weil nach dem Besitz noch ein eigener
                // Satz folgen kann: "... under an opponent's control. Sacrifice it."
                //
                // Suche ab Position 1, nicht ab 0: an Position 0 steht hier das "u" von "under",
                // und ein Komma oder Punkt kann dort nicht stehen - aber der Index liefert bei
                // "nicht gefunden" -1, und -1 als Schnittstelle waere "rest[..-1]" und damit der
                // ganze String. Die Schleife schrumpft dann nie und endet nie.
                var satz = rest.IndexOfAny(new[] { ',', '.', ';' }, 1);

                rest = satz < 0 ? string.Empty : rest[..satz].Trim();
                continue;
            }

            if (ZusatzIstZulaessig(rest))
                return true;

            // Ein Punkt beendet den Satz, und danach beginnt in diesem Katalog oft der NAECHSTE
            // Satz im selben Feld. Der Punkt ist Satzzeichen, kein Zusatz.
            if (rest[0] == '.')
                return true;

            return false;
        }

        return zoneGesehen || rest.Length == 0;
    }

    private static bool ZusatzIstZulaessig(string zusatz)
    {
        // Leer ist erlaubt: "onto the battlefield" steht ohne Zusatz am Satzende, und das ist die
        // haeufigste Tokenzeile im Katalog. Leer als verboten zu lesen wuerde jede davon ablehnen.
        if (zusatz.Length == 0)
            return true;

        if (!zusatz.StartsWith("with ", StringComparison.OrdinalIgnoreCase))
            return false;

        var rest = zusatz["with ".Length..].Trim().TrimEnd('.').Trim();

        if (rest.Length == 0)
            return false;

        // "with flying onto the battlefield" ist eine Form, keine zwei. Schlussworte werden
        // abgeschnitten und einzeln geprueft, weil jedes ein Keyword sein MUSS - "flying" ja,
        // "onto the battlefield" nein, und die ganze Zeile deshalb verweigert.
        foreach (var abschneiden in new[] { " onto the battlefield", " onto the battlefield tapped" })
        {
            if (rest.EndsWith(abschneiden, StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[..^abschneiden.Length].Trim();
                break;
            }
        }

        foreach (var teil in rest.Split(new[] { " and ", ", " }, StringSplitOptions.RemoveEmptyEntries))
        {
            // Jeder Teil kann ein Keyword ODER eine Ergaenzung sein ("first strike", "deathtouch
            // until end of turn") - und die zweite Form ist eine eigene Regel, die hier nicht
            // existiert. Deshalb wird verweigert, und nicht geraten.
            if (OracleInterpreter.ReadKeywords.KeywordFor(teil.Trim()) is null
                && !System.Text.RegularExpressions.Regex.IsMatch(teil.Trim(), @"\Atoxic\s+[1-9]\z",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
                return false;
        }

        return true;
    }

    /// <summary>Reads the description between "a" and "token", without the leading article.</summary>
    private static TokenDefinitionSpec? FromBody(string body)
    {
        // Die Menge und der Artikel gehoeren nicht in die Definition. "Create two 1/1 colorless
        // Servo artifact creature tokens" beschreibt einen Servo - die "two" sagt, wie viele, und
        // sie waere sonst Teil des Namens und hiesse "two Servo".
        body = Trim(body, NumberWords.Keys.Cast<string>()
            .Concat(new[] { "a", "an", "the", "X" })
            .ToArray());

        // CR111.10f: the predefined Clue has a type, subtype and ability, not guessed name metadata.
        if (string.Equals(body, "Clue", StringComparison.OrdinalIgnoreCase))
            return new TokenDefinitionSpec(null, null, ["colorless"], [MagicCardTypes.Artifact, "Clue"], "Clue")
                { IsPredefinedClue = true };

        // CR111.10a supplies the artifact subtype and mana ability for the predefined token.
        if (string.Equals(body, "Treasure", StringComparison.OrdinalIgnoreCase))
            return new TokenDefinitionSpec(null, null, ["colorless"], [MagicCardTypes.Artifact, "Treasure"], "Treasure")
                { IsPredefinedTreasure = true };

        if (string.Equals(body, "Lander", StringComparison.OrdinalIgnoreCase))
            return new TokenDefinitionSpec(null, null, ["colorless"], [MagicCardTypes.Artifact, "Lander"], "Lander")
                { IsPredefinedLander = true };
        if (string.Equals(body, "Food", StringComparison.OrdinalIgnoreCase))
            return FoodTokenRecipe.Token;
        // CR 111.10g: the predefined Blood token.
        if (string.Equals(body, "Blood", StringComparison.OrdinalIgnoreCase))
            return new TokenDefinitionSpec(null, null, ["colorless"], [MagicCardTypes.Artifact, "Blood"], "Blood") { IsPredefinedBlood = true };

        int? power = null;
        int? tough = null;
        var rest = body;

        // P/T zuerst, weil es vorn steht und alles danach verschiebt.
        var slash = rest.IndexOf('/');

        if (slash > 0)
        {
            var left = rest[..slash].Trim();
            var right = rest[(slash + 1)..].TrimEnd();

            // Nur Ziffern sind P/T. "1/1/1" ist kein Koerper und wird nicht geraten.
            var space = right.IndexOf(' ');
            var rightZahl = space > 0 ? right[..space] : right;

            if (!int.TryParse(left, out var p) || !int.TryParse(rightZahl, out var t))
                return null;

            power = p;
            tough = t;
            rest = (space > 0 ? right[space..] : string.Empty).TrimStart();
        }

        var farben = new List<string>();
        var typen = new List<string>();
        var woerter = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var i = 0;

        // Der Name des Tokens: alles, was kein Typ ist. Wird weiter unten gefuellt, sobald die
        // Farben abgehakt sind, weil "white" eine Farbe und kein Teil des Namens ist.
        var nameRest = string.Empty;

        // Die Farben, ueberall in der Zeile und nicht nur am Anfang. "1/1 white and black Inkling
        // creature" druckt zwei Farben mit einem "and" dazwischen - ein Leser, der bei der ersten
        // nicht-Farbe aufhoert, sieht eine weisse Inkling-Karte aus einem zweifarbigen Token.
        //
        // "and" wird dabei uebersprungen statt beendet: es trennt Farben, es beendet die Liste nicht.
        foreach (var wort in woerter)
        {
            var w = wort.TrimEnd(',').ToLowerInvariant();

            if (w is "and" or "or")
                continue;

            // "colourless" wird zu "colorless" - die Schreibweise gehoert nicht zur Karte.
            if (ColourSpellings.TryGetValue(w, out var kanonisch) && !farben.Contains(kanonisch))
                farben.Add(kanonisch);
        }

        i = woerter.Length;

        // Die Typzeile ist die Liste der bekannten Typen, in der Reihenfolge, in der sie gedruckt
        // sind - und der Name ist der Rest, wo auch immer er steht.
        //
        // "2/2 green Wolf creature" druckt den Typen ZULETZT, "1/1 colorless Thopter artifact
        // creature" druckt den Namen ZUERST. Ein Leser, der am ersten Wort aufhoert, nimmt den
        // Namen fuer den Typen; einer, der am ersten Typ aufhoert, verliert den zweiten. Die Regel
        // ist deshalb: jedes Wort der Zeile wird geprueft, und was uebrig bleibt, ist der Name.
        foreach (var wort in woerter)
        {
            var w = wort.TrimEnd(',').TrimEnd('.');
            var bekannt = KnownTypes.FirstOrDefault(t => string.Equals(t, w, StringComparison.OrdinalIgnoreCase));

            if (bekannt is not null && !typen.Contains(bekannt))
                typen.Add(bekannt);
        }

        // Der Name ist alles, was KEIN Typ ist - nicht "der Rest ab einer Position", denn die
        // Position haengt davon ab, wo im Satz der erste Typ stand.
        nameRest = string.Join(
            " ",
            woerter.Where(w =>
            {
                var rein = w.TrimEnd(',').TrimEnd('.');

                // "and" und "or" trennen Farben, sie gehoeren zu keinem Teil des Tokens.
                // ColourSpellings, nicht KnownColours: "colourless" steht nicht in der Liste der
                // kanonischen Farben, ist aber eine gedruckte und wuerde sonst Teil des Namens.
                return !KnownTypes.Any(t => string.Equals(t, rein, StringComparison.OrdinalIgnoreCase))
                    && !ColourSpellings.ContainsKey(rein)
                    && rein is not ("and" or "or");
            })).Trim();


        // Der Name gehoert NICHT in die Typenliste. "Treasure" ist der Name eines Artefakt-Tokens
        // und nicht dessen Typ - mit dem Namen in der Typenliste wurde aus "create a Treasure token"
        // ein Token vom Typ "Treasure", und der Spieler sieht auf dem Feld etwas, das keine Karte
        // ist. Der Typ wird geraten, der Name gedruckt.
        if (typen.Count == 0)
        {
            if (nameRest.Length == 0)
                return null;

            return new TokenDefinitionSpec(
                null,
                null,
                farben,
                new[] { GuessArtifactOrLand(nameRest) },
                nameRest);
        }

        if (nameRest.Length == 0)
            return null;

        typen.Add(nameRest);

        return new TokenDefinitionSpec(power, tough, farben, typen, nameRest)
        {
            UseDefaultCreatureName = typen.Contains(MagicCardTypes.Creature, StringComparer.Ordinal),
        };
    }

    /// <summary>
    /// A non-creature token's type, from its name.
    /// </summary>
    /// <remarks>
    /// Only two of the printed non-creature tokens are Artifact in the rules and one is an Enchantment
    /// - and the name is what distinguishes them, because the line says "create a Treasure token" with
    /// no type word at all. Defaulting to Artifact is the rules' own default (CR 111.2) and is right
    /// for Treasure, Food and Clue; a name this parser does not know stays Artifact rather than being
    /// refused, because a token that exists is better than a token that silently does not.
    /// </remarks>
    private static string GuessArtifactOrLand(string name) =>
        string.Equals(name, "Clue", StringComparison.OrdinalIgnoreCase) ? "Enchantment" : "Artifact";

    /// <summary>The printed number words. Read because "create two Servos" is a real sentence.</summary>
    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18,
        ["nineteen"] = 19, ["twenty"] = 20,
    };

    /// <summary>
    /// How many tokens a "create ..." sentence makes, and whether they arrive tapped.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read before the definition, because it changes what the definition means: "create two 1/1
    /// Servo artifact creature tokens" and "create a 1/1 Servo token" describe the same token and
    /// make a different number of them.
    /// </para>
    /// <para>
    /// <b>"a" is one.</b> It is the most common word in the whole construction, and a reader that
    /// skips it and then finds no number has to guess - and the guess is either one token or a
    /// refusal, for the sentence that appears most often in the catalogue.
    /// </para>
    /// <para>
    /// <b>"{X}" is not a number.</b> It depends on the board when the effect resolves. Reported
    /// separately so the caller can make it a dynamic value, and refused by anything that cannot.
    /// Guessing would create a number of tokens nobody printed.
    /// </para>
    /// </remarks>
    public sealed record TokenAmount(int? HowMany, bool Tapped, bool IsX, bool Attacking = false);

    /// <summary>The number and arrival state a "create ..." sentence prints, or null for none.</summary>
    public static TokenAmount? ReadAmount(string sentence)
    {
        // Hier wird der Artikel bewusst NICHT entfernt. "create a 1/1 Servo token" traegt seine
        // Einzahl im Artikel, und SentenceBody streicht ihn - mit ihm waere kein "a" mehr da, an dem
        // man die Menge ablesen koennte, und int.TryParse("1/1") scheitert.
        var rest = sentence.Trim();

        var verbLength = rest.StartsWith("create ", StringComparison.OrdinalIgnoreCase) ? "create ".Length
            : rest.StartsWith("put ", StringComparison.OrdinalIgnoreCase) ? "put ".Length : 0;
        if (verbLength == 0)
            return null;

        rest = rest[verbLength..].TrimStart();

        if (!rest.Contains("token", StringComparison.OrdinalIgnoreCase))
            return null;

        var woerter = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Preserve the supported destination suffix as well as a leading tapped adjective.
        var tapped = rest.Contains(" onto the battlefield tapped", StringComparison.OrdinalIgnoreCase);
        var i = 0;

        // Die Schleife laeuft weiter, bis sie ZAHL und Zustand weiss. "create a tapped 2/2 Zombie
        // token" hat das "tapped" VOR der Zahl, "create thirteen tapped 2/2 Zombie tokens" hat es
        // danach - bei der Zahl zurueckzukehren haette die zweite Form als "nicht angeklopft"
        // gelesen, und das Token waere sofort wieder benutzbar.
        int? anzahl = null;
        var istX = false;

        for (; i < woerter.Length; i++)
        {
            var w = woerter[i].TrimEnd(',').TrimEnd('.').ToLowerInvariant();

            if (w is "tapped" or "untapped")
            {
                tapped = w == "tapped";
                continue;
            }

            if (anzahl is not null)
                break;

            if (w is "a" or "an" or "the")
            {
                anzahl = 1;
                continue;
            }

            if (NumberWords.TryGetValue(w, out var n))
            {
                anzahl = n;
                continue;
            }

            if (w == "x")
            {
                istX = true;
                continue;
            }

            if (int.TryParse(w, out var z))
            {
                anzahl = z;
                continue;
            }

            break;
        }

        // "that's tapped and attacking" (Den of the Bugbear): the tokens enter tapped and attacking.
        var attacking = rest.Contains("tapped and attacking", StringComparison.OrdinalIgnoreCase);
        if (anzahl is not null || istX || tapped || attacking)
            return new TokenAmount(anzahl, tapped || attacking, istX, attacking);

        // "create a tapped ... token" ohne Zahl: ein Token, angeklopft.
        return tapped ? new TokenAmount(1, true, false) : null;
    }

    /// <summary>
    /// Removes leading filler words: the article, and any number word the sentence printed.
    /// </summary>
    /// <remarks>
    /// Leading only. "two 1/1 colorless Servo" loses the "two" and keeps the rest, because a number
    /// in the middle of a type line is not a number - it is part of a name, and a name is printed.
    /// </remarks>
    private static string Trim(string body, IEnumerable<string> filler)
    {
        var woerter = body.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var i = 0;

        while (i < woerter.Length)
        {
            var w = woerter[i].TrimEnd(',');
            var istFuell = filler.Contains(w, StringComparer.OrdinalIgnoreCase)
                || int.TryParse(w, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);

            // "X" ist Fuell, wenn danach ein Koerper folgt - "X 1/1 green Saproling creature" ist
            // ein Saproling und kein X. Ein Name, der mit X beginnt, waere ein Name; im Katalog gibt
            // es keinen, und ohne diese Pruefung wird aus "X 1/1" ein Koerper namens "X 1/1".
            if (istFuell && w.Equals("X", StringComparison.OrdinalIgnoreCase))
                istFuell = i + 1 < woerter.Length
                    && (int.TryParse(woerter[i + 1].TrimEnd(','), out _)
                        || NumberWords.ContainsKey(woerter[i + 1].TrimEnd(','))
                        || woerter[i + 1].TrimEnd(',').Contains('/'));

            if (!istFuell)
                break;

            i++;
        }

        return string.Join(" ", woerter.Skip(i));
    }

    /// <summary>Strips the leading "create a" / "create an" from a sentence.</summary>
    /// <summary>
    /// Strips the leading verb and article off a token sentence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both verbs, because the catalogue prints both: "create a 2/2 green Wolf creature token" and
    /// "put a 2/2 white Cat creature token onto the battlefield". Kemba, Kha Regent - a card in most
    /// of the 82 decks - prints the second, and a reader that only knew the first left it unread.
    /// </para>
    /// <para>
    /// The article is stripped here and read again by <see cref="ReadAmount"/>, which sees the whole
    /// sentence. Stripping it twice would lose the "one" that "a" carries - and "create a 1/1
    /// Soldier token" is the commonest sentence in the catalogue.
    /// </para>
    /// </remarks>
    private static string? SentenceBody(string sentence)
    {
        var ganz = sentence.Trim();

        // Das Verb steht NICHT immer am Satzanfang. Der Katalog hat beide Formen:
        //
        //   "Create a 1/1 red Goblin creature token."                      - Zauber, am Anfang
        //   "When Kathari Bomber deals combat damage to a player, put two   - Ausloeser, mitten
        //    1/1 red Goblin creature tokens onto the battlefield."            im Satz
        //
        // Nur am Anfang zu suchen las den zweiten Satz nie. Das sind 1329 Saetze im Katalog, und
        // ein Ausloeser, der ein Token erzeugen soll, erzeugt keines: die Karte sieht vollstaendig
        // aus und tut nichts, wenn sie ausloest.
        //
        // Gesucht wird ab dem Verb: alles davor ist der Ausloeser, alles bis "token" die Definition.
        string? rest = null;

        foreach (var verb in new[] { "create ", "put ", "make " })
        {
            var at = ganz.IndexOf(verb, StringComparison.OrdinalIgnoreCase);

            if (at < 0)
                continue;

            // "make" ist zweideutig - "Scarmaker" ist ein Kartenname. Grossbuchstaben sind der
            // Hinweis, und deshalb wird es nur klein und nicht am Satzanfang gesucht.
            if (verb == "make " && (at == 0 || char.IsUpper(ganz[at])))
                continue;

            rest = ganz[(at + verb.Length)..];
            break;
        }

        if (rest is null)
            return null;

        rest = rest.TrimStart();

        // Zwischen dem Verb und dem Artikel steht bei einem Ausloeser haeufig noch eine
        // Wahlmarke: "you may put a 1/1 ... token". Ohne sie wird der Artikel nie gefunden und
        // die Definition beginnt mit "may" - ein Token-Typ, den keine Regel ueber Typen findet.
        //
        // In einer Schleife, weil die Marke mehrfach vorkommen kann ("you may also put ...",
        // "you may instead put ...") und jede davon dieselbe Form hat.
        bool fortschritt;

        do
        {
            fortschritt = false;

            foreach (var marke in new[] { "you may ", "you may also ", "you may instead ", "also ", "instead " })
            {
                if (rest.StartsWith(marke, StringComparison.OrdinalIgnoreCase))
                {
                    rest = rest[marke.Length..].TrimStart();
                    fortschritt = true;
                    break;
                }
            }
        }
        while (fortschritt);

        foreach (var artikel in new[] { "a ", "an ", "the " })
        {
            if (rest.StartsWith(artikel, StringComparison.OrdinalIgnoreCase))
            {
                rest = rest[artikel.Length..].TrimStart();
                break;
            }
        }

        return rest.Contains("token", StringComparison.OrdinalIgnoreCase) ? rest : null;
    }
}
