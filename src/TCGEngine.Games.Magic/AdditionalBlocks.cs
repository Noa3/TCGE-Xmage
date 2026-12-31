// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ can block an additional creature each combat." and "~ can block any number of creatures." (CR 509.1a): how many
/// attackers one blocker may block, read from the permanent's own printed text when blockers are declared.
/// </summary>
internal static class AdditionalBlocks
{
    private static readonly string[] Subjects = ["this creature"];

    /// <summary>Extra attackers this sentence lets its creature block (int.MaxValue for "any number"), otherwise null.</summary>
    internal static int? Read(string name, string line)
    {
        line = line.Trim();
        foreach (var subject in Subjects.Prepend(name))
        {
            if (line == $"{subject} can block an additional creature each combat.") return 1;
            if (line == $"{subject} can block any number of creatures.") return int.MaxValue;
        }
        return null;
    }

    internal static int? Of(CardDefinition definition) => definition.HasType(MagicCardTypes.Creature)
        ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).Where(extra => extra is not null)
            .Aggregate((int?)null, (sum, extra) => sum is null ? extra : (int)Math.Min(int.MaxValue, (long)sum + extra!.Value))
        : null;

    /// <summary>How many attackers this blocker may block at most (its own text, and its controller's vanguard, CR 902.7).</summary>
    internal static int Capacity(MatchState state, CardInstance blocker) =>
        (int)Math.Min(int.MaxValue, 1L + (!blocker.IsFaceDown && Of(state.Cards.GetDefinition(blocker.Id)) is { } extra ? extra : 0)
            + EquipmentAttachment.AttachedRules(state, blocker.Id).Sum(rules => rules.ExtraBlocks)
            + VanguardStatics.AdditionalBlocks(state, blocker)
            + FromBattlefieldStatics(state, blocker));

    private static int FromBattlefieldStatics(MatchState state, CardInstance blocker)
    {
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.Controller != blocker.Controller || permanent.IsFaceDown) continue;
            var def = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in def.OracleText.Split('$'))
                if (line.Trim() == "Each creature you control can block an additional creature each combat.")
                    total++;
        }
        return total;
    }
}
