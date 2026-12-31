// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever (another|a) [nontoken] creature [you control] dies, ..." and "Whenever ~ or another creature [you control] dies,
/// ..." (CR 603.6c, 603.10a): a permanent that watches creatures die. MagicRules observes the watchers before the move (like
/// Soul Net, so a watcher dying in the same event still sees the others) and queues their triggers at the graveyard move.
/// </summary>
internal sealed record DeathWatchCondition(bool Another, bool IncludesSelf, bool YouControl, bool Nontoken, bool OpponentControls = false,
    bool AttachedHost = false, string? Subtype = null, string? Qualifier = null, bool? OwnedByYou = null) : IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "a watched creature died";

    /// <summary>Whether the dying creature (last known facts) is one this watcher listens for.</summary>
    internal bool Watches(CardInstanceId watcher, PlayerId watcherController, CardInstanceId dying, PlayerId dyingController, bool dyingToken,
        CardInstanceId? watcherHost = null, MatchState? state = null) =>
        AttachedHost ? watcherHost == dying :
        // "another nontoken Elf or Berserker you control" (Skemfar Avenger): either type.
        (Subtype is null || state is not null && Subtype.Split(" or ").Any(type => MagicRules.HasCurrentSubtype(state, dying, type))) &&
        // "put into your/an opponent's graveyard": the owner is the graveyard's owner, checked before the card leaves.
        (OwnedByYou is null || state is not null && state.Cards.TryGet(dying) is { } owned
            && (owned.Owner == watcherController) == OwnedByYou.Value) &&
        // "with power 4 or greater", "with a +1/+1 counter on it", "with flying": read before the move (CR 603.10a).
        (Qualifier is null || state is not null && state.Cards.TryGet(dying) is { } died && PermanentSubject.Read("creature " + Qualifier) is { } qualified
            && qualified(state, died, watcherController)) &&
        (dying != watcher ? true : IncludesSelf || !Another)
        && (!YouControl || dyingController == watcherController)
        && (!OpponentControls || dyingController != watcherController)
        && (!Nontoken || !dyingToken);
}

internal static partial class DeathWatcher
{
    [GeneratedRegex(@"\AWhenever (?:(?<self>.+?) or another|(?<another>another)|an?) (?<nontoken>nontoken )?(?:creature|(?<subtype>[A-Z][a-z]+(?: or [A-Z][a-z]+)?)(?<typed> creature)?)(?: (?<qual1>(?:with|without) [^,]+?))?(?:(?<you> you control)|(?<opponent> an opponent controls| you don't control))?(?: (?<qual2>(?:with|without) [^,]+?))? dies, ",
        RegexOptions.CultureInvariant)]
    private static partial Regex HeadText();

    [GeneratedRegex(@"\AWhen(?:ever)? (?:equipped|enchanted) creature dies, ", RegexOptions.CultureInvariant)]
    private static partial Regex AttachedHeadText();

    [GeneratedRegex(@"\AWhenever a creature is put into (?<yard>your|an opponent's) graveyard from the battlefield, ", RegexOptions.CultureInvariant)]
    private static partial Regex PutIntoGraveyardHeadText();

