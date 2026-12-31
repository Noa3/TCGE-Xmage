// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using System.Text.Json;

namespace TCGEngine.Games.Magic;

/// <summary>Immutable printed characteristics of one face, not an executable spell program.</summary>
public sealed class MagicSpellFace
{
    internal MagicSpellFace(string name, string printedManaCost, IEnumerable<string> types, string oracleText)
    {
        Name = name;
        PrintedManaCost = printedManaCost;
        Types = Array.AsReadOnly(types.ToArray());
        OracleText = oracleText;
    }

    public string Name { get; }
    public string PrintedManaCost { get; }
    public IReadOnlyList<string> Types { get; }
    public string OracleText { get; }
}

/// <summary>
/// A strict, module-owned reading of the packed two-spell layout. Keeping these facts does not
/// certify either face's behavior or permit casting an otherwise unimplemented printing.
/// </summary>
public sealed class MagicSplitCardFaces
{
    private readonly string _id;
    private readonly string _name;
    private readonly string _oracle;
    private readonly string _cost;
    private readonly string _type;

    private MagicSplitCardFaces(XmageCard card, MagicSpellFace first, MagicSpellFace second, bool hasFuse, bool hasAftermath)
    {
        _id = card.Id;
        _name = card.Name;
        _oracle = card.OracleText;
        _cost = card.ManaCost;
        _type = card.Types[0];
        First = first;
        Second = second;
        HasFuse = hasFuse;
        HasAftermath = hasAftermath;
        Characteristics = JsonSerializer.SerializeToElement(new[] { first, second });
    }

    public MagicSpellFace First { get; }
    public MagicSpellFace Second { get; }
    public bool HasFuse { get; }
    public bool HasAftermath { get; }
    internal JsonElement Characteristics { get; }

    internal bool Matches(CardDefinition definition)
    {
        var combined = definition.Extra.TryGetValue(MagicCardPool.SplitCharacteristicsKey, out var data);
        return definition.Id == _id && definition.Name == _name && definition.OracleText == _oracle
            && definition.PrintedManaCost == (combined ? First.PrintedManaCost + Second.PrintedManaCost : _cost)
            && definition.Types.SequenceEqual(combined
                ? First.Types.Concat(Second.Types).Distinct(StringComparer.Ordinal) : new[] { _type })
            && (!combined || data.GetRawText() == Characteristics.GetRawText()
                && definition.ManaValue == XmageCardText.GenericOf(First.PrintedManaCost + Second.PrintedManaCost)
                && definition.ManaColors.SequenceEqual(XmageCatalogLoader.NormaliseColours(
                    XmageCardText.ManaColorsOf(First.PrintedManaCost + Second.PrintedManaCost))));
    }

    internal static MagicSplitCardFaces? Read(XmageCard card)
    {
        // Only the unambiguous two-spell layout is read here (fuse/aftermath layout fields are recorded
        // and stripped from the faces; flattened multi-type headers are not guessed at).
        if (!card.Name.Contains(" // ", StringComparison.Ordinal) || card.Types.Count != 1
            || card.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery))
            return null;
        var names = card.Name.Split(" // ", StringSplitOptions.None);
        if (names.Length != 2 || names.Any(string.IsNullOrWhiteSpace) || names[0] == names[1])
            return null;
        var fields = card.OracleText.Split('$', StringSplitOptions.None);
        var hasFuse = fields.Any(field => LayoutKeyword(field, "Fuse"));
        var hasAftermath = fields.Any(field => LayoutKeyword(field, "Aftermath"));
        var boundary = Array.FindIndex(fields, field => field.StartsWith("<strong>" + names[1] + "</strong>", StringComparison.Ordinal));
        if (boundary < 1 || boundary + 3 >= fields.Length || fields.Any(string.IsNullOrWhiteSpace)
            || fields.Count(field => field.Contains("<strong>", StringComparison.Ordinal)) != 2)
            return null;
        // The second face's header is either "<strong>Name</strong>$cost$<strong>Type</strong>" or the
        // cost rides on the name field itself ("<strong>Oblivion</strong> {4}{B}$<strong>Sorcery</strong>").
        var head = fields[boundary];
        var headTail = head[(head.IndexOf("</strong>", StringComparison.Ordinal) + "</strong>".Length)..].Trim();
        var (secondCost, typeAt) = headTail.Length > 0 ? (headTail, boundary + 1) : (fields[boundary + 1], boundary + 2);
        if (typeAt >= fields.Length) return null;
        var secondType = fields[typeAt] switch {
            "<strong>Instant</strong>" => MagicCardTypes.Instant,
            "<strong>Sorcery</strong>" => MagicCardTypes.Sorcery,
            _ => null,
        };
        if (secondType is null || !FixedCost(card.ManaCost) || !FixedCost(secondCost))
            return null;
        static bool LayoutField(string field) => LayoutKeyword(field, "Fuse") || LayoutKeyword(field, "Aftermath");
        var first = new MagicSpellFace(names[0], card.ManaCost, card.Types,
            string.Join('$', fields.Take(boundary).Where(field => !LayoutField(field))));
        var second = new MagicSpellFace(names[1], secondCost, new[] { secondType },
            string.Join('$', fields.Skip(typeAt + 1).Where(field => !LayoutField(field))));
        return new MagicSplitCardFaces(card, first, second, hasFuse, hasAftermath);
    }

    private static bool LayoutKeyword(string field, string keyword) =>
        field.Equals(keyword, StringComparison.OrdinalIgnoreCase)
        || field.StartsWith(keyword + " ", StringComparison.OrdinalIgnoreCase)
        || field.StartsWith(keyword + "(", StringComparison.OrdinalIgnoreCase);

    private static bool FixedCost(string printed) => MagicPrintedManaCost.IsSupported(
        new CardDefinition { Id = "split-face-cost", Name = "Split face cost", PrintedManaCost = printed });
}
