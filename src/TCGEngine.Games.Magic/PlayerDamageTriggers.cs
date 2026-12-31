// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever ~ deals damage to a player/an opponent, ..." with any exact body, and "Whenever ~ deals combat damage to a
/// player, that player discards N cards." MagicRules.ApplyPlayerDamage collects them for the damage source with the damaged
/// player as the event player ("that player").
/// </summary>
internal static partial class PlayerDamageTriggers
{
    // "Whenever a source an opponent controls deals damage to you, if ~ is untapped, you may draw a card." (Farsight Mask)
    [GeneratedRegex(@"\AWhenever a source an opponent controls deals damage to you, if (?<self>.+?) is untapped, you may draw a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentSourceDamageToYouMayDraw();

    // "Whenever a source an opponent controls deals damage to you, that player sacrifices a permanent." (Michiko Konda, Truth Seeker)
    [GeneratedRegex(@"\AWhenever a source an opponent controls deals damage to you, that player sacrifices a permanent\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentSourceDamageToYouSourceControllerSacrifices();

    // "Whenever a source an opponent controls deals damage to you, you may put that many +1/+1 counters on ~." (Retaliator Griffin)
    [GeneratedRegex(@"\AWhenever a source an opponent controls deals damage to you, you may put that many \+1/\+1 counters on (?<self>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentSourceDamageToYouMayPutThatManyCounters();

    internal static bool SupportsOpponentSourceDamageToYou(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentSourceDamagedYouCondition] }
        && ReadOpponentSourceDamageToYou(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id) is { } again
        && again.Effects is [OptionalTriggerEffect { Inner: [DrawCardsEffect] or [EventAmountPlusOneCountersOnSourceEffect] }]
            or [EventSourceControllerSacrificesPermanentEffect];

    internal static TriggeredAbility? ReadOpponentSourceDamageToYou(XmageCard card, string text, string id)
    {
        if (OpponentSourceDamageToYouMayDraw().Match(text) is { Success: true } m)
        {
            var self = m.Groups["self"].Value;
            if (!string.Equals(self, card.Name, StringComparison.Ordinal) && self is not "this artifact" and not "this permanent") return null;
            return new TriggeredAbility(id, "source an opponent controls deals damage to you", TriggerType.OnDealtDamageToPlayer,
                [], [], [new OptionalTriggerEffect([new DrawCardsEffect(1)])], text,
                [new OpponentSourceDamagedYouCondition(requireUntapped: true)], needsOnBattlefield: true, step: "");
        }
        if (OpponentSourceDamageToYouSourceControllerSacrifices().IsMatch(text))
            return new TriggeredAbility(id, "source an opponent controls deals damage to you", TriggerType.OnDealtDamageToPlayer,
                [], [], [new EventSourceControllerSacrificesPermanentEffect()], text,
                [new OpponentSourceDamagedYouCondition(requireUntapped: false)], needsOnBattlefield: true, step: "");
        if (OpponentSourceDamageToYouMayPutThatManyCounters().Match(text) is { Success: true } c)
        {
            var self = c.Groups["self"].Value;
            if (!string.Equals(self, card.Name, StringComparison.Ordinal) && self is not "this creature" and not "this permanent") return null;
            return new TriggeredAbility(id, "source an opponent controls deals damage to you", TriggerType.OnDealtDamageToPlayer,
                [], [], [new OptionalTriggerEffect([new EventAmountPlusOneCountersOnSourceEffect()])], text,
                [new OpponentSourceDamagedYouCondition(requireUntapped: false)], needsOnBattlefield: true, step: "");
        }
        return null;
    }

    // "Whenever a creature deals damage to you, destroy it." (Dread, No Mercy)
    [GeneratedRegex(@"\AWhenever a creature deals damage to you, destroy it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureDealsDamageToYouDestroyIt();

    internal static TriggeredAbility? ReadSourceDamageToYouDestroy(XmageCard card, string text, string id)
    {
        if (!CreatureDealsDamageToYouDestroyIt().IsMatch(text)) return null;
        return new TriggeredAbility(id, "a creature deals damage to you", TriggerType.OnDealtDamageToPlayer,
            [], [], [new DestroyEventSourceEffect()], text,
            [new SourceDamagedYouCondition()], needsOnBattlefield: true, step: "");
    }

    private static readonly string[] Subjects = ["this creature"];

    [GeneratedRegex(@"\Athat player discards (?<n>a card|two cards|three cards)(?<random> at random)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThatPlayerDiscards();

    private static IEnumerable<(string Head, bool Combat, bool Opponent, bool Watcher)> Heads(string name) => Subjects.Prepend(name).SelectMany(subject =>
        (IEnumerable<(string, bool, bool, bool)>)[
            ($"Whenever {subject} deals damage to a player, ", false, false, false),
            ($"Whenever {subject} deals damage to an opponent, ", false, true, false),
            ($"Whenever {subject} deals combat damage to a player, ", true, false, false),
            ($"Whenever {subject} deals combat damage to an opponent, ", true, true, false)])
        // "Whenever a creature you control deals combat damage to a player, ...": any of the controller's creatures.
        // (Rogue Class's catalogue row prints "you controls"; the misprint reads the same.)
        .Concat([("Whenever a creature you control deals combat damage to a player, ", true, false, true),
            ("Whenever a creature you control deals combat damage to an opponent, ", true, true, true),
            ("Whenever a creature you controls deals combat damage to a player, ", true, false, true),
            ("Whenever a creature you controls deals combat damage to an opponent, ", true, true, true)]);

    // "Whenever equipped/enchanted creature deals [combat] damage to a player/an opponent, ...": the creature this is attached to.
    private static readonly (string Head, bool Combat, bool Opponent)[] AttachedHeads =
    [
        .. new[] { "equipped", "enchanted" }.SelectMany(kind => new (string, bool, bool)[]
        {
            ($"Whenever {kind} creature deals combat damage to a player, ", true, false),
            ($"Whenever {kind} creature deals combat damage to an opponent, ", true, true),
            ($"Whenever {kind} creature deals damage to a player, ", false, false),
            ($"Whenever {kind} creature deals damage to an opponent, ", false, true),
        }),
    ];

    // "Whenever a Merfolk you control deals combat damage to a player, ...": a watcher limited to one creature subtype.
    // Also any creature subject the subject reader knows: "an artifact creature you control", "a creature you control with flying",
    // "a creature you control with a +1/+1 counter on it".
    [GeneratedRegex(@"\AWhenever an? (?<subtype>[A-Za-z][A-Za-z +/'-]*?) (?:(?<yours>you control) )?(?:(?<qual>with [^,]+?|without [^,]+?) )?deals combat damage to (?<who>a player|an opponent), ", RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeWatcherHeadText();

    private static Match? SubtypeWatcherHead(string text) =>
        SubtypeWatcherHeadText().Match(text) is { Success: true } head && WatchedOf(head) is not null ? head : null;

    // The watched creature: one creature type ("Merfolk"), or a creature subject phrase ("creature with flying"); not plain "creature".
    private static string? WatchedOf(Match head)
    {
        var subject = head.Groups["subtype"].Value + (head.Groups["qual"].Success ? " " + head.Groups["qual"].Value : "");
        if (subject is [>= 'A' and <= 'Z', ..] && !subject.Contains(' ', StringComparison.Ordinal))
            return CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subject)) ? subject : null;
        return subject != "creature" && PermanentSubject.IsCreatureSubject(subject) ? subject : null;
    }

    private static int? NumberWord(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
        "eight" => 8, "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12, "thirteen" => 13, "fourteen" => 14, "fifteen" => 15, "twenty" => 20,
        _ => int.TryParse(word, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null
    };

    private static IReadOnlyList<IEffect>? WatcherEffects(string rest) => rest switch
    {
        "put a +1/+1 counter on it." or "put a +1/+1 counter on that creature." => [new EventObjectCounterEffect()],
        "put that many +1/+1 counters on it." or "put that many +1/+1 counters on that creature." => [new EventObjectEventAmountCountersEffect()],
        // Ikra Shidiqi, the Usurper: the damage source's toughness as the trigger resolves (it is still on the battlefield).
        "you gain life equal to that creature's toughness." or "you gain life equal to its toughness." => [new ChangeLifeEffect(new EventObjectToughness())],
        "you gain life equal to that creature's power." or "you gain life equal to its power." => [new ChangeLifeEffect(new EventObjectPower())],
        _ => null,
    };

    private static bool WatcherEffectsMatch(string rest, IReadOnlyList<IEffect> effects) =>
        WatcherEffects(rest) is { } expected && expected.Count == effects.Count
        && expected.Zip(effects).All(pair => pair.First.Id == pair.Second.Id);

    private static IReadOnlyList<IEffect>? ThatPlayer(string body)
    {
        // Catalogue typo tolerance (e.g. Graveblade Marauder ORI/PRM): "that player player loses..."
        if (body.StartsWith("that player player ", StringComparison.Ordinal))
            body = "that player " + body["that player player ".Length..];
        return body == "that player discards their hand." ? [new EventPlayerDiscardHandEffect()]
        : body == "that player discards that many cards." ? [new EventPlayerDiscardEventAmountEffect()]
        : body == "that player exiles the top card of their library." ? [new EventPlayerExilesTopEffect(1)]
        : body.StartsWith("that player exiles the top ", StringComparison.Ordinal) && body.EndsWith(" cards of their library.", StringComparison.Ordinal)
            && NumberWord(body["that player exiles the top ".Length..^(" cards of their library.".Length)]) is { } exileCount ? [new EventPlayerExilesTopEffect(exileCount)]
        : body == "that player mills a card." ? [new EventPlayerMillsEffect(1)]
        : body.StartsWith("that player mills ", StringComparison.Ordinal) && body.EndsWith(" cards.", StringComparison.Ordinal)
            && NumberWord(body["that player mills ".Length..^(" cards.".Length)]) is { } millCount ? [new EventPlayerMillsEffect(millCount)]
        : body.StartsWith("that player puts the top ", StringComparison.Ordinal) && body.EndsWith(" cards of their library into their graveyard.", StringComparison.Ordinal)
            && NumberWord(body["that player puts the top ".Length..^(" cards of their library into their graveyard.".Length)]) is { } millTopCount ? [new EventPlayerMillsEffect(millTopCount)]
        : body == "that player puts the top card of their library into their graveyard." ? [new EventPlayerMillsEffect(1)]
        : body == "that player mills that many cards." ? [new EventPlayerMillsEventAmountEffect()]
        : body == "that player puts that many cards from the top of their library into their graveyard." ? [new EventPlayerMillsEventAmountEffect()]
        : body == "that player loses 1 life for each artifact they control." ? [new EventPlayerLosesLifePerControlledArtifactEffect()]
        : body == "that player loses life equal to the number of creature cards in your graveyard." ? [new EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect()]
        : body == "you gain 1 life for each artifact that player controls." ? [new EventControllerGainsLifePerArtifactThatPlayerControlsEffect()]
        : body == "you gain 1 life and surveil 1." ? [new GainLifeAndSurveilEffect(1, 1)]
        : body == "remove all -1/-1 counters from it." ? [new RemoveAllMinusOneMinusOneCountersFromSourceEffect()]
        : body == "draw cards equal to its power." ? [new DrawCardsEffect(new SourcePowerValue())]
        : body == "that player discards a card and you put a 2/2 black Zombie creature token onto the battlefield tapped."
            || body == "that player discards a card and you create a 2/2 black Zombie creature token tapped."
            ? [new DiscardEffect(1, DrawCardsEffect.EventPlayer), new CreateTokenEffect(TokenDefinitionReader.Read("Create a 2/2 black Zombie creature token.")!.DefinitionId, 1, tapped: true)]
        : ThatPlayerDiscards().Match(body) is { Success: true } match
        ? match.Groups["random"].Success
            ? [new DiscardAtRandomEffect(match.Groups["n"].Value switch { "a card" => 1, "two cards" => 2, _ => 3 }, DrawCardsEffect.EventPlayer)]
            : [new DiscardEffect(match.Groups["n"].Value switch { "a card" => 1, "two cards" => 2, _ => 3 }, DrawCardsEffect.EventPlayer)]
        : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body) =>
        ReadNoncombat(card, text, id, body) ?? ReadExact(card, text, id, body) ?? ReadTargeted(card, text, id, body);

    private const string OpponentNoncombatHead = "Whenever an opponent is dealt noncombat damage, ";
    private const string SourceNoncombatHead = "Whenever a source you control deals noncombat damage to an opponent, ";

    private static TriggeredAbility? ReadNoncombat(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var (head, sourceControlled) in new[] { (OpponentNoncombatHead, false), (SourceNoncombatHead, true) })
        {
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            if (body(text[head.Length..]) is not { Count: > 0 } effects || effects is [TargetedBody]) return null;
            return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [], effects, text,
                [new NoncombatDamageToOpponentCondition(sourceControlled)], needsOnBattlefield: true, step: "");
        }
        return null;
    }

    internal static bool SupportsNoncombat(CardDefinition definition, TriggeredAbility ability, bool sourceControlled)
    {
        if (ability is not { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: 0,
                NeedsOnBattlefield: true, Step.Length: 0, Conditions: [NoncombatDamageToOpponentCondition condition] }
            || condition.SourceControlled != sourceControlled) return false;
        var head = sourceControlled ? SourceNoncombatHead : OpponentNoncombatHead;
        return ability.Text.StartsWith(head, StringComparison.Ordinal)
            && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }

    // A single-target body ("Whenever ~ deals combat damage to a player, untap target creature."): the target is chosen as the
    // trigger is put on the stack (TargetedTriggerBody's generic protocol).
    private static TriggeredAbility? ReadTargeted(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        TriggeredAbility Targeted(string head, IReadOnlyList<IEffect> effects, DealtDamageToPlayerCondition condition, bool onBattlefield) =>
            TargetedTriggerBody.Expand(new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [], effects, text,
                [condition], needsOnBattlefield: onBattlefield, step: ""));
        foreach (var (head, combat, opponent) in AttachedHeads)
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is [TargetedBody] attached)
                return Targeted(head, attached, new DealtDamageToPlayerCondition(combat, opponent, Attached: true), true);
        if (SubtypeWatcherHead(text) is { } typed && (ThatPlayer(text[typed.Length..]) ?? body(text[typed.Length..])) is [TargetedBody] typedBody)
            return Targeted(typed.Value, typedBody,
                new DealtDamageToPlayerCondition(true, typed.Groups["who"].Value == "an opponent", true) { Subtype = WatchedOf(typed) }, true);
        foreach (var (head, combat, opponent, watcher) in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is [TargetedBody] own)
                return Targeted(head, own, new DealtDamageToPlayerCondition(combat, opponent, watcher), watcher);
        return null;
    }

    // Edric: "Whenever a creature deals combat damage to one of your opponents, its controller may draw a card."
    internal const string EdricHead = "Whenever a creature deals combat damage to one of your opponents, ";

    private static TriggeredAbility? ReadExact(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (text.StartsWith(EdricHead, StringComparison.Ordinal)
            && text[EdricHead.Length..] == "its controller may draw a card.")
            return new TriggeredAbility(id, EdricHead.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [],
                [new EventControllerMayDrawEffect()], text,
                [new DealtDamageToPlayerCondition(true, true, true) { AnyCreature = true }], needsOnBattlefield: true, step: "");
        foreach (var (head, combat, opponent) in AttachedHeads)
            if (text.StartsWith(head, StringComparison.Ordinal)
                && (ThatPlayer(text[head.Length..]) ?? WatcherEffects(text[head.Length..]) ?? body(text[head.Length..])) is { } attachedEffects && attachedEffects is not [TargetedBody])
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [], attachedEffects, text,
                    [new DealtDamageToPlayerCondition(combat, opponent, Attached: true)], needsOnBattlefield: true, step: "");
        if (SubtypeWatcherHead(text) is { } typed)
        {
            var rest = text[typed.Length..];
            var typedEffects = ThatPlayer(rest) ?? WatcherEffects(rest) ?? body(rest);
            if (typedEffects is null && rest == "its controller may draw a card.") typedEffects = [new EventControllerMayDrawEffect()];
            if (typedEffects is null && (rest == "its controller may create a 1/1 colorless Sliver creature token." || rest == "its controller may put a 1/1 colorless Sliver creature token onto the battlefield."))
                typedEffects = [new EventControllerMayCreateTokenEffect("Create a 1/1 colorless Sliver creature token.", "a 1/1 colorless Sliver creature token")];
            if (typedEffects is { } && typedEffects is not [TargetedBody])
                return new TriggeredAbility(id, typed.Value.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [], typedEffects, text,
                    [new DealtDamageToPlayerCondition(true, typed.Groups["who"].Value == "an opponent", true) { Subtype = WatchedOf(typed), AnyCreature = !typed.Groups["yours"].Success }],
                    needsOnBattlefield: true, step: "");
        }
        foreach (var (head, combat, opponent, watcher) in Heads(card.Name))
        {
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            var rest = text[head.Length..];
            // An own combat sentence with a body the shared reader knows is OwnCombatDrawRecipe's.
            // ... except a body about "that player" (the damaged player), which only this event supplies.
            if ((ThatPlayer(rest) ?? WatcherEffects(rest) ?? (combat && !watcher ? body(rest) is { } own && own.Any(effect => effect is IEventPlayerEffect) ? own : null
                    : body(rest))) is { } effects && effects is not [TargetedBody])
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [], effects, text,
                    [new DealtDamageToPlayerCondition(combat, opponent, watcher)], needsOnBattlefield: watcher, step: "");
        }
        return null;
    }

    internal static bool SupportsSourceDamageToYouDestroy(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [SourceDamagedYouCondition] }
        && ReadSourceDamageToYouDestroy(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id) is { } again
        && again.Effects is [DestroyEventSourceEffect];

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (SupportsNoncombat(definition, ability, sourceControlled: false)
            || SupportsNoncombat(definition, ability, sourceControlled: true)) return true;
        if (SupportsOpponentSourceDamageToYou(definition, ability)) return true;
        if (SupportsSourceDamageToYouDestroy(definition, ability)) return true;
        // A leading Class band condition gates the trigger without changing its family.
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        if (ability is { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: > 0, Step.Length: 0 }
            && conds is [DealtDamageToPlayerCondition])
            return TargetedTriggerBody.Supports(definition, ability);
        if (ability is not { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: 0, Step.Length: 0 }
            || conds is not [DealtDamageToPlayerCondition condition]) return false;
        if (condition.Attached)
            return ability.NeedsOnBattlefield && AttachedHeads.FirstOrDefault(entry => ability.Text.StartsWith(entry.Head, StringComparison.Ordinal)
                    && entry.Combat == condition.Combat && entry.Opponent == condition.Opponent) is { Head: { } attachedHead }
                && (ThatPlayer(ability.Text[attachedHead.Length..]) is [DiscardAtRandomEffect randomExpected]
                    ? ability.Effects is [DiscardAtRandomEffect randomActual] && randomActual.Id == randomExpected.Id
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [DiscardEffect expected]
                    ? ability.Effects is [DiscardEffect actual] && actual.Count == expected.Count && actual.Whom == expected.Whom
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerDiscardEventAmountEffect]
                    ? ability.Effects is [EventPlayerDiscardEventAmountEffect]
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerExilesTopEffect exileExpected]
                    ? ability.Effects is [EventPlayerExilesTopEffect exileActual] && exileActual.Count == exileExpected.Count
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerMillsEffect millExpected]
                    ? ability.Effects is [EventPlayerMillsEffect millActual] && millActual.Count == millExpected.Count
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerMillsEventAmountEffect]
                    ? ability.Effects is [EventPlayerMillsEventAmountEffect]
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerLosesLifePerControlledArtifactEffect]
                    ? ability.Effects is [EventPlayerLosesLifePerControlledArtifactEffect]
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect]
                    ? ability.Effects is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect]
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect]
                    ? ability.Effects is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect]
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [GainLifeAndSurveilEffect expectedGS]
                    ? ability.Effects is [GainLifeAndSurveilEffect actualGS] && actualGS.Life == expectedGS.Life && actualGS.Surveil == expectedGS.Surveil
                    : ThatPlayer(ability.Text[attachedHead.Length..]) is [RemoveAllMinusOneMinusOneCountersFromSourceEffect]
                    ? ability.Effects is [RemoveAllMinusOneMinusOneCountersFromSourceEffect]
                    : ability.Text[attachedHead.Length..] == "draw cards equal to its power." && ThatPlayer(ability.Text[attachedHead.Length..]) is [DrawCardsEffect de]
                    ? ability.Effects is [DrawCardsEffect da] && da.Id == de.Id
                    : WatcherEffects(ability.Text[attachedHead.Length..]) is not null
                    ? WatcherEffectsMatch(ability.Text[attachedHead.Length..], ability.Effects)
                    : ExactTriggerBody.Matches(ability.Text[attachedHead.Length..], definition.Name, ability.Effects));
        if (condition.AnyCreature && condition.Subtype is null)
            return ability.Text.StartsWith(EdricHead, StringComparison.Ordinal)
                && ability.Text[EdricHead.Length..] == "its controller may draw a card."
                && condition.Combat && condition.Opponent && condition.Watcher && ability.NeedsOnBattlefield
                && ability.Effects is [EventControllerMayDrawEffect];
        if (condition.Subtype is { } subtype)
        {
            if (SubtypeWatcherHead(ability.Text) is not { } typed || WatchedOf(typed) != subtype
                || !condition.Combat || !condition.Watcher || !ability.NeedsOnBattlefield
                || condition.Opponent != (typed.Groups["who"].Value == "an opponent")) return false;
            var rest = ability.Text[typed.Length..];
            if (ThatPlayer(rest) is [DiscardAtRandomEffect randomExpected])
                return ability.Effects is [DiscardAtRandomEffect randomActual] && randomActual.Id == randomExpected.Id;
            if (ThatPlayer(rest) is [DiscardEffect expected])
                return ability.Effects is [DiscardEffect actual] && actual.Count == expected.Count && actual.Whom == expected.Whom;
            if (ThatPlayer(rest) is [EventPlayerDiscardEventAmountEffect])
                return ability.Effects is [EventPlayerDiscardEventAmountEffect];
            if (ThatPlayer(rest) is [EventPlayerExilesTopEffect exileExpected])
                return ability.Effects is [EventPlayerExilesTopEffect exileActual] && exileActual.Count == exileExpected.Count;
            if (ThatPlayer(rest) is [EventPlayerMillsEffect millExpected])
                return ability.Effects is [EventPlayerMillsEffect millActual] && millActual.Count == millExpected.Count;
            if (ThatPlayer(rest) is [EventPlayerMillsEventAmountEffect])
                return ability.Effects is [EventPlayerMillsEventAmountEffect];
            if (ThatPlayer(rest) is [EventPlayerLosesLifePerControlledArtifactEffect])
                return ability.Effects is [EventPlayerLosesLifePerControlledArtifactEffect];
            if (ThatPlayer(rest) is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect])
                return ability.Effects is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect];
            if (ThatPlayer(rest) is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect])
                return ability.Effects is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect];
            if (ThatPlayer(rest) is [GainLifeAndSurveilEffect expectedGS])
                return ability.Effects is [GainLifeAndSurveilEffect actualGS] && actualGS.Life == expectedGS.Life && actualGS.Surveil == expectedGS.Surveil;
            if (ThatPlayer(rest) is [RemoveAllMinusOneMinusOneCountersFromSourceEffect])
                return ability.Effects is [RemoveAllMinusOneMinusOneCountersFromSourceEffect];
            if (rest == "draw cards equal to its power." && ThatPlayer(rest) is [DrawCardsEffect de])
                return ability.Effects is [DrawCardsEffect da] && da.Id == de.Id;
            if (ThatPlayer(rest) is [DiscardEffect de2, CreateTokenEffect te2])
                return ability.Effects is [DiscardEffect da2, CreateTokenEffect ta2]
                    && da2.Count == de2.Count && da2.Whom == de2.Whom && ta2.TokenDefinitionId == te2.TokenDefinitionId && ta2.Tapped == te2.Tapped;
            if (rest == "its controller may draw a card.")
                return ability.Effects is [EventControllerMayDrawEffect];
            if (rest == "its controller may create a 1/1 colorless Sliver creature token." || rest == "its controller may put a 1/1 colorless Sliver creature token onto the battlefield.")
                return ability.Effects is [EventControllerMayCreateTokenEffect];
            if (WatcherEffects(rest) is not null) return WatcherEffectsMatch(rest, ability.Effects);
            return ExactTriggerBody.Matches(rest, definition.Name, ability.Effects);
        }
        foreach (var (head, combat, opponent, watcher) in Heads(definition.Name))
        {
            if (!ability.Text.StartsWith(head, StringComparison.Ordinal) || combat != condition.Combat || opponent != condition.Opponent
                || watcher != condition.Watcher || watcher != ability.NeedsOnBattlefield) continue;
            var rest = ability.Text[head.Length..];
            if (ThatPlayer(rest) is [DiscardAtRandomEffect randomExpected])
                return ability.Effects is [DiscardAtRandomEffect randomActual] && randomActual.Id == randomExpected.Id;
            if (ThatPlayer(rest) is [DiscardEffect expected])
                return ability.Effects is [DiscardEffect actual] && actual.Count == expected.Count && actual.Whom == expected.Whom;
            if (ThatPlayer(rest) is [EventPlayerDiscardEventAmountEffect])
                return ability.Effects is [EventPlayerDiscardEventAmountEffect];
            if (ThatPlayer(rest) is [EventPlayerExilesTopEffect exileExpected])
                return ability.Effects is [EventPlayerExilesTopEffect exileActual] && exileActual.Count == exileExpected.Count;
            if (ThatPlayer(rest) is [EventPlayerMillsEffect millExpected])
                return ability.Effects is [EventPlayerMillsEffect millActual] && millActual.Count == millExpected.Count;
            if (ThatPlayer(rest) is [EventPlayerMillsEventAmountEffect])
                return ability.Effects is [EventPlayerMillsEventAmountEffect];
            if (ThatPlayer(rest) is [EventPlayerLosesLifePerControlledArtifactEffect])
                return ability.Effects is [EventPlayerLosesLifePerControlledArtifactEffect];
            if (ThatPlayer(rest) is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect])
                return ability.Effects is [EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect];
            if (ThatPlayer(rest) is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect])
                return ability.Effects is [EventControllerGainsLifePerArtifactThatPlayerControlsEffect];
            if (ThatPlayer(rest) is [GainLifeAndSurveilEffect expectedGS])
                return ability.Effects is [GainLifeAndSurveilEffect actualGS] && actualGS.Life == expectedGS.Life && actualGS.Surveil == expectedGS.Surveil;
            if (ThatPlayer(rest) is [RemoveAllMinusOneMinusOneCountersFromSourceEffect])
                return ability.Effects is [RemoveAllMinusOneMinusOneCountersFromSourceEffect];
            if (rest == "draw cards equal to its power." && ThatPlayer(rest) is [DrawCardsEffect drawExpected])
                return ability.Effects is [DrawCardsEffect drawActual] && drawActual.Id == drawExpected.Id;
            if (ThatPlayer(rest) is [DiscardEffect de2, CreateTokenEffect te2])
                return ability.Effects is [DiscardEffect da2, CreateTokenEffect ta2]
                    && da2.Count == de2.Count && da2.Whom == de2.Whom && ta2.TokenDefinitionId == te2.TokenDefinitionId && ta2.Tapped == te2.Tapped;
            if (WatcherEffects(rest) is not null) return WatcherEffectsMatch(rest, ability.Effects);
            return (!combat || watcher || ability.Effects.Any(effect => effect is IEventPlayerEffect or IEventAmountEffect))
                && ExactTriggerBody.Matches(rest, definition.Name, ability.Effects);
        }
        return false;
    }
}

