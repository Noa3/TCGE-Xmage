// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Group instructions of triggered abilities that the shared group reader (SubjectGroup) does not read in their printed form:
/// <list type="bullet">
/// <item>"return each creature your opponents control with toughness X or less to its owner's hand, where X is the number of
/// Islands you control" (Scourge of Fleets): X is counted as the ability resolves (CR 608.2h), then every matching permanent
/// returns at once.</item>
/// <item>"return all creatures to their owners' hands except for Merfolk, Krakens, Leviathans, Octopuses, and Serpents" (Slinn
/// Voda): the exception list is the same subject as "all non-Merfolk, non-Kraken, ... creatures", which the group reader
/// reads; the clause is rewritten to that form, so the trigger keeps the group reader's effect and gates.</item>
/// </list>
/// </summary>
internal static partial class GroupClauseForms
{
    [GeneratedRegex(@"\Areturn each (?<subject>[A-Za-z ]+?) with toughness X or less to its owner's hand, where X is the number of (?<count>[A-Za-z ]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ToughnessX();

    [GeneratedRegex(@"\A(?<head>(?:return|destroy|exile|tap) all )(?<noun>creatures|permanents)(?<tail>(?: to their owners' hands)?) except for (?<types>[A-Z][A-Za-z]+(?:, [A-Z][A-Za-z]+)*,? (?:and|or) [A-Z][A-Za-z]+|[A-Z][A-Za-z]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExceptFor();

    private static string Singular(string subject) =>
        Regex.Replace(subject, @"\b(creature|land|artifact|enchantment|permanent|Island|Swamp|Mountain|Forest)s\b", "$1", RegexOptions.CultureInvariant);

    /// <summary>The Scourge of Fleets instruction (clause without its period), or null.</summary>
    internal static ToughnessXBounceEffect? ReadToughnessX(string clause)
    {
        if (ToughnessX().Match(clause) is not { Success: true } match) return null;
        var subject = match.Groups["subject"].Value;
        var count = Singular(match.Groups["count"].Value);
        return PermanentSubject.Read(subject) is not null && PermanentSubject.IsCreatureSubject(subject) && PermanentSubject.Read(count) is not null
            ? new ToughnessXBounceEffect(subject, count) : null;
    }

    // "Merfolk" -> "Merfolk", "Krakens" -> "Kraken", "Octopuses" -> "Octopus": a printed plural of one creature type.
    private static string? CreatureType(string plural) =>
        new[] { plural, plural.EndsWith("es", StringComparison.Ordinal) ? plural[..^2] : null, plural.EndsWith('s') ? plural[..^1] : null }
            .FirstOrDefault(form => form is not null && CreatureTypes.All.Contains(form));

    /// <summary>The clause with its "except for" list written as "non-" qualifiers, or null when it has none or a word is not a type.</summary>
    internal static string? RewriteExceptFor(string clause)
    {
        if (ExceptFor().Match(clause) is not { Success: true } match) return null;
        var words = Regex.Split(match.Groups["types"].Value, @",? (?:and|or) |, ", RegexOptions.CultureInvariant);
        var types = words.Select(CreatureType).ToArray();
        if (types.Length == 0 || types.Any(type => type is null)) return null;
        return $"{match.Groups["head"].Value}{string.Join(", ", types.Select(type => "non-" + type))} {match.Groups["noun"].Value}{match.Groups["tail"].Value}";
    }
}

internal sealed class ToughnessXBounceEffect(string subject, string count) : EffectComponent
{
    internal string Subject { get; } = subject;
    internal string Count { get; } = count;

    public override string Id => $"bounce-each-toughness-x:{Subject}:{Count}";

    public override string Describe() => $"return each {Subject} with toughness X or less to its owner's hand, where X is the number of {Count}";

    public override void Resolve(EffectContext context)
    {
        if (PermanentSubject.Read(Subject) is not { } subject || PermanentSubject.Read(Count) is not { } counted) return;
        var state = context.State;
        var x = state.Battlefields.Count(card => counted(state, card, context.Controller));
        var returning = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && subject(state, card, context.Controller)
                && MagicRules.ToughnessOf(state, card) <= x)
            .Select(card => card.Id).ToArray();
        foreach (var id in returning)
            if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card)
                context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        context.Log($"X is {x}: {returning.Length} creature(s) return to their owners' hands.");
    }
}
