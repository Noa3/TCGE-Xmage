// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature you control attacks alone, &lt;body about it&gt;" (CR 506.5): collected when attackers are declared with
/// exactly one attacker; that creature is the event's object (EventController.Object), which "it" / "that creature" names.
/// </summary>
internal static partial class AttacksAloneTriggers
{
    private const string Head = "Whenever a creature you control attacks alone, ";

    [GeneratedRegex(@"\A(?:it|that creature) (?:gets (?<p>[+-]\d+)/(?<t>[+-]\d+)(?: and gains (?<kw>[a-z ,]+?))?|gains (?<kw2>[a-z ,]+?)) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectPump();

    [GeneratedRegex(@"\A(?:its|that creature's) controller loses (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectControllerLosesLife();

    [GeneratedRegex(@"\A(?:it|that creature) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn for each other attacking creature that shares a creature type with it\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectSharedTypePump();

    [GeneratedRegex(@"\A(?:it|that creature) deals (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) damage to each opponent\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectDamageEachOpponent();

    private static IReadOnlyList<string>? ParseKeywords(string list)
    {
        var parsed = new List<string>();
        foreach (var part in list.Split(','))
            foreach (var piece in part.Split(new[] { " and " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = piece.Trim().TrimEnd('.').Trim();
                if (word.StartsWith("and ", StringComparison.OrdinalIgnoreCase)) word = word["and ".Length..].Trim();
                if (word.Length == 0) continue;
                if (OracleInterpreter.ReadKeywords.KeywordFor(word) is not { } keyword || !SourceSelfBody.IsGrantable(keyword)
                    || parsed.Contains(keyword, StringComparer.OrdinalIgnoreCase)) return null;
                parsed.Add(keyword);
            }
        return parsed.Count > 0 ? parsed : null;
    }

    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) \+1/\+1 counters? on (?:it|that creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectCounter();

    internal static IReadOnlyList<IEffect>? ObjectBody(string body)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (!text.EndsWith('.')) return null;
        text = text[..^1];
        if (ObjectCounter().Match(text) is { Success: true } counter)
            return [new EventObjectCounterEffect(ObjectCount(counter.Groups["n"].Value))];
        if (text is "untap it" or "untap that creature") return [new EventObjectUntapEffect()];
        if (ObjectControllerLosesLife().Match(text) is { Success: true } loses)
            return [new EventObjectControllerLoseLifeEffect(ObjectCount(loses.Groups["n"].Value))];
        if (ObjectSharedTypePump().Match(text) is { Success: true } shared
            && int.TryParse(shared.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var sharedPower)
            && int.TryParse(shared.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var sharedToughness))
            return [new EventObjectSharedTypePumpEffect(sharedPower, sharedToughness)];
        if (ObjectDamageEachOpponent().Match(text) is { Success: true } eachOpponent
            && ObjectCount(eachOpponent.Groups["n"].Value) is > 0 and < 100 and var eachAmount)
            return [new EventObjectDamageEachOpponentEffect(eachAmount)];
        if (ObjectPump().Match(text) is not { Success: true } match) return null;
        var list = match.Groups["kw"].Success ? match.Groups["kw"].Value : match.Groups["kw2"].Success ? match.Groups["kw2"].Value : null;
        IReadOnlyList<string> keywords = [];
        if (list is not null && ParseKeywords(list) is not { Count: > 0 } parsed) return null;
        if (list is not null) keywords = ParseKeywords(list)!;
        var power = match.Groups["p"].Success ? int.Parse(match.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0;
        var toughness = match.Groups["t"].Success ? int.Parse(match.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0;
        return power == 0 && toughness == 0 && keywords.Count == 0 ? null : [new EventObjectPumpEffect(power, toughness, keywords)];
    }

    internal static int ObjectCount(string word) => word switch
    {
        "a" or "an" or "one" => 1,
        "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ? amount : 0,
    };

    [GeneratedRegex(@"\AWhenever (?<who>[^,]+?) attacks alone, ", RegexOptions.CultureInvariant)]
    private static partial Regex AnyHead();

    // "a creature you control" (any), the card itself ("~" / "this creature"), or "a <subject> you control" (PermanentSubject).
    private static AttacksAloneCondition? ConditionFor(string who, string name) => who switch
    {
        "a creature you control" => new AttacksAloneCondition(),
        "this creature" => new AttacksAloneCondition(self: true),
        _ when who == name || name.Contains(',') && who == name[..name.IndexOf(',')] => new AttacksAloneCondition(self: true),
        _ when who.StartsWith("a ", StringComparison.Ordinal) && who.EndsWith(" you control", StringComparison.Ordinal)
            && PermanentSubject.Read(who[2..]) is not null => new AttacksAloneCondition(subject: who[2..]),
        _ => null,
    };

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (AnyHead().Match(text) is not { Success: true } head || ConditionFor(head.Groups["who"].Value, card.Name) is not { } condition)
            return null;
        var body = text[head.Length..];
        var conditions = new List<ICondition> { condition };
        const string firstCombat = "if it's the first combat phase of the turn, ";
        if (body.StartsWith(firstCombat, StringComparison.Ordinal))
        {
            conditions.Add(new FirstCombatPhaseCondition());
            body = body[firstCombat.Length..];
        }
        // "it" is the lone attacker (the event's object); other bodies are the exact clause list.
        // For another creature's attack, an exact body must not name the attacker ("it" would read as this permanent).
        var namesAttacker = !condition.Self && Regex.IsMatch(body, @"\b(?:it|its|that creature)\b", RegexOptions.IgnoreCase);
        IReadOnlyList<IEffect>? effects = ObjectBody(body);
        if (effects is null && body.StartsWith("untap that creature. ", StringComparison.Ordinal))
        {
            var rest = body["untap that creature. ".Length..];
            if (ExactTriggerBody.Read(rest, card.Name) is { Count: > 0 } restEffects && !restEffects.Any(ExactTriggerBody.IsQuestion))
                effects = [new EventObjectUntapEffect(), .. restEffects];
        }
        if (effects is null && !namesAttacker && ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } exact
            && (!exact.Any(ExactTriggerBody.IsQuestion)
                || ResolutionChoice.Trailing(exact) is not null && !ExactTriggerBody.HasUnanswerableScry(exact))) effects = exact;
        if (effects is not null)
            return new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacksAlone, [], [], effects, text,
                conditions, needsOnBattlefield: true, step: "");
        // "you may tap target creature." / "target opponent loses 1 life and you gain 1 life.": the target is chosen as the
        // trigger is put on the stack (TargetedTriggerBody); the lone attacker is not named by the sentence.
        if (!namesAttacker && TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacksAlone,
                [], [], [targeted], text, conditions, needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnAttacksAlone, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }) return false;
        AttacksAloneCondition? carried = ability.Conditions switch
        {
            [AttacksAloneCondition c] => c,
            [AttacksAloneCondition c, FirstCombatPhaseCondition] => c,
            _ => null,
        };
        if (carried is null) return false;
        if (Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is not { Conditions: { Count: > 0 } conds } again) return false;
        if (conds[0] is not AttacksAloneCondition expectedCondition) return false;
        if (expectedCondition.Self != carried.Self || expectedCondition.Subject != carried.Subject) return false;
        if (conds.Count != ability.Conditions.Count) return false;
        if (!conds.Skip(1).Zip(ability.Conditions.Skip(1)).All(pair => pair.First.GetType() == pair.Second.GetType())) return false;
        if (ability.Targets.Count > 0 && !TargetedTriggerBody.Supports(definition, ability)) return false;
        if (again.Targets.Count != ability.Targets.Count
            || !again.Targets.Zip(ability.Targets).All(pair => pair.First.GetType() == pair.Second.GetType()
                && pair.First.Describe() == pair.Second.Describe())) return false;
        return again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }
}

/// <summary>The lone attacker is controlled by this trigger's controller (and is its source, or matches the printed subject).</summary>
internal sealed class AttacksAloneCondition(bool self = false, string? subject = null) : IEventAwareCondition
{
    internal bool Self { get; } = self;
    internal string? Subject { get; } = subject;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Self ? "this creature attacked alone" : "a creature you control attacked alone";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var attacker]
        && context.State.Cards.TryGet(attacker) is { } card && card.Controller == context.Controller
        && (!Self || attacker == context.Resolution.Source)
        && (Subject is null || PermanentSubject.Read(Subject) is { } test && test(context.State, card, context.Controller));
}

/// <summary>"it / that creature gets +N/+N and/or gains &lt;keywords&gt; until end of turn" for the event's creature.</summary>
internal sealed class EventObjectPumpEffect(int power, int toughness, IReadOnlyList<string> keywords) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal IReadOnlyList<string> Keywords { get; } = keywords;
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"event-object-pump:{Power}/{Toughness}:{string.Join("+", Keywords)}");
    public override string Describe() => $"that creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} and gains {string.Join(", ", Keywords)} until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        if (Power != 0 || Toughness != 0) new ModifyStatsEffect(Power, Toughness, "until end of turn").ApplyTo(ctx, card);
        foreach (var keyword in Keywords) GrantKeywordUntilEndOfTurnEffect.TryGrant(card, keyword, ctx.State.TurnNumber);
    }
}

/// <summary>"put N +1/+1 counters on it / that creature" for the event's creature.</summary>
internal sealed class EventObjectCounterEffect(int count = 1) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => Count == 1 ? "event-object-counter" : $"event-object-counter:{Count}";
    public override string Describe() => $"put {Count} +1/+1 counter(s) on that creature";

    public override void Resolve(EffectContext ctx)
    {
        if (Count > 0 && ctx.Resolution.EventController is { Object: var id } && ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            ctx.Runtime.AddCounter(id, MagicCounters.PlusOnePlusOne, Count);
    }
}

/// <summary>"it gets +P/+T until end of turn for each other attacking creature that shares a creature type with it."</summary>
internal sealed class EventObjectSharedTypePumpEffect(int power, int toughness) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"event-object-shared-type-pump:{Power}/{Toughness}");
    public override string Describe() => $"that creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn for each other attacking creature that shares a creature type with it";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var own = MagicRules.CurrentSubtypeSymbols(ctx.State, id);
        var count = ctx.State.Battlefields.Count(other => other.Id != id && other.IsAttacking
            && MagicRules.HasCurrentType(ctx.State, other.Id, MagicCardTypes.Creature)
            && MagicRules.CurrentSubtypeSymbols(ctx.State, other.Id).Overlaps(own));
        if (count <= 0) return;
        new ModifyStatsEffect(Power * count, Toughness * count, "until end of turn").ApplyTo(ctx, card);
    }
}

