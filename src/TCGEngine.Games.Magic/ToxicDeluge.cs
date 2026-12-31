// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast Toxic Deluge, pay X life. All creatures get -X/-X until end of
/// turn." X is announced while casting like a mana X, but paid in life: offers enumerate X by the
/// caster's life total, validation requires life to cover it, and the life is lost as the cast
/// completes (MagicRules.CompleteSpellCast).
/// </summary>
internal static partial class ToxicDeluge
{
    [GeneratedRegex(@"\AAs an additional cost to cast (?<name>.+?), pay X life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AdditionalLine();

    internal static bool IsAdditionalXLife(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field =>
            AdditionalLine().Match(field.Trim()) is { Success: true } match
            && (match.Groups["name"].Value == definition.Name || match.Groups["name"].Value == "this spell"));
}

/// <summary>"All creatures get -X/-X until end of turn" for the X announced at casting.</summary>
internal sealed class AllCreaturesMinusAnnouncedXEffect : EffectComponent
{
    public override string Id => "all-creatures-minus-announced-x";
    public override string Describe() => "all creatures get -X/-X until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        var x = XValue.TryRead(ctx.Resolution.ChosenModes, out var announced) ? announced : 0;
        if (x > 0) new ModifyAllCreatureStatsEffect(-x, -x).Resolve(ctx);
    }
}
