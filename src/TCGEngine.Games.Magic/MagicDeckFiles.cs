// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Magic's deck files for the shared deck editor: the format is read from the file.</summary>
public static class MagicDeckFiles
{
    /// <summary>The deck's format, when it was built from Magic's pool.</summary>
    public static MagicFormat? FormatOf(this DeckBuilder builder) => (builder.Source as MagicDeckSource)?.Format;

    /// <summary>
    /// Reads a deck file into a builder, so a deck written by <see cref="DeckBuilder.ToDeckFile"/> comes back
    /// as the same deck.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>This is the other half of the feature.</b> A deck creator that can write a file and not
    /// read one is a text editor with extra steps, and the request behind this was "saving and
    /// loading decks external as textfile" — both, in that order, because a file that only goes out
    /// cannot be version-controlled, diffed, or handed to somebody else.
    /// </para>
    /// <para>
    /// <b>Unresolved cards are reported, not skipped.</b> A name that is not in the pool is a
    /// problem the person building the deck needs to see, because the alternative — a deck that
    /// silently loses cards — is a deck that plays differently from the file it came from. They end
    /// up in <see cref="Unresolved"/> and the builder carries on with the rest, so one typo does not
    /// cost a whole import.
    /// </para>
    /// </remarks>
    /// <param name="text">The file's contents.</param>
    /// <param name="pool">
    /// The cards to resolve names against. A parameter rather than something the format carries,
    /// because the pool is what the running server loaded and a deck file should be checked against
    /// the same cards the game will actually deal.
    /// </param>
    /// <param name="format">
    /// The format to build in, or null to take it from the file's own header. A file naming a format
    /// this build does not have falls back to Constructed rather than failing, because the cards are
    /// still the cards.
    /// </param>
    public static DeckBuilder FromDeckFile(
        string text,
        MagicCardPool pool,
        MagicFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pool);

        var parsed = DeckList.ParseText(text);

        // Das Format aus der Datei, sonst das uebergebene, sonst Constructed. Die Reihenfolge ist
        // wichtig: eine Datei, die "Commander" ueber sich selbst sagt, weiss es besser als ein
        // Aufrufer, der sie gerade oeffnet - und Constructed ist der letzte Ausweg, nicht der erste.
        var gewaehlt = format
            ?? Games.Magic.MagicFormat.ByName(parsed.Format)
            ?? Games.Magic.MagicFormat.Constructed;

        var builder = new DeckBuilder(new MagicDeckSource(pool, gewaehlt))
        {
            Name = parsed.Name,
        };

        DeckBuilder.LoadInto(builder, parsed);

        return builder;
    }
}