/// <summary>"it / that creature deals N damage to each opponent" for the event's attacker.</summary>
internal sealed class EventObjectDamageEachOpponentEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-object-damage-each-opponent:{Amount}";
    public override string Describe() => $"that creature deals {Amount} damage to each opponent";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        foreach (var opponent in ctx.State.OpponentsOf(card.Controller))
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(card.Id, card.Controller, opponent.Id, Amount));
    }
}

/// <summary>"untap it / untap that creature" for the event's lone attacker.</summary>
internal sealed class EventObjectUntapEffect : EffectComponent
{
    public override string Id => "event-object-untap";
    public override string Describe() => "untap that creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is { Object: var id } && ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true })
            ctx.Runtime.Untap(id);
    }
}

/// <summary>"its controller loses 1 life" for the event's attacking creature (Hissing Miasma).</summary>
internal sealed class EventObjectControllerLoseLifeEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-object-controller-loses-life:{Amount}";
    public override string Describe() => $"that creature's controller loses {Amount} life";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { } card) return;
        ctx.Runtime.LoseLife(card.Controller, Amount);
    }
}

/// <summary>"if it's the first combat phase of the turn" (Finest Hour).</summary>
internal sealed class FirstCombatPhaseCondition : ICondition
{
    public bool IsMet(EffectContext context) => context.State.Player(context.State.ActivePlayer).Resources[ZarielEmblemTriggers.CombatsKey] == 1;
    public string Describe() => "it's the first combat phase of the turn";
}
