// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you control a commander, you may cast this spell without paying its mana cost" - CR 607.2.
/// </summary>
/// <remarks>
/// <para>
/// Printed on eleven cards in the test collection - Deflecting Swat, Obscuring Haze, Flawless
/// Maneuver and their kin - and every one of them has its effect sentence <i>behind</i> the
/// condition, in the next "$" field. The condition is not decoration: the sentence walk stops as
/// soon as a pattern matches nothing, so a card that starts with a cost clause never reaches its
/// effect, and Deflecting Swat was a card that did nothing and cost two.
/// </para>
/// <para>
/// <b>Why this is a condition and not a cost reduction.</b> The rule is about paying, and paying
/// happens when the spell is cast. This object holds the condition, not the waiver. The waiver
/// belongs to <c>MagicRules.Validate</c>, which asks the question at the moment the cost is charged
/// - and asking it twice, once here and once there, produces a card that can disagree with itself
/// between casting and resolution. A card that stops being free because a commander left the
/// battlefield in between is a card with two answers to one question.
/// </para>
/// <para>
/// The condition text is kept. The reader refuses every card whose condition is another one ("you control a dragon"), so no
/// card costs full mana while it is read as if it did not.
/// </para>
/// </remarks>
public sealed class CommanderFreeCastCondition : EffectComponent
{
    public CommanderFreeCastCondition(string condition) =>
        Condition = condition;

    /// <summary>The printed condition, e.g. "you control a commander".</summary>
    public string Condition { get; }

    public override string Id => $"commander_free_cast:{Condition}";

    public override string Describe() =>
        $"cast without paying its mana cost if {Condition}";

    /// <summary>Does nothing, on purpose, and says so in the log.</summary>
    /// <remarks>
    /// <para>
    /// This object is a condition, not an instruction. It has no effect at resolution time, because
    /// the thing it describes happened at cast time or not at all - the caster either paid or did
    /// not. Resolving it a second time would be the card checking a question it already answered.
    /// </para>
    /// <para>
    /// The log line is not noise. A card that is in this list and does nothing when it resolves is
    /// exactly what a reviewer needs to see: without the line, the effect list would show an entry
    /// with no explanation, and the next person would look for the missing rule.
    /// </para>
    /// </remarks>
    public override void Resolve(EffectContext ctx) =>
        ctx.Log($"Free-cast condition noted: {Condition} (decided when the cost was paid).");

    /// <summary>Whether the caster satisfies this condition right now.</summary>
    public bool IsSatisfied(MatchState state, PlayerId caster) =>
        Matches(state, caster, Condition);

    /// <summary>
    /// "you control a commander": any player's designated commander (CR 903.3) on the battlefield under the caster's control -
    /// "a commander", not "your commander". An ordinary creature is none. Any other condition is not answered here: false.
    /// </summary>
    public static bool Matches(MatchState state, PlayerId caster, string condition)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Equals(ControlsACommander, StringComparison.OrdinalIgnoreCase)
            && state.TurnOrder.SelectMany(player => CommanderManaIdentity.CommanderCards(state, player)).Any(id =>
                state.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == caster);
    }

    internal const string ControlsACommander = "you control a commander";
}

/// <summary>
/// The announced cast without the mana cost (CR 118.9): an alternative cost of {0}, offered beside the ordinary cast. Taxes and
/// additional costs are still added to it (CR 118.9d), and the condition counts only as the spell is cast.
/// </summary>
internal static class CommanderFreeCast
{
    internal const string Choice = "magic.commander-free";
    private const string Line = "If you control a commander, you may cast this spell without paying its mana cost.";

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static bool Has(CardDefinition definition) => definition.OracleText.Contains(Line, StringComparison.OrdinalIgnoreCase);

    internal static bool IsOpen(MatchState state, PlayerId caster, CardDefinition definition) =>
        Has(definition) && CommanderFreeCastCondition.Matches(state, caster, CommanderFreeCastCondition.ControlsACommander);
}
