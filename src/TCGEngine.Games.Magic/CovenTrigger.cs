// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Coven combat triggers (Innistrad: Midnight Hunt): "Coven — At the beginning of combat on
/// your turn, if you control three or more creatures with different powers, &lt;tail&gt;."
/// The stored text drops the "Coven —" ability word so step collection reads "beginning of
/// combat on your turn" as the controller's own turn; the different-powers clause is an
/// intervening-if gate on the effects.
/// </summary>
internal static partial class CovenTrigger
{
    internal const string ConditionText = "you control three or more creatures with different powers";
    internal const string LowPowerUnblockableKind = "coven:cant-be-blocked-by-power-2-or-less";

    [GeneratedRegex(@"\ACoven (?:—|--|-) At the beginning of combat on your turn, if you control three or more creatures with different powers, (?<tail>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\A(?<who>.+?) gains (?<kw>flying|trample|lifelink|haste|vigilance|first strike|double strike|deathtouch|reach|menace|indestructible|hexproof) until end of turn\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SelfKeywordGain();

    [GeneratedRegex(@"\A(?<who>.+?) can't be blocked by creatures with power 2 or less this turn\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex LowPowerUnblockable();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var line = text.Trim();
        if (Line().Match(line) is not { Success: true } match) return null;
        if (ReadTail(match.Groups["tail"].Value, card.Name) is not { Count: > 0 } tail) return null;
        if (InterveningIfGate.Read(ConditionText, card.Name) is not { } gate) return null;
        return new TriggeredAbility($"{card.Id}:trigger{index}", "Coven", TriggerType.OnCombatDamageDealt,
            [], [], [gate, .. tail], AbilityWords.Strip(line),
            [], needsOnBattlefield: true, step: nameof(MagicPhase.Combat));
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnCombatDamageDealt, Step: nameof(MagicPhase.Combat), Targets.Count: 0, Costs.Count: 0 }
            || ability.Effects.Count < 2
            || ability.Effects[0] is not InterveningIfGate { Condition: ConditionText }) return false;
        var tail = ability.Effects.Skip(1).ToArray();
        return definition.OracleText.Split('$').Select(field => field.Trim()).Any(field =>
            Line().Match(field) is { Success: true } match
            && AbilityWords.Strip(field) == ability.Text
            && ReadTail(match.Groups["tail"].Value, definition.Name) is { Count: > 0 } expected
            && tail.Select(effect => effect.Id).SequenceEqual(expected.Select(effect => effect.Id)));
    }

    /// <summary>Whether the player controls at least three creatures with different powers (current powers).</summary>
    internal static bool Holds(MatchState state, PlayerId player) =>
        state.Battlefields
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => MagicRules.PowerOf(state, card))
            .Distinct()
            .Count() >= 3;

    /// <summary>The tail sentence after the coven clause. Targeted tails (Duelcraft Trainer) stay unread.</summary>
    internal static IReadOnlyList<IEffect>? ReadTail(string tail, string cardName)
    {
        var body = tail.Trim();
        if (body.StartsWith("target ", StringComparison.Ordinal)) return null;
        if (LowPowerUnblockable().Match(body) is { Success: true } lowPower && IsSelf(lowPower.Groups["who"].Value, cardName))
            return [new SourceTurnRestrictionEffect(LowPowerUnblockableKind,
                "this permanent can't be blocked by creatures with power 2 or less this turn")];
        if (SelfKeywordGain().Match(body) is { Success: true } gain && IsSelf(gain.Groups["who"].Value, cardName))
            return [new GrantSourceKeywordEffect(KeywordOf(gain.Groups["kw"].Value))];
        return ExactTriggerBody.Read(body, cardName) is { Count: > 0 } exact ? exact : null;
    }

    private static string KeywordOf(string word) => word switch
    {
        "flying" => MagicKeywords.Flying,
        "trample" => MagicKeywords.Trample,
        "lifelink" => MagicKeywords.Lifelink,
        "haste" => MagicKeywords.Haste,
        "vigilance" => MagicKeywords.Vigilance,
        "first strike" => MagicKeywords.FirstStrike,
        "double strike" => MagicKeywords.DoubleStrike,
        "deathtouch" => MagicKeywords.Deathtouch,
        "reach" => MagicKeywords.Reach,
        "menace" => MagicKeywords.Menace,
        "indestructible" => MagicKeywords.Indestructible,
        "hexproof" => MagicKeywords.Hexproof,
        _ => word,
    };

    private static bool IsSelf(string named, string cardName) =>
        named == cardName
        || cardName.IndexOf(',') is var comma && comma > 0 && cardName[..comma] == named;
}
