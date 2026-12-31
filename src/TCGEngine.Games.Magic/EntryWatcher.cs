// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever another creature enters (the battlefield) [under your control], ..." and its kin: a permanent that watches other
/// objects arrive (CR 603.2, 603.6a). The arriving object is the event's subject; the printed subject (another, a creature,
/// a creature type, whose control) is this condition. Collected by MagicRules.CollectEntryWatchers for every arrival, never as
/// the watcher's own entry.
/// </summary>
internal sealed record EntryWatchCondition(bool Another, bool YouControl, string? Subtype, bool IncludesSelf = false) : IEventAwareCondition
{
    /// <summary>The card types the arriving permanent must have ("Creature" by default; none for "a permanent" or a subtype).</summary>
    public IReadOnlyList<string> CardTypes { get; init; } = [MagicCardTypes.Creature];

    public bool OpponentControls { get; init; }

    /// <summary>Evolve (CR 702.100): the arriving creature has greater power or toughness than the source.</summary>
    public bool Evolves { get; init; }
    public bool Nontoken { get; init; }
    public string? Color { get; init; }
    public int? MinPower { get; init; }
    public int? MaxPower { get; init; }
    /// <summary>"a legendary creature": the arriving permanent is legendary (CR 205.4d).</summary>
    public bool Legendary { get; init; }
    /// <summary>"if it doesn't have the same name as another creature you control or a creature card in your graveyard"
    /// (ArrivalNameTriggers): checked for the arriving creature as it enters (CR 603.4).</summary>
    public bool UniqueName { get; init; }

    public bool Equals(EntryWatchCondition? other) =>
        other is not null && Another == other.Another && YouControl == other.YouControl && Subtype == other.Subtype
        && IncludesSelf == other.IncludesSelf && CardTypes.SequenceEqual(other.CardTypes) && OpponentControls == other.OpponentControls
        && Nontoken == other.Nontoken && Color == other.Color && MinPower == other.MinPower && MaxPower == other.MaxPower
        && Legendary == other.Legendary && UniqueName == other.UniqueName;

    public override int GetHashCode() => HashCode.Combine(Another, YouControl, Subtype, IncludesSelf, string.Join(",", CardTypes),
        OpponentControls, Nontoken, HashCode.Combine(Color, MinPower, MaxPower, Legendary, UniqueName));

    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> arrivals) =>
        arrivals is [var self] && IncludesSelf && self == context.Resolution.Source
            && context.State.Cards.TryGet(self) is { Zone.Kind: ZoneKind.Battlefield }
        || arrivals is [var id] && (!Another || id != context.Resolution.Source)
        && context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && CardTypes.All(type => MagicRules.HasCurrentType(context.State, id, type))
        && (!YouControl || card.Controller == context.Controller)
        && (!OpponentControls || card.Controller != context.Controller)
        && (!Nontoken || !card.IsToken)
        && (!Legendary || MagicRules.HasCurrentSupertype(context.State, id, "Legendary"))
        && (Color is null || MagicRules.HasCurrentColor(context.State, id, Color))
        && (MinPower is null || MagicRules.PowerOf(context.State, card) >= MinPower)
        && (MaxPower is null || MagicRules.PowerOf(context.State, card) <= MaxPower)
        && (!Evolves || context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } evolving
            && (MagicRules.PowerOf(context.State, card) > MagicRules.PowerOf(context.State, evolving)
                || MagicRules.ToughnessOf(context.State, card) > MagicRules.ToughnessOf(context.State, evolving)))
        && (Subtype is null || CountSubtypePermanents.MatchesSubtype(card, context.State.Cards.GetDefinition(id), Subtype, context.State))
        && (!UniqueName || ArrivalNameTriggers.IsUnique(context.State, ArrivalNameTriggers.NameOnBattlefield(context.State, card), context.Controller, id));

    public string Describe() => (Another ? "another " : "a ") + (Subtype ?? string.Join(" ", CardTypes).ToLowerInvariant()) + " entered"
        + (YouControl ? " under your control" : OpponentControls ? " under an opponent's control" : "");
}

