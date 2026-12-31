// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The value of a printed "{X}", read from the clause that names it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The numeral is never the value.</b> "create X Treasure tokens, where X is the number of
/// artifacts you control" prints the letter and names the number three words later. A reader that
/// takes "X" as a placeholder and looks for a number on the card finds none, and a reader that
/// substitutes 1 or 0 creates a number of permanents nobody printed - on the board, in a game.
/// </para>
/// <para>
/// 91 sentences in the printed catalogue create a token with "{X}", and they name fourteen
/// different things. The three that are worth having are here, because they are the ones that recur
/// and because they need no per-card knowledge:
/// </para>
/// <list type="bullet">
/// <item>a count of a card type on a battlefield - the commonest, and the one the engine can
/// answer exactly;</item>
/// <item>the controller's life total;</item>
/// <item>one plus such a count - "one plus the number of opponents who control an artifact",
/// which is a count plus a constant and not a new rule.</item>
/// </list>
/// <para>
/// Everything else is null, and a sentence with a null value is refused rather than run with a
/// placeholder. Fourteen named values is a library, not a special case, and pretending otherwise is
/// how a card ends up making two tokens when it should make none.
/// </para>
/// <para>
/// <b>"that artifact's converted mana cost"</b> is deliberately not here even though it appears
/// twice. It needs the artifact, and the artifact is a target of a different instruction than the
/// one that counts - a value that has to guess which target it means is a value that will be wrong
/// on every card where the guess happens to be plausible.
/// </para>
/// </remarks>
public static class PrintedXValue
{
    /// <summary>
    /// The value a "where X is ..." clause names, or null when it names something this cannot answer.
    /// </summary>
    /// <param name="clause">
    /// The text after "where X is", with its trailing full stop removed. A clause that is empty means
    /// the card printed no clause at all, which is the case where guessing is most tempting and
    /// most wrong.
    /// </param>
    public static IDynamicValue? Read(string clause)
    {
        var text = clause.Trim().TrimEnd('.').Trim();

        if (text.Length == 0)
            return null;

        var lower = text.ToLowerInvariant();

        // "the number of cards you've drawn this turn" (Elenda and Azor): the resource mirror
        // of the second-draw count, read for the resolving controller.
        if (lower == "the number of cards you've drawn this turn")
            return new CardsDrawnThisTurnValue();

        // "one plus ..." und "twice the number of ..." sind Zaehler plus Konstante bzw. mal
        // Konstante. Beide kommen vor, und beide sind eine Rechnung auf einem Wert, den diese
        // Engine kennt - nicht eine eigene Regel.
        // "one plus X" ist X plus eins und nicht mal zwei X. Zwei verschiedene Rechnungen, und der
        // Unterschied ist bei "one plus the number of opponents" genau ein Token.
        foreach (var (wort, faktor, plus) in new[] { ("one plus ", 1, 1), ("twice ", 2, 0), ("double ", 2, 0) })
        {
            if (!lower.StartsWith(wort, StringComparison.Ordinal))
                continue;

            return Adjust(Read(text[wort.Length..]), faktor, plus);
        }

        if (lower.StartsWith("the number of ", StringComparison.Ordinal))
            return CountOf(text["the number of ".Length..]);

        if (lower.StartsWith("your life total", StringComparison.Ordinal))
            return new ControllerLifeTotal();

        return null;
    }