/// <summary>The source dealt the damage (combat damage only, to an opponent only, as printed); checked at collection.</summary>
internal sealed class OpponentSourceDamagedYouCondition(bool requireUntapped = false) : IEventAwareCondition
{
    internal bool RequireUntapped { get; } = requireUntapped;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects)
    {
        // subjects = [damage.Source]
        if (subjects is not [var sourceId]) return false;
        if (context.State.Cards.TryGet(sourceId) is not { } source) return false;
        // source controlled by an opponent of this card's controller ("you" = damaged player; collected only for damaged player)
        if (!context.State.OpponentsOf(context.Controller).Any(o => o.Id == source.Controller)) return false;
        // optional "if ~ is untapped"
        return !RequireUntapped || context.State.Cards.TryGet(context.Resolution.Source) is { IsTapped: false };
    }
    public string Describe() => RequireUntapped
        ? "a source an opponent controls dealt damage to you while this is untapped"
        : "a source an opponent controls dealt damage to you";
}

/// <summary>A creature dealt damage to this permanent's controller ("you").</summary>
internal sealed class SourceDamagedYouCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects)
    {
        if (subjects is not [var sourceId]) return false;
        if (context.State.Cards.TryGet(sourceId) is not { } source) return false;
        return source.Controller != context.Controller && MagicRules.HasCurrentType(context.State, sourceId, MagicCardTypes.Creature);
    }
    public string Describe() => "a creature dealt damage to you";
}

