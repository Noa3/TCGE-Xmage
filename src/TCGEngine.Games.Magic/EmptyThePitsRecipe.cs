// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Empty the Pits ({X}{X}{B}{B}{B}{B}, instant): "Delve. Put X 2/2 black Zombie creature tokens onto the battlefield
/// tapped." (newer wording "Create X tapped 2/2 black Zombie creature tokens."). The announced X is the token count and is
/// charged twice (VariableEntryCreatureRecipe.XSymbols counts the printed symbols); delve pays generic mana, X included
/// (CR 702.66a, 107.3). Bound to the whole printed text; this gate joins the printed-cost support and RequiresX.
/// </summary>
internal static class EmptyThePitsRecipe
{
    internal const string PutText = "Put X 2/2 black Zombie creature tokens onto the battlefield tapped.";
    internal const string CreateText = "Create X tapped 2/2 black Zombie creature tokens.";

    internal static bool Matches(CardDefinition definition) =>
        definition.PrintedManaCost == "{X}{X}{B}{B}{B}{B}" && definition.HasType(MagicCardTypes.Instant)
        && definition.OracleText.Split('$') is [var delve, var program]
        && delve.StartsWith("Delve", StringComparison.Ordinal) && program.Trim() is PutText or CreateText;

    internal static ICardAbility? ReadSpell(CardDefinition own, MagicMana.ManaCost? cost, string? programText)
    {
        if (!own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)
            || programText?.Trim() is not (PutText or CreateText) || own.PrintedManaCost != "{X}{X}{B}{B}{B}{B}"
            || ExactTriggerBody.Read("create a 2/2 black Zombie creature token.", own.Name) is not [CreateTokenEffect zombie]) return null;
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), [new CreateTokenEffect(zombie.TokenDefinitionId, new AnnouncedXValue(), tapped: true)],
            own.OracleText);
    }
}

public static partial class SpellInterpreter
{
    private static ICardAbility? WithEmptyThePits(CardDefinition own, MagicMana.ManaCost? cost) =>
        EmptyThePitsRecipe.ReadSpell(own, cost, ProgramText(own));
}
