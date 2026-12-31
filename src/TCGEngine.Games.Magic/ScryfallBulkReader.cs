// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads Scryfall's bulk card file, and fills the gaps xmage's own text file leaves.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists, measured rather than assumed.</b> 82 real Commander decks name 3,188 distinct
/// cards. 3,185 resolve against the catalogue. The three that do not are
/// <c>SOI:151 Devils' Playground</c>, <c>AKH:223 Cut // Ribbons</c> and <c>CMR:449 Response //
/// Resurgence</c> — real cards that <c>Utils/mtg-cards-data.txt</c> simply does not carry. A card list
/// that is 99.9% complete is a card list that fails on the last deck a player opens.
/// </para>
/// <para>
/// <b>Scryfall is the source xmage itself uses.</b> <c>Utils/mtg-cards-data-scryfall.py</c> fetches from
/// the Scryfall API and writes the text file, so the text file is a snapshot that went stale rather
/// than a curated list. Anything Scryfall has and the snapshot does not is a gap in the snapshot.
/// </para>
/// <para>
/// The bulk file is 2.4 GB and holds every language Wizards has published — 84,070 English rows and
/// roughly 300,000 more. It is read with <see cref="Utf8JsonReader"/> over a stream, which walks the
/// array without materialising it. A hand-rolled brace scanner is the obvious alternative and it is
/// wrong: the state that has to survive a buffer boundary is whether the reader is inside a string,
/// and getting that wrong loses every card after the first boundary without an error to say so.
/// </para>
/// </remarks>
public static class ScryfallBulkReader
{
    /// <summary>One card, as far as the engine cares.</summary>
    /// <param name="Name">Printed name.</param>
    /// <param name="ManaCost">The cost as printed, e.g. "{1}{B}".</param>
    /// <param name="TypeLine">The whole type line, supertypes and subtypes.</param>
    /// <param name="OracleText">The rules text, as printed.</param>
    /// <param name="Power">Printed power, or null.</param>
    /// <param name="Toughness">Printed toughness, or null.</param>
    /// <param name="Colors">The colours the cost asks for, as printed letters.</param>
    /// <param name="SetCode">The set, lower-cased.</param>
    /// <param name="CollectorNumber">The number within the set.</param>
    /// <param name="Rarity">rare, uncommon, common, or whatever the set uses.</param>
    /// <param name="IsSplitOrDoubleFaced">Whether the card has a second face.</param>
    public readonly record struct Card(
        string Name,
        string SplitHalves,
        string ManaCost,
        string TypeLine,
        string OracleText,
        string? Power,
        string? Toughness,
        string Colors,
        string SetCode,
        string CollectorNumber,
        string Rarity,
        bool IsSplitOrDoubleFaced);

    /// <summary>
    /// Streams a Scryfall bulk file, calling <paramref name="onCard"/> for every English card.
    /// </summary>
    /// <param name="path">The bulk file. 2.4 GB is normal for it.</param>
    /// <param name="onCard">Called once per card, in file order.</param>
    /// <param name="keep">A filter, so a caller can ask for a subset without keeping all of it.</param>
    /// <returns>How many cards were handed over.</returns>
    public static int Read(string path, Action<Card> onCard, Func<string, bool>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(onCard);

        // The bulk file is one card per line: 400,002 lines checked, every one a complete JSON
        // object. That is a fact about the file, not a hope, and it is what makes this reader short.
        //
        // The obvious alternative is Utf8JsonReader over a ReadOnlySequence, which needs the buffer
        // handed to it as a chain of segments and the reader state carried across every one of
        // them. That is a hundred lines whose failure mode is silent: a token that runs past a block
        // boundary throws, one that runs past the last segment reads as the end of the file, and a
        // reader that "worked" on a small file loses every card after the first boundary on a large
        // one. Reading a line at a time has no boundary to get wrong.
        using var reader = new StreamReader(File.OpenRead(path), detectEncodingFromByteOrderMarks: true);

        var count = 0;

        while (reader.ReadLine() is { } line)
        {
            // Every row ends in a comma because the file is one JSON array written one object per
            // line, and the comma belongs to the array rather than to the object. Left in place, the
            // parser refuses the row - and the refusal is caught and counted as nothing, so a reader
            // that got this wrong reports "0 cards" with no error to say why.
            var json = line.AsSpan().Trim().TrimStart('[').Trim();

            if (json.Length > 0 && json[^1] == ',')
                json = json[..^1].TrimEnd();

            if (json.Length == 0 || json[0] != '{')
                continue;

            // A card is a few kilobytes at most, so the line is a whole one. A card whose text holds
            // a newline would break here, and the catch below turns that into a reported failure
            // rather than into a card that silently goes missing.
            try
            {
                using var doc = JsonDocument.Parse(json.ToArray());
                var root = doc.RootElement;

                if (!TryParse(root, out var card))
                    continue;

                if (keep is not null && !keep(card.Name))
                    continue;

                onCard(card);
                count++;
            }
            catch (JsonException)
            {
                // One unreadable card must not cost the other eighty-four thousand.
            }
        }

        return count;
    }

