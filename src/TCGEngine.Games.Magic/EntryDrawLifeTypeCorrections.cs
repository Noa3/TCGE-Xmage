// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Current Phyrexian errata for the two verified draw-and-life entry creatures.</summary>
internal static class EntryDrawLifeTypeCorrections
{
    public static IReadOnlyList<string> Read(XmageCard card, IReadOnlyList<string> types)
    {
        var expected = card.Name switch
        {
            "Phyrexian Rager" => (Price: "{2}{B}", Power: "2", Toughness: "2", Count: 1),
            "Phyrexian Gargantua" => (Price: "{4}{B}{B}", Power: "4", Toughness: "4", Count: 2),
            _ => default,
        };
        if (expected.Price is null || card.ManaCost != expected.Price || card.Power != expected.Power
            || card.Toughness != expected.Toughness
            || !types.SequenceEqual(new[] { "Creature", "Horror" }, StringComparer.Ordinal)) return types;

        var body = expected.Count == 1 ? "you draw a card and you lose 1 life."
            : "you draw two cards and you lose 2 life.";
        if (!card.OracleText.Equals($"When {card.Name} enters the battlefield, {body}", StringComparison.Ordinal)
            && !card.OracleText.Equals($"When this creature enters, {body}", StringComparison.Ordinal)) return types;

        // Keep the importer's type-field representation. The source row and printing identity
        // remain untouched; only these whole verified older definitions gain the current subtype.
        return new[] { "Creature", "Phyrexian Horror" };
    }
}
