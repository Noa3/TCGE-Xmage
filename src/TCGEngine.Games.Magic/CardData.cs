// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A card definition loaded from outside the code, in a form a human or a data provider can
/// produce: JSON. This is what makes the card pool open for future cards.
///
/// The engine still needs to know how each card behaves, so a data file describes *what* a card is
/// and refers to *implemented behaviour* by id. That split is deliberate: a data file can add a
/// new card that reuses existing mechanics (a new burn spell, a new vanilla creature) without any
/// C# change, while a genuinely new mechanic still needs an implementation, and the loader reports
/// that honestly instead of loading a card that would silently do nothing.
/// </summary>
public sealed class CardDataFile
{
    public string FormatVersion { get; set; } = "1";

    public List<CardDataEntry> Cards { get; set; } = new();

    public List<string> Decks { get; set; } = new();
}

/// <summary>One card as it appears in a data file.</summary>
public sealed class CardDataEntry
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? OracleText { get; set; }

    /// <summary>Magic card types: creature, instant, sorcery, artifact, enchantment, land, ...</summary>
    public List<string> Types { get; set; } = new();

    public List<string> Keywords { get; set; } = new();

    public List<string> Tags { get; set; } = new();

    public int? Power { get; set; }

    public int? Toughness { get; set; }

    /// <summary>Generic portion of the printed mana cost, e.g. 2 in {2}{G}.</summary>
    public int ManaValue { get; set; }

    /// <summary>Coloured symbols in the printed mana cost, e.g. ["Green"].</summary>
    public List<string> ManaColors { get; set; } = new();

    /// <summary>
    /// Id of an implemented behaviour to reuse, e.g. "burn:3" or "draw:2". Unknown ids are
    /// reported as errors rather than silently producing an inert card.
    /// </summary>
    public string? Behaviour { get; set; }

    /// <summary>When true, the card enters the battlefield untapped with summoning sickness.</summary>
    public bool Vanilla { get; set; }
}