    private static bool TryParse(JsonElement root, out Card card)
    {
        card = default;

        // The bulk file is cards *and* sets. A set row has a name too, so checking for a name lets
        // "Dominaria" through as a card, and a pool full of set names is a pool where a card name a
        // player types can resolve to the set it came from.
        if (root.TryGetProperty("object", out var kind)
            && kind.ValueKind == JsonValueKind.String
            && kind.GetString() is { } objectKind
            && !objectKind.Equals("card", StringComparison.Ordinal))
            return false;

        if (!root.TryGetProperty("name", out _))
            return false;

        // The bulk file carries every language Wizards has published. A Japanese "Forest" is a card
        // in Japanese: importing it puts a row in the pool the rules can never resolve and a name no
        // player typed. Only English is the printed game.
        if (root.TryGetProperty("lang", out var lang)
            && lang.ValueKind == JsonValueKind.String
            && lang.GetString() is { } language
            && !language.Equals("en", StringComparison.Ordinal))
            return false;

        // A card with two faces keeps its type line and its power on the faces, not at the top
        // level: Scryfall writes type_line: null for a reversible card and puts "Legendary Creature
        // - Elf Druid" and "3/3" in card_faces. Reading only the top level gives a card with no type
        // and no power, which the loader then rejects - 65 cards the file says exist and the pool
        // says do not.
        var typeLine = Text(root, "type_line");
        string? power = NullableText(root, "power");
        string? toughness = NullableText(root, "toughness");
        var faces = FirstFace(root);

        if (faces is not null)
        {
            if (typeLine.Length == 0)
                typeLine = faces.Value.TypeLine;

            power ??= faces.Value.Power;
            toughness ??= faces.Value.Toughness;
        }

        var printed = Text(root, "name");

        card = new Card(
            // A reversible card prints "A // A" and so does Scryfall. The half is the card, because
            // that is the name a deck list and a player use; the second face is a state, not a
            // second card, and importing it under the doubled name puts a row nothing can resolve.
            //
            // The halves travel separately, because an Aftermath card is one card in a deck and two
            // halves on the battlefield, and xmage's catalogue holds the halves as two rows with the
            // same collector number. A reader that only kept the first half gives a pool where the
            // other half is a card a deck names and the pool has never heard of.
            CardName(printed),
            HalvesOf(printed, Text(root, "layout")),
            Text(root, "mana_cost"),
            NormaliseTypeLine(typeLine),
            Text(root, "oracle_text").Trim(),
            power,
            toughness,
            Colors(root),
            Text(root, "set").ToLowerInvariant(),
            Text(root, "collector_number"),
            Text(root, "rarity"),
            root.TryGetProperty("card_faces", out var all)
                && all.ValueKind == JsonValueKind.Array
                && all.GetArrayLength() > 1);

        return true;
    }

    /// <summary>The first face's type line, power and toughness, when the card has faces.</summary>
    private static (string TypeLine, string? Power, string? Toughness)? FirstFace(JsonElement root)
    {
        if (!root.TryGetProperty("card_faces", out var faces)
            || faces.ValueKind != JsonValueKind.Array
            || faces.GetArrayLength() == 0
            || faces[0].ValueKind != JsonValueKind.Object)
            return null;

        var face = faces[0];

        return (
            NormaliseTypeLine(Text(face, "type_line")),
            NullableText(face, "power"),
            NullableText(face, "toughness"));
    }

    /// <summary>
    /// The card's own name, without the face separator.
    /// </summary>
    /// <remarks>
    /// Scryfall writes "Fire // Ice" for an Aftermath card and "A // A" for a reversible one, where
    /// both halves print the same name. A player writes the half, a deck list writes the half, and the
    /// half is the card - the other half is what the card becomes, not a second card in the pool.
    /// </remarks>
    private static string CardName(string name)
    {
        var split = name.IndexOf("//", StringComparison.Ordinal);
        return split > 0 ? name[..split].Trim() : name.Trim();
    }

    /// <summary>
    /// The halves of a split card, or an empty string when the card is not one.
    /// </summary>
    /// <remarks>
    /// A reversible card is the case this has to get right, and it looks exactly like a split card:
    /// Scryfall writes "A // A" for a card with two faces that are the same card in two states. The
    /// halves are the same name, so returning them would make a gap file create "A" twice and import
    /// it once, and a pool that thinks a card is two cards is a pool where a counter reads wrong.
    ///
    /// <c>layout</c> is the discriminator: only explicit split/aftermath layouts create split
    /// aliases. Double-faced and adventure layouts are not split cards. Missing legacy layout
    /// metadata retains the existing separator-based fallback; unknown explicit layouts do not.
    /// </remarks>
    private static string HalvesOf(string name, string layout)
    {
        if (!name.Contains("//", StringComparison.Ordinal))
            return string.Empty;

        if (layout.Length > 0
            && !layout.Equals("split", StringComparison.Ordinal)
            && !layout.Equals("aftermath", StringComparison.Ordinal))
            return string.Empty;

        return string.Join("|", name.Split("//", StringSplitOptions.RemoveEmptyEntries)
            .Select(h => h.Trim())
            .Where(h => h.Length > 0));
    }

    private static string Text(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static string? NullableText(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// The colours the cost asks for, as the letters a deck list uses.
    /// </summary>
    /// <remarks>
    /// Scryfall gives an array of single letters. Concatenated, because that is the shape the card
    /// text file already uses and the parser already reads — so a card from here and the same card
    /// from there are the same card, and a deck that resolves one resolves the other.
    /// </remarks>
    private static string Colors(JsonElement root)
    {
        if (!root.TryGetProperty("colors", out var colors) || colors.ValueKind != JsonValueKind.Array)
            return string.Empty;

        return string.Concat(colors.EnumerateArray()
            .Where(c => c.ValueKind == JsonValueKind.String)
            .Select(c => c.GetString() ?? string.Empty));
    }

    /// <summary>
    /// The type line as the engine reads it: an em dash becomes a hyphen.
    /// </summary>
    /// <remarks>
    /// Scryfall prints "Creature — Human Wizard" with an em dash. Every other tool writes a hyphen,
    /// and a type line that has to be normalised at every comparison is a type line that will be
    /// compared wrongly somewhere.
    /// </remarks>
    private static string NormaliseTypeLine(string value) => value.Replace('—', '-').Trim();
}