    [GeneratedRegex(@"\Ait deals damage equal to its power to (?<target>target player or planeswalker|target opponent|target player|any target|each opponent|each player)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathLkiDamageBody();

    // "target opponent loses N life and you gain M life. If this is the fourth time this ability
    // has resolved this turn, transform ~." (Sephiroth, Fabled SOLDIER).
    [GeneratedRegex(@"\Atarget opponent loses (?<n>\d+) life and you gain (?<m>\d+) life\. If this is the fourth time this ability has resolved this turn, transform (?<who>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex FourthTransformBody();

    internal static (string Header, DeathWatchCondition Condition)? Head(string text, string name)
    {
        // "Whenever equipped creature dies" / "When enchanted creature dies": the creature the source was attached to as it
        // died (CR 603.10a looks back, so the Aura or Equipment still sees its host).
        if (AttachedHeadText().Match(text) is { Success: true } attached)
            return (attached.Value, new DeathWatchCondition(false, false, false, false, AttachedHost: true));
        if (PutIntoGraveyardHeadText().Match(text) is { Success: true } yardHead)
            return (yardHead.Value, new DeathWatchCondition(false, false, false, false,
                OwnedByYou: yardHead.Groups["yard"].Value == "your"));
        if (HeadText().Match(text) is not { Success: true } head) return null;
        var self = head.Groups["self"].Success;
        if (self && head.Groups["self"].Value != name && head.Groups["self"].Value != "this creature") return null;
        var qualifier = head.Groups["qual1"].Success ? head.Groups["qual1"].Value : head.Groups["qual2"].Success ? head.Groups["qual2"].Value : null;
        if (qualifier is not null && PermanentSubject.Read("creature " + qualifier) is null) return null;
        // "~ or another creature dies" without "you control" is printed too; both forms include the watcher itself.
        return (head.Value, new DeathWatchCondition(self || head.Groups["another"].Success, self, head.Groups["you"].Success,
            head.Groups["nontoken"].Success, head.Groups["opponent"].Success,
            Subtype: head.Groups["subtype"].Success ? head.Groups["subtype"].Value : null, Qualifier: qualifier));
    }

    private static bool TryReadLkiDamageBody(string body, out ITargetSpec? target, out IEffect effect)
    {
        target = null;
        effect = null!;
        if (DeathLkiDamageBody().Match(body.Trim()) is not { Success: true } match) return false;
        effect = match.Groups["target"].Value switch
        {
            "each opponent" => new DeathObjectDamageEachOpponentEffect(new DeathObjectPower()),
            "each player" => new DeathObjectDamageEachPlayerEffect(new DeathObjectPower()),
            _ => new DeathObjectDamageTargetEffect(new DeathObjectPower()),
        };
        target = match.Groups["target"].Value switch
        {
            "target player or planeswalker" => new DamageTargetSpec { PlaneswalkersOnly = true },
            "target opponent" => new PlayerTargetSpec(opponentsOnly: true),
            "target player" => new PlayerTargetSpec(),
            "any target" => new DamageTargetSpec(),
            _ => null,
        };
        return true;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (!card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            && !card.Types.Contains(MagicCardTypes.Enchantment, StringComparer.OrdinalIgnoreCase)
            && !card.Types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
            && !card.Types.Contains(MagicCardTypes.Planeswalker, StringComparer.OrdinalIgnoreCase)
            && !card.Types.Contains("Emblem", StringComparer.OrdinalIgnoreCase)) return null;
        if (Head(text, card.Name) is not { } head) return null;
        var body = text[head.Header.Length..];
        // "return that card to the battlefield under your control": the attached host's card moved on (DiedCardMove).
        if (head.Condition.AttachedHost && DiedCardMove.Read(body) is { } move)
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [], [move], text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // Creature Bond: damage equal to the dead host's toughness to its controller.
        if (head.Condition.AttachedHost && CreatureBondDamageEffect.MatchesBody(body, card.Name))
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [], [new CreatureBondDamageEffect()],
                text, [head.Condition], needsOnBattlefield: false, step: "");
        // Heirloom Blade's reveal: it shares a type with the dead host, read at resolution.
        if (head.Condition.AttachedHost && body == HeirloomRevealEffect.BodyText)
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [new PlayerTargetSpec()], [new HeirloomRevealEffect()], text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // "target opponent loses N life and you gain M life. If this is the fourth time this
        // ability has resolved this turn, transform ~." (Sephiroth, Fabled SOLDIER).
        if (FourthTransformBody().Match(body.Trim()) is { Success: true } fourth
            && int.TryParse(fourth.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fourthLoss)
            && int.TryParse(fourth.Groups["m"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fourthGain)
            && (fourth.Groups["who"].Value == card.Name || fourth.Groups["who"].Value == "this creature"
                || card.Name.Contains(',') && fourth.Groups["who"].Value == card.Name[..card.Name.IndexOf(',')]))
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [],
                [new PlayerTargetSpec(opponentsOnly: true)],
                [new LoseLifeTargetPlayerEffect(fourthLoss), new ChangeLifeEffect(fourthGain), new FourthResolutionTransformEffect()],
                text, [head.Condition], needsOnBattlefield: false, step: "");
        // "return it to the battlefield under its owner's control with a flying counter on it" (Luminous Broodmoth).
        if (body.Trim() == "return it to the battlefield under its owner's control with a flying counter on it.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [],
                [new ReturnDiedCreatureWithCounterEffect("flying")], text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // "that creature's controller may draw a card" (Fecundity): the one "that creature"
        // body the trigger readers name exactly (the dying creature's controller is the event
        // player, and the optional asks them).
        if (body.Trim() == "that creature's controller may draw a card.")
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [],
                [new OptionalTriggerEffect([new EventPlayerDrawEffect(1)])], text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // "it deals damage equal to its power to ..." (Stalking Vengeance): the dying creature is the damage source.
        if (TryReadLkiDamageBody(body, out var damageTarget, out var damageEffect))
        {
            var ability = new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [],
                damageTarget is null ? [damageEffect] : [new TargetedBody(damageTarget, [damageEffect])], text, [head.Condition],
                needsOnBattlefield: false, step: "");
            return damageTarget is null ? ability : TargetedTriggerBody.Expand(ability);
        }
        // Death last-known information ("its power/toughness", "that creature's toughness") is read before the move.
        if (ExactTriggerBody.Read(body, card.Name, deathLki: true) is { Count: > 0 } deathEffects && !ExactTriggerBody.HasUnanswerableScry(deathEffects))
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [], deathEffects, text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // "it" in the body is the dying creature, which no clause here can name.
        if (System.Text.RegularExpressions.Regex.IsMatch(body, @"\bit\b|\bits\b|\bthat creature\b")) return null;
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [], effects, text, [head.Condition],
                needsOnBattlefield: false, step: "");
        // A single-target body ("Whenever ~ or another creature dies, target player loses 1 life and you gain 1 life."): the target
        // is chosen as the trigger is put on the stack (TargetedTriggerBody).
        return TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted
            ? TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnCreatureDied, [], [], [targeted],
                text, [head.Condition], needsOnBattlefield: false, step: ""))
            : null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnCreatureDied, Costs.Count: 0, Step.Length: 0 }
            || Head(ability.Text, definition.Name) is not { } head) return false;
        var condition = head.Condition;
        var body = ability.Text[head.Header.Length..];
        if (ability.Conditions is not [DeathWatchCondition carried] || carried != condition) return false;
        if (ability.Targets.Count > 0)
        {
            if (ability.Effects is [LoseLifeTargetPlayerEffect fourthLoss, ChangeLifeEffect fourthGain, FourthResolutionTransformEffect]
                && FourthTransformBody().Match(body.Trim()) is { Success: true } fourthCheck
                && int.TryParse(fourthCheck.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fourthN)
                && int.TryParse(fourthCheck.Groups["m"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fourthM)
                && fourthLoss.Amount == fourthN && fourthGain.Amount == fourthM
                && ability.Targets is [PlayerTargetSpec { OpponentsOnly: true }]) return true;
            if (TryReadLkiDamageBody(body, out var lkiTarget, out var lkiEffect) && lkiTarget is not null
                && ability.Effects is [var actualEffect] && ability.Targets is [var actualTarget]
                && actualTarget.GetType() == lkiTarget.GetType() && actualTarget.Describe() == lkiTarget.Describe()
                && actualEffect is DeathObjectDamageTargetEffect && actualEffect.Id == lkiEffect.Id)
                return true;
            return TargetedTriggerBody.Supports(definition, ability);
        }
        if (ability.Effects is [ReturnDiedCreatureWithCounterEffect returned]
            && returned.CounterKind == "flying"
            && body.Trim() == "return it to the battlefield under its owner's control with a flying counter on it.") return true;
        if (TryReadLkiDamageBody(body, out var lkiUntargeted, out var lkiUntargetedEffect) && lkiUntargeted is null
            && ability.Effects is [var actualUntargeted] && actualUntargeted.GetType() == lkiUntargetedEffect.GetType()
            && actualUntargeted.Id == lkiUntargetedEffect.Id) return true;
        if (condition.AttachedHost && ability.Effects is [DiedCardMoveEffect moved]
            && DiedCardMove.Read(body)?.Id == moved.Id) return true;
        if (condition.AttachedHost && ability.Effects is [HeirloomRevealEffect]
            && body == HeirloomRevealEffect.BodyText) return true;
        if (condition.AttachedHost && ability.Effects is [CreatureBondDamageEffect]
            && CreatureBondDamageEffect.MatchesBody(body, definition.Name)) return true;
        return ExactTriggerBody.Matches(body, definition.Name, ability.Effects, deathLki: true)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }

    internal static bool MayWatch(CardDefinition definition) => definition.OracleText.Contains(" dies, ", StringComparison.Ordinal)
        || definition.OracleText.Contains(" die, ", StringComparison.Ordinal) // a once-each-turn batch head (TriggerOncePerTurn)
        || definition.OracleText.Contains(" graveyard from the battlefield, ", StringComparison.Ordinal);
}

/// <summary>
/// "If this is the fourth time this ability has resolved this turn, transform ~."
/// (Sephiroth, Fabled SOLDIER): resolutions this turn are stamped on the source as
/// turn-bound entries (they expire at cleanup), and the fourth transforms it.
/// </summary>
internal sealed class FourthResolutionTransformEffect : EffectComponent
{
    internal const string Kind = "magic.fourth-resolution";

    public override string Id => "fourth-resolution-transform";
    public override string Describe() => "if this is the fourth time this ability has resolved this turn, transform this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var resolved = source.TurnBound.Count(entry => entry.Kind == Kind && entry.ExpiresOnTurn == context.State.TurnNumber);
        source.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
        if (resolved + 1 == 4) new TransformSelfEffect().Resolve(context);
    }
}
