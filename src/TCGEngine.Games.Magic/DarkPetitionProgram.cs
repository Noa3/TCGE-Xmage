// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Dark Petition: "Search your library for a card and put that card into your hand. Then shuffle your library. Spell
/// mastery — If there are two or more instant and/or sorcery cards in your graveyard, add {B}{B}{B}." An exact program
/// bound to the whole printed text (both search wordings). The hidden search of a card into the hand is the same one
/// Demonic Tutor runs; spell mastery is read as the spell resolves, while Dark Petition itself is still on the stack and
/// cannot count itself (CR 608.2c).
/// </summary>
internal static partial class DarkPetitionProgram
{
    [GeneratedRegex(@"\A(?:Search your library for a card and put that card into your hand\. Then shuffle your library\.|Search your library for a card, put that card into your hand, then shuffle\.)\s*Spell mastery\s*(?:—|\uFFFD|--|-)\s*If there are two or more instant and/or sorcery cards in your graveyard, add \{B\}\{B\}\{B\}\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, string? programText) =>
        own.HasType(MagicCardTypes.Sorcery) && !own.HasType(MagicCardTypes.Instant) && programText is not null && Text().IsMatch(programText.Trim())
            ? new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
                Array.Empty<ITargetSpec>(),
                [new EntryLibrarySearchEffect("card", optionalSearch: false, forSpell: true, revealSelected: false),
                    new SpellMasteryAddManaEffect(MagicColors.Black, 3)], own.OracleText)
            : null;
}

/// <summary>"Spell mastery — If there are two or more instant and/or sorcery cards in your graveyard, add {B}{B}{B}."</summary>
internal sealed class SpellMasteryAddManaEffect(MagicColors color, int amount) : EffectComponent
{
    private static readonly CountInstantOrSorceryCardsInYourGraveyard SpellCards = new();

    internal MagicColors Color { get; } = color;
    internal int Amount { get; } = amount;

    public override string Id => $"spell-mastery:add-mana:{Color}:{Amount}";
    public override string Describe() => $"with spell mastery, add {string.Concat(Enumerable.Repeat("{" + Color.Letter() + "}", Amount))}";

    public override void Resolve(EffectContext ctx)
    {
        if (SpellCards.Amount(ctx.State, ctx.Resolution) < 2)
        {
            ctx.Log("Spell mastery: fewer than two instant and/or sorcery cards in the graveyard; no mana is added.");
            return;
        }
        new AddManaEffect(Color, Amount).Resolve(ctx);
    }
}

public static partial class SpellInterpreter
{
    private static ICardAbility? WithDarkPetition(CardDefinition own, MagicMana.ManaCost? cost) =>
        DarkPetitionProgram.ReadSpell(own, cost, ProgramText(own));
}