/// <summary>Destroy the source of the damage event (Dread / No Mercy).</summary>
internal sealed class DestroyEventSourceEffect : EffectComponent
{
    public override string Id => "destroy-event-source";
    public override string Describe() => "destroy it";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController?.Object is not { } source) return;
        if (ctx.State.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        ctx.Runtime.DestroyPermanent(source, "destroy");
    }
}

/// <summary>"put that many +1/+1 counters on ~" where "that many" is the dealt damage amount (Retaliator Griffin).</summary>
internal sealed class EventAmountPlusOneCountersOnSourceEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount-p1p1-counters-on-source";
    public override string Describe() => "put that many +1/+1 counters on this permanent";
    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var amount = EventAmount.Of(ctx.Resolution);
        if (amount <= 0) return;
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        ctx.Runtime.AddCounter(card.Id, "+1/+1", amount);
    }
}

/// <summary>"remove all -1/-1 counters from it" (Ammit Eternal).</summary>
internal sealed class RemoveAllMinusOneMinusOneCountersFromSourceEffect : EffectComponent
{
    public override string Id => "remove-all-minus-one-minus-one-counters-from-source";
    public override string Describe() => "remove all -1/-1 counters from it";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var counters = card.CountersOfType("-1/-1").Where(c => c.Amount > 0).ToList();
        foreach (var counter in counters)
        {
            counter.Add(-counter.Amount);
            if (counter.Amount == 0) card.Counters.Remove(counter);
        }
        if (counters.Count > 0) ctx.Log("Removed all -1/-1 counters.");
    }
}

