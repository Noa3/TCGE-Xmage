// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Object-local, turn-bound prevention of combat damage to and from one creature.</summary>
public sealed class PreventCombatDamageToAndByTargetEffect : EffectComponent
{
    internal const string Kind = "magic:prevent_combat_damage_to_and_by";
    public override string Id => "prevent_combat_damage_to_and_by_target";
    public override string Describe() => "prevent all combat damage to and by target until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null || target.Zone.Kind != ZoneKind.Battlefield) return;
        // Do not use the generic numeric shield: it also prevents noncombat damage and is spent.
        if (!target.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == ctx.State.TurnNumber))
            target.TurnBound.Add(new TurnBoundEffect(Kind, null, ctx.State.TurnNumber));
        ctx.Log("Combat damage to and by the chosen creature is prevented this turn.");
    }

    internal static bool Applies(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { } card && card.Zone.Kind == ZoneKind.Battlefield
        && (card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn is { } turn && turn >= state.TurnNumber)
            || HasStaticPrevention(state, card));

    /// <summary>
    /// "Prevent all combat damage that would be dealt to and dealt by ~." (Fog Bank) on the face-up permanent itself, or
    /// "... by enchanted creature." (Gaseous Form) on an Aura attached to it: a static prevention (CR 615.1).
    /// </summary>
    private static bool HasStaticPrevention(MatchState state, CardInstance card) =>
        !card.IsFaceDown && MagicRules.HasPrintedAbilities(card) && IsSelfLine(state.Cards.GetDefinition(card.Id))
        || state.Battlefields.Any(aura => aura.AttachedTo == card.Id && aura.Id != card.Id && !aura.IsFaceDown
            && IsEnchantedLine(state.Cards.GetDefinition(aura.Id)) && AuraAttachment.HasLegalHost(state, aura));

    internal static bool IsSelfLine(CardDefinition definition) =>
        definition.OracleText.Contains("Prevent all combat damage that would be dealt to and dealt by ", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(field => IsStaticLine(field, definition.Name) == false);

    internal static bool IsEnchantedLine(CardDefinition definition) =>
        AuraAttachment.IsAura(definition)
        && definition.OracleText.Split('$').Any(field => IsStaticLine(field, definition.Name) == true);

    /// <summary>The static line: false for the permanent itself, true for "enchanted creature", null otherwise.</summary>
    internal static bool? IsStaticLine(string field, string name)
    {
        const string head = "Prevent all combat damage that would be dealt to and dealt by ";
        var text = field.Trim();
        if (!text.StartsWith(head, StringComparison.Ordinal) || !text.EndsWith('.')) return null;
        var who = text[head.Length..^1];
        return who == "enchanted creature" ? true
            : who == name || who is "this creature" || name.Contains(',') && who == name[..name.IndexOf(',')] ? false : null;
    }
}
