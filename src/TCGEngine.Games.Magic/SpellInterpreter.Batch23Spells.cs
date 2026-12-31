// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain (?<base>\d+) life\. If a creature died this turn, you gain (?<morbid>\d+) life instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch23MorbidLifeGain();

    private static bool IsBatch23SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.All(type => type.Equals(MagicCardTypes.Instant, StringComparison.OrdinalIgnoreCase)
            || type.Equals(MagicCardTypes.Sorcery, StringComparison.OrdinalIgnoreCase) || type.Equals("Arcane", StringComparison.OrdinalIgnoreCase));

    private static bool TryReadBatch23Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch23SpellShape(definition) || !IsPrintedProgram(definition) || !IsPrintedRowOrMode(definition)) return false;
        if (ProgramText(definition) is not { } programText) return false;
        var text = programText.Trim();
        if (Batch23MorbidLifeGain().Match(text) is { Success: true } morbid
            && int.TryParse(morbid.Groups["base"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var baseline) && baseline > 0
            && int.TryParse(morbid.Groups["morbid"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var instead) && instead > 0)
        {
            ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                [], [new MorbidLifeGainInsteadEffect(baseline, instead)], definition.OracleText);
            return true;
        }
        return false;
    }
}

/// <summary>"You gain N life. If a creature died this turn, you gain M life instead." (Life Goes On):
/// the replacement is decided as the spell resolves from this turn's death fact.</summary>
internal sealed class MorbidLifeGainInsteadEffect(int baseline, int instead) : EffectComponent
{
    internal int Baseline { get; } = baseline;
    internal int Instead { get; } = instead;
    public override string Id => $"morbid-life-gain:{Baseline}:{Instead}";
    public override string Describe() => $"gain {Baseline} life ({Instead} instead if a creature died this turn)";

    public override void Resolve(EffectContext context)
    {
        var amount = TragicSlipEffect.CreatureDiedThisTurn(context.State) ? Instead : Baseline;
        if (amount > 0) context.Runtime.GainLife(context.Controller, amount);
    }
}