/// <summary>"you gain 1 life and surveil 1" (Basilica Stalker).</summary>
internal sealed class GainLifeAndSurveilEffect(int life, int surveil) : EffectComponent
{
    internal int Life { get; } = life;
    internal int Surveil { get; } = surveil;
    public override string Id => $"gain-life-and-surveil:{Life}:{Surveil}";
    public override string Describe() => $"you gain {Life} life and surveil {Surveil}";
    public override void Resolve(EffectContext ctx)
    {
        if (Life > 0) ctx.Runtime.GainLife(ctx.Controller, Life);
        if (Surveil > 0) new SurveilEffect(Surveil).Resolve(ctx);
    }
}

/// <summary>"it deals N damage to each creature that player controls" (Shockmaw Dragon).</summary>
internal sealed class EventPlayerCreaturesDamageEffect(int amount) : EffectComponent, IEventPlayerEffect
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-player-creatures-damage:{Amount}";
    public override string Describe() => $"it deals {Amount} damage to each creature that player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var creatures = ctx.State.Battlefields
            .Where(c => c.Controller == player && MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Creature))
            .Select(c => c.Id)
            .ToList();
        MagicRules.DealSourceDamageToPermanents(ctx.State, ctx.Runtime, ctx.Resolution.Source, creatures, Amount, "Shockmaw Dragon");
    }
}