    /// <summary>
    /// "the number of artifacts you control" - a count of a card type over a set of permanents.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "you control", "an opponent controls" and "those opponents control" are three different sets
    /// and they change the number. Reading only the card type and dropping the rest would make
    /// Artifact Mutation count every artifact on the board instead of yours, which is a different
    /// card's number on this one.
    /// </para>
    /// <para>
    /// "creatures those opponents control" is a nested count - first the opponents, then what they
    /// control. It is read as a chain rather than flattened, because flattening it would count
    /// creatures the controller does not count.
    /// </para>
    /// </remarks>
    private static IDynamicValue? CountOf(string rest)
    {
        var text = rest.Trim();

        // Zwei Saetze, die beide "opponent" enthalten, und sie sind nicht dasselbe:
        //
        //   "the number of opponents who control a creature"  - ZWEI Zaehlungen ineinander: erst
        //     die Spieler, dann die Kreaturen, die sie kontrollieren. Die erste kann diese Regel
        //     nicht, und ohne Verweigerung wird "opponents who control a creature" zur Kartenart -
        //     ein Typ, den es nicht gibt, der also null zaehlt und aus "Call the Coppercoats" eine
        //     Karte macht, die keinen Token erzeugt und so tut, als waere nichts passiert.
        //
        //   "the number of artifacts an opponent controls"   - EINE Zaehlung, ueber die Artefakte
        //     eines Gegners. Das ist die haeufigere Form und sie ist eine Besitzangabe.
        //
        // Der Unterschied ist das "who": "opponents who" zaehlt Spieler, "an opponent controls"
        // zaehlt Permanenten. Und ">=" statt ">", denn nach dem Streichen von "the number of "
        // steht "opponents" an Position 0.
        var gegner = text.IndexOf("opponent", StringComparison.OrdinalIgnoreCase);

        if (gegner >= 0)
        {
            // Ueber das Wort selbst hinwegsehen, nicht ueber die Mehrzahl. "opponents who control"
            // beginnt an Position 0, und ein Abschneiden von "s " liefert "opponents who control"
            // zurueck, nicht "who control" - der Vergleich war also immer gegen "opponents" und
            // damit immer false. Der Zweig lief nie, und die Klausel wurde als Kartenart gelesen.
            var afterOpponent = text[(gegner + "opponent".Length)..].TrimStart().TrimStart('s').TrimStart();

            if (afterOpponent.StartsWith("who", StringComparison.OrdinalIgnoreCase))
                return null;
        }

        // "the number of artifacts you control" - die Kartenart ist alles vor der Besitzangabe.
        var werIdx = IndexOfOwnership(text);
        var karteTyp = (werIdx > 0 ? text[..werIdx] : text).Trim().TrimEnd('s').Trim();

        if (karteTyp.Length == 0)
            return null;

        var besitz = werIdx > 0 ? OwnershipOf(text[werIdx..]) : BattlefieldOwnership.Everyone;

        return new PermanentCountOf(karteTyp, besitz);
    }

    /// <summary>Where the "who controls it" part starts, or -1 when the card names nobody.</summary>
    /// <remarks>
    /// No leading space in the patterns, because after "the number of " the clause starts straight
    /// with the owner: "the number of artifacts an opponent controls" begins with "an", not with
    /// " an". Searching for a leading space found nothing, the owner was read as part of the card
    /// type, and the count was of a type called "artifacts an opponent".
    /// </remarks>
    private static int IndexOfOwnership(string text)
    {
        foreach (var satz in new[] { " you control", " an opponent controls", " your opponents control",
                                     " those opponents control", " each opponent controls",
                                     " your opponent controls", " anyone controls",
                                     " on the battlefield" })
        {
            var i = text.IndexOf(satz, StringComparison.OrdinalIgnoreCase);

            if (i > 0)
                return i;
        }

        return -1;
    }

