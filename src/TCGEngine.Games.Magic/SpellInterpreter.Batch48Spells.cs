// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"(?=,\s*(?:and\s+)?(?:a|an)\s+)|(?=\s+and\s+(?:a|an)\s+)", RegexOptions.CultureInvariant)]
    private static partial Regex Batch48TokenListSplit();

    private static bool IsBatch48SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Lesson"));

    private static bool TryReadBatch48Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch48SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        string list;
        if (text.StartsWith("Create ", StringComparison.Ordinal) && text.EndsWith('.'))
            list = text["Create ".Length..^1];
        else if (text.StartsWith("Put ", StringComparison.Ordinal) && text.EndsWith(" onto the battlefield.", StringComparison.Ordinal))
            list = text["Put ".Length..^" onto the battlefield.".Length];
        else return false;
        var parts = Batch48TokenListSplit().Split(list)
            .Select(part => part.Trim().TrimStart(',').Trim())
            .Select(part => part.StartsWith("and ", StringComparison.Ordinal) ? part[4..].Trim() : part)
            .Where(part => part.Length > 0).ToArray();
        if (parts.Length < 2) return false;
        var tokens = new List<TokenDefinitionSpec>();
        foreach (var part in parts)
        {
            if (!(part.StartsWith("a ", StringComparison.OrdinalIgnoreCase) || part.StartsWith("an ", StringComparison.OrdinalIgnoreCase))
                || TokenDefinitionReader.Read("Create " + part + ".") is not { } token) return false;
            tokens.Add(token);
        }
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
            [], [new MixedBattlefieldTokenGroupEffect(tokens.Select(token => token.DefinitionId))], definition.OracleText);
        return true;
    }
}