/// <summary>"create a Treasure token for each artifact they control" (Hoard Hauler, damaged player).</summary>
internal sealed class EventPlayerCreateTreasurePerArtifactTheyControlEffect : EffectComponent, IEventPlayerEffect, IDeclaresCardDependency
{
    public override string Id => "event-player-create-treasure-per-artifact-they-control";
    public override string Describe() => "create a Treasure token for each artifact they control";
    public IEnumerable<string> DefinitionIds { get { yield return TreasureSpellRecipe.Treasure.DefinitionId; } }
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var count = 0;
        foreach (var c in ctx.State.Battlefields)
        {
            if (c.Controller != player) continue;
            if (ctx.State.Cards.TryGetDefinition(c.DefinitionId, out var d) && d.Types.Contains("Artifact"))
                count++;
        }
        if (count > 0)
            new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, count).Resolve(ctx);
    }
}

/// <summary>"gain control of all artifacts that player controls" (Hellkite Tyrant).</summary>
internal sealed class EventPlayerGainControlOfAllArtifactsEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-player-gain-control-all-artifacts";
    public override string Describe() => "gain control of all artifacts that player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } damagedPlayer) return;
        foreach (var card in ctx.State.Battlefields.ToArray())
        {
            if (card.Controller != damagedPlayer) continue;
            if (!ctx.State.Cards.TryGetDefinition(card.DefinitionId, out var def) || !def.Types.Contains("Artifact")) continue;
            if (card.Controller == ctx.Controller) continue;
            card.Controller = ctx.Controller;
            card.HasSummoningSickness = true;
        }
    }
}

