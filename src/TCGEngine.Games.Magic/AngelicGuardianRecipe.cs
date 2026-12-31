// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AngelicGuardianRecipe
{
    internal const string Name = "Angelic Guardian";
    private const string Text = "Whenever one or more creatures you control attack, they gain indestructible until end of turn.";
    private const string Oracle = "Flying$" + Text;
    private const string Suffix = ":declared-attack-protection";
    private const string Cost = "{4}{W}{W}";

    private static bool Matches(string id, string? edition, string? number, string? cost, string text, IReadOnlyList<string> types) =>
        ((edition, number) is ("Core Set 2020", "302") or ("Arena Beginner Set", "2"))
        && id == "angelic-guardian|" + XmageCard.Slug(edition!) && cost == Cost && text == Oracle
        && types is [MagicCardTypes.Creature, "Angel"];

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card is { Power: "5", Toughness: "5", Loyalty: null, Rules: ["Flying", Text] }
        && Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText, card.Types)
        ? new([new TriggeredAbility(card.Id + Suffix, Name + " — protect attackers", TriggerType.OnAttacks,
            [], [], [new ProtectDeclaredAttackersEffect()], Text, [new ControlledAttackDeclaration()])], [], [MagicKeywords.Flying])
        : new([], [card.OracleText], []);

    internal static string? TriggerSource(ICardAbility ability) =>
        ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => card.Name == Name
        && Matches(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText, card.Types)
        && card.RulesText == Oracle && card.Keywords is [MagicKeywords.Flying] && card.ManaValue == 4
        && card.Stats is { Power: 5, Toughness: 5, Extra.Count: 0 }
        && ability.Id == card.Id + Suffix && ability.Text == Text
        && ability is { Trigger: TriggerType.OnAttacks, Step: "", NeedsOnBattlefield: true,
            Costs.Count: 0, Targets.Count: 0, Conditions: [ControlledAttackDeclaration], Effects: [ProtectDeclaredAttackersEffect { Recipients: null }] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetManaCost(card) is { Value: 4, Colors: [MagicColors.White, MagicColors.White] }
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;

    private sealed class ControlledAttackDeclaration : IEventAwareCondition
    {
        public string Describe() => "One or more creatures you control are declared as attackers.";
        public bool IsMet(EffectContext ctx) => false;

        public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> attackers) => attackers.Count != 0
            && ctx.State.PhaseContext is MagicCombatContext combat && combat.AttackingPlayer == ctx.Controller;
    }

    internal sealed class ProtectDeclaredAttackersEffect(IReadOnlyList<CardInstanceId>? recipients = null) : EffectComponent
    {
        internal IReadOnlyList<CardInstanceId>? Recipients { get; } = recipients;
        public override string Id => "protect-declared-attackers";
        public override string Describe() => "The declared attackers gain indestructible until end of turn.";

        public override void Resolve(EffectContext ctx)
        {
            if (Recipients is null)
                throw new InvalidOperationException("Attack protection requires the bound declaration.");
            foreach (var id in Recipients)
                if (ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } attacker
                    && GrantKeywordUntilEndOfTurnEffect.TryGrant(attacker, MagicKeywords.Indestructible, ctx.State.TurnNumber))
                    ctx.Log($"{MagicCardNames.Name(ctx, attacker)} ({id}) gains indestructible until end of turn.");
        }
    }
}