/// <summary>"its power" where "it" is the arriving creature (the event object), e.g. Warstorm Surge's damage.</summary>
internal sealed record EventObjectPower : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var arriving = resolution.EventController?.Object;
        return arriving is { IsValid: true } id && state.Cards.TryGet(id) is { } card
            ? Math.Max(0, MagicRules.PowerOf(state, card)) : 0;
    }

    public string Describe() => "its power";
}

/// <summary>"that creature's toughness" for a creature that is still on the battlefield (entry and damage events).</summary>
internal sealed record EventObjectToughness : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var arriving = resolution.EventController?.Object;
        return arriving is { IsValid: true } id && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            ? Math.Max(0, MagicRules.ToughnessOf(state, card)) : 0;
    }

    public string Describe() => "that creature's toughness";
}

/// <summary>"Put X +1/+1 counters on Hamletback Goliath, where X is that creature's power":
/// counters on the source equal to the entering creature's current power.</summary>
internal sealed class EventPowerCountersOnSourceEffect : EffectComponent
{
    public override string Id => "event-power-counters-on-source";
    public override string Describe() => "put X +1/+1 counters on this permanent, where X is that creature's power";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var amount = new EventObjectPower().Amount(context.State, context.Resolution);
        if (amount > 0) context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, amount);
    }
}

internal static partial class EntryWatcher
{
    [GeneratedRegex(@"\AWhenever (?:(?<self>.+?) or (?<another>another)|(?<another>another|a)) (?<subject>creature|[A-Z][a-z]+) (?:enters the battlefield under your control|you control enters|enters the battlefield|enters), ",
        RegexOptions.CultureInvariant)]
    private static partial Regex HeadText();

    // The wider subject grammar: card types, nontoken, a color and a minimum power, and either controller.
    [GeneratedRegex(@"\AWhenever (?:(?<self>.+?) or (?<another>another)|(?<another>another|an?)) (?<nontoken>nontoken )?(?<legendary>legendary )?(?<color>white |blue |black |red |green )?(?<subject>artifact creature|creature|artifact|enchantment|land|planeswalker|permanent|[A-Z][a-z]+)(?<typed> creature)?(?<yours> you control)?(?: with power (?<power>\d+) or (?<pdir>greater|less))? (?<control>enters the battlefield under your control|you control enters|enters the battlefield under an opponent's control|an opponent controls enters|enters the battlefield|enters), ",
        RegexOptions.CultureInvariant)]
    private static partial Regex WideHeadText();

    // The watcher's printed short name: the full name, the part before a comma, or first-and-last
    // words ("Captain Janeway" for Captain Kathryn Janeway, CR 201.5).
    private static bool IsSelfName(string who, string? name) =>
        name is not null && (who == name || who is "this creature" or "this artifact" or "this enchantment"
            || name.Contains(',') && who == name[..name.IndexOf(',')]
            || !name.Contains(',') && name.Split(' ') is { Length: >= 3 } words && who == words[0] + " " + words[^1]);

    internal static (string Header, EntryWatchCondition Condition)? Head(string text, string? name = null)
    {
        if (HeadText().Match(text) is not { Success: true } head) return WideHead(text, name);
        // "Whenever ~ or another Ally enters ...": the watcher's own arrival counts too.
        var self = head.Groups["self"].Success;
        if (self && !IsSelfName(head.Groups["self"].Value, name)) return null;
        var subject = head.Groups["subject"].Value;
        var you = head.Value.Contains("under your control", StringComparison.Ordinal) || head.Value.Contains("you control", StringComparison.Ordinal);
        // "a Human enters" names a creature type; "a creature" names the card type. Nothing else is read.
        if (subject != "creature" && (!you || subject is "Creature" or "Land" or "Artifact" or "Enchantment" or "Permanent" or "Token"))
            return WideHead(text, name);
        // "a Vehicle you control enters": Vehicle is an artifact type, not a creature subtype (Kolodin).
        if (subject == "Vehicle")
            return (head.Value, new EntryWatchCondition(head.Groups["another"].Value == "another", you, null, self)
            { CardTypes = ["Vehicle"] });
        return (head.Value, new EntryWatchCondition(head.Groups["another"].Value == "another", you, subject == "creature" ? null : subject, self));
    }