/// <summary>"you gain 1 life for each artifact that player controls" (Emissary of Hope).</summary>
internal sealed class EventControllerGainsLifePerArtifactThatPlayerControlsEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-controller-gains-life-per-artifact-that-player-controls";
    public override string Describe() => "you gain 1 life for each artifact that player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } damagedPlayer) return;
        var count = 0;
        foreach (var c in ctx.State.Battlefields)
        {
            if (c.Controller != damagedPlayer) continue;
            if (ctx.State.Cards.TryGetDefinition(c.DefinitionId, out var d) && d.Types.Contains("Artifact"))
                count++;
        }
        if (count > 0) ctx.Runtime.GainLife(ctx.Controller, count);
    }
}

/// <summary>"that player loses 1 life for each artifact they control" (Emissary of Despair).</summary>
internal sealed class EventPlayerLosesLifePerControlledArtifactEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-player-loses-life-per-controlled-artifact";
    public override string Describe() => "that player loses 1 life for each artifact they control";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var count = 0;
        foreach (var c in ctx.State.Battlefields)
        {
            if (c.Controller != player) continue;
            if (ctx.State.Cards.TryGetDefinition(c.DefinitionId, out var d) && d.Types.Contains("Artifact"))
                count++;
        }
        if (count > 0) ctx.Runtime.LoseLife(player, count);
    }
}

