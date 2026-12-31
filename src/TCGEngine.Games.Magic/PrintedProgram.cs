// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Binds an ability on the stack to the card it is printed on, whatever head it has.
/// </summary>
/// <remarks>
/// A question asked while an ability resolves is checked against its source before the answer counts. The readers admit a
/// scry or a library search under any head they can read ("Whenever a green creature enters the battlefield under your
/// control, scry 1."), so that check may not keep a list of heads of its own: a head missing from it left the player with a
/// question every answer to was refused, and the match stood still. An ability id starts with the id of the definition that
/// registered it, and its text is the printed sentence, which is all the binding needs.
/// </remarks>
internal static class PrintedProgram
{
    private const string ReflexiveHead = "When you do, ";

    /// <summary>Whether <paramref name="ability"/> is registered by <paramref name="definition"/> and printed on it.</summary>
    internal static bool IsOf(CardDefinition definition, ICardAbility ability)
    {
        if (ability.Id.Length <= definition.Id.Length || ability.Id[definition.Id.Length] != ':'
            || !ability.Id.StartsWith(definition.Id, StringComparison.Ordinal))
            return false;
        // The chosen mode of a modal trigger carries the whole trigger's text and the number of the mode.
        if (ability is TriggeredAbility mode && OracleInterpreter.IsModalTriggerMode(mode))
            return OracleInterpreter.SupportsModalTriggerMode(definition, mode);
        var sentence = ability.Text;
        // The reader writes the head of a reflexive trigger itself (ReflexiveTriggerEffect.For); the card may print another.
        if (ReflexiveTriggerEffect.IsReflexive(ability) && sentence.StartsWith(ReflexiveHead, StringComparison.Ordinal))
            sentence = sentence[ReflexiveHead.Length..];
        if (sentence.Length > 0 && definition.OracleText.Contains(sentence, StringComparison.OrdinalIgnoreCase)) return true;
        // An Adventure is printed in the card's other frame and registered under the card's own id (CR 715.2).
        if (sentence.Length > 0 && ability.Id == definition.Id + ":adventure"
            && Adventure.FaceOf(definition)?.OracleText.Contains(sentence, StringComparison.OrdinalIgnoreCase) == true) return true;
        // "Whenever ~ attacks or blocks, scry 2." is read as two triggers with a head of their own each; the instruction stays.
        var body = sentence.IndexOf(", ", StringComparison.Ordinal) is > 0 and var comma ? sentence[(comma + 2)..] : string.Empty;
        return ability is TriggeredAbility && body.Length > 0 && definition.OracleText.Contains(body, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The definition that registered <paramref name="ability"/>, for a source that is gone or no longer the card it was when
    /// the ability was put on the stack: the ability exists independently of its source (CR 113.7a).
    /// </summary>
    internal static CardDefinition? DefinitionOf(MatchState state, ICardAbility ability)
    {
        for (var end = ability.Id.LastIndexOf(':'); end > 0; end = ability.Id.LastIndexOf(':', end - 1))
            if (state.Cards.TryGetDefinition(ability.Id[..end], out var definition))
                return definition;
        return null;
    }
}
