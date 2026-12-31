// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Dragon creatures get +1/+1 until end of turn." (Bladewing the Risen) and "All Zombies gain
/// menace until end of turn." (Lord of the Accursed): every creature of the subtype everywhere
/// receives the pump and/or keywords until end of turn — a snapshot group chosen at resolution
/// (CR 611.2c), unlike the controller-scoped ModifyControlledCreatureStatsEffect.
/// </summary>
internal sealed class GlobalSubtypeTeamEffect(string subtype, int power, int toughness, IReadOnlyList<string> keywords) : EffectComponent
{
    internal string Subtype { get; } = subtype;
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal IReadOnlyList<string> Keywords { get; } = keywords;

    public override string Id => $"subtype-team:{Subtype}:{Power}:{Toughness}:{string.Join("+", Keywords)}";
    public override string Describe() => $"{Subtype} creatures"
        + (Power != 0 || Toughness != 0 ? $" get {Power:+#;-#;0}/{Toughness:+#;-#;0}" : "")
        + (Keywords.Count == 0 ? "" : (Power != 0 || Toughness != 0 ? " and gain " : " gain ") + string.Join(" and ", Keywords))
        + " until end of turn";

    public override void Resolve(EffectContext context)
    {
        var recipients = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && CountSubtypePermanents.MatchesSubtype(card, context.State.Cards.GetDefinition(card.Id), Subtype, context.State))
            .ToArray();
        var source = context.Resolution.Source.IsValid ? context.Resolution.Source.ToString() : "effect";
        foreach (var creature in recipients)
        {
            if (Power != 0)
                context.Runtime.AddCounterModifier(creature.Id, new StatModifier("power", Power, source, context.State.TurnNumber));
            if (Toughness != 0)
                context.Runtime.AddCounterModifier(creature.Id, new StatModifier("toughness", Toughness, source, context.State.TurnNumber));
            foreach (var keyword in Keywords)
                GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, keyword, context.State.TurnNumber);
        }
        context.Log($"Applied a temporary {Subtype} creature-group effect to {recipients.Length} permanent(s).");
    }
}