/// <summary>"that player loses life equal to the number of creature cards in your graveyard" (Graveblade Marauder).</summary>
internal sealed class EventPlayerLosesLifePerCreatureCardInYourGraveyardEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-player-loses-life-per-creature-card-in-your-graveyard";
    public override string Describe() => "that player loses life equal to the number of creature cards in your graveyard";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var count = 0;
        foreach (var cardId in ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)).Order)
        {
            if (ctx.State.Cards.TryGet(cardId) is { } card
                && ctx.State.Cards.TryGetDefinition(card.DefinitionId, out var def)
                && def.Types.Contains("Creature"))
                count++;
        }
        if (count > 0) ctx.Runtime.LoseLife(player, count);
    }
}

/// <summary>"that player mills that many cards" where amount is combat damage dealt (Crosstown Courier).</summary>
internal sealed class EventPlayerMillsEventAmountEffect : EffectComponent, IEventAmountEffect, IEventPlayerEffect
{
    public override string Id => "event-player-mills-event-amount";
    public override string Describe() => "that player mills that many cards";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var count = EventAmount.Of(ctx.Resolution);
        if (count <= 0) return;
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(count).ToArray();
        if (cards.Length > 0) ctx.Runtime.MillCardsTogether(player, cards);
    }
}

/// <summary>"that player discards that many cards" where amount is combat damage dealt (Needle Specter).</summary>
internal sealed class EventPlayerDiscardEventAmountEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-player-discard-event-amount";
    public override string Describe() => "that player discards that many cards";
    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var player = ctx.Resolution.EventController?.Player ?? PlayerId.None;
        if (!player.IsValid) return;
        var count = EventAmount.Of(ctx.Resolution);
        if (count <= 0) return;
        var hand = ZoneId.Of(ZoneKind.Hand, player);
        List<DecisionOption> options = [];
        foreach (var card in ctx.State.Cards.InZone(hand))
        {
            ctx.State.Cards.TryGetDefinition(card.DefinitionId, out var definition);
            options.Add(new DecisionOption(card.Id.Value.ToString(), definition?.Name ?? "?", card.Id));
        }
        if (options.Count == 0) { ctx.Log($"{player} has no cards to discard."); return; }
        var max = Math.Min(count, options.Count);
        ctx.Runtime.CreateDecision(new DecisionRequest(
            ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard, Describe(), options, max, max, DiscardEffect.KeyFor(ctx))
        { MoveToZone = ZoneId.Of(ZoneKind.Graveyard, player) });
    }
}

