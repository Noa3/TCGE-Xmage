// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Kicker—Sacrifice a creature. Target creature gets -2/-2 until end of turn. If this spell was
/// kicked, that creature gets -5/-5 until end of turn instead." (Vicious Offering; the Final
/// Flourish family sacrifices "an artifact or creature" for a -6/-6 instead amount): the kicker
/// cost is a sacrificed permanent (chosen cost card), not mana - offers announce it beside the
/// plain cast (MagicRules.WithKickedOffers), SpellCostFor adds no mana for it, and the sacrifice
/// is paid in PayCastingCardCosts.
/// </summary>
internal static partial class ViciousOffering
{
    [GeneratedRegex(@"\AKicker(?:—|–|--|-)\s*Sacrifice (?<what>a creature|an artifact or creature)\.", RegexOptions.CultureInvariant)]
    private static partial Regex KickerLine();

    [GeneratedRegex(@"If this spell was kicked, that creature gets (?<p>-\d+)/(?<t>-\d+) until end of turn instead\.", RegexOptions.CultureInvariant)]
    private static partial Regex InsteadSentence();

    [GeneratedRegex(@"\AKicker(?:—|–|--|-)\s*Sacrifice (?:a creature|an artifact or creature)\. Target creature gets (?<bp>-\d+)/(?<bt>-\d+) until end of turn\. If this spell was kicked, that creature gets (?<kp>-\d+)/(?<kt>-\d+) until end of turn instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PumpSentence();

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => KickerLine().IsMatch(field.Trim()))
        && InsteadSentence().IsMatch(definition.OracleText);

    internal static bool IsLine(string line) => KickerLine().IsMatch(line.Trim());

    /// <summary>The base and kicked pump amounts of the whole printed program, or null.</summary>
    internal static (int PlainP, int PlainT, int KickedP, int KickedT)? ReadPump(string programText) =>
        PumpSentence().Match(programText) is { Success: true } match
            ? (int.Parse(match.Groups["bp"].Value, CultureInfo.InvariantCulture),
               int.Parse(match.Groups["bt"].Value, CultureInfo.InvariantCulture),
               int.Parse(match.Groups["kp"].Value, CultureInfo.InvariantCulture),
               int.Parse(match.Groups["kt"].Value, CultureInfo.InvariantCulture))
            : null;

    /// <summary>Whether the kicker sacrifices "an artifact or creature" (creatures alone otherwise).</summary>
    internal static bool AllowsArtifacts(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(field => KickerLine().Match(field.Trim()))
            .Any(match => match.Success && match.Groups["what"].Value.StartsWith("an artifact", StringComparison.Ordinal));

    internal static string SacrificeErrorText(CardDefinition definition) =>
        AllowsArtifacts(definition)
            ? "Sacrifice an artifact or creature you control as the kicker cost."
            : "Sacrifice a creature you control as the kicker cost.";

    /// <summary>Every permanent the player controls that can be sacrificed for the kicker.</summary>
    internal static IReadOnlyList<CardInstanceId> Eligible(MatchState state, PlayerId player, CardInstanceId source, CardDefinition definition)
    {
        var artifacts = AllowsArtifacts(definition);
        return state.Battlefields.Where(card => card.Controller == player && card.Id != source
            && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                || (artifacts && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact))))
            .Select(card => card.Id).ToArray();
    }
}

public sealed partial class MagicRules
{
    private string? ViciousKickerError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        return chosen.Count == 1 && ViciousOffering.Eligible(state, player, source, definition).Contains(chosen[0])
            ? null : ViciousOffering.SacrificeErrorText(definition);
    }
}

/// <summary>The kicked amount replaces the base amount (Vicious Offering).</summary>
internal sealed class KickedInsteadPumpEffect(int plainPower, int plainToughness, int kickedPower, int kickedToughness) : EffectComponent
{
    public override string Id => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"kicked-instead-pump:{plainPower:+#;-#;0}/{plainToughness:+#;-#;0}:{kickedPower:+#;-#;0}/{kickedToughness:+#;-#;0}");
    public override string Describe() => $"target creature gets {plainPower:+#;-#;0}/{plainToughness:+#;-#;0} until end of turn ({kickedPower:+#;-#;0}/{kickedToughness:+#;-#;0} instead if kicked)";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target) return;
        var kicked = Kicker.IsKicked(ctx.Resolution.ChosenModes);
        new ModifyStatsEffect(kicked ? kickedPower : plainPower, kicked ? kickedToughness : plainToughness, "until end of turn").ApplyTo(ctx, target);
    }
}