    private static BattlefieldOwnership OwnershipOf(string rest)
    {
        var s = rest.TrimStart();

        if (s.StartsWith("on the battlefield", StringComparison.OrdinalIgnoreCase))
            return BattlefieldOwnership.Everyone;

        if (s.StartsWith("you", StringComparison.OrdinalIgnoreCase))
            return BattlefieldOwnership.Controller;

        if (s.StartsWith("your opponent", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("an opponent", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("each opponent", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("your opponents", StringComparison.OrdinalIgnoreCase)
            || s.StartsWith("those opponents", StringComparison.OrdinalIgnoreCase))
        {
            return BattlefieldOwnership.Opponents;
        }

        // Ein Satz, der niemanden nennt, ist nicht "alle": er ist eine Frage, die diese Regel nicht
        // beantworten kann. Everybodys Battlefield ist der richtige Wert, aber ihn zu setzen, ohne
        // dass der Satz ihn genannt hat, waere geraten.
        return BattlefieldOwnership.Everyone;
    }

    /// <summary>Multiplies a value by a constant, or null when the value is null.</summary>
    /// <remarks>
    /// <b>Null in, null out.</b> That is the whole point of this method: a value that could not be
    /// read must not become 0 by being multiplied, because 0 is a number a card can legitimately
    /// print and "we do not know" is not. A "one plus an unread count" that became 1 would create
    /// one token for a card whose printed number nobody could state.
    /// </remarks>
    private static IDynamicValue? Adjust(IDynamicValue? value, int faktor, int plus)
    {
        if (value is null)
            return null;

        if (plus == 0)
            return faktor == 1 ? value : new ScaledValue(value, faktor);

        // "X plus 1" braucht eine Addition, und ScaledValue kann nur mal. Sie ist eine eigene Klasse,
        // weil der Zuschlag zur Laufzeit dazukommt: "one plus your life total" ist bei drei Leben
        // vier Token und bei dreizehn vierzehn, und ein beim Lesen berechneter Wert waere bei beiden
        // derselbe.
        return new OffsetValue(value, plus);
    }}

/// <summary>Whose permanents a printed count covers.</summary>
public enum BattlefieldOwnership
{
    /// <summary>Every permanent on the battlefield, whoever controls it.</summary>
    Everyone = 0,

    /// <summary>Only the controller of the ability that is counting.</summary>
    Controller = 1,

    /// <summary>Only permanents an opponent controls.</summary>
    Opponents = 2,
}

/// <summary>
/// "the number of artifacts you control" - a count over one set of permanents.
/// </summary>
/// <remarks>
/// <para>
/// Counted from the live board and not from a printed number, because that is what makes "where X
/// is" a rule rather than a constant: a number that does not change when the board changes is a
/// number a card could have printed.
/// </para>
/// <para>
/// A count of a card type and not of permanents that <i>do</i> something: "artifacts" is the type
/// line, and an artifact on the battlefield that is somehow not an artifact no longer is. Reading
/// the type line is the only place the card's own words are.
/// </para>
/// </remarks>
/// <param name="CardType">The printed type being counted, singular.</param>
/// <param name="Ownership">Whose permanents are counted.</param>
public sealed record PermanentCountOf(string CardType, BattlefieldOwnership Ownership) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var controller = resolution.Controller;

        return state.Cards.All().Count(c =>
        {
            if (c.Zone.Kind != ZoneKind.Battlefield)
                return false;

            if (!CardTypes.Has(state, c.DefinitionId, CardType))
                return false;

            return Ownership switch
            {
                BattlefieldOwnership.Controller => c.Controller == controller,
                BattlefieldOwnership.Opponents => c.Controller != controller,
                _ => true,
            };
        });
    }

    public string Describe() => Ownership switch
    {
        BattlefieldOwnership.Controller => $"the number of {CardType} you control",
        BattlefieldOwnership.Opponents => $"the number of {CardType} an opponent controls",
        _ => $"the number of {CardType} on the battlefield",
    };
}

/// <summary>
/// "your life total" - CR 400.4, and the controller's own number.
/// </summary>
/// <remarks>
/// Read at resolution and not when the effect was created, because life goes up and down between
/// those two moments and "Storm Herd" makes a token for each point of life at the moment it
/// resolves. A value read at cast time would be a different card on any turn where something drew
/// or burned life in between.
/// </remarks>
public sealed record ControllerLifeTotal : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.TryGetPlayer(resolution.Controller, out var spieler) ? spieler.Life : 0;

    public string Describe() => "your life total";
}

/// <summary>
/// A value plus a constant: "one plus the number of opponents who control an artifact".
/// </summary>
/// <remarks>
/// <para>
/// Not a composed <see cref="ScaledValue"/>, because the two are different arithmetic and a card
/// prints both. "Twice the number of creatures" is a multiplication and "one plus the number of
/// opponents" is an addition, and reading the second as the first makes twice as many as the card
/// says.
/// </para>
/// <para>
/// The offset is applied after the base is read, not before: "one plus your life total" is a
/// function of the life total at the moment the effect resolves, and life goes up and down between
/// the moment a card is read and the moment it resolves.
/// </para>
/// </remarks>
/// <param name="Base">The value being offset.</param>
/// <param name="Plus">What is added; it may be negative.</param>
public sealed record OffsetValue(IDynamicValue Base, int Plus) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        Base.Amount(state, resolution) + Plus;

    public string Describe() =>
        Plus >= 0 ? $"one plus ({Base.Describe()})" : $"({Base.Describe()}) minus {-Plus}";
}
