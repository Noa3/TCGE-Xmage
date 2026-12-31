// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// What the deck workshop needs from a deck whose format has an Oathbreaker and a Signature Spell.
/// </summary>
/// <remarks>
/// <para>
/// <b>An adapter, not a rule.</b> Whether a card may be the signature spell (an instant or sorcery within the
/// Oathbreaker's color identity) is the Magic module's answer, given by the deck builder of the Oathbreaker lane
/// (<c>DeckBuilder</c> set/clear signature spell). The workshop only shows the slot, sends the player's choice and
/// shows the refusal sentence it gets back.
/// </para>
/// <para>
/// <b>Bound to the Magic module.</b> <see cref="SignatureSpellEditing.Bind"/> defaults to an adapter over the
/// <c>DeckBuilder</c> signature spell API (<c>DeckBuilder.SignatureSpell.cs</c>), so exactly the formats with a
/// Signature Spell (Oathbreaker) show the slot. Checks may bind a stand-in and reset it with null.
/// </para>
/// </remarks>
public interface ISignatureSpellDeck
{
    /// <summary>The deck's format has an Oathbreaker (its commander slot) and a signature spell.</summary>
    bool HasSignatureSpellRules { get; }

    /// <summary>The deck's signature spell, or null.</summary>
    CardDefinition? SignatureSpell { get; }

    /// <summary>Makes a card of the deck's pool the signature spell; the refusal sentence, or null when it was taken.</summary>
    string? SetSignatureSpell(string cardId);

    /// <summary>Returns the signature spell to the main deck.</summary>
    void ClearSignatureSpell();
}

/// <summary>The binding of a workshop deck to its signature spell API; see <see cref="ISignatureSpellDeck"/>.</summary>
public static class SignatureSpellEditing
{
    /// <summary>The module's binding: the deck builder's own Signature Spell API when its format has one.</summary>
    public static readonly Func<DeckBuilder, ISignatureSpellDeck?> ModuleBinding =
        builder => builder.SupportsSignatureSpell ? new DeckBuilderSignatureSpell(builder) : null;

    private static Func<DeckBuilder, ISignatureSpellDeck?> _bind = ModuleBinding;

    /// <summary>The adapter for a deck, or null when its format has no signature spell.</summary>
    public static Func<DeckBuilder, ISignatureSpellDeck?> Bind
    {
        get => _bind;
        set => _bind = value ?? ModuleBinding;
    }

    /// <summary>The deck's adapter when its format has a signature spell; never throws into the screen.</summary>
    public static ISignatureSpellDeck? For(DeckBuilder? builder)
    {
        if (builder is null) return null;
        var deck = _bind(builder);
        return deck is { HasSignatureSpellRules: true } ? deck : null;
    }

    /// <summary>The adapter over <see cref="DeckBuilder"/>'s Signature Spell API; every rule stays the module's.</summary>
    private sealed class DeckBuilderSignatureSpell(DeckBuilder builder) : ISignatureSpellDeck
    {
        public bool HasSignatureSpellRules => builder.SupportsSignatureSpell;
        public CardDefinition? SignatureSpell => builder.SignatureSpell;
        public string? SetSignatureSpell(string cardId) => builder.SetSignatureSpell(cardId);
        public void ClearSignatureSpell() => builder.ClearSignatureSpell();
    }
}
