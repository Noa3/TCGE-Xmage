// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Splice (CR 702.47): "As you cast an Arcane spell, you may reveal this card from your hand and pay
/// its splice cost. If you do, add this card's effects to that spell." The revealed card stays in
/// hand; its cost is announced with the cast (a magic.splice:&lt;card&gt; mode) and its untargeted
/// program's effects run after the spell's own at resolution (MagicCardPool.SpellEffectsFor).
/// Spliced programs that name targets or ask questions are not offered: the combined spell has no
/// slots for their targets in this engine. Non-mana splice costs (sacrifice, exile from graveyard,
/// an opponent gains life) keep the line out of the spell text but are not offered either.
/// </summary>
internal static partial class Splice
{
    internal const string ChoicePrefix = "magic.splice:";

    internal sealed record SpliceCost(bool OntoArcane, MagicMana.ManaCost Cost);

    [GeneratedRegex(@"\ASplice onto (?<onto>Arcane|arcane|instant or sorcery)(?<cost>(?:\s*\{\d{1,2}\}|\s*\{[WUBRGC]\})+)?(?:\s*(?:<i>.*</i>|\(.*\)))?\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>Any splice keyword line, mana cost or not (the non-mana costs are stripped from the
    /// spell text but never offered; see the class note).</summary>
    internal static bool IsLine(string line) => line.Trim().StartsWith("Splice onto ", StringComparison.OrdinalIgnoreCase);

    internal static SpliceCost? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match || !match.Groups["cost"].Success) continue;
            var generic = 0;
            var colors = new List<MagicColors>();
            foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRGC])\}"))
            {
                var text = symbol.Groups[1].Value;
                if (char.IsDigit(text[0])) generic += int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
                else if (text[0] != 'C') colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                    'R' => MagicColors.Red, _ => MagicColors.Green,
                });
                else generic++;
            }
            return new SpliceCost(match.Groups["onto"].Value.Equals("Arcane", StringComparison.OrdinalIgnoreCase)
                && !match.Groups["onto"].Value.Contains("instant", StringComparison.OrdinalIgnoreCase),
                new MagicMana.ManaCost(generic, colors));
        }
        return null;
    }

    internal static string ChoiceFor(CardInstanceId card) =>
        ChoicePrefix + card.Value.ToString(CultureInfo.InvariantCulture);

    internal static bool TryChosen(IReadOnlyList<string>? choices, out CardInstanceId card)
    {
        card = default;
        if (choices is null) return false;
        var chosen = choices.FirstOrDefault(choice => choice.StartsWith(ChoicePrefix, StringComparison.Ordinal));
        return chosen is not null
            && long.TryParse(chosen.AsSpan(ChoicePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && chosen == ChoicePrefix + id.ToString(CultureInfo.InvariantCulture)
            && (card = new CardInstanceId(id)) is { Value: > 0 };
    }

    private static bool OntoMatches(SpliceCost splice, CardDefinition spell) =>
        splice.OntoArcane
            ? spell.Types.Contains("Arcane", StringComparer.Ordinal)
            : spell.HasType(MagicCardTypes.Instant) || spell.HasType(MagicCardTypes.Sorcery);

    /// <summary>Whether the spliced card's untargeted program can join this spell (see the class note).</summary>
    internal static bool CanSplice(MatchState state, CardInstance spellCard, CardDefinition spellDefinition,
        PlayerId payer, CardInstanceId spliceCardId, MagicCardPool pool)
    {
        if (spellCard.Zone.Kind != ZoneKind.Hand || spellCard.Controller != payer || spliceCardId == spellCard.Id) return false;
        if (state.Cards.TryGet(spliceCardId) is not { Zone.Kind: ZoneKind.Hand } spliced || spliced.Controller != payer) return false;
        var splicedDefinition = state.Cards.GetDefinition(spliceCardId);
        if (Of(splicedDefinition) is not { } splice || !OntoMatches(splice, spellDefinition)) return false;
        return pool.SpellEntryOf(splicedDefinition.Id) is { Targets.Count: 0 } program
            && program.Effects.Count > 0
            && !program.Effects.Any(effect => effect is AnnouncedXProgramEffect or ResolutionChoiceEffect or OptionalTriggerEffect);
    }

    /// <summary>Every hand card that can be spliced onto this spell right now.</summary>
    internal static IEnumerable<CardInstanceId> Candidates(MatchState state, MagicCardPool pool,
        CardInstance spellCard, CardDefinition spellDefinition, PlayerId payer) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, payer)).Order
            .Where(id => id != spellCard.Id && CanSplice(state, spellCard, spellDefinition, payer, id, pool));
}