    private static (string Header, EntryWatchCondition Condition)? WideHead(string text, string? name)
    {
        if (WideHeadText().Match(text) is not { Success: true } head) return null;
        var self = head.Groups["self"].Success;
        if (self && !IsSelfName(head.Groups["self"].Value, name))
            return null;
        var subject = head.Groups["subject"].Value;
        // "a Rogue creature": the subtype on a creature (a "Rogue creature" is the creature subtype itself).
        if (head.Groups["typed"].Success && subject is not [>= 'A' and <= 'Z', ..]) return null;
        var control = head.Groups["control"].Value;
        // "a creature you control with power 4 or greater enters": the controller phrase before the power qualifier.
        if (head.Groups["yours"].Success && control is not ("enters" or "enters the battlefield")) return null;
        var you = control is "enters the battlefield under your control" or "you control enters" || head.Groups["yours"].Success;
        var opponent = control is "enters the battlefield under an opponent's control" or "an opponent controls enters";
        string[] types = head.Groups["typed"].Success ? [MagicCardTypes.Creature] : subject switch
        {
            "artifact creature" => [MagicCardTypes.Artifact, MagicCardTypes.Creature],
            "creature" => [MagicCardTypes.Creature], "artifact" => [MagicCardTypes.Artifact],
            "enchantment" => [MagicCardTypes.Enchantment], "land" => [MagicCardTypes.Land],
            "planeswalker" => [MagicCardTypes.Planeswalker], _ => [],
        };
        // Land arrivals are landfall's (OnLandEntersBattlefield); capitalized non-subtype words are not subjects.
        if (subject == "land" || subject is [>= 'A' and <= 'Z', ..] && !CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subject)))
            return null;
        var condition = new EntryWatchCondition(head.Groups["another"].Value == "another", you,
            subject is [>= 'A' and <= 'Z', ..] ? subject : null, self)
        {
            CardTypes = types, OpponentControls = opponent, Nontoken = head.Groups["nontoken"].Success,
            Color = head.Groups["color"].Success ? head.Groups["color"].Value.Trim() : null,
            MinPower = head.Groups["power"].Success && head.Groups["pdir"].Value == "greater"
                ? int.Parse(head.Groups["power"].Value, System.Globalization.CultureInfo.InvariantCulture) : null,
            MaxPower = head.Groups["power"].Success && head.Groups["pdir"].Value == "less"
                ? int.Parse(head.Groups["power"].Value, System.Globalization.CultureInfo.InvariantCulture) : null,
            Legendary = head.Groups["legendary"].Success,
        };
        return (head.Value, condition);
    }

    [GeneratedRegex(@"\AEvolve(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EvolveLine();

    /// <summary>"Evolve" as its watcher: another creature you control enters bigger than this one; put a +1/+1 counter on it.</summary>
    internal static TriggeredAbility? ReadEvolve(XmageCard card, string line)
    {
        if (!EvolveLine().IsMatch(line.Trim()) || !card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)) return null;
        return new TriggeredAbility($"{card.Id}:evolve", "Evolve", TriggerType.OnEnterBattlefield, [], [], [new PlusOneCounterOnSourceEffect()],
            line.Trim(), [new EntryWatchCondition(true, true, null) { Evolves = true }]);
    }

    internal static bool SupportsEvolve(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Effects: [PlusOneCounterOnSourceEffect],
            Conditions: [EntryWatchCondition { Evolves: true, Another: true, YouControl: true, Subtype: null }] }
        && ability.Id == definition.Id + ":evolve" && EvolveLine().IsMatch(ability.Text);

    /// <summary>The watcher's body acts on the arriving permanent (the pending trigger's event object).</summary>
    internal static bool ActsOnArrival(ICardAbility ability) =>
        ability is TriggeredAbility { Effects: [.., SuspectEnteringCreatureEffect] }
        || ability is TriggeredAbility { Effects: [EventObjectPumpEffect or EventObjectCounterEffect or AttachSourceToEventObjectEffect
            or BecomeSaddledEventObjectEffect or BecomeArtifactCreatureEventObjectEffect or ExploreArrivalEffect] }
        // The Great Henge: "put a +1/+1 counter on it and draw a card."
        || ability is TriggeredAbility { Effects: [EventObjectCounterEffect, DrawCardsEffect] }
        // Trostani, Angelic Chorus, Verdant Sun's Avatar: life equal to the arriving creature's toughness.
        || ability is TriggeredAbility { Effects: [ChangeLifeEffect { Value: EventObjectToughness }] }
        || ability is TriggeredAbility { Effects: [OptionalTriggerEffect { Inner: [ChangeLifeEffect { Value: EventObjectToughness }] }] }
        // Juniper Order Ranger: the arriving creature's counter rides beside the source's.
        || ability is TriggeredAbility { Effects: [EventObjectCounterEffect, PlusOneCounterOnSourceEffect] }
        || ability is TriggeredAbility { Effects: [OptionalTriggerEffect { Inner: [AttachSourceToEventObjectEffect] }] }
        || ability is TriggeredAbility { Effects: [OptionalTriggerEffect { Inner: [EventPowerCountersOnSourceEffect] }] }
        || ability is TriggeredAbility { Effects: [OptionalTriggerEffect { Inner: var inner }] }
            && inner.Any(effect => effect is IEventPlayerEffect or EventObjectControllerLoseLifeEffect or EventObjectUntapEffect)
        || ability is TriggeredAbility { Effects: [EventObjectControllerLoseLifeEffect or EventObjectUntapEffect] }
        // Warstorm Surge: "it deals damage equal to its power to any target" - the amount is the arriving creature's power.
        || ability is TriggeredAbility { Effects: [DamageTargetEffect { Amount: EventObjectPower }] };

    internal static bool IsWatcher(ICardAbility ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, Conditions: [EntryWatchCondition] };

    /// <summary>The watcher for a printed line, or null when the head or any clause of the body is not known.</summary>
    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head(text, card.Name) is not { } head) return null;
        var body = text[head.Header.Length..];
        // "it" in the body is the arriving creature, which no clause here can name.
        // "it gets +2/+0 and gains haste until end of turn" / "put a +1/+1 counter on it": the arriving permanent, the event object
        // (MagicRules.CollectEntryWatchers passes it as the pending trigger's EventController).
        // "put a +1/+1 counter on that creature and a +1/+1 counter on Juniper Order Ranger."
        if (body.Trim() == $"put a +1/+1 counter on that creature and a +1/+1 counter on {card.Name}.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new EventObjectCounterEffect(), new PlusOneCounterOnSourceEffect()], text, [head.Condition]);
        if (AttacksAloneTriggers.ObjectBody(body) is { } objectEffects)
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [], objectEffects, text, [head.Condition]);
        // "it becomes saddled until end of turn" / "it becomes an artifact creature until end of turn" (Kolodin).
        if (body.Trim() == "it becomes saddled until end of turn.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new BecomeSaddledEventObjectEffect()], text, [head.Condition]);
        if (body.Trim() == "it becomes an artifact creature until end of turn.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new BecomeArtifactCreatureEventObjectEffect()], text, [head.Condition]);
        // "it deals damage equal to its power to any target" (Warstorm Surge): the arriving creature ("it") is the
        // damage source amount; the target is chosen as the trigger is put on the stack.
        if (body.Trim() == "it deals damage equal to its power to any target.")
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield,
                [], [], [new TargetedBody(new DamageTargetSpec(), [new DamageTargetEffect(new EventObjectPower())])], text, [head.Condition]));
        // "that creature explores" (Captain Janeway): the arriving creature explores.
        if (body.Trim() == "that creature explores.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new ExploreArrivalEffect()], text, [head.Condition]);
        // "you may put X +1/+1 counters on Hamletback Goliath, where X is that creature's power".
        if (body.Trim() == $"you may put X +1/+1 counters on {card.Name}, where X is that creature's power.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new OptionalTriggerEffect([new EventPowerCountersOnSourceEffect()])], text, [head.Condition]);
        // "put a +1/+1 counter on it and draw a card." (The Great Henge).
        if (body.Trim() == "put a +1/+1 counter on it and draw a card.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new EventObjectCounterEffect(), new DrawCardsEffect(1)], text, [head.Condition]);
        // "you gain life equal to that creature's toughness." (Trostani, Verdant Sun's Avatar, Angelic Chorus).
        if (body.Trim() is "you gain life equal to that creature's toughness." or "you gain life equal to its toughness.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new ChangeLifeEffect(new EventObjectToughness())], text, [head.Condition]);
        if (body.Trim() is "you may gain life equal to that creature's toughness." or "you may gain life equal to its toughness.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
                [new OptionalTriggerEffect([new ChangeLifeEffect(new EventObjectToughness())])], text, [head.Condition]);
        // "you may attach ~ to it" (Hero's Blade): this Equipment onto the arriving creature, the event object.
        if (AttachToArrival(body, card.Name) is { } attach)
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [], attach, text, [head.Condition]);
        if (!ExactTriggerBody.ItIsTheSource(head.Header, card.Name, body))
        {
            // "gain control of target creature until end of turn. Untap that creature. Until end of turn, it gains haste ..."
            // (Coercive Recruiter): every pronoun comes after the target it refers to, never the arriving creature.
            var targetAt = body.IndexOf("target ", StringComparison.Ordinal);
            var pronoun = Regex.Match(body, @"\b(?:it|its|It|Its)\b");
            return targetAt >= 0 && pronoun.Success && pronoun.Index > targetAt
                && TargetedTriggerBody.Read(body, card.Name, another: true) is { } pronounTargeted
                ? TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield,
                    [], [], [pronounTargeted], text, [head.Condition]))
                : null;
        }
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield,
                [], [], effects, text, [head.Condition]);
        // A single-target body ("Whenever a Human enters the battlefield under your control, ~ deals 1 damage to any target."):
        // the target is chosen as the trigger is put on the stack (TargetedTriggerBody).
        return TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted
            ? TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield,
                [], [], [targeted], text, [head.Condition]))
            : null;
    }

    internal static IReadOnlyList<IEffect>? AttachToArrival(string body, string name)
    {
        var text = body.Trim().TrimEnd('.');
        var may = text.StartsWith("you may ", StringComparison.Ordinal);
        if (may) text = text["you may ".Length..];
        if (!text.StartsWith("attach ", StringComparison.Ordinal) || !text.EndsWith(" to it", StringComparison.Ordinal)) return null;
        var who = text["attach ".Length..^" to it".Length];
        if (who != name && who is not "this Equipment" && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        return may ? [new OptionalTriggerEffect([new AttachSourceToEventObjectEffect()])] : [new AttachSourceToEventObjectEffect()];
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition attachCondition] }
        && EquipmentAttachment.IsEquipment(definition)
        && Head(ability.Text, definition.Name) is { } attachHead && attachHead.Condition == attachCondition
        && AttachToArrival(ability.Text[attachHead.Header.Length..], definition.Name) is { } expectedAttach
        && expectedAttach.Count == ability.Effects.Count
        && expectedAttach.Zip(ability.Effects).All(pair => pair.First.GetType() == pair.Second.GetType())
        ||
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: > 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition targetedCondition] }
        && Head(ability.Text, definition.Name) is { } targetedHead && targetedHead.Condition == targetedCondition
        && TargetedTriggerBody.Supports(definition, ability)
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition objectCondition], Effects: [EventObjectPumpEffect or EventObjectCounterEffect or EventObjectControllerLoseLifeEffect or EventObjectUntapEffect] }
        && Head(ability.Text, definition.Name) is { } objectHead && objectHead.Condition == objectCondition
        && AttacksAloneTriggers.ObjectBody(ability.Text[objectHead.Header.Length..]) is [var expectedObject]
        && expectedObject.GetType() == ability.Effects[0].GetType() && ((EffectComponent)expectedObject).Id == ((EffectComponent)ability.Effects[0]).Id
        // "Whenever a Mount/Vehicle you control enters, it becomes saddled / an artifact creature until end of turn." (Kolodin)
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition becomesCondition], Effects: [BecomeSaddledEventObjectEffect] }
        && Head(ability.Text, definition.Name) is { } becomesHead && becomesHead.Condition == becomesCondition
        && ability.Text[becomesHead.Header.Length..].Trim() == "it becomes saddled until end of turn."
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition animateCondition], Effects: [BecomeArtifactCreatureEventObjectEffect] }
        && Head(ability.Text, definition.Name) is { } animateHead && animateHead.Condition == animateCondition
        && ability.Text[animateHead.Header.Length..].Trim() == "it becomes an artifact creature until end of turn."
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition hamletbackCondition], Effects: [OptionalTriggerEffect] }
        && Head(ability.Text, definition.Name) is { } hamletbackHead && hamletbackHead.Condition == hamletbackCondition
        && ability.Text[hamletbackHead.Header.Length..].Trim() == $"you may put X +1/+1 counters on {definition.Name}, where X is that creature's power."
        // "Whenever another creature enters..., put a +1/+1 counter on that creature and a +1/+1 counter on ~." (Juniper Order Ranger)
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition juniperCondition], Effects: [EventObjectCounterEffect, PlusOneCounterOnSourceEffect] }
        && Head(ability.Text, definition.Name) is { } juniperHead && juniperHead.Condition == juniperCondition
        && ability.Text[juniperHead.Header.Length..].Trim() == $"put a +1/+1 counter on that creature and a +1/+1 counter on {definition.Name}."
        // "Whenever ~ or another creature you control enters, that creature explores." (Captain Janeway)
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition exploreCondition], Effects: [ExploreArrivalEffect] }
        && Head(ability.Text, definition.Name) is { } exploreHead && exploreHead.Condition == exploreCondition
        && ability.Text[exploreHead.Header.Length..].Trim() == "that creature explores."
        // The Great Henge: the arriving creature gets a +1/+1 counter and its controller draws a card.
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition counterDrawCondition], Effects: [EventObjectCounterEffect, DrawCardsEffect { Count: 1, Who: null }] }
        && Head(ability.Text, definition.Name) is { } counterDrawHead && counterDrawHead.Condition == counterDrawCondition
        && ability.Text[counterDrawHead.Header.Length..].Trim() == "put a +1/+1 counter on it and draw a card."
        // Trostani / Angelic Chorus / Verdant Sun's Avatar: life equal to the arriving creature's toughness.
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition lifeCondition], Effects: [ChangeLifeEffect { Who: null, Value: EventObjectToughness }] }
        && Head(ability.Text, definition.Name) is { } lifeHead && lifeHead.Condition == lifeCondition
        && ability.Text[lifeHead.Header.Length..].Trim() is "you gain life equal to that creature's toughness." or "you gain life equal to its toughness."
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition mayLifeCondition], Effects: [OptionalTriggerEffect { Inner: [ChangeLifeEffect { Who: null, Value: EventObjectToughness }] }] }
        && Head(ability.Text, definition.Name) is { } mayLifeHead && mayLifeHead.Condition == mayLifeCondition
        && ability.Text[mayLifeHead.Header.Length..].Trim() is "you may gain life equal to that creature's toughness." or "you may gain life equal to its toughness."
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition carried] }
        && Head(ability.Text, definition.Name) is { } head && head.Condition == carried
        && ExactTriggerBody.Matches(ability.Text[head.Header.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
}
