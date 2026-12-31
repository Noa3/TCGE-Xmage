// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads a printed "create"/"put a ... token" instruction into a <see cref="CreateTokenEffect"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>One reading, two doors.</b> A token sentence reaches the engine either as a spell - a saga
/// chapter is its own instruction - or as a step inside a triggered ability, and both have to
/// produce the same effect for the same printed words. Two copies of this reading would be two cards
/// that disagree, and the disagreement would only surface on a card that prints both forms.
/// </para>
/// <para>
/// <b>Both printed verbs, because the catalogue uses both.</b> "create a 2/2 green Wolf creature
/// token" and "put a 2/2 white Cat creature token onto the battlefield" are both printed, in the
/// same catalogue. Treating the second as unknown leaves a family of cards unreadable for the sake
/// of a word - and Kemba, Kha Regent is the one everyone plays.
/// </para>
/// <para>
/// <b>Refuses rather than guesses.</b> A token sentence whose count is "{X}" is refused: the count
/// is read when the effect resolves, and a value with no rule behind it would be invented. A
/// guessed count is a number of permanents nobody printed, on the board, in a game.
/// </para>
/// </remarks>
public static partial class TokenSentence
{
    /// <summary>The token effect a printed instruction asks for, or null when it asks for none.</summary>
    /// <param name="sentence">The whole instruction, starting at "create" or "put".</param>
    /// <param name="klausel">
    /// The text after "where X is" on the same card, or null when the card prints no clause.
    /// </param>
    /// <remarks>
    /// The clause belongs to the card, not to the instruction: "create X Treasure tokens" is an
    /// instruction, and the card may continue "... where X is the number of artifacts you control".
    /// Keeping the two apart in the signature is what stops the reader from having to guess which
    /// sentence the clause belongs to.
    /// </remarks>
    public static CreateTokenEffect? Read(string sentence, string? klausel = null)
    {
        var satz = sentence.Trim();

        if (!satz.StartsWith("create ", StringComparison.OrdinalIgnoreCase)
            && !satz.StartsWith("put ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // "put ... for each ... attached to" zuerst. Der einfache Zweig liest die ganze Zeile als
        // Token, und der "for each"-Teil waere dann der unlesbare Rest - also wuerde die Karte gar
        // nicht erst gelesen, statt etwa zu viel zu erzeugen.
        const string selfController = " under your control";
        var withoutFinalPeriod = satz.TrimEnd().TrimEnd('.');
        if (withoutFinalPeriod.EndsWith(selfController, StringComparison.OrdinalIgnoreCase))
            satz = withoutFinalPeriod[..^selfController.Length];

        // Creation for another controller has no modeled subject here; never default it to self.
        if (satz.Contains(" under ", StringComparison.OrdinalIgnoreCase))
            return null;

        if (ReadPerAttached(satz) is { } anhang)
            return anhang;

        // Only the explicit attached-card value above implements a per-object count.
        if (satz.Contains("for each", StringComparison.OrdinalIgnoreCase))
            return null;

        // "that's tapped and attacking" (Den of the Bugbear): the arrival state, not part of the
        // token's definition sentence the spec reader anchors on.
        var attackingSentence = satz.Contains("tapped and attacking", StringComparison.OrdinalIgnoreCase)
            ? Regex.Replace(satz, @"\s*(?:that's|that is)?\s*tapped and attacking", "", RegexOptions.IgnoreCase)
            : satz;

        if (TokenDefinitionReader.Read(attackingSentence) is not { } spec)
            return null;

        if (TokenDefinitionReader.ReadAmount(satz) is not { } anzahl)
            return null;

        // "{X}" ist nie der Wert. Die Zahl steht nicht auf der Karte, sie steht in einer Klausel -
        // und ohne Klausel gibt es keine ehrliche Antwort, nur eine geratene. Ein geratener Wert
        // erzeugt eine Anzahl Token, die niemand gedruckt hat.
        if (anzahl.IsX)
        {
            return PrintedXValue.Read(klausel ?? string.Empty) is { } wert
                ? new CreateTokenEffect(spec.DefinitionId, wert, anzahl.Tapped, attacking: anzahl.Attacking)
                : null;
        }

        return new CreateTokenEffect(
            spec.DefinitionId,
            new StaticValue(anzahl.HowMany ?? 1),
            anzahl.Tapped, attacking: anzahl.Attacking);
    }

    /// <summary>
    /// "put a 2/2 white Cat creature token onto the battlefield for each Equipment attached to Kemba"
    /// </summary>
    /// <remarks>
    /// <para>
    /// The count is a value read at resolution - it is how many Equipment are on the permanent right
    /// now, not a number the card prints - so it becomes an <see cref="AttachedCountOf"/> and not a
    /// constant. A Kemba with three Equipment on it makes three Cats; the same Kemba with one makes
    /// one, and no snapshot of the printed text can tell you which.
    /// </para>
    /// <para>
    /// The card type is taken from the printed words and checked for a capital letter, because
    /// "a 2/2" is not a card type. Without that check the sentence parses, produces a type named
    /// "2/2", and every permanent attached to the source counts - which is a Kemba making a Cat per
    /// Aura, an Equipment, and whatever else is lying next to it.
    /// </para>
    /// </remarks>
    private static CreateTokenEffect? ReadPerAttached(string satz)
    {
        var match = AttachedTail().Match(satz);

        if (!match.Success)
            return null;

        if (TokenDefinitionReader.Read(satz) is not { } spec)
            return null;

        var erste = match.Groups["was"].Value;
        var zweite = match.Groups["zweit"].Success ? match.Groups["zweit"].Value : null;
        var karteTyp = zweite is null ? erste : $"{erste} {zweite}";

        if (!char.IsUpper(karteTyp[0]))
            return null;

        // This value models one token per attachment, not an ignored printed multiplier.
        if (TokenDefinitionReader.ReadAmount(satz) is not { HowMany: 1, IsX: false } amount)
            return null;

        return new CreateTokenEffect(spec.DefinitionId, new AttachedCountOf(karteTyp), amount.Tapped);
    }

    /// <summary>
    /// The "for each X attached to ..." tail, which comes after the token line and its own full stop.
    /// </summary>
    /// <remarks>
    /// Two optional words because the card type is one or two of them: "for each Equipment attached
    /// to" and "for each Aura Equipment attached to" are both printed, and a pattern that only reads
    /// one word turns the second into a type called "Aura" and leaves "Equipment" unread.
    /// </remarks>
    [GeneratedRegex(
        @"\btokens?\s+(?:onto\s+the\s+battlefield\s+)?for\s+each\s+(?<was>[A-Z]\w*)(?:\s+(?<zweit>[A-Z]\w*))?\s+attached\s+to\b",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AttachedTail();
}