/// <summary>"that player sacrifices a permanent" where "that player" is the controller of the damage source (Michiko Konda).</summary>
internal sealed class EventSourceControllerSacrificesPermanentEffect : EffectComponent
{
    public override string Id => "event-source-controller-sacrifices-permanent";
    public override string Describe() => "that player sacrifices a permanent";

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (ctx.Resolution.EventController is not { Object: var sourceId } || ctx.State.Cards.TryGet(sourceId) is not { } source) return;
        var player = source.Controller;
        List<DecisionOption> options = [];
        foreach (var id in ctx.State.Zone(ZoneId.Battlefield).Order)
        {
            var card = ctx.State.Cards.Get(id);
            if (card.Controller != player) continue;
            var definition = ctx.State.Cards.GetDefinition(id);
            options.Add(new DecisionOption(id.ToString(), definition.Name, id));
        }
        if (options.Count == 0)
        {
            ctx.Log($"Nothing to sacrifice for '{Describe()}'.");
            return;
        }
        ctx.Runtime.CreateDecision(new DecisionRequest(
            ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard, Describe(), options, 1, 1, KeyFor(ctx)));
    }

    internal static string KeyFor(EffectContext ctx) => "sacrifice:" + ctx.Resolution.Id.Value;
}

/// <summary>"Whenever an opponent is dealt noncombat damage" or "Whenever a source you control deals
/// noncombat damage to an opponent": the damage event itself is filtered by the collector, which also
/// supplies the damaged player as the event player for event-amount effects.</summary>
internal sealed class NoncombatDamageToOpponentCondition(bool sourceControlled) : IEventAwareCondition
{
    internal bool SourceControlled { get; } = sourceControlled;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [_] && context.State.Cards.TryGet(subjects[0]) is not null;
    public string Describe() => SourceControlled
        ? "a source you control dealt noncombat damage to an opponent"
        : "an opponent was dealt noncombat damage";
}

internal sealed class DealtDamageToPlayerCondition(bool combat, bool opponent, bool watcher = false, bool Attached = false) : IEventAwareCondition
{
    internal bool Combat { get; } = combat;
    internal bool Opponent { get; } = opponent;
    internal bool Watcher { get; } = watcher;
    internal bool Attached { get; } = Attached;
    /// <summary>A subtype the watched creature must have ("a Merfolk you control").</summary>
    internal string? Subtype { get; init; }
    /// <summary>The watched creature may be anyone's ("Whenever a creature deals combat damage
    /// to one of your opponents", Edric): the collecting controller is the watcher's, not the creature's.</summary>
    internal bool AnyCreature { get; init; }
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => Attached
        ? subjects is [var host] && context.State.Cards.TryGet(context.Resolution.Source) is { } attachment && attachment.AttachedTo == host
        : Watcher
        ? subjects is [var creature] && context.State.Cards.TryGet(creature) is { } card && (AnyCreature || card.Controller == context.Controller)
            && MagicRules.HasCurrentType(context.State, creature, MagicCardTypes.Creature)
            && (Subtype is null || (Subtype.Contains(' ', StringComparison.Ordinal) || Subtype is [>= 'a' and <= 'z', ..]
                ? PermanentSubject.Read(Subtype) is { } watched && watched(context.State, card, context.Controller)
                : MagicRules.HasCurrentSubtype(context.State, creature, Subtype)))
        : subjects.Contains(context.Resolution.Source);
    public string Describe() => Combat ? "this creature dealt combat damage to a player" : "this source dealt damage to a player";
}
