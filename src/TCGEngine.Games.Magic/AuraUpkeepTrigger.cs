// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of the upkeep of enchanted creature's controller, ~ deals N damage to that player." and its kin (Aura
/// upkeep triggers, CR 503.1): the trigger checks every upkeep that the enchanted permanent's controller is the active player,
/// and "that player" is that active player (the event witness, as for each player's upkeep).
/// </summary>
internal static partial class AuraUpkeepTrigger
{
    [GeneratedRegex(@"\AAt the beginning of the upkeep of enchanted (?:creature|artifact|land|enchantment|permanent)'s controller, ",
        RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    // "put a -1/-1 counter on that creature." (Unstable Mutation; Essence Flare prints -0/-1,
    // which StatCounterBonus reads as a toughness-only counter).
    [GeneratedRegex(@"\Aput a (?<counter>[+-]\d+/[+-]\d+) counter on that creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterBody();

    // "that player may pay any amount of mana. Power Leak deals 2 damage to that player.
    // Prevent X of that damage, where X is the amount of mana that player paid this way."
    [GeneratedRegex(@"\Athat player may pay any amount of mana\. (?<who>.+?) deals (?<n>\d+) damage to that player\. Prevent X of that damage, where X is the amount of mana that player paid this way\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PowerLeakBody();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var line = text.Trim();
        if (!card.Types.Contains("Aura", StringComparer.Ordinal) || Head().Match(line) is not { Success: true } head) return null;
        var body = line[head.Length..];
        IReadOnlyList<IEffect> effects;
        if (CounterBody().Match(body) is { Success: true } counter)
            effects = [new AddCounterToEnchantedEffect(counter.Groups["counter"].Value)];
        else if (PowerLeakBody().Match(body) is { Success: true } leak
            && (leak.Groups["who"].Value == card.Name
                || card.Name.Contains(',') && leak.Groups["who"].Value == card.Name[..card.Name.IndexOf(',')])
            && int.TryParse(leak.Groups["n"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var leakDamage))
            effects = [new PowerLeakAmountEffect(leakDamage)];
        else if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } exact
            && !ExactTriggerBody.HasUnanswerableScry(exact))
            effects = exact;
        else return null;
        return new TriggeredAbility($"{card.Id}:trigger{index}", "Upkeep of enchanted permanent's controller", TriggerType.OnTurnStart,
            [], [], effects, line, [new EnchantedControllerUpkeepCondition()], needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep));
    }

    internal static bool Is(ICardAbility ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnTurnStart, Conditions: [EnchantedControllerUpkeepCondition] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep), Targets.Count: 0, Costs.Count: 0,
            Conditions: [EnchantedControllerUpkeepCondition] }
        && Head().Match(ability.Text) is { Success: true } head
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && (ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            || CounterBody().Match(ability.Text[head.Length..]) is { Success: true } counter
                && ability.Effects is [AddCounterToEnchantedEffect effect] && effect.CounterType == counter.Groups["counter"].Value
            || PowerLeakBody().Match(ability.Text[head.Length..]) is { Success: true } leak
                && leak.Groups["who"].Value == definition.Name
                && ability.Effects is [PowerLeakAmountEffect leakEffect]
                && int.TryParse(leak.Groups["n"].Value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var leakDamage)
                && leakEffect.Damage == leakDamage)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
}

/// <summary>"put a -1/-1 counter on that creature" in an Aura's upkeep trigger
/// (Essence Flare, Unstable Mutation): put the counter on the enchanted creature.</summary>
internal sealed class AddCounterToEnchantedEffect(string counterType) : EffectComponent
{
    internal string CounterType { get; } = counterType;

    public override string Id => $"enchanted-counter:{CounterType}";
    public override string Describe() => $"put a {CounterType} counter on the enchanted creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield })
            context.Runtime.AddCounter(host, CounterType, 1);
    }
}

/// <summary>The source Aura is attached to a permanent whose controller is the active player.</summary>
internal sealed class EnchantedControllerUpkeepCondition : IEventPlayerCondition
{
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
        && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } enchanted
        && context.State.IsActivePlayer(enchanted.Controller);

    public string Describe() => "it is the upkeep of the enchanted permanent's controller";
}
