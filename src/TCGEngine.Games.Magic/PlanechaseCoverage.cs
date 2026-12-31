// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// What the rules run of each implemented plane and phenomenon, as the printed sentences themselves, so a test
/// can hold them against the card's Oracle text line by line.
/// </summary>
/// <remarks>
/// A card is in <see cref="MagicPlanechase.Implemented"/> only when every line of its Oracle text is one of these
/// sentences: a static ability (CR 311.4) or a triggered ability (CR 311.7, 312.5, 901.11) written from that
/// exact sentence. A line nobody implemented would show up here as a missing sentence.
/// </remarks>
public static class PlanechaseCoverage
{
    /// <summary>The distinct printed sentences of <paramref name="card"/> the rules implement; empty for an unknown card.</summary>
    public static IReadOnlyList<string> ImplementedSentences(string card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return PlanechaseRules.StaticTexts.GetValueOrDefault(card, [])
            .Concat(PlanechaseRules.AllAbilities.Where(ability => ability.Card == card).Select(ability => ability.Text))
            .Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>The text of the inherent planeswalking ability (CR 901.8), which has no card.</summary>
    public static string PlaneswalkingAbilityText => PlanechaseRules.Planeswalking.Text;
}
