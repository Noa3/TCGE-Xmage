// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The printed price of "... unless its controller pays {2}": who pays and how much, read as a whole clause. What stands behind the
/// price belongs to the clause ("for each card in your graveyard") and must be understood; a clause that is not is refused, because a
/// price read by its first symbol alone lets the other player off too cheaply and hides that the rest was never read.
/// </summary>
internal static partial class UnlessPrice
{
    [GeneratedRegex(@"\bunless (?<who>its controller|that player|(?:that|the) [a-z]+'s controller) pays (?:\{(?<n>\d+)\}(?: plus an additional \{(?<more>\d+)\})?(?: for each (?<each>[^.$]+?))?|\{X\}, where X is (?<source>[^.$]+?)['\u2019]s power)\.?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    [GeneratedRegex(@"\Acard named (?<name>[^.$]+?) in each graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamedInGraveyards();

    /// <summary>The condition of a text that ends with the clause, or null.</summary>
    internal static UnlessPaymentCondition? Read(string text)
    {
        if (Clause().Match(text) is not { Success: true, Groups: var clause }) return null;
        var payer = clause["who"].Value.Equals("that player", StringComparison.OrdinalIgnoreCase) ? PaymentPayer.ThatPlayer : PaymentPayer.TargetController;
        if (clause["source"].Success) return new UnlessPaymentCondition(payer, new SourcePower());
        if (!int.TryParse(clause["n"].Value, out var first) || first <= 0) return null;
        if (!clause["each"].Success) return clause["more"].Success ? null : new UnlessPaymentCondition(payer, new StaticValue(first));
        if (Each(clause["each"].Value) is not { } count) return null;
        if (!clause["more"].Success) return new UnlessPaymentCondition(payer, new ScaledValue(count, first));
        return int.TryParse(clause["more"].Value, out var more) && more > 0
            ? new UnlessPaymentCondition(payer, new SumValue(new StaticValue(first), new ScaledValue(count, more))) : null;
    }

    private static IDynamicValue? Each(string what)
    {
        if (what == "card in your hand") return new CountCardsInHand();
        if (what == "card in your graveyard") return new CountCardsInYourGraveyard();
        if (NamedInGraveyards().Match(what) is { Success: true } named) return new CountNamedCardsInGraveyards(named.Groups["name"].Value);
        foreach (var (where, yours) in new[] { (" you control", true), (" on the battlefield", false) })
            if (what.EndsWith(where, StringComparison.Ordinal) && what[..^where.Length] is var subject && PermanentSubject.Read(subject) is not null)
                return new CountPermanentSubject(subject, yours);
        return null;
    }
}

/// <summary>Counts the cards in the controller's graveyard.</summary>
public sealed record CountCardsInYourGraveyard : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Count;

    public string Describe() => "card in your graveyard";
}

/// <summary>Counts the cards with one name in all graveyards.</summary>
public sealed record CountNamedCardsInGraveyards(string Name) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => state.Players.Sum(player =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, player.Id)).Order.Count(id => state.Cards.GetDefinition(id).Name == Name));

    public string Describe() => $"card named {Name} in each graveyard";
}

/// <summary>Counts the permanents a printed description names ("blue permanent", "Wizard").</summary>
public sealed record CountPermanentSubject(string Subject, bool Yours) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => PermanentSubject.Read(Subject) is { } test
        ? state.Battlefields.Count(card => (!Yours || card.Controller == resolution.Controller) && test(state, card, resolution.Controller)) : 0;

    public string Describe() => Subject + (Yours ? " you control" : " on the battlefield");
}
