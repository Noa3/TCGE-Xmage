// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever enchanted land is tapped for mana, its controller adds an additional {G}." (Wild Growth, Fertile Ground's fixed
/// cousins, Overgrowth): a triggered mana ability (CR 605.1b) that resolves immediately, right after the land's own mana
/// ability (MagicRules.ActivateAbility's mana path).
/// </summary>
internal static partial class LandManaAura
{
    [GeneratedRegex(@"\AWhenever enchanted land is tapped for mana, its controller adds (?:an additional )?(?<mana>(?:\{[WUBRGC]\})+)(?: to (?:his or her|their) mana pool)?(?: \(in addition to the mana the land produces\))?\s*\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static IReadOnlyList<MagicColors>? ManaOf(CardDefinition aura)
    {
        if (!aura.OracleText.Contains("tapped for mana", StringComparison.Ordinal)) return null;
        foreach (var field in aura.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
                return Regex.Matches(match.Groups["mana"].Value, @"\{([WUBRGC])\}").Select(symbol => symbol.Groups[1].Value[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red,
                    'G' => MagicColors.Green, _ => MagicColors.Colorless,
                }).ToArray();
        return null;
    }
}

public sealed partial class MagicRules
{
    private void AddLandAuraMana(MatchState state, CardInstance land, EffectContext context)
    {
        if (!HasCurrentType(state, land.Id, MagicCardTypes.Land)) return;
        foreach (var aura in state.Battlefields.Where(aura => aura.AttachedTo == land.Id && !aura.IsFaceDown && HasPrintedAbilities(aura)
                     && AuraAttachment.HasLegalHost(state, aura)).OrderBy(aura => aura.Id.Value).ToArray())
            if (LandManaAura.ManaOf(state.Cards.GetDefinition(aura.Id)) is { Count: > 0 } mana)
                foreach (var group in mana.GroupBy(color => color))
                    new AddManaEffect(group.Key, group.Count()).Resolve(context);
    }
}
