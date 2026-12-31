// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool IsBatch53SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch53Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch53SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text is "Mill three cards, then you may return a creature card from your graveyard to your hand."
            or "Put the top three cards of your library into your graveyard, then you may return a creature card from your graveyard to your hand.")
        {
            ability = Program([], [new MillSelfEffect(3), new OptionalGraveyardReturnEffect("creature")]);
            return true;
        }
        if (text is "Mill three cards, then you may return a creature or land card from your graveyard to your hand."
            or "Put the top three cards of your library into your graveyard, then you may return a creature or land card from your graveyard to your hand.")
        {
            ability = Program([], [new MillSelfEffect(3), new OptionalGraveyardReturnEffect("creature or land")]);
            return true;
        }
        return false;
    }
}
