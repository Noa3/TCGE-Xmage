// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Single-target trigger bodies for the card's own entry and attack triggers: "target creature gets +2/+2 until end of
/// turn", "target creature can't block this turn", "put a +1/+1 counter on target creature you control", "tap/untap/destroy
/// target &lt;permanent&gt;", "return target &lt;permanent&gt; to its owner's hand", "~ deals N damage to target creature" and
/// "target creature gains &lt;keyword&gt; until end of turn", optionally behind "you may". The target is chosen when the
/// trigger is put on the stack through the shared targeted-trigger protocol (<see cref="TargetedEntryPrograms.GenericTarget"/>).
/// </summary>
internal static partial class TargetedTriggerBody
{
    // The subjects EntryPermanentTargetSpec can judge on its own.
    private static readonly string[] CreatureSubjects =
        ["creature", "creature you control", "creature an opponent controls", "tapped creature"];
    private static readonly string[] PermanentSubjects =
    [
        .. CreatureSubjects, "permanent", "nonland permanent", "artifact", "enchantment", "artifact or enchantment", "land",
        "creature or enchantment", "artifact an opponent controls", "enchantment an opponent controls",
        "artifact or enchantment an opponent controls", "permanent an opponent controls", "nonland permanent an opponent controls",
        "land an opponent controls",
    ];

    internal static bool IsGrantable(string keyword) => GrantableKeywords.Contains(keyword);

    private static readonly HashSet<string> GrantableKeywords = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flying, MagicKeywords.FirstStrike, MagicKeywords.Trample, MagicKeywords.Vigilance, MagicKeywords.Haste,
        MagicKeywords.Lifelink, MagicKeywords.Deathtouch, MagicKeywords.Menace, MagicKeywords.Indestructible, MagicKeywords.Hexproof,
        MagicKeywords.Reach, MagicKeywords.DoubleStrike,
        // Evasion that blocking reads through HasBlockingKeyword, which sees a turn-bound grant.
        MagicKeywords.Fear, MagicKeywords.Intimidate, MagicKeywords.Shadow, MagicKeywords.Horsemanship, MagicKeywords.Skulk,
        MagicKeywords.Plainswalk, MagicKeywords.Islandwalk, MagicKeywords.Swampwalk, MagicKeywords.Mountainwalk, MagicKeywords.Forestwalk,
    };

    [GeneratedRegex(@"\Atarget (?<subject>.+?) gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and gains (?<kw>[a-z ,]+?))? until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pump();
    // "Target creature gets +2/+0 until end of turn and can't be blocked this turn." / "... and can attack this turn as though it didn't have defender."
    [GeneratedRegex(@"\Atarget (?<subject>.+?) gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and gains (?<kw>[a-z ,]+?))? until end of turn and (?<permission>can't be blocked this turn|is unblockable this turn|can attack this turn as though it didn't have defender)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PumpThenPermission();
    [GeneratedRegex(@"\Atarget (?<subject>.+?) gains (?<kw>[a-z ,]+?) until end of turn and (?<permission>can't be blocked this turn|is unblockable this turn)\z", RegexOptions.CultureInvariant)]
    private static partial Regex GainsThenPermission();
    [GeneratedRegex(@"\Atarget (?<subject>.+?) is unblockable this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex IsUnblockable();
    [GeneratedRegex(@"\Atarget (?<subject>.+?) can attack this turn as though it didn't have defender\z", RegexOptions.CultureInvariant)]
    private static partial Regex CanAttackIgnoringDefender();
    // "Target creature has base power and toughness 4/4 until end of turn." / "Until end of turn, target creature you control has base power and toughness 5/5 and gains trample."
    [GeneratedRegex(@"\A(?:(?<eot>until end of turn), )?target (?<subject>.+?) has base power and toughness (?<p>\d{1,2})/(?<t>\d{1,2})(?<eot2> until end of turn)?(?: and gains? (?<kw>[a-z ,]+?))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetBasePowerToughness();
    // "Target creature becomes 1/1 until end of turn." / "Until end of turn, target creature becomes 3/3 and gains trample."
    [GeneratedRegex(@"\A(?:(?<eot>until end of turn), )?target (?<subject>.+?) becomes (?<p>\d{1,2})/(?<t>\d{1,2})(?: and gains? (?<kw>[a-z ,]+?))?(?<eot2> until end of turn)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetBecomesBasePowerToughness();

    // "Target creature gets -1/-1 until end of turn. Morbid - That creature gets -13/-13 until end of turn instead if a creature died this turn." (Tragic Slip).
    [GeneratedRegex(@"\Atarget creature gets -1/-1 until end of turn\. morbid [-\u2014]+ that creature gets -13/-13 until end of turn instead if a creature died this turn\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TragicSlipBody();

    // "Target creature gets -2/-2 until end of turn. Landfall - If you had a land enter the battlefield under your control this turn, that creature gets -4/-4 until end of turn instead." (Tomb Hex).
    [GeneratedRegex(@"\Atarget creature gets -2/-2 until end of turn\. landfall [-\u2014]+ if you had a land enter the battlefield under your control this turn, that creature gets -4/-4 until end of turn instead\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TombHexBody();

    // "Target creature gets -1/-1 until end of turn. If it's a Cyclops, destroy it." (Eye Gouge).
    [GeneratedRegex(@"\Atarget creature gets -1/-1 until end of turn\. if it's a cyclops, destroy it\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EyeGougeBody();

    // "Tap target creature. Metalcraft - If you control three or more artifacts, exile that creature." (Dispatch).
    [GeneratedRegex(@"\Atap target creature\. metalcraft [-\u2014]+ if you control three or more artifacts, exile that creature\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DispatchBody();
    [GeneratedRegex(@"\Atarget (?<subject>.+?) gains (?<kw>[a-z ,]+?) until (?<duration>end of turn|your next upkeep)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Gains();
    [GeneratedRegex(@"\Atarget (?<who>player|opponent) reveals their hand\. You choose (?<what>a card|an? [a-z ,]+? card) from it\. That player discards that card\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandRevealDiscardBody();

    [GeneratedRegex(@"\Atarget (?<who>player|opponent) reveals their hand(?:\.\s*[Yy]ou choose| and you choose) (?<what>a card|an? [a-z ,]+? card) from it(?:\. Exile| and exile) that card\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandRevealExileBody();

    [GeneratedRegex(@"\Atarget (?<who>player|opponent) reveals their hand(?:\.\s*[Yy]ou choose| and you choose) (?<what>a card|an? [a-z ,]+? card) from it\. Exile that card until (?<source>.+?) leaves the battlefield\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandRevealExileUntilLeavesBody();

    [GeneratedRegex(@"\Aput (?<n>two|three|four|five|six) (?<kind>\+1/\+1|-1/-1|[a-z]+) counters on target (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SeveralCounters();

    // "tap target creature an opponent controls and put a stun counter on it." (Ultros, Obnoxious Octopus).
    [GeneratedRegex(@"\Atap target (?<subject>.+?) and put (?<n>a|an|one|two|three|four|\d+) stun counters? on it\z", RegexOptions.CultureInvariant)]
    private static partial Regex TapAndStun();

    [GeneratedRegex(@"\Aput (?<n>a|an|one|\d+) (?<kind>\+1/\+1|-1/-1|[a-z]+(?: [a-z]+)*?) counters? on target (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex OneCounterOnTarget();

    private static readonly HashSet<string> RuleBearingCounters = new(StringComparer.Ordinal)
    {
        "shield", "stun", "finality", "defense", "loyalty", "lore", "time", "poison", "experience",
    };

    [GeneratedRegex(@"\Aput (?<n>two|three|four|five|six) \+1/\+1 counters on target (?<subject>.+?)\. If it isn't a creature, it becomes a (?<p>\d+)/(?<t>\d+) (?<subtype>[A-Z][A-Za-z]+) creature in addition to its other types\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountersThenAnimate();

    [GeneratedRegex(@"\Atarget (?<subject>.+?) gets \+(?<p>\d{1,3})/\+(?<t>\d{1,3}) for each other attacking creature and gains (?<kw>[a-z ]+?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex OtherAttackersPump();

    [GeneratedRegex(@"\Atarget (?<subject>.+?) gets \+X/\+X until end of turn, where X is the number of (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandSizePump();

    // "until end of turn, target creature gains trample and gets +X/+X, where X is the number of creatures you control" (Appeal).
    [GeneratedRegex(@"\Auntil end of turn, target creature gains (?<kw>.+?) and gets \+X/\+X, where X is the number of (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AppealPump();

    [GeneratedRegex(@"\A(?:you may )?move any number of \+1/\+1 counters from (?<src>.+?) onto (?:another )?target (?<subj>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MoveCountersToTarget();

    [GeneratedRegex(@"\Ayou may destroy up to three target (?<subj>.+?) permanents\. For each permanent put into a graveyard this way, its controller (?:puts a (?<stats>\d+/\d+) (?<cols>[a-z ]+?) (?<subtype>[A-Z][a-z]+) creature token onto the battlefield|creates a (?<stats>\d+/\d+) (?<cols>[a-z ]+?) (?<subtype>[A-Z][a-z]+) creature token)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TerastodonBody();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to its power to (?<whom>any target|target .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PowerDamage();

    // "~ deals X damage to target creature, where X is the number of permanents you control that are creatures and/or Vehicles" (Collision Course).
    [GeneratedRegex(@"\A(?<who>.+?) deals X damage to target creature, where X is the number of permanents you control that are creatures and/or Vehicles\.?\z", RegexOptions.CultureInvariant)]
    internal static partial Regex CountedDamage();

    // "~ deals damage to target creature equal to the number of lands you control" (Ruin, Struggle).
    [GeneratedRegex(@"\A(?<who>.+?) deals damage to target creature equal to the number of lands you control\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountedLandsDamage();

    // "~ deals damage to any target equal to the number of +1/+1 counters on ~" (Preyseizer Dragon).
    [GeneratedRegex(@"\A(?<who>.+?) deals damage to any target equal to the number of \+1/\+1 counters on (?<src>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyTargetPlusOneCountersDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to target (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Damage();
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to (?<whom>any target|target player|target opponent)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyTargetDamage();
    // "~ deals X damage to any target" behind a "you may pay {X}..." payment (Flameblast Dragon).
    [GeneratedRegex(@"\A(?<who>.+?) deals X damage to any target\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnnouncedXDamage();
    [GeneratedRegex(@"\Ahave target (?<subject>.+?) (?<verb>get|gain|become)(?<rest> .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HaveTarget();
    [GeneratedRegex(@"\A(?:have )?(?<who>.+?) fights? target (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceFight();
    [GeneratedRegex(@"\Aexile target (?<subject>.+?) until (?<who>.+) leaves the battlefield\z", RegexOptions.CultureInvariant)]
    private static partial Regex UntilLeaves();

    private static bool IsSource(string who, string cardName) =>
        who == cardName || who is "this creature" or "this enchantment" or "this artifact" or "this permanent" or "this Vehicle"
            or "this Equipment"
        || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')]
        // A follow-up reader lower-cases the first word of "If you do, Brawl-Bash Ogre ...".
        || who.Length > 1 && char.IsLower(who[0]) && !who.StartsWith("this ", StringComparison.Ordinal)
            && IsSource(char.ToUpperInvariant(who[0]) + who[1..], cardName);

    /// <summary>The single-target program of this body, or null.</summary>
    internal static TargetedBody? Read(string body, string cardName, bool allowSpellBody = true, bool another = false) =>
        // A question asked on resolution (tap or untap, a color) waits as the program's last instruction (ResolutionChoice.Trailing).
        ReadAny(body, cardName, allowSpellBody, another) is { } read
        && !read.Effects.Take(read.Effects.Count - 1).Any(effect => effect is TapOrUntapTargetEffect) ? read : null;

    private static TargetedBody? ReadAny(string body, string cardName, bool allowSpellBody, bool another) =>
        ObuunRecipe.Read(body, cardName)
        ?? EmeriaShepherdRecipe.Read(body, cardName)
        ?? ScaretillerRecipe.ReadTargeted(body, cardName)
        // "it deals 3 damage divided as you choose among one, two, or three targets." (DividedDamageAmong)
        ?? (DividedDamageAmong.Read(body, cardName) is { } divided ? new TargetedBody(divided.Spec, [divided.Effect]) : null)
        // "exile ... . You may cast that card ..." (Hostage Taker, Dire Fleet Daredevil): the exile and its permission (ExileCastGrant.cs).
        ?? ExileGrantBody(body, cardName, allowSpellBody, another)
        ?? MultiTargetBody(body, cardName, allowSpellBody, another)
        ?? ReadOwn(body, cardName, allowSpellBody, another) ?? ReadCounted(body, cardName, allowSpellBody, another)
        ?? ReadWithThenClause(body, cardName, allowSpellBody, another)
        ?? ReadWithTail(body, cardName, allowSpellBody, another) ?? ReadWithLead(body, cardName, allowSpellBody, another)
        ?? ReadWithJoinedLife(body, cardName, allowSpellBody, another)
        // "until end of turn, target creature gets +2/+0 and gains trample.": the duration-last wording.
        ?? (SpellInterpreter.UnfrontDuration(body.Trim()) is { } unfronted ? ReadAny(unfronted, cardName, allowSpellBody, another) : null)
        // The counted fronted form ("until end of turn, target attacking creature gets +1/+1 for each
        // other attacking creature and gains double strike.", Paladin Class): the same instruction
        // with the duration moved to the end, for a single-sentence body.
        ?? (FrontedDurationLast(body.Trim()) is { } frontedLast ? ReadAny(frontedLast, cardName, allowSpellBody, another) : null);

    private static string? FrontedDurationLast(string text)
    {
        const string prefix = "until end of turn, ";
        return text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && text.EndsWith('.')
            && !text[prefix.Length..^1].Contains(". ", StringComparison.Ordinal)
            ? text[prefix.Length..^1] + " until end of turn." : null;
    }

    /// <summary>
    /// "tap up to two target creatures your opponents control." / "put a +1/+1 counter on each of up to two target Merfolk you
    /// control." / "destroy two target artifacts.": one targeted instruction for several different objects (MultiTargetGroup),
    /// chosen together as the trigger is put on the stack; the instruction runs once per target (EachTargetEffect).
    /// </summary>
    private static TargetedBody? MultiTargetBody(string body, string cardName, bool allowSpellBody, bool another)
    {
        var text = body.Trim();
        // "... Those creatures don't untap during their controllers' untap steps for as long as you control ~." (ControlLockedTap).
        var locked = ControlLockedTap.StripClosing(text, cardName);
        if (locked is not null) text = locked + ".";
        if (text.Length < 2 || !text.Contains(" target ", StringComparison.Ordinal) && !text.StartsWith("up to ", StringComparison.Ordinal)
            && !text.StartsWith("support ", StringComparison.Ordinal)) return null;
        var capital = char.ToUpperInvariant(text[0]) + text[1..];
        // Support N on a permanent puts the counters on other creatures (CR 701.41a).
        capital = Regex.Replace(ExactActivationBody.WithoutReminder(capital), @"\ASupport (two|three|four|five|[2-5])\.\z", m =>
            $"Put a +1/+1 counter on each of up to {(m.Groups[1].Value switch { "2" => "two", "3" => "three", "4" => "four", "5" => "five", var word => word })} other target creatures.");
        if (MultiTargetGroup.ReadAny(capital) is not { Closing.Length: 0 } group) return null;
        var single = char.ToLowerInvariant(group.Single[0]) + group.Single[1..];
        if (ReadOwn(single, cardName, allowSpellBody, another) is not { } read
            || read.Effects.Count == 0 || !read.Effects.All(IsTargetEffect)) return null;
        TargetSpec? slot = read.Spec switch
        {
            TargetSpec { Count: 1 } plain => plain,
            EntryPermanentTargetSpec { UpToOne: false } permanent => new TargetSpec(permanent.Describe(),
                (state, chooser, id) => permanent.IsLegalTarget(state, id, chooser)),
            _ => null,
        };
        if (slot is null) return null;
        if (locked is not null && read.Effects is not [TapTargetEffect]) return null;
        return new TargetedBody(new UpToTargetsSpec(slot, group.Count, group.Min) { ExcludesSource = ExcludesSource(read.Spec) },
            [new EachTargetEffect(group.Count, locked is null ? read.Effects : [new TapLockedWhileSourceControlledEffect()])]);
    }

    // Fallback: "exile target creature card from a graveyard. Create a 2/2 black Zombie creature token." - one targeted
    // sentence, then one or two untargeted sentences that do not refer back to it (ExactTriggerBody), in printed order.
    // "<targeted instruction> and you gain 4 life." (Demonic Pact): the controller's own life change joined to the sentence.
    [GeneratedRegex(@"\A(?<head>[^.]+?) and you (?<verb>gain|lose) (?<n>\d+) life\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex JoinedLifeTail();

    private static TargetedBody? ReadWithJoinedLife(string body, string cardName, bool allowSpellBody, bool another)
    {
        if (JoinedLifeTail().Match(body.Trim()) is not { Success: true } joined
            || joined.Groups["head"].Value.Contains(" and ", StringComparison.Ordinal)
            || ReadOwn(joined.Groups["head"].Value + ".", cardName, allowSpellBody, another) is not { } head
            || head.Effects.Any(effect => effect is OptionalTriggerEffect or OptionalPaymentEffect or ResolutionChoiceEffect)) return null;
        var amount = int.Parse(joined.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
        return new TargetedBody(head.Spec, [.. head.Effects, new ChangeLifeEffect(joined.Groups["verb"].Value == "lose" ? -amount : amount)], head.FromSpell);
    }

    private static TargetedBody? ReadWithTail(string body, string cardName, bool allowSpellBody, bool another)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (!text.EndsWith('.') || text.Contains('"')) return null;
        var sentences = WithStillALandJoined(Regex.Split(text[..^1], @"(?<=\.)\s+(?=[A-Z])").Select(sentence => sentence.Trim().TrimEnd('.')).ToArray());
        if (sentences.Length is < 2 or > 3) return null;
        if (ReadOwn(sentences[0] + ".", cardName, allowSpellBody, another) is not { } head
            || head.Effects.Any(effect => effect is OptionalTriggerEffect or OptionalPaymentEffect)) return null;
        var tail = new List<IEffect>();
        foreach (var sentence in sentences.Skip(1))
        {
            // "Untap that creature." / "It gains haste until end of turn.": the pronoun names the head's one target, so the
            // sentence is read as the same targeted instruction on that target (its effects act on target 0 as well).
            // "That creature is a black Zombie in addition to its other colors and types." after a reanimation of the target.
            if (head.Effects is [.., ReanimateTargetEffect] && AddedCharacteristics.Read(sentence) is { } added)
            {
                tail.Add(added);
                continue;
            }
            // "You gain life equal to its toughness." / "You lose life equal to its power.": the controller's
            // life change measured by the head's one target (read after the head has moved it, CR 608.2h).
            if (TargetStatLifeTail().Match(sentence) is { Success: true } statTail)
            {
                IDynamicValue measure = statTail.Groups["stat"].Value switch
                {
                    "power" => new TargetPower(0),
                    "toughness" => new TargetToughness(0),
                    _ => new TargetManaValueAmount(0),
                };
                tail.Add(new ChangeLifeEffect(statTail.Groups["lose"].Value == "lose"
                    ? new ScaledValue(measure, -1) : measure));
                continue;
            }
            // "Then if <condition>, <instruction>." (Emeritus of Truce): a mid-body condition on the tail.
            if (ThenIfTail().Match(sentence) is { Success: true } thenIf
                && InterveningIfGate.ReadStateCondition(thenIf.Groups["cond"].Value, cardName) is { } tailHolds)
            {
                var tailRest = thenIf.Groups["rest"].Value;
                var loweredRest = char.ToLowerInvariant(tailRest[0]) + tailRest[1..];
                if (ExactTriggerBody.Read(loweredRest + ".", cardName) is not { Count: > 0 } inner
                    || inner.Any(ExactTriggerBody.IsQuestion) || inner.Any(effect => effect is InterveningIfGate)) return null;
                tail.Add(new ConditionalClauseEffect(tailHolds, inner));
                continue;
            }
            // "Its controller manifests dread / the top card of their library.": the manifesting player is the head
            // target's controller (a permanent) or the countered spell's controller (a stack target).
            if (ExactTriggerBody.ItsControllerManifestsTail().Match(sentence) is { Success: true } itsManifest)
            {
                var who = head.Spec is StackTargetSpec ? ManifestWho.StackTargetController : ManifestWho.TargetController;
                tail.Add(itsManifest.Groups["dread"].Success
                    ? new ManifestDreadEffect(who) : new ManifestTopEffect(1, who));
                continue;
            }
            // Puppeteer Clique's tail on its reanimation head: "It gains haste. At the
            // beginning of your next end step, exile it." Both sentences act on the head's target.
            if (head.Effects is [.., ReanimateTargetEffect])
            {
                if (sentence == "It gains haste")
                {
                    tail.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Haste));
                    continue;
                }
                if (sentence == "At the beginning of your next end step, exile it")
                {
                    tail.Add(new MarkExileAtNextEndStepEffect());
                    continue;
                }
            }
            if (AnimatedTargetTail(sentence, head.Spec, cardName) is { } animatedTail) { tail.AddRange(animatedTail); continue; }
            if (TailBackReference().IsMatch(sentence))
            {
                if (SameTargetTail(sentence, head.Spec, cardName) is not { } again) return null;
                tail.AddRange(again);
                continue;
            }
            var lowered = sentence.StartsWith(cardName, StringComparison.Ordinal) ? sentence : char.ToLowerInvariant(sentence[0]) + sentence[1..];
            if (ExactTriggerBody.Read(lowered + ".", cardName) is not { Count: > 0 } part || part.Any(ExactTriggerBody.IsQuestion)
                || part.Any(effect => effect is InterveningIfGate or OptionalTriggerEffect)) return null;
            tail.AddRange(part);
        }
        return new TargetedBody(head.Spec, [.. head.Effects, .. tail], head.FromSpell);
    }

    // One compound sentence "target instruction, then untargeted instruction" ("Destroy target creature, then proliferate.",
    // "Destroy target artifact or enchantment, then populate."): the targeted head gives the one target slot and its effects,
    // and the strict exact-clause reader reads the tail. Only tails that do not refer back to the target or source, do not ask
    // a question ahead of another instruction, and are ordinary spell/trigger instructions are accepted.
    private static TargetedBody? ReadWithThenClause(string body, string cardName, bool allowSpellBody, bool another)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (!text.EndsWith('.') || text.Contains('"') || text.Contains(". ", StringComparison.Ordinal)) return null;
        var trimmed = text[..^1];
        var at = trimmed.IndexOf(", then ", StringComparison.Ordinal);
        if (at <= 0 || trimmed.IndexOf(", then ", at + 1, StringComparison.Ordinal) >= 0) return null;
        var headText = trimmed[..at].Trim();
        var tailText = trimmed[(at + ", then ".Length)..].Trim();
        if (headText.Length == 0 || tailText.Length == 0 || tailText.Contains(" target ", StringComparison.OrdinalIgnoreCase)) return null;
        // A third-person finite verb ("then discards four cards") has an elided subject (the head's player); reading it as
        // the spell/trigger controller's own discard would be the wrong player, so only imperative/self-contained tails go on.
        if (Regex.IsMatch(tailText, @"\A(?:adds|amasses|creates|discards|draws|exiles|gains|loses|mills|sacrifices|shuffles|puts|reveals)\b", RegexOptions.IgnoreCase))
            return null;
        if (ReadOwn(headText + ".", cardName, allowSpellBody, another) is not { } head || head.Effects.Count == 0) return null;
        var lowered = char.ToLowerInvariant(tailText[0]) + tailText[1..];
        if (ExactTriggerBody.Read(lowered + ".", cardName) is not { Count: > 0 } tail) return null;
        if (!tail.All(effect => effect is ProliferateEffect or PopulateEffect or AmassEffect or DrawCardsEffect
                or DiscardEffect or MillSelfEffect or ChangeLifeEffect or CreateTokenEffect)) return null;
        if (tail.Any(effect => effect is not ProliferateEffect && ExactTriggerBody.IsQuestion(effect))
            && tail[^1] is not ResolutionChoiceEffect) return null;
        return new TargetedBody(head.Spec, [.. head.Effects, .. tail], head.FromSpell);
    }

    // Mirror of ReadWithTail for one compound sentence: an untargeted lead clause, then a
    // targeted instruction joined by " and " ("you gain 3 life and suspect up to one target
    // creature your opponent controls", Absolving Lammasu). The lead runs first; the target
    // is chosen as the trigger is put on the stack either way.
    private static TargetedBody? ReadWithLead(string body, string cardName, bool allowSpellBody, bool another)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (!text.EndsWith('.') || text.Contains('"') || text.Contains(". ", StringComparison.Ordinal)) return null;
        var trimmed = text[..^1];
        var at = trimmed.LastIndexOf(" and ", StringComparison.Ordinal);
        if (at < 0) return null;
        var lead = trimmed[..at];
        var tail = trimmed[(at + " and ".Length)..];
        if (ExactTriggerBody.Read(lead + ".", cardName) is not { Count: > 0 } leadEffects
            || leadEffects.Any(ExactTriggerBody.IsQuestion)
            || leadEffects.Any(effect => effect is InterveningIfGate or OptionalTriggerEffect or OptionalPaymentEffect)) return null;
        if (ReadOwn(tail + ".", cardName, allowSpellBody, another) is not { } targeted) return null;
        return new TargetedBody(targeted.Spec, [.. leadEffects, .. targeted.Effects], targeted.FromSpell);
    }

    [GeneratedRegex(@"\A(?:It|That (?:creature|permanent|artifact|enchantment|land)) (?<rest>.+)\z|\A(?<verb>Untap|Tap|Exile|Destroy|Regenerate|Goad) (?:it|that (?:creature|permanent|artifact|enchantment|land))\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex PronounTail();

    [GeneratedRegex(@"\AThen if (?<cond>.+), (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThenIfTail();

    [GeneratedRegex(@"\AYou (?<lose>lose|gain) life equal to (?:its|that (?:creature|permanent|artifact|enchantment)'s) (?<stat>power|toughness|mana value|converted mana cost)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex TargetStatLifeTail();

    [GeneratedRegex(@"\bup to one (?:(?<other>other|another) )?target ", RegexOptions.CultureInvariant)]
    private static partial Regex UpToOneTarget();

    [GeneratedRegex(@"\Again control of target (?<subject>[a-z ]+?) until end of turn\. Untap (?:it|that creature)\. (?:It|That creature) gains haste until end of turn\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Threaten();

    [GeneratedRegex(@"\Again control of target (?<subject>[a-z ]+?) until end of turn\. Untap (?:it|that creature)\. Until end of turn, (?:it|that creature) gains haste and becomes an? (?<type>[A-Z][a-z]+) in addition to its other types\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex ThreatenWithType();

    [GeneratedRegex(@"\Asuspect target (?<subject>[a-z ]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SuspectTarget();

    [GeneratedRegex(@"\A(?<eot>until end of turn, )?target (?<subject>[a-z ]+?) becomes (?<rest>an? (?:\d{1,2}/\d{1,2} )?.+?)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AnimateTarget();

    [GeneratedRegex(@"\Atarget (?<subject>[a-z ,'-]+?) gains protection from (?<what>.+?) until (?:the )?end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProtectionGrant();
    [GeneratedRegex(@"\Auntil your next turn, target (?<subject>.+?) can't be blocked\z", RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedUntilNextTurn();

    [GeneratedRegex(@"\Acopy target (?<kind>instant or sorcery|instant|sorcery) spell\. You may choose new targets for the copy\z", RegexOptions.CultureInvariant)]
    private static partial Regex CopySpell();

    // "~ deals damage to target spell's controller equal to that spell's converted mana cost" (Refuse).
    [GeneratedRegex(@"\A(?<who>.+?) deals damage to target spell's controller equal to that spell's converted mana cost\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpellControllerDamage();

    [GeneratedRegex(@"\Again control of target (?<subject>[a-z0-9 ,'-]+?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex GainControlAlone();

    /// <summary>
    /// A back-referring sentence after a single-target head, read as the same targeted clause: the pronoun becomes the head's
    /// printed target phrase, and the reading must name exactly that target again. Only permanent targets (EntryPermanentTargetSpec).
    /// </summary>
    internal static IReadOnlyList<IEffect>? SameTargetTail(string sentence, ITargetSpec head, string cardName)
    {
        if (head is not EntryPermanentTargetSpec { IsUnqualified: true, Another: false } permanent
            || PronounTail().Match(sentence) is not { Success: true } match) return null;
        var phrase = "target " + permanent.Subject;
        var text = match.Groups["verb"].Success ? match.Groups["verb"].Value.ToLowerInvariant() + " " + phrase : phrase + " " + match.Groups["rest"].Value;
        return Clause(text, cardName) is { Spec: EntryPermanentTargetSpec { IsUnqualified: true, Another: false } again } read
            && again.Subject == permanent.Subject && read.Effects.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect))
            ? read.Effects : null;
    }

    [GeneratedRegex(@"\A(?:If|Otherwise|That|Those|It|They|Its|Then)\b|\b(?:it|its|that card|that creature|that player|those cards|this way|them|instead|the exiled card)\b", RegexOptions.CultureInvariant)]
    private static partial Regex TailBackReference();

    // Fallback: "target creature gets +1/+1 until end of turn for each ..." / "..., where X is the number of ...": the
    // counted instruction (CountedAmount) on the one target every count shares. The source may have left (a leave trigger),
    // so counts of its counters or attachments are refused.
    private static TargetedBody? ReadCounted(string body, string cardName, bool allowSpellBody, bool another)
    {
        if (!body.Contains(" for each ", StringComparison.Ordinal) && !body.Contains("where X is", StringComparison.Ordinal)
            && CountedEqualTo.Rewrite(body.Trim()) is null) return null;
        var sentence = ExactActivationBody.WithoutReminder(body.Trim());
        if (CountedAmount.TemplateOf(sentence) is not { } template
            || AnnouncedXSpell.TextsFor(template, 2).Select(text => ReadOwn(text, cardName, allowSpellBody, another))
                .FirstOrDefault(read => read is not null) is not { } sample) return null;
        var spec = sample.Spec.Describe();
        return CountedAmount.Read(sentence, cardName,
            text => ReadOwn(text, cardName, allowSpellBody, another) is { } read && read.Spec.Describe() == spec ? read.Effects : null,
            onBattlefield: false) is { } counted ? new TargetedBody(sample.Spec, [counted]) : null;
    }

    [GeneratedRegex(@"\btarget (?<subject>[a-z ,'-]+?) that player controls\b", RegexOptions.CultureInvariant)]
    private static partial Regex ThatPlayerControls();

    private static TargetedBody? ReadOwn(string body, string cardName, bool allowSpellBody = true, bool another = false)
    {
        // "destroy target artifact that player controls": the plain target, chosen among the event player's permanents (the
        // trigger family must supply that player, EventPlayer.Supplied).
        if (ThatPlayerControls().Matches(body) is { Count: 1 } thatPlayer
            && body.Split("that player").Length == 2 && !body.Contains("that player's", StringComparison.Ordinal))
        {
            var plain = ThatPlayerControls().Replace(body, "target ${subject}");
            return ReadOwnPlain(plain, cardName, allowSpellBody, another) is { Spec: EntryPermanentTargetSpec { IsUnqualified: true } spec } read
                && !spec.Subject.EndsWith(" controls", StringComparison.Ordinal)
                ? new TargetedBody(spec.AsThatPlayer(), read.Effects, read.FromSpell) : null;
        }
        return ReadOwnPlain(body, cardName, allowSpellBody, another);
    }

    private static TargetedBody? ReadOwnPlain(string body, string cardName, bool allowSpellBody = true, bool another = false)
    {
        var text = body.Trim();
        if (!text.EndsWith('.')) return null;
        text = text[..^1];
        // "you may pay {2}. If you do, target creature can't block this turn.": the target is chosen as the trigger is put on the
        // stack, the payment is asked on resolution, and only a paid resolution performs the targeted instruction.
        if (text.StartsWith("you may pay {", StringComparison.Ordinal))
        {
            ITargetSpec? paidSpec = null;
            var payment = OptionalPaymentEffect.Read(text + ".", rest =>
            {
                var inner = rest.TrimEnd('.');
                // The payment reader lower-cases the first word; a leading card name stays the source.
                if (cardName.Length > 0 && inner.StartsWith(char.ToLowerInvariant(cardName[0]) + cardName[1..], StringComparison.Ordinal))
                    inner = cardName + inner[cardName.Length..];
                // Behind an {X} payment the announced X is in scope for the damage amount.
                var paid = Clause(inner, cardName) ?? XDamage(inner, cardName);
                if (paid is null) return null;
                paidSpec = paid.Spec;
                return paid.Effects;
            });
            return payment is not null && paidSpec is not null ? new TargetedBody(paidSpec, [payment]) : null;
        }
        // "if a creature died this turn, target creature gets -4/-4 until end of turn": an intervening if (CR 603.4) in front of
        // the single-target instruction.
        if (text.StartsWith("if ", StringComparison.Ordinal) && text.IndexOf(", ", StringComparison.Ordinal) is > 3 and var comma)
        {
            var condition = text[3..comma];
            if (InterveningIfGate.Read(condition, cardName) is { } gate
                && Read(text[(comma + 2)..] + ".", cardName, allowSpellBody, another) is { } gatedBody
                && !gatedBody.Effects.Any(effect => effect is InterveningIfGate))
                return new TargetedBody(gatedBody.Spec, [gate, .. gatedBody.Effects], gatedBody.FromSpell);
        }
        // "choose up to one target creature. If it's suspected, exile it. Otherwise, suspect it." (Agrus Kos).
        if (text == "choose up to one target creature. If it's suspected, exile it. Otherwise, suspect it")
            return new TargetedBody(new EntryPermanentTargetSpec("creature").AsUpToOne(),
                [new SuspectOrExileTargetEffect()]);
        // "choose up to one target Mount or Vehicle you control. Until end of turn, that permanent becomes
        // saddled if it's a Mount and becomes an artifact creature if it's a Vehicle." (Alacrian Armory).
        if (text == "choose up to one target Mount or Vehicle you control. Until end of turn, that permanent becomes saddled if it's a Mount and becomes an artifact creature if it's a Vehicle")
            return new TargetedBody(new EntryPermanentTargetSpec("Mount or Vehicle you control").AsUpToOne(),
                [new BecomeSaddledOrArtifactTargetEffect()]);
        // "you may destroy up to three target noncreature permanents. For each permanent put into a graveyard
        // this way, its controller puts a 3/3 green Elephant creature token onto the battlefield." (Terastodon).
        if (TerastodonBody().Match(text) is { Success: true } terastodon
            && TokenDefinitionReader.Read($"Create a {terastodon.Groups["stats"].Value} {terastodon.Groups["cols"].Value} {terastodon.Groups["subtype"].Value} creature token.") is { } elephantToken)
        {
            var permanent = new EntryPermanentTargetSpec(terastodon.Groups["subj"].Value + " permanent");
            var slot = new TargetSpec(permanent.Describe(), (state, chooser, id) => permanent.IsLegalTarget(state, id, chooser));
            return new TargetedBody(new UpToTargetsSpec(slot, 3, 0), [new TerastodonDestroyEffect(elephantToken.DefinitionId)]);
        }
        // "you may destroy another target creature. If a creature is destroyed this way, you gain life equal
        // to its toughness." (Noxious Gearhulk): the optional destroy and the life gain are one instruction.
        if (text == "you may destroy another target creature. If a creature is destroyed this way, you gain life equal to its toughness")
            return new TargetedBody(new EntryPermanentTargetSpec("creature").AsAnother(), [new OptionalTriggerEffect([new DestroyTargetGainLifeEffect()])]);
        // "exile up to one other target creature. That creature's controller gains life equal to its power." (Solitude).
        if (text == "exile up to one other target creature. That creature's controller gains life equal to its power")
            return new TargetedBody(new EntryPermanentTargetSpec("creature").AsAnother().AsUpToOne(), [new ExileCreatureForControllerLifeEffect()]);
        // "Exile another target creature you own. Return it to the battlefield under your control at the beginning of the next end
        // step." (Charming Prince): the card is yours, so it returns under its owner's control, which is yours (Flicker, delayed).
        if (text.TrimEnd('.') == "exile another target creature you own. Return it to the battlefield under your control at the beginning of the next end step")
            return new TargetedBody(new EntryPermanentTargetSpec("creature you own").AsAnother(), [new FlickerEffect(yourControl: false, delayed: true)]);
        // "attach up to one target Equipment you control to it" keeps its own up-to-N target before the generic up-to-one rewrite below.
        if (EquipmentAttachBodies.ReadTargeted(text) is { } attachUpTo) return attachUpTo;
        // "return up to one other target permanent you control to its owner's hand": the same single-target instruction, whose
        // permanent target may also be left unchosen (EntryPermanentTargetSpec.UpToOne). Only instructions that act on a
        // chosen target and do nothing without one.
        if (UpToOneTarget().Matches(text).Count == 1)
        {
            var plain = UpToOneTarget().Replace(text, match => match.Groups["other"].Success ? "another target " : "target ", 1);
            if (ReadOwn(plain + ".", cardName, allowSpellBody: false, another) is not { } read
                || !read.Effects.All(effect => effect is ModifyStatsEffect or GrantKeywordUntilEndOfTurnEffect or DestroyEffect or ExileEffect
                    or TapTargetEffect or UntapTargetEffect or AddCounterEffect or ReturnToHandEffect or CannotBlockUntilEndOfTurnEffect or DetainTargetEffect
                    or CannotBeBlockedThisTurnEffect or RegenerateTargetEffect or GainControlUntilEndOfTurnEffect or CreatureFightEffect or SuspectTargetEffect or SuspectOrExileTargetEffect
                    or SourceFightEffect or DamageTargetEffect or ReanimateTargetEffect or GraveyardTargetToLibraryTopEffect or FlickerEffect
                    or TargetCanAttackIgnoringDefenderEffect or BasePowerToughnessEffect or GoadEffect or CannotBeBlockedUntilNextTurnEffect
                    or ExileUntilSourceLeavesEffect))
                return null;
            // A card in a graveyard (or another single card slot) is marked rather than rebuilt (UpToOneTarget).
            return read.Spec switch
            {
                EntryPermanentTargetSpec { UpToOne: false } single => new TargetedBody(single.AsUpToOne(), read.Effects),
                TargetSpec { Count: 1 } card when IsAnyGraveyardCardSpec(card) || IsGraveyardCardSpec(card) => new TargetedBody(Magic.UpToOneTarget.Mark(card), read.Effects),
                _ => null,
            };
        }
        // "exile target nonland permanent other than ~.": the same single target as "another target ..." (the source is never legal).
        if (OtherThanSource(text, cardName) is { } otherThan) text = otherThan;
        var optional = text.StartsWith("you may ", StringComparison.Ordinal);
        if (optional) text = text["you may ".Length..];
        // "you may have target creature get +2/+0 until end of turn": the same instruction with "have" and the base verb.
        if (optional && HaveTarget().Match(text) is { Success: true } have)
            text = $"target {have.Groups["subject"].Value} {have.Groups["verb"].Value}s{have.Groups["rest"].Value}";
        else if (optional && MayHave.Rewrite(text) is { } had) text = had;
        TargetedBody? program;
        // "another target creature" on a trigger: the same single target, never the trigger's own source (chosen when the
        // trigger is put on the stack, where the source is known).
        if (text.Contains("another target ", StringComparison.Ordinal))
        {
            var at = text.IndexOf("another target ", StringComparison.Ordinal);
            if (!another || text.IndexOf("another target ", at + 1, StringComparison.Ordinal) >= 0) return null;
            var plain = text.Remove(at, "another ".Length);
            if ((Clause(plain, cardName) ?? (allowSpellBody ? SpellBody(plain, cardName) : null)) is not { } inner
                || AnotherSpec(inner.Spec) is not { } spec) return null;
            program = new TargetedBody(spec, inner.Effects, inner.FromSpell);
        }
        else if ((Clause(text, cardName) ?? (allowSpellBody ? SpellBody(text, cardName) : null)) is not { } read) return null;
        else program = read;
        // "you may tap or untap target permanent": declining is a third answer to the same question.
        if (optional && program.Effects is [TapOrUntapTargetEffect]) return new TargetedBody(program.Spec, [new TapOrUntapTargetEffect(true)], program.FromSpell);
        // A move-counters-to-target body carries its own decline (count 0), so the optional wrapper would bury its question.
        return optional && program.Effects.All(effect => effect is not MoveCountersToTargetEffect)
            ? new TargetedBody(program.Spec, [new OptionalTriggerEffect(program.Effects)], program.FromSpell) : program;
    }

    private static string? OtherThanSource(string text, string cardName)
    {
        foreach (var self in new[] { cardName, cardName.Contains(',') ? cardName[..cardName.IndexOf(',')] : cardName }.Distinct())
        {
            var tail = " other than " + self;
            var end = text.EndsWith(tail + ".", StringComparison.OrdinalIgnoreCase) ? tail.Length + 1
                : text.EndsWith(tail, StringComparison.OrdinalIgnoreCase) ? tail.Length : 0;
            if (end == 0) continue;
            var head = text[..^end];
            var at = head.LastIndexOf("target ", StringComparison.Ordinal);
            if (at < 0 || text.Contains("another target ", StringComparison.Ordinal)) return null;
            return head[..at] + "another target " + head[(at + "target ".Length)..] + (end > tail.Length ? "." : "");
        }
        return null;
    }

    /// <summary>The same target with "another" in front: legal for everything but the ability's own source.</summary>
    private static ITargetSpec? AnotherSpec(ITargetSpec spec) => spec switch
    {
        EntryPermanentTargetSpec permanent => permanent.AsAnother(),
        TargetSpec { Count: 1 } card when card.Describe().StartsWith("target ", StringComparison.Ordinal) => card.RequiresChooser
            ? new TargetSpec("another " + card.Describe(), (state, chooser, id) => card.IsLegalTarget(state, id, chooser))
            : new TargetSpec("another " + card.Describe(), (state, id) => card.IsLegalTarget(state, id)),
        _ => null,
    };

    /// <summary>Whether the printed target says "another": the trigger's source is never a legal choice.</summary>
    internal static bool ExcludesSource(ITargetSpec spec) => spec is EntryPermanentTargetSpec { Another: true }
        || spec.Describe().StartsWith("another target ", StringComparison.Ordinal);

    // Trigger texts whose single-target body the spell reader read, with the signature of the ability built from it.
    private static readonly ConcurrentDictionary<string, string> SpellBodies = new(StringComparer.Ordinal);

    /// <summary>
    /// Any other single-target body the instant reader reads as a complete program ("destroy target nonartifact, nonblack
    /// creature", "it deals 4 damage to any target", "exile target card from an opponent's graveyard"): the same effects
    /// resolve from the trigger, with the target chosen as the trigger is put on the stack (CR 603.3d).
    /// </summary>
    private static TargetedBody? SpellBody(string text, string cardName)
    {
        if (text.Length == 0) return null;
        var sentence = char.ToUpperInvariant(text[0]) + text[1..] + ".";
        foreach (var subject in new[] { "It ", "This creature ", "This enchantment ", "This artifact ", "This permanent ", "This Equipment " })
            if (sentence.StartsWith(subject + "deals ", StringComparison.Ordinal))
            {
                sentence = cardName + " " + sentence[subject.Length..];
                break;
            }
        if (!IsPlainSentence(sentence[..^1].Replace(cardName, "~", StringComparison.Ordinal))) return null;
        var definition = new CardDefinition { Id = "magic.trigger-body", Name = cardName, OracleText = sentence, Types = [MagicCardTypes.Instant] };
        if (SpellInterpreter.Read(definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>()))
                is not { Targets: [var spec], Effects.Count: > 0 } read
            || read.Costs.Any(cost => cost is not MagicManaCost { Cost.TotalRequired: 0 })
            || spec is not (TargetSpec { Count: 1 } or DamageTargetSpec or PlayerTargetSpec or ArtifactCreatureOrLandTargetSpec)
            || read.Effects.Any(effect => effect is TargetedBody))
            return null;
        // The instant reader tolerates riders it does not model; the target it built must be the whole printed target phrase.
        if (spec is not DamageTargetSpec && !EndsTargetPhrase(sentence, spec.Describe())) return null;
        if (spec is DamageTargetSpec && !sentence.Contains(" damage to any target.", StringComparison.Ordinal)
            && !sentence.Contains(" damage to " + spec.Describe() + ".", StringComparison.Ordinal)) return null;
        return new TargetedBody(spec, read.Effects, FromSpell: true);
    }

    // One sentence without conditions, riders, alternatives or back references: the shapes the instant reader reads whole.
    private static readonly string[] Riders =
    [
        " if ", " unless ", " where ", " that ", " who ", " with ", " without ", " defending ", " this way", " instead", " except",
        " then ", " and ", " or ", " for each ", " equal to ", " this turn", " When ", " when ", "seek", " stun ", " counter",
        " its controller", " it ", " it.", " their ", " they ", " each ", " all ", " another ", " other ", "(", ";", ":",
    ];

    private static bool IsPlainSentence(string text) =>
        !text.Contains('.') && !Riders.Any(rider => (" " + text + " ").Contains(rider, StringComparison.Ordinal));

    private static bool EndsTargetPhrase(string sentence, string described)
    {
        var at = sentence.IndexOf(described, StringComparison.Ordinal);
        if (at < 0) return false;
        var after = sentence[(at + described.Length)..];
        return after is "." || after.StartsWith(" controls.", StringComparison.Ordinal)
            || after.StartsWith(" to its owner's hand.", StringComparison.Ordinal)
            || after.StartsWith(" on top of its owner's library.", StringComparison.Ordinal)
            || after.StartsWith(" gets ", StringComparison.Ordinal) || after.StartsWith(" gains ", StringComparison.Ordinal)
            || after.StartsWith(" can't ", StringComparison.Ordinal) || after.StartsWith(" from ", StringComparison.Ordinal)
            || after.StartsWith(" to your hand.", StringComparison.Ordinal) || after.StartsWith(" to the battlefield", StringComparison.Ordinal)
            || after.StartsWith(" loses ", StringComparison.Ordinal) || after.StartsWith(" draws ", StringComparison.Ordinal)
            || after.StartsWith(" discards ", StringComparison.Ordinal) || after.StartsWith(" mills ", StringComparison.Ordinal);
    }

    private static string Signature(TriggeredAbility ability) => string.Join("|",
        ability.Targets.Select(spec => spec.GetType().Name + ":" + spec.Describe()).Concat(ability.Effects.Select(effect => effect.Id)));

    private static bool IsSpellBody(TriggeredAbility ability) =>
        SpellBodies.TryGetValue(ability.Text, out var signature) && signature == Signature(ability);

    [GeneratedRegex(@"\Atarget (?<who>player|opponent) (?:(?<verb>draws|loses|gains|mills) (?<n>a|one|two|three|four|five|\d+)(?: cards?| life)?|discards (?<d>a card|two cards))\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerClause();

    private static int? Count(string word) => word switch
    {
        "a" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : null,
    };

    [GeneratedRegex(@"\Atarget (?<who>player|opponent) sacrifices (?<n>a|an|two|three) (?<kind>[a-z ]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetSacrifices();

    [GeneratedRegex(@"\Atarget (?<who>player|opponent) creates (?<rest>an? .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerCreatesToken();

    /// <summary>The token specs "target player creates ..." sentences name, for registration.</summary>
    internal static IEnumerable<TokenDefinitionSpec> TargetPlayerTokensOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var match = TargetPlayerCreatesTokenAnywhere().Match(field.Trim().TrimEnd('.'));
            if (!match.Success) continue;
            if (TokenDefinitionReader.Read("Create " + match.Groups["rest"].Value + ".") is { } spec)
                yield return spec;
        }
    }

    [GeneratedRegex(@"target (?<who>player|opponent) creates (?<rest>[^.]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerCreatesTokenAnywhere();

    [GeneratedRegex(@"\Ayou and target (?<who>opponent|player) each draw (?<n>\w+) cards\z", RegexOptions.CultureInvariant)]
    private static partial Regex YouAndTargetDraw();

    private static TargetedBody? PlayerBody(string text, string cardName)
    {
        // "You and target opponent each draw three cards." (Secret Rendezvous, Joined Researchers' prepare spell).
        if (YouAndTargetDraw().Match(text) is { Success: true } bothDraw && Count(bothDraw.Groups["n"].Value) is { } drawn)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: bothDraw.Groups["who"].Value == "opponent"),
                [new DrawCardsEffect(drawn), new DrawTargetPlayerEffect(drawn)]);
        // "target player creates a 1/1 white and black Inkling creature token with flying" (Emeritus of Truce).
        if (TargetPlayerCreatesToken().Match(text) is { Success: true } tokenText
            && TokenSentence.Read("Create " + tokenText.Groups["rest"].Value + ".") is { } tokenEffect)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: tokenText.Groups["who"].Value == "opponent"),
                [new CreateTokenForPlayerEffect(tokenEffect.TokenDefinitionId, tokenEffect.Amount)]);
        if (text is "tap all creatures target player controls")
            return new TargetedBody(new PlayerTargetSpec(), [new TapAllCreaturesOfPlayerEffect()]);
        if (text is "untap all creatures target player controls")
            return new TargetedBody(new PlayerTargetSpec(), [new UntapAllCreaturesOfPlayerEffect()]);
        if (text is "put a +1/+1 counter on each creature target player controls")
            return new TargetedBody(new PlayerTargetSpec(), [new CounterEachCreatureOfTargetPlayerEffect()]);
        // "target opponent sacrifices a creature" (an edict): the targeted player chooses (EachPlayerSacrificeEffect).
        if (TargetSacrifices().Match(text) is { Success: true } edict && Count(edict.Groups["n"].Value == "an" ? "a" : edict.Groups["n"].Value) is { } sacrificed
            && ExactTriggerBody.SacrificeKind(edict.Groups["kind"].Value, sacrificed) is { } kind)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: edict.Groups["who"].Value == "opponent"),
                [new EachPlayerSacrificeEffect(sacrificed, kind: kind, targeted: true)]);
        if (text is "target opponent loses that much life" or "target player loses that much life")
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: text.StartsWith("target opponent", StringComparison.Ordinal)),
                [new TargetLosesEventAmountLifeEffect()]);
        // "target player loses life equal to its power" (Mortis Dogs): the dying creature's last-known power.
        if (Regex.Match(text, @"\Atarget (?<who>player|opponent) loses life equal to its (?<stat>power|toughness)\z", RegexOptions.CultureInvariant)
            is { Success: true } deathLose)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: deathLose.Groups["who"].Value == "opponent"),
                [new LoseLifeTargetPlayerEffect(DeathLki.Stat(deathLose.Groups["stat"].Value))]);

        // "target player takes an extra turn after this one" (CR 500.7): scheduled for that player by the turn sequence.
        // "target player loses 1 life and you gain 1 life" (Blood Artist, Thief of Hope): the drain with a targeted player.
        if (Regex.Match(text, @"\Atarget (?<who>player|opponent) loses (?<n>\d+) life and you gain (?<m>\d+) life\z", RegexOptions.CultureInvariant) is { Success: true } drain)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: drain.Groups["who"].Value == "opponent"),
                [new LoseLifeTargetPlayerEffect(int.Parse(drain.Groups["n"].Value, CultureInfo.InvariantCulture)),
                    new ChangeLifeEffect(int.Parse(drain.Groups["m"].Value, CultureInfo.InvariantCulture))]);
        // "add {R} for each card in target opponent's hand" (Jeska's Will): mana scaling with the target's hand.
        if (Regex.Match(text, @"\Aadd \{(?<color>[WUBRG])\} for each card in target (?<who>player|opponent)'s hand\z", RegexOptions.CultureInvariant) is { Success: true } addMana)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: addMana.Groups["who"].Value == "opponent"),
                [new ScaledManaEffect(addMana.Groups["color"].Value switch
                {
                    "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red, _ => MagicColors.Green,
                }, new TargetHandCardCount())]);
        // "target player draws two cards, then discards two cards" (Prismari Command) / "... discards four cards."
        if (Regex.Match(text, @"\Atarget (?<who>player|opponent) draws (?<n>a|one|two|three|four|\d+) cards?, then discards (?<d>a|one|two|three|four|\d+) cards?\z", RegexOptions.CultureInvariant) is { Success: true } loot
            && Count(loot.Groups["n"].Value) is { } looted && Count(loot.Groups["d"].Value) is { } discarded)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: loot.Groups["who"].Value == "opponent"),
                [new DrawTargetPlayerEffect(looted), new DiscardEffect(discarded, "target player")]);
        // "target opponent discards a card at random" (CR 701.9b): the targeted player's random discard.
        if (Regex.Match(text, @"\Atarget (?<who>player|opponent) discards (?<n>a card|two cards) at random\z", RegexOptions.CultureInvariant) is { Success: true } random)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: random.Groups["who"].Value == "opponent"),
                [new DiscardAtRandomEffect(random.Groups["n"].Value == "a card" ? 1 : 2, "target player")]);
        if (text is "target player loses half their life, rounded up" or "target opponent loses half their life, rounded up")
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: text.StartsWith("target opponent", StringComparison.Ordinal)),
                [new LoseHalfLifeEffect(LoseHalfLifeEffect.Target)]);
        // "target opponent reveals their hand. You choose a nonland card from it. That player discards that card."
        // (Deceit): the revealed-hand choice is the resolution question (HandPickChoiceEffect).
        if (HandRevealDiscardBody().Match(text) is { Success: true } reveal
            && SpellInterpreter.HandPickFilterOf(reveal.Groups["what"].Value) is { } revealFilter)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: reveal.Groups["who"].Value == "opponent"),
                [new HandPickChoiceEffect(revealFilter, reveal.Groups["who"].Value == "opponent")]);
        if (HandRevealExileUntilLeavesBody().Match(text) is { Success: true } revealUntil
            && SpellInterpreter.HandPickFilterOf(revealUntil.Groups["what"].Value) is { } untilFilter
            && IsSource(revealUntil.Groups["source"].Value, cardName))
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: revealUntil.Groups["who"].Value == "opponent"),
                [new HandPickExileEffect(untilFilter, HandPickExileMode.UntilSourceLeavesToHand)]);
        if (HandRevealExileBody().Match(text) is { Success: true } revealExile
            && SpellInterpreter.HandPickFilterOf(revealExile.Groups["what"].Value) is { } exileFilter)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: revealExile.Groups["who"].Value == "opponent"),
                [new HandPickExileEffect(exileFilter, HandPickExileMode.LinkOnLeaveTrigger)]);
        // "exile all cards from target player's graveyard" / "exile target opponent's graveyard" (Angel of Finality, Bojuka Bog).
        if (Regex.Match(text, @"\Aexile (?:all cards from )?target (?<who>player|opponent)'s graveyard\z", RegexOptions.CultureInvariant) is { Success: true } purge)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: purge.Groups["who"].Value == "opponent"), [new ExileTargetPlayerGraveyardEffect()]);
        if (text is "target player takes an extra turn after this one")
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: false), [new TargetPlayerExtraTurnInstruction()]);
        // "look at target player's hand" (CR 701.16-like private look): only the controller sees the cards.
        if (Regex.Match(text, @"\Alook at target (?<who>player|opponent)'s hand\z", RegexOptions.CultureInvariant) is { Success: true } peek)
            return new TargetedBody(new PlayerTargetSpec(opponentsOnly: peek.Groups["who"].Value == "opponent"), [new LookAtTargetPlayerHandEffect()]);
        // The older wording of mill (CR 701.13b): "target player puts the top three cards of their library into their graveyard".
        text = Regex.Replace(text, @"\Atarget (player|opponent) puts the top (card|\w+ cards) of (?:their|his or her) library into (?:their|his or her) graveyard\z",
            m => $"target {m.Groups[1].Value} mills {(m.Groups[2].Value == "card" ? "a card" : m.Groups[2].Value)}");
        if (PlayerClause().Match(text) is not { Success: true } match) return null;
        var spec = new PlayerTargetSpec(opponentsOnly: match.Groups["who"].Value == "opponent");
        if (match.Groups["d"].Success)
            return new TargetedBody(spec, [new DiscardEffect(match.Groups["d"].Value == "a card" ? 1 : 2, "target player")]);
        if (Count(match.Groups["n"].Value) is not { } n) return null;
        var unit = text.EndsWith(" life", StringComparison.Ordinal) ? "life" : text.EndsWith(" card", StringComparison.Ordinal)
            || text.EndsWith(" cards", StringComparison.Ordinal) ? "cards" : "";
        IEffect? effect = (match.Groups["verb"].Value, unit) switch
        {
            ("draws", "cards") => new DrawTargetPlayerEffect(n),
            ("mills", "cards") when n is 5 or 7 or 10 => new MillTargetPlayerEffect(n),
            ("mills", "cards") => new PlayersMillEffect(n, PlayersMillEffect.Target),
            ("loses", "life") => new LoseLifeTargetPlayerEffect(n),
            ("gains", "life") => new GainLifeTargetPlayerEffect(n),
            _ => null,
        };
        return effect is null ? null : new TargetedBody(spec, [effect]);
    }

    [GeneratedRegex(@"\Areturn target (?:(?<kind>[a-zA-Z ,-]+?) )?card(?: that isn't an? (?<exclude>[A-Z][A-Za-z]+))?(?: with (?:mana value|converted mana cost) (?<mv>\d+) or (?<cmp>less|greater))? from your graveyard to (?<dest>your hand|the battlefield)\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardReturn();

    /// <summary>
    /// "return target artifact card from your graveyard to your hand" / "return target creature card with mana value 2 or less
    /// from your graveyard to the battlefield": one card in its controller's own graveyard, of a kind the card-kind reader knows.
    /// </summary>
    [GeneratedRegex(@"\Aput target (?:(?<kind>[a-zA-Z ,-]+?) )?card from your graveyard on top of your library\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardLibraryTop();

    /// <summary>"put target creature card from your graveyard on top of your library" (Mortuary Mire).</summary>
    private static TargetedBody? GraveyardTopBody(string text)
    {
        if (GraveyardLibraryTop().Match(text) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Success ? match.Groups["kind"].Value : null;
        var matches = kind is null ? (_ => true) : TopCardsPickEffect.KindMatcher(kind);
        if (matches is null) return null;
        var spec = new TargetSpec(text["put ".Length..text.IndexOf(" from your graveyard", StringComparison.Ordinal)] + " in your graveyard",
            (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser) && matches(state.Cards.GetDefinition(id)));
        return new TargetedBody(spec, [new GraveyardTargetToLibraryTopEffect()]);
    }

    [GeneratedRegex(@"\Acounter target (?<kind>spell|creature spell|noncreature spell|instant or sorcery spell|instant spell|sorcery spell|artifact spell|enchantment spell|artifact or enchantment spell|multicolored spell|colorless spell)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterSpell();

    /// <summary>"counter target noncreature spell" on a trigger (Mystic Snake): one spell on the stack (CR 701.6, 115.1).</summary>
    private static TargetedBody? CounterSpellBody(string text)
    {
        if (CounterSpell().Match(text) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Value;
        Func<CardDefinition, bool> fits = kind switch
        {
            "spell" => _ => true,
            "creature spell" => definition => definition.HasType(MagicCardTypes.Creature),
            "noncreature spell" => definition => !definition.HasType(MagicCardTypes.Creature),
            "instant or sorcery spell" => definition => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
            "instant spell" => definition => definition.HasType(MagicCardTypes.Instant),
            "sorcery spell" => definition => definition.HasType(MagicCardTypes.Sorcery),
            "artifact spell" => definition => definition.HasType(MagicCardTypes.Artifact),
            "enchantment spell" => definition => definition.HasType(MagicCardTypes.Enchantment),
            "artifact or enchantment spell" => definition => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Enchantment),
            "multicolored spell" => definition => definition.ManaColors.Distinct(StringComparer.OrdinalIgnoreCase).Count() >= 2,
            _ => definition => definition.ManaColors.Count == 0,
        };
        var spec = new StackTargetSpec("target " + kind, (state, entry) => entry.Kind == StackItemKind.Spell
            && (kind == "spell" || state.Cards.TryGet(MagicRules.SpellCardOf(entry)) is { } card && fits(state.Cards.GetDefinition(card.Id))));
        return new TargetedBody(spec, [new CounterTargetSpellEffect()]);
    }

    [GeneratedRegex(@"\Atarget (?<subject>.+?) loses (?<kw>[a-z]+(?: [a-z]+)?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex LosesKeyword();

    [GeneratedRegex(@"\Aput target (?:(?<kind>[a-zA-Z ,-]+?) )?card from (?<whose>a|your) graveyard on the bottom of (?:its owner's|your) library\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardLibraryBottom();

    [GeneratedRegex(@"\A(?:put|return) target (?:(?<kind>[a-zA-Z ,-]+?) )?card from (?<whose>a|an opponent's|that player's) graveyard (?:onto|to) the battlefield under your control\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyGraveyardReanimation();

    /// <summary>"put target creature card from a graveyard onto the battlefield under your control" (Reanimate's reach, CR 110.2).</summary>
    private static TargetedBody? AnyGraveyardReanimationBody(string text)
    {
        if (AnyGraveyardReanimation().Match(text) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Success ? match.Groups["kind"].Value : null;
        if (kind is not null && kind.Contains("Aura", StringComparison.Ordinal)) return null;
        var printed = kind is null ? (_ => true) : TopCardsPickEffect.KindMatcher(kind);
        if (printed is null) return null;
        // A returned Aura would need something to enchant (CR 303.4f): never offered.
        Func<CardDefinition, bool> matches = definition => printed(definition) && !definition.Types.Contains("Aura", StringComparer.Ordinal)
            && MagicCardTypes.IsPermanent(definition.Types);
        var whose = match.Groups["whose"].Value;
        var opponents = whose == "an opponent's";
        // "that player's graveyard" (Ink-Eyes): the owner is the trigger event's player, which
        // the predicate cannot see; EntryTargetCandidates filters by the event witness instead.
        var spec = new TargetSpec($"target {(kind is null ? "" : kind + " ")}card in {(whose == "a" ? "a" : whose)} graveyard",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card
                && (!opponents || card.Owner != chooser) && matches(state.Cards.GetDefinition(id)));
        return new TargetedBody(spec, [new ReanimateTargetEffect(spec)]);
    }

    private static TargetedBody? GraveyardBody(string text)
    {
        if (AnyGraveyardReanimationBody(text) is { } anyGraveyard) return anyGraveyard;
        if (GraveyardTopBody(text) is { } top) return top;
        if (GraveyardReturn().Match(text) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Success ? match.Groups["kind"].Value : null;
        var matches = kind is null ? (_ => true) : TopCardsPickEffect.KindMatcher(kind);
        if (matches is null) return null;
        // "enchantment card that isn't a God" (Heliod, the Radiant Dawn): the excluded word is a
        // creature subtype the card must not have.
        if (match.Groups["exclude"].Success)
        {
            var excluded = match.Groups["exclude"].Value;
            if (!CreatureTypes.All.Contains(excluded)) return null;
            var positive = matches;
            matches = definition => positive(definition) && !definition.Types.Contains(excluded, StringComparer.Ordinal);
        }
        var battlefield = match.Groups["dest"].Value == "the battlefield";
        // A returned Aura would need something to enchant (CR 303.4f), which this body does not choose: an Aura card is not offered
        // as the target of a battlefield return; every other card of the kind is.
        if (battlefield && kind is not null && kind.Contains("Aura", StringComparison.Ordinal)) return null;
        if (battlefield && (kind is null || kind.Contains("enchantment", StringComparison.Ordinal) || kind.Contains("permanent", StringComparison.Ordinal)))
        {
            var printed = matches;
            matches = definition => printed(definition) && !definition.Types.Contains("Aura", StringComparer.Ordinal)
                && (kind is not null || MagicCardTypes.IsPermanent(definition.Types));
        }
        int? limit = match.Groups["mv"].Success ? int.Parse(match.Groups["mv"].Value, CultureInfo.InvariantCulture) : null;
        var greater = match.Groups["cmp"].Value == "greater";
        var description = text["return ".Length..text.IndexOf(" from your graveyard", StringComparison.Ordinal)] + " in your graveyard";
        var spec = new TargetSpec(description, (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
            && state.Cards.GetDefinition(id) is var definition && matches(definition)
            && (limit is not { } most || (greater ? MagicPermanentManaValue.OfDefinition(definition) >= most : MagicPermanentManaValue.OfDefinition(definition) <= most)));
        return new TargetedBody(spec, battlefield ? [new ReanimateTargetEffect(spec)] : [new ReturnToHandEffect { ToController = true }]);
    }

    [GeneratedRegex(@"\Aexile target (?:(?<kind>[a-zA-Z ,-]+?) )?card(?: with (?:mana value|converted mana cost) (?<mv>\d+) or (?<cmp>less|greater))? from (?<whose>a|an opponent's|your|defending player's) graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardExile();

    /// <summary>
    /// "exile target card from a graveyard" / "exile target creature card from an opponent's graveyard": one card in a
    /// graveyard (any, an opponent's, or the controller's own), of a kind the card-kind reader knows, moved to exile.
    /// </summary>
    private static TargetedBody? GraveyardExileBody(string text)
    {
        if (GraveyardExile().Match(text) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Success ? match.Groups["kind"].Value : null;
        var matches = kind is null ? (_ => true) : TopCardsPickEffect.KindMatcher(kind);
        if (matches is null) return null;
        var whose = match.Groups["whose"].Value;
        // "exile target permanent card with mana value 3 or less from your graveyard" (Trove Warden).
        int? limit = match.Groups["mv"].Success ? int.Parse(match.Groups["mv"].Value, CultureInfo.InvariantCulture) : null;
        var greater = match.Groups["cmp"].Value == "greater";
        var description = "target " + (kind is null ? "" : kind + " ") + "card"
            + (limit is { } shown ? $" with mana value {shown} or {(greater ? "greater" : "less")}" : "") + " in " + whose + " graveyard";
        var spec = new TargetSpec(description, (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card
            && (limit is not { } most || (greater ? MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(id)) >= most : MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(id)) <= most))
            && (whose == "a" || (whose == "your" ? card.Owner == chooser
                : whose == "defending player's" ? card.Owner == DefendingPlayer.Of(state)
                : card.Owner != chooser))
            && matches(state.Cards.GetDefinition(id)));
        return new TargetedBody(spec, [new ExileEffect()]);
    }

    private static bool IsAnyGraveyardCardSpec(ITargetSpec spec) => spec is TargetSpec { Count: 1 } card
        && card.Describe() is var described && described.StartsWith("target ", StringComparison.Ordinal)
        && (described.EndsWith(" card in a graveyard", StringComparison.Ordinal)
            || described.EndsWith(" card in an opponent's graveyard", StringComparison.Ordinal)
            || described.EndsWith(" card in your graveyard", StringComparison.Ordinal)
            // "exile target permanent card with mana value 3 or less from your graveyard" (Trove Warden)
            || described.Contains(" card with mana value ", StringComparison.Ordinal) && described.EndsWith(" in your graveyard", StringComparison.Ordinal)
            || described.EndsWith(" card in that player's graveyard", StringComparison.Ordinal)
            || described.EndsWith(" card in defending player's graveyard", StringComparison.Ordinal));

    private static bool IsGraveyardCardSpec(ITargetSpec spec) => spec is TargetSpec { Count: 1 } card
        && card.Describe() is var described && (described.StartsWith("target ", StringComparison.Ordinal) || described.StartsWith("another target ", StringComparison.Ordinal))
        && (described.EndsWith(" card in your graveyard", StringComparison.Ordinal)
            || described.Contains(" card with ", StringComparison.Ordinal) && described.EndsWith(" in your graveyard", StringComparison.Ordinal)
            // "target enchantment card that isn't a God in your graveyard" (Heliod, the Radiant Dawn)
            || described.Contains(" card that isn't ", StringComparison.Ordinal) && described.EndsWith(" in your graveyard", StringComparison.Ordinal));

    [GeneratedRegex(@"\Atarget (?<kind>instant or sorcery|sorcery|instant) card in your graveyard gains flashback until end of turn\. The flashback cost is equal to its mana cost(?<saddled>\. That card gains flashback \{0\} until end of turn instead if .+ is saddled)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FlashbackGrantBody();

    // "~ deals X damage to any target" with the X announced by the surrounding payment (Flameblast Dragon).
    private static TargetedBody? XDamage(string text, string cardName) =>
        AnnouncedXDamage().Match(text) is { Success: true } xDamage
        && (IsSource(xDamage.Groups["who"].Value, cardName) || xDamage.Groups["who"].Value is "it")
            ? new TargetedBody(new DamageTargetSpec(), [new DamageTargetEffect(new AnnouncedXValue())])
            : null;

    private static TargetedBody? Clause(string text, string cardName)
    {
        // "Change the target of target spell or ability with a single target." (Willbender, Redirect Lightning).
        if (text is "change the target of target spell or ability with a single target"
            or "change the target of target spell with a single target")
            return new TargetedBody(new StackTargetSpec("target spell or ability with a single target",
                (state, entry) => !entry.Countered && ChooseNewTargetsEffect.HasSingleTarget(entry)),
                [new ChooseNewTargetsEffect(mustChange: true)]);
        if (CounterSpellBody(text) is { } counter) return counter;
        if (Regex.Match(text, @"\A(?<who>.+?) deals that much damage to (?<whom>any target|target (?:player|opponent))\z", RegexOptions.CultureInvariant) is { Success: true } eventDamage
            && (IsSource(eventDamage.Groups["who"].Value, cardName) || eventDamage.Groups["who"].Value is "it" or "It"))
        {
            var whom = eventDamage.Groups["whom"].Value;
            return whom == "any target"
                ? new TargetedBody(new DamageTargetSpec(), [new EventAmountDamageEffect()])
                : new TargetedBody(new PlayerTargetSpec(opponentsOnly: whom == "target opponent"), [new EventAmountDamageEffect()]);
        }
        if (GoadEffect.Read(text) is { NeedsPlayerTarget: true } playerGoad)
            return new TargetedBody(new PlayerTargetSpec(), [playerGoad]);
        if (PlayerBody(text, cardName) is { } player) return player;
        // "target instant or sorcery card in your graveyard gains flashback until end of turn. The
        // flashback cost is equal to its mana cost." (Snapcaster Mage, Recoup, Archmage's Newt).
        if (FlashbackGrantBody().Match(text) is { Success: true } flashbackGrant)
            return new TargetedBody(Flashback.GraveyardSpec(flashbackGrant.Groups["kind"].Value),
                [new GrantFlashbackEffect(flashbackGrant.Groups["saddled"].Success)]);
        if (GraveyardBody(text) is { } graveyard) return graveyard;
        if (GraveyardExileBody(text) is { } graveyardExile) return graveyardExile;
        // "attach up to one target Equipment you control to it" / "attach any number of target Equipment to it" (Cloud, Armory Automaton).
        if (EquipmentAttachBodies.ReadTargeted(text) is { } attachEquipment) return attachEquipment;
        // "attach it to target creature you control" on an Equipment's own trigger (the equip action without its cost).
        if (text is "attach it to target creature you control"
            || text.StartsWith("attach ", StringComparison.Ordinal) && text.EndsWith(" to target creature you control", StringComparison.Ordinal)
               && IsSource(text["attach ".Length..^" to target creature you control".Length], cardName))
            return new TargetedBody(new EntryPermanentTargetSpec("creature you control"), [new EquipEffect()]);
        EntryPermanentTargetSpec? Creature(string subject) =>
            CreatureSubjects.Contains(subject) || PermanentSubject.IsCreatureSubject(subject) ? new(subject) : null;
        EntryPermanentTargetSpec? Permanent(string subject) =>
            PermanentSubjects.Contains(subject) || PermanentSubject.Read(subject) is not null ? new(subject) : null;
        static int Signed(string value) => int.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        // "tap or untap target permanent" (Pestermite, Teardrop Kami): which of the two is chosen on resolution.
        if (text.StartsWith("tap or untap target ", StringComparison.Ordinal) && Permanent(text["tap or untap target ".Length..]) is { } either)
            return new TargetedBody(either, [new TapOrUntapTargetEffect(false)]);
        // "tap target creature an opponent controls and put a stun counter on it" (Ultros, Obnoxious Octopus):
        // one target, the tap and the stun counter both act on it.
        if (TapAndStun().Match(text) is { Success: true } stunned
            && (Creature(stunned.Groups["subject"].Value) ?? Permanent(stunned.Groups["subject"].Value)) is { } stunnedTarget
            && (stunned.Groups["n"].Value switch
            {
                "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4,
                var digits => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
            }) is > 0 and var stunCount)
            return new TargetedBody(stunnedTarget, [new TapTargetEffect(), new AddCounterEffect(MagicRules.StunCounter, stunCount)]);

        // "flying", "flying and first strike", "first strike, vigilance, and lifelink": every keyword one this reader grants.
        static string[]? Grantable(string list)
        {
            var keywords = list.Replace(", and ", ", ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal)
                .Split(", ", StringSplitOptions.RemoveEmptyEntries);
            return keywords.Length > 0 && keywords.All(GrantableKeywords.Contains) && keywords.Distinct().Count() == keywords.Length ? keywords : null;
        }
        // "gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn." (Threaten)
        if (Threaten().Match(text) is { Success: true } threaten && Creature(threaten.Groups["subject"].Value) is { } stolen)
            return new TargetedBody(stolen, [new GainControlUntilEndOfTurnEffect()]);
        // "gain control of target creature until end of turn. Untap that creature. Until end of turn, it gains haste and becomes a
        // Pirate in addition to its other types." (Coercive Recruiter): Threaten, then the creature type added until end of turn
        // (CR 205.1b, 613.1d) on the creature now controlled.
        if (ThreatenWithType().Match(text) is { Success: true } typedThreaten && Creature(typedThreaten.Groups["subject"].Value) is { } typedStolen
            && CreatureTypes.All.Contains(typedThreaten.Groups["type"].Value))
            return new TargetedBody(typedStolen, [new GainControlUntilEndOfTurnEffect(), new AddTypeToTargetUntilEndOfTurnEffect(typedThreaten.Groups["type"].Value)]);
        // "suspect target creature your opponent controls" (Absolving Lammasu's dies clause).
        if (SuspectTarget().Match(text) is { Success: true } suspect && Permanent(suspect.Groups["subject"].Value) is { } suspected)
            return new TargetedBody(suspected, [new SuspectTargetEffect()]);
        // "target land you control becomes a 0/0 Elemental creature with haste until end of turn. It's still a land.": the same
        // animation SelfAnimation reads for the source, on the target permanent.
        if (AnimateTarget().Match(text) is { Success: true } animate && Permanent(animate.Groups["subject"].Value) is { } animated
            && SelfAnimation.Read((animate.Groups["eot"].Success ? "Until end of turn, " : "") + "this permanent becomes " + animate.Groups["rest"].Value + ".", cardName) is { } animation)
            return new TargetedBody(animated, [new AnimateSelfEffect(animation, target: true)]);
        if (ControlLockedTap.StripClosing(text, cardName) is { } lockedOne && Clause(lockedOne, cardName) is { Effects: [TapTargetEffect] } lockedRead)
            return new TargetedBody(lockedRead.Spec, [new TapLockedWhileSourceControlledEffect()]);
        if (NextCombatAttack.ReadSubject(text) is { } forcedAttacker && Permanent(forcedAttacker) is { } forcedSpec) return new TargetedBody(forcedSpec, [new AttacksNextCombatEffect()]);
        // "exile target creature you control, then return it to the battlefield under its owner's control" (Flicker).
        if (Flicker.Read(text) is var (flickered, yourControl, delayedReturn) && Permanent(flickered) is { } flickerSpec)
            return new TargetedBody(flickerSpec, [new FlickerEffect(yourControl, delayedReturn)]);
        // "Put a token onto the battlefield that's a copy of target creature. If ~ was kicked, put five of those tokens instead." (Rite of Replication).
        if (text.Equals($"put a token onto the battlefield that's a copy of target creature. if {cardName} was kicked, put five of those tokens onto the battlefield instead", StringComparison.OrdinalIgnoreCase)
            && Creature("creature") is { } riteTarget)
            return new TargetedBody(riteTarget, [new CreateTokenCopyEffect(target: true, amountValue: new KickedCopyCountValue(5, 1))]);
        // "create a token that's a copy of target creature you control" (TokenCopy).
        if (TokenCopy.ReadTarget(text) is var (copiedSubject, copies, exceptLegendary, artifactInAddition) && Permanent(copiedSubject) is { } copiedSpec)
            return new TargetedBody(copiedSpec, [new CreateTokenCopyEffect(true, copies, exceptLegendary, null, artifactInAddition)]);
        // "copy target instant or sorcery spell. You may choose new targets for the copy": a copy of that spell on the stack
        // (MagicRules.PushSpellCopy) whose controller is asked for new targets (MagicRules.CopyTargets.cs); without the sentence it stays unread.
        if (CopySpell().Match(text) is { Success: true } copySpell)
        {
            var kind = copySpell.Groups["kind"].Value;
            return new TargetedBody(new StackTargetSpec($"target {kind} spell", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false } && MagicRules.StackSpellTypes(state, entry) is { } types
                && (kind != "sorcery" && types.Contains(MagicCardTypes.Instant, StringComparer.OrdinalIgnoreCase)
                    || kind != "instant" && types.Contains(MagicCardTypes.Sorcery, StringComparer.OrdinalIgnoreCase))),
                [new CopyTargetSpellEffect()]);
        }
        // "~ deals damage to target spell's controller equal to that spell's converted mana cost" (Refuse).
        if (SpellControllerDamage().Match(text) is { Success: true } spellDamage && IsSource(spellDamage.Groups["who"].Value, cardName))
            return new TargetedBody(new StackTargetSpec("target spell", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }),
                [new SpellControllerManaValueDamageEffect()]);
        // "gain control of target creature an opponent controls until end of turn" alone: the bounded control change; the sentences
        // after it ("Untap that creature.", "It gains haste until end of turn.") are read as tails about the same target.
        if (GainControlAlone().Match(text) is { Success: true } control)
        {
            if (Creature(control.Groups["subject"].Value) is { } creature)
                return new TargetedBody(creature, [new GainControlUntilEndOfTurnEffect(untapAndHaste: false)]);
            if (Permanent(control.Groups["subject"].Value) is { } permanent)
                return new TargetedBody(permanent, [new GainControlUntilEndOfTurnEffect(untapAndHaste: false, creatureOnly: false)]);
        }
        // "target attacking creature gets +1/+1 for each other attacking creature and gains double strike until end of turn" (Paladin Class level 3).
        if (OtherAttackersPump().Match(text) is { Success: true } otherPump && Permanent(otherPump.Groups["subject"].Value) is { } otherTarget
            && Grantable(otherPump.Groups["kw"].Value) is [var pumpKeyword])
            return new TargetedBody(otherTarget, [new OtherAttackersTargetPumpEffect(
                int.Parse(otherPump.Groups["p"].Value, CultureInfo.InvariantCulture),
                int.Parse(otherPump.Groups["t"].Value, CultureInfo.InvariantCulture), pumpKeyword)]);
        // "until end of turn, target creature gains trample and gets +X/+X, where X is the number of creatures you control" (Appeal).
        if (AppealPump().Match(text) is { Success: true } appeal && Creature("creature") is { } appealTarget
            && Grantable(appeal.Groups["kw"].Value) is { } appealKeywords
            && ForEachCount.ReadNumberOf(appeal.Groups["what"].Value, cardName) is { } appealCount)
            return new TargetedBody(appealTarget,
                [new CountedTargetPumpEffect(1, 1, appeal.Groups["what"].Value, appealCount),
                 .. appealKeywords.Select(keyword => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))]);
        // "target attacking creature gets +X/+X until end of turn, where X is the number of cards in your hand" (Party Dude level 3).
        if (HandSizePump().Match(text) is { Success: true } handPump && Permanent(handPump.Groups["subject"].Value) is { } handTarget
            && ForEachCount.ReadNumberOf(handPump.Groups["what"].Value, cardName) is { } handCount)
            return new TargetedBody(handTarget, [new CountedTargetPumpEffect(1, 1, handPump.Groups["what"].Value, handCount)]);
        // "Target creature gets -1/-1 until end of turn. Morbid - ... -13/-13 ... instead if a creature died this turn." (Tragic Slip).
        if (TragicSlipBody().IsMatch(text) && Creature("creature") is { } slipTarget)
            return new TargetedBody(slipTarget, [new TragicSlipEffect()]);
        // "Target creature gets -2/-2 until end of turn. Landfall — ... gets -4/-4 ... instead." (Tomb Hex).
        if (TombHexBody().IsMatch(text) && Creature("creature") is { } hexTarget)
            return new TargetedBody(hexTarget, [new TombHexEffect()]);
        // "Target creature gets -1/-1 until end of turn. If it's a Cyclops, destroy it." (Eye Gouge).
        if (EyeGougeBody().IsMatch(text) && Creature("creature") is { } gougeTarget)
            return new TargetedBody(gougeTarget, [new ModifyStatsEffect(-1, -1, "until end of turn"), new DestroyIfSubtypeEffect("Cyclops")]);
        // "Tap target creature. Metalcraft - If you control three or more artifacts, exile that creature." (Dispatch).
        if (DispatchBody().IsMatch(text) && Creature("creature") is { } dispatchTarget)
            return new TargetedBody(dispatchTarget, [new DispatchEffect()]);
        if (PumpThenPermission().Match(text) is { Success: true } pumpPerm && Creature(pumpPerm.Groups["subject"].Value) is { } pumpPermTarget
            && (!pumpPerm.Groups["kw"].Success || Grantable(pumpPerm.Groups["kw"].Value) is not null))
        {
            var permission = pumpPerm.Groups["permission"].Value;
            IEffect permissionEffect = permission.Contains("defender", StringComparison.Ordinal)
                ? new TargetCanAttackIgnoringDefenderEffect()
                : new CannotBeBlockedThisTurnEffect();
            return new TargetedBody(pumpPermTarget,
            [
                new ModifyStatsEffect(Signed(pumpPerm.Groups["p"].Value), Signed(pumpPerm.Groups["t"].Value), "until end of turn"),
                .. (pumpPerm.Groups["kw"].Success
                    ? Grantable(pumpPerm.Groups["kw"].Value)!.Select(keyword => (IEffect)new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))
                    : []),
                permissionEffect,
            ]);
        }
        if (GainsThenPermission().Match(text) is { Success: true } gainsPerm
            && (Creature(gainsPerm.Groups["subject"].Value) ?? Permanent(gainsPerm.Groups["subject"].Value)) is { } gainsPermTarget
            && Grantable(gainsPerm.Groups["kw"].Value) is { } gainsPermKeywords)
            return new TargetedBody(gainsPermTarget,
            [
                .. gainsPermKeywords.Select(keyword => (IEffect)new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword)),
                new CannotBeBlockedThisTurnEffect(),
            ]);
        if (IsUnblockable().Match(text) is { Success: true } unblockable
            && (Creature(unblockable.Groups["subject"].Value) ?? Permanent(unblockable.Groups["subject"].Value)) is { } unblockableTarget)
            return new TargetedBody(unblockableTarget, [new CannotBeBlockedThisTurnEffect()]);
        if (CanAttackIgnoringDefender().Match(text) is { Success: true } canAttack
            && (Creature(canAttack.Groups["subject"].Value) ?? Permanent(canAttack.Groups["subject"].Value)) is { } canAttackTarget)
            return new TargetedBody(canAttackTarget, [new TargetCanAttackIgnoringDefenderEffect()]);
        // "Target creature has base power and toughness 4/4 until end of turn." /
        // "Until end of turn, target creature you control has base power and toughness 5/5 and gains trample."
        if (TargetBasePowerToughness().Match(text) is { Success: true } baseStats
            && (baseStats.Groups["eot"].Success || baseStats.Groups["eot2"].Success)
            && (Creature(baseStats.Groups["subject"].Value) ?? Permanent(baseStats.Groups["subject"].Value)) is { } baseStatsTarget
            && int.TryParse(baseStats.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var baseStatsPower)
            && int.TryParse(baseStats.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var baseStatsToughness)
            && (!baseStats.Groups["kw"].Success || Grantable(baseStats.Groups["kw"].Value) is not null))
            return new TargetedBody(baseStatsTarget,
            [
                new BasePowerToughnessEffect(baseStatsPower, baseStatsToughness, target: true),
                .. (baseStats.Groups["kw"].Success
                    ? Grantable(baseStats.Groups["kw"].Value)!.Select(keyword => (IEffect)new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))
                    : []),
            ]);
        // "Target creature becomes 1/1 until end of turn." (and the same with a gained keyword).
        if (TargetBecomesBasePowerToughness().Match(text) is { Success: true } becomesStats
            && (becomesStats.Groups["eot"].Success || becomesStats.Groups["eot2"].Success)
            && (Creature(becomesStats.Groups["subject"].Value) ?? Permanent(becomesStats.Groups["subject"].Value)) is { } becomesStatsTarget
            && int.TryParse(becomesStats.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var becomesStatsPower)
            && int.TryParse(becomesStats.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var becomesStatsToughness)
            && (!becomesStats.Groups["kw"].Success || Grantable(becomesStats.Groups["kw"].Value) is not null))
            return new TargetedBody(becomesStatsTarget,
            [
                new BasePowerToughnessEffect(becomesStatsPower, becomesStatsToughness, target: true),
                .. (becomesStats.Groups["kw"].Success
                    ? Grantable(becomesStats.Groups["kw"].Value)!.Select(keyword => (IEffect)new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))
                    : []),
            ]);
        if (CannotBeBlockedUntilNextTurn().Match(text) is { Success: true } nextTurnBlocked
            && (Creature(nextTurnBlocked.Groups["subject"].Value) ?? Permanent(nextTurnBlocked.Groups["subject"].Value)) is { } nextTurnBlockedTarget)
            return new TargetedBody(nextTurnBlockedTarget, [new CannotBeBlockedUntilNextTurnEffect()]);
        if (Pump().Match(text) is { Success: true } pump && Creature(pump.Groups["subject"].Value) is { } pumped
            && (!pump.Groups["kw"].Success || Grantable(pump.Groups["kw"].Value) is not null))
        {
            IEffect[] effects = pump.Groups["kw"].Success
                ? [new ModifyStatsEffect(Signed(pump.Groups["p"].Value), Signed(pump.Groups["t"].Value), "until end of turn"),
                    .. Grantable(pump.Groups["kw"].Value)!.Select(keyword => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))]
                : [new ModifyStatsEffect(Signed(pump.Groups["p"].Value), Signed(pump.Groups["t"].Value), "until end of turn")];
            return new TargetedBody(pumped, effects);
        }
        // "target creature you control gains protection from the color of your choice until end of turn" (chosen on resolution,
        // ChosenColorProtectionEffect) and "target creature gains protection from artifacts until end of turn" (ProtectionQuality).
        if (ProtectionGrant().Match(text) is { Success: true } shield
            && (Creature(shield.Groups["subject"].Value) ?? Permanent(shield.Groups["subject"].Value)) is { } protectedTarget)
        {
            if (shield.Groups["what"].Value == "the color of your choice")
                return new TargetedBody(protectedTarget, [new ChosenColorProtectionEffect(true)]);
            if ((ProtectionQuality.KeywordsOfLine("protection from " + shield.Groups["what"].Value)
                    ?? ProtectionQuality.ColorKeywords(shield.Groups["what"].Value)) is { } fixedShield)
                return new TargetedBody(protectedTarget, [.. fixedShield.Select(keyword => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword))]);
        }
        if (Gains().Match(text) is { Success: true } gains && (Creature(gains.Groups["subject"].Value) ?? Permanent(gains.Groups["subject"].Value)) is { } granted
            && Grantable(gains.Groups["kw"].Value) is { } grantedKeywords)
        {
            var duration = gains.Groups["duration"].Value == "your next upkeep"
                ? KeywordGrantDuration.UntilControllerNextUpkeep : KeywordGrantDuration.UntilEndOfTurn;
            return new TargetedBody(granted, [.. grantedKeywords.Select(keyword => new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, duration, keyword))]);
        }
        if (text.StartsWith("target ", StringComparison.Ordinal) && text.EndsWith(" can't block this turn", StringComparison.Ordinal)
            && Creature(text["target ".Length..^" can't block this turn".Length]) is { } blocked)
            return new TargetedBody(blocked, [new CannotBlockUntilEndOfTurnEffect()]);
        // "double the number of +1/+1 counters on target creature" (Ornery Tumblewagg).
        if (text.StartsWith("double the number of +1/+1 counters on target ", StringComparison.Ordinal)
            && Creature(text["double the number of +1/+1 counters on target ".Length..]) is { } doubled)
            return new TargetedBody(doubled, [new DoubleCountersOnTargetEffect()]);
        // "double the number of each kind of counter on target artifact, creature, or land" (Vorel of the Hull Clade).
        if (text.StartsWith("double the number of each kind of counter on target ", StringComparison.Ordinal))
        {
            var subject = text["double the number of each kind of counter on target ".Length..];
            if (subject == "artifact, creature, or land")
                return new TargetedBody(new ArtifactCreatureOrLandTargetSpec(), [new DoubleAllCountersOnTargetEffect()]);
            if (Permanent(subject) is { } doubleAllTarget)
                return new TargetedBody(doubleAllTarget, [new DoubleAllCountersOnTargetEffect()]);
        }
        // Vorel's older wording: "For each counter on target artifact, creature, or land, put another of those counters on that permanent."
        if (text == "for each counter on target artifact, creature, or land, put another of those counters on that permanent")
            return new TargetedBody(new ArtifactCreatureOrLandTargetSpec(), [new DoubleAllCountersOnTargetEffect()]);
        // "Put a +1/+1 counter on target creature [you control], then double the number of +1/+1 counters on that creature."
        if (Regex.Match(text, @"\Aput a \+1/\+1 counter on target (?<subject>creature(?: you control)?), then double the number of \+1/\+1 counters on that creature\z",
                RegexOptions.CultureInvariant) is { Success: true } counterThenDouble
            && Creature(counterThenDouble.Groups["subject"].Value) is { } surged)
            return new TargetedBody(surged, [new AddCounterEffect(MagicCounters.PlusOnePlusOne), new DoubleCountersOnTargetEffect()]);
        if (text.StartsWith("put a +1/+1 counter on target ", StringComparison.Ordinal)
            && (Creature(text["put a +1/+1 counter on target ".Length..]) ?? Permanent(text["put a +1/+1 counter on target ".Length..])) is { } countered)
            return new TargetedBody(countered, [new AddCounterEffect(MagicCounters.PlusOnePlusOne)]);
        // "put three +1/+1 counters on target artifact you control. If it isn't a creature, it becomes
        // a 0/0 Robot creature in addition to its other types." (Does Machines level 3).
        if (CountersThenAnimate().Match(text) is { Success: true } animateCounters
            && Permanent(animateCounters.Groups["subject"].Value) is { } animateTarget)
            return new TargetedBody(animateTarget, [new CountersThenAnimateEffect(
                animateCounters.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, _ => 6 },
                int.Parse(animateCounters.Groups["p"].Value, CultureInfo.InvariantCulture),
                int.Parse(animateCounters.Groups["t"].Value, CultureInfo.InvariantCulture),
                animateCounters.Groups["subtype"].Value)]);
        // "put three +1/+1 counters on target creature" / "put two -1/-1 counters on target creature an opponent controls" /
        // "put five charge counters on target Spacecraft or Planet you control" (Drill Too Deep).
        if (SeveralCounters().Match(text) is { Success: true } several
            && (Creature(several.Groups["subject"].Value) ?? Permanent(several.Groups["subject"].Value)) is { } severalTarget)
            return new TargetedBody(severalTarget, [new AddCounterEffect(several.Groups["kind"].Value switch
            {
                "+1/+1" => MagicCounters.PlusOnePlusOne,
                "-1/-1" => MagicCounters.MinusOneMinusOne,
                var kind => kind,
            }, several.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, _ => 6 })]);
        // "put a lifelink counter on target creature you control" / "put a charge counter on target artifact":
        // one named or keyword counter on a single permanent (CR 122.1).
        if (OneCounterOnTarget().Match(text) is { Success: true } one
            && (Creature(one.Groups["subject"].Value) ?? Permanent(one.Groups["subject"].Value)) is { } oneTarget
            && (one.Groups["n"].Value is "a" or "an" or "one"
                || int.TryParse(one.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            var rawKind = one.Groups["kind"].Value;
            var kind = rawKind is "+1/+1" ? MagicCounters.PlusOnePlusOne : rawKind is "-1/-1" ? MagicCounters.MinusOneMinusOne
                : OracleInterpreter.ReadKeywords.KeywordFor(rawKind) ?? rawKind;
            if (!RuleBearingCounters.Contains(rawKind))
                return new TargetedBody(oneTarget, [new AddCounterEffect(kind,
                    one.Groups["n"].Value is "a" or "an" or "one" ? 1
                        : int.TryParse(one.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var oneCount) && oneCount > 0 ? oneCount : 1)]);
        }
        if (text.StartsWith("put target ", StringComparison.Ordinal)
            && text.EndsWith(" on the bottom of its owner's library", StringComparison.Ordinal)
            && Permanent(text["put target ".Length..^" on the bottom of its owner's library".Length]) is { } buriedOnBottom)
            return new TargetedBody(buriedOnBottom, [new BattlefieldTargetToLibraryBottomEffect()]);
        // "put target spell or nonland permanent into its owner's library second from the top" (Commit).
        if (text == "put target spell or nonland permanent into its owner's library second from the top")
            return new TargetedBody(new SpellOrNonlandPermanentTargetSpec(), [new PutSecondFromTopOfLibraryEffect()]);
        // "Goad target creature [an opponent controls / defending player controls]" and the same optional form.
        if (GoadEffect.Read(text) is { NeedsTarget: true } goad && text.StartsWith("goad target ", StringComparison.OrdinalIgnoreCase))
        {
            var subject = goad.TargetSubject ?? "creature";
            if ((Creature(subject) ?? Permanent(subject)) is { } goadTarget)
                return new TargetedBody(goadTarget, [goad]);
        }
        if (text.StartsWith("tap target ", StringComparison.Ordinal) && Permanent(text["tap target ".Length..]) is { } tapped)
            return new TargetedBody(tapped, [new TapTargetEffect()]);
        // "detain target creature an opponent controls" (CR 701.35a).
        if (text.StartsWith("detain target ", StringComparison.Ordinal) && Permanent(ExactActivationBody.WithoutReminder(text["detain target ".Length..]).TrimEnd('.')) is { } detained)
            return new TargetedBody(detained, [new DetainTargetEffect()]);
        if (text.StartsWith("untap target ", StringComparison.Ordinal) && Permanent(text["untap target ".Length..]) is { } untapped)
            return new TargetedBody(untapped, [new UntapTargetEffect()]);
        if (text.StartsWith("destroy target ", StringComparison.Ordinal) && text.EndsWith(". It can't be regenerated", StringComparison.Ordinal)
            && Permanent(text["destroy target ".Length..^". It can't be regenerated".Length]) is { } buried)
            return new TargetedBody(buried, [new DestroyEffect(true)]);
        if (text.StartsWith("destroy target ", StringComparison.Ordinal) && Permanent(text["destroy target ".Length..]) is { } destroyed)
            return new TargetedBody(destroyed, [new DestroyEffect()]);
        if (text.StartsWith("exile target ", StringComparison.Ordinal) && !text.Contains(" until ", StringComparison.Ordinal)
            && Permanent(text["exile target ".Length..]) is { } exiledForGood)
            return new TargetedBody(exiledForGood, [new ExileEffect()]);
        if (text.StartsWith("put a -1/-1 counter on target ", StringComparison.Ordinal)
            && Creature(text["put a -1/-1 counter on target ".Length..]) is { } weakened)
            return new TargetedBody(weakened, [new AddCounterEffect(MagicCounters.MinusOneMinusOne)]);
        if (text.StartsWith("regenerate target ", StringComparison.Ordinal) && Creature(text["regenerate target ".Length..]) is { } shielded)
            return new TargetedBody(shielded, [new RegenerateTargetEffect()]);
        // "regenerate target artifact" / "regenerate target Wall": any permanent the target reader knows (CR 701.19a).
        if (text.StartsWith("regenerate target ", StringComparison.Ordinal) && Permanent(text["regenerate target ".Length..]) is { } shieldedPermanent)
            return new TargetedBody(shieldedPermanent, [new RegenerateTargetEffect()]);
        // "target creature doesn't untap during its controller's next untap step".
        if (text.StartsWith("target ", StringComparison.Ordinal)
            && text.EndsWith(" doesn't untap during its controller's next untap step", StringComparison.Ordinal)
            && Permanent(text["target ".Length..^" doesn't untap during its controller's next untap step".Length]) is { } held)
            return new TargetedBody(held, [new SkipTargetsNextUntapEffect()]);
        // "target creature loses flying until end of turn" (CR 613.1f).
        if (LosesKeyword().Match(text) is { Success: true } loses && Creature(loses.Groups["subject"].Value) is { } stripped
            && Grantable(loses.Groups["kw"].Value) is [var lost] && LoseSourceKeywordEffect.RemovableKeywords.Contains(lost))
            return new TargetedBody(stripped, [new LoseTargetKeywordEffect(lost)]);
        // "put target card from a graveyard on the bottom of its owner's library" (Reito Lantern, Epitaph Golem).
        if (GraveyardLibraryBottom().Match(text) is { Success: true } bottom)
        {
            var kind = bottom.Groups["kind"].Success ? bottom.Groups["kind"].Value : null;
            var matches = kind is null ? (_ => true) : TopCardsPickEffect.KindMatcher(kind);
            if (matches is not null)
            {
                var whose = bottom.Groups["whose"].Value;
                var spec = new TargetSpec($"target {(kind is null ? "" : kind + " ")}card in {(whose == "your" ? "your" : "a")} graveyard",
                    (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card
                        && (whose != "your" || card.Owner == chooser) && matches(state.Cards.GetDefinition(id)));
                return new TargetedBody(spec, [new GraveyardTargetToLibraryBottomEffect()]);
            }
        }
        // "All creatures able to block target creature this turn do so." (LureUntilEndOfTurnEffect)
        if (text.StartsWith("all creatures able to block target ", StringComparison.Ordinal) && text.EndsWith(" this turn do so", StringComparison.Ordinal)
            && Creature(text["all creatures able to block target ".Length..^" this turn do so".Length]) is { } lure)
            return new TargetedBody(lure, [new LureUntilEndOfTurnEffect()]);
        // "Target creature must be blocked this turn if able." (Irresistible Prey): the same lure stamp.
        if (text.StartsWith("target ", StringComparison.Ordinal) && text.EndsWith(" must be blocked this turn if able", StringComparison.Ordinal)
            && Creature(text["target ".Length..^" must be blocked this turn if able".Length]) is { } mustBlock)
            return new TargetedBody(mustBlock, [new LureUntilEndOfTurnEffect()]);
        if (text.StartsWith("target ", StringComparison.Ordinal) && text.EndsWith(" can't be blocked this turn", StringComparison.Ordinal)
            && Creature(text["target ".Length..^" can't be blocked this turn".Length]) is { } evasive)
            return new TargetedBody(evasive, [new CannotBeBlockedThisTurnEffect()]);
        if (text.StartsWith("return target ", StringComparison.Ordinal) && text.EndsWith(" to its owner's hand", StringComparison.Ordinal)
            && Permanent(text["return target ".Length..^" to its owner's hand".Length]) is { } bounced)
            return new TargetedBody(bounced, [new ReturnToHandEffect()]);
        if (text.StartsWith("exile target ", StringComparison.Ordinal)
            && UntilLeaves().Match(text) is { Success: true } exile && IsSource(exile.Groups["who"].Value, cardName)
            && Permanent(exile.Groups["subject"].Value) is { } exiled)
            return new TargetedBody(exiled, [new ExileUntilSourceLeavesEffect()]);
        if (text.StartsWith("tap target ", StringComparison.Ordinal)
            && text.EndsWith(". That creature doesn't untap during its controller's next untap step", StringComparison.Ordinal)
            && Creature(text["tap target ".Length..^". That creature doesn't untap during its controller's next untap step".Length]) is { } frozen)
            return new TargetedBody(frozen, [new TapTargetEffect(), new SkipTargetsNextUntapEffect()]);
        // "it fights target creature you don't control" / "have it fight ..." (with "you may" before it): the source fights the target.
        if (SourceFight().Match(text) is { Success: true } fight
            && (fight.Groups["who"].Value is "it" || IsSource(fight.Groups["who"].Value, cardName))
            && Creature(fight.Groups["subject"].Value) is { } fought)
            return new TargetedBody(fought, [new SourceFightEffect()]);
        // "switch target creature's power and toughness until end of turn" (CR 701.18).
        if (text.StartsWith("switch target ", StringComparison.Ordinal) && text.EndsWith("'s power and toughness until end of turn", StringComparison.Ordinal)
            && Creature(text["switch target ".Length..^"'s power and toughness until end of turn".Length]) is { } switched)
            return new TargetedBody(switched, [new SwitchTargetPowerToughnessEffect()]);
        // "~ deals X damage to target creature, where X is the number of permanents you control that are creatures and/or Vehicles" (Collision Course).
        if (CountedDamage().Match(text) is { Success: true } counted
            && Clause(counted.Groups["who"].Value + " deals 1 damage to target creature", cardName) is { } countedProbe
            && countedProbe.Effects is [DamageTargetEffect])
            return new TargetedBody(countedProbe.Spec, [new DamageTargetEffect(new CreatureOrVehicleCount())]);
        // "~ deals damage to target creature equal to the number of lands you control" (Ruin, Struggle).
        if (CountedLandsDamage().Match(text) is { Success: true } countedLands
            && Clause(countedLands.Groups["who"].Value + " deals 1 damage to target creature", cardName) is { } landsProbe
            && landsProbe.Effects is [DamageTargetEffect])
            return new TargetedBody(landsProbe.Spec, [new DamageTargetEffect(new CountBattlefieldLands())]);
        // "~ deals damage to any target equal to the number of +1/+1 counters on ~" (Preyseizer Dragon).
        if (AnyTargetPlusOneCountersDamage().Match(text) is { Success: true } plusOneDamage
            && (IsSource(plusOneDamage.Groups["who"].Value, cardName) || plusOneDamage.Groups["who"].Value is "it")
            && IsSource(plusOneDamage.Groups["src"].Value, cardName))
            return new TargetedBody(new DamageTargetSpec(), [new DamageTargetEffect(new CountCountersOnSource(MagicCounters.PlusOnePlusOne))]);
        // "~ deals damage equal to the sacrificed creature's power to any target": the captured value of an activation's sacrifice.
        if (SacrificedValue.DamageHead().Match(text) is { Success: true } sacrificed
            && Clause(sacrificed.Groups["who"].Value + " deals 1 damage to " + text[sacrificed.Length..], cardName) is { } probe
            && probe.Effects is [DamageTargetEffect])
            return new TargetedBody(probe.Spec, [new DamageTargetEffect(new SacrificedAmount(SacrificedValue.Stat(sacrificed.Groups["stat"].Value)))]);
        // "you may move any number of +1/+1 counters from ~ onto another target creature" (Scrounging Bandar):
        // the target is chosen as the trigger is put on the stack, the count on resolution.
        if (MoveCountersToTarget().Match(text) is { Success: true } moveTo
            && IsSource(moveTo.Groups["src"].Value, cardName)
            && Creature(moveTo.Groups["subj"].Value) is { } moveCreature
            && AnotherSpec(moveCreature) is { } moveSpec)
            return new TargetedBody(moveSpec, [new MoveCountersToTargetEffect(fromFirstTarget: false)]);
        // "it deals damage equal to its power to any target" (Murderous Redcap): the source's power as the damage resolves.
        if (PowerDamage().Match(text) is { Success: true } powerDamage
            && (IsSource(powerDamage.Groups["who"].Value, cardName) || powerDamage.Groups["who"].Value is "it")
            && Clause(powerDamage.Groups["who"].Value + " deals 1 damage to " + powerDamage.Groups["whom"].Value, cardName) is { Effects: [DamageTargetEffect] } fixedDamage)
            return new TargetedBody(fixedDamage.Spec, [new DamageTargetEffect(new SourcePowerValue())]);
        if (AnyTargetDamage().Match(text) is { Success: true } anyDamage
            && (IsSource(anyDamage.Groups["who"].Value, cardName) || anyDamage.Groups["who"].Value is "it")
            && int.TryParse(anyDamage.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var anyAmount) && anyAmount is > 0 and <= 1000)
            return anyDamage.Groups["whom"].Value switch
            {
                "any target" => new TargetedBody(new DamageTargetSpec(), [new DamageTargetEffect(anyAmount)]),
                "target player" => new TargetedBody(new PlayerTargetSpec(), [new DamageTargetEffect(anyAmount)]),
                _ => new TargetedBody(new PlayerTargetSpec(opponentsOnly: true), [new DamageTargetEffect(anyAmount)]),
            };
        if (Damage().Match(text) is { Success: true } damage
            && (IsSource(damage.Groups["who"].Value, cardName) || damage.Groups["who"].Value is "it")
            && (Creature(damage.Groups["subject"].Value) ?? Permanent(damage.Groups["subject"].Value)) is { } damaged
            && int.TryParse(damage.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount is > 0 and <= 1000)
            return new TargetedBody(damaged, [new DamageTargetEffect(amount)]);
        return null;
    }

    /// <summary>The ability with its single target spec, when its effects are a targeted body; otherwise the ability itself.</summary>
    internal static TriggeredAbility? Expand(TriggeredAbility? ability)
    {
        if (ability is not { Effects: [TargetedBody targeted] }) return ability;
        // Only the card's own entry and attack triggers are collected on paths that place targeted triggers generically.
        if (!IsSupportedShape(ability.Trigger, ability.Conditions, ability.Text)) return null;
        var expanded = new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, [targeted.Spec], targeted.Effects,
            ability.Text, ability.Conditions, ability.NeedsOnBattlefield, ability.Step);
        if (targeted.FromSpell) SpellBodies[ability.Text] = Signature(expanded);
        return expanded;
    }

    // A leading Class/leveler band condition gates the body without changing its head: the collector
    // evaluates it, so the shape check looks at the conditions behind it.
    private static IReadOnlyList<ICondition> WithoutBandCondition(IReadOnlyList<ICondition> conditions) =>
        conditions.Count > 0 && conditions[0] is LevelBandCondition ? conditions.Skip(1).ToArray() : conditions;

    // The heads whose collectors accept this reader's triggers: own entry, own attack, own death, landfall, draws and casts.
    private static bool IsSupportedShape(TriggerType trigger, IReadOnlyList<ICondition> conditions, string text) =>
        IsSupportedShapeCore(trigger, WithoutBandCondition(conditions), text);

    private static bool IsSupportedShapeCore(TriggerType trigger, IReadOnlyList<ICondition> conditions, string text) =>
        trigger == TriggerType.OnAttacksAlone && conditions is [AttacksAloneCondition] or [AttacksAloneCondition, FirstCombatPhaseCondition]
        || trigger == TriggerType.OnEnterBattlefield && conditions.Count == 0
        || trigger == TriggerType.OnAttacks && conditions is [BattleCryRecipe.SelfDeclaredAttackCondition or AttachedAttackerCondition or AttackWithAtLeastCondition
            or BattalionCondition or OdricAttackCondition or CounteredAttackerCondition or CreatureAttacksCondition or OpponentsAttackedCondition or OpponentAttacksYourPlaneswalkerCondition or SaddledAttackerCondition or AnyAttackCondition]
        || trigger == TriggerType.OnDestroyed && conditions is [DiesAsItselfCondition or DeathWatchCondition] && (text.Contains(" dies, ", StringComparison.Ordinal)
            || text.Contains(" is put into a graveyard from the battlefield, ", StringComparison.Ordinal))
        || trigger == TriggerType.OnTurnedFaceUp && conditions is [TurnedFaceUpAsItselfCondition]
        || trigger == TriggerType.OnPutIntoGraveyardFromBattlefield && conditions is [PutIntoGraveyardCondition]
        || trigger == TriggerType.OnEnterBattlefield && conditions is [EntryWatchCondition { Evolves: false }]
        || trigger == TriggerType.OnEnterBattlefield && conditions is [GroupEntryCondition]
        // "Whenever ~ or another creature dies, <single target>": queued at the graveyard move (MagicRules.DeathWatchers).
        || trigger == TriggerType.OnCreatureDied && conditions is [DeathWatchCondition { AttachedHost: false }]
        // Attached-host watches with a targeted body (Heirloom Blade's reveal): the host is the event object.
        || trigger == TriggerType.OnCreatureDied && conditions is [DeathWatchCondition { AttachedHost: true }] && text.Contains(" dies, ", StringComparison.Ordinal)
        || trigger == TriggerType.OnDiscard && conditions is [CycledItselfCondition or DiscardCondition]
        || trigger == TriggerType.OnDealtDamageToPlayer && conditions is [DealtDamageToPlayerCondition or CombatBatchCondition]
        // "Whenever ~ deals/is dealt [combat] damage, <single target>": MagicRules.DamageEvents.
        || (trigger is TriggerType.OnDealsDamage or TriggerType.OnIsDealtDamage) && conditions is [DamageEventCondition]
            && (text.Contains(" deals damage, ", StringComparison.Ordinal) || text.Contains(" deals combat damage, ", StringComparison.Ordinal)
                || text.Contains(" is dealt damage, ", StringComparison.Ordinal) || text.Contains(" is dealt combat damage, ", StringComparison.Ordinal))
        || trigger == TriggerType.OnBecameTarget && conditions is [TargetedItselfCondition]
        || trigger == TriggerType.OnCardDrawn && conditions is [SecondDrawCondition]
        || trigger == TriggerType.OnSpellCast && conditions is [CastItselfCondition]
        // "When ~ leaves the battlefield, <single target>": queued as it leaves (MagicRules.CollectSelfDeparture).
        || trigger == TriggerType.OnLeavesBattlefield && conditions is [var departure] && ReferenceEquals(departure, SelfDeparture.Condition)
        // "Whenever ~ deals combat damage to a player, <single target>": MagicRules.CollectOwnCombatHit.
        || trigger == TriggerType.OnCombatDamageDealt && conditions.Count == 0 && text.Contains(" deals combat damage to a player, ", StringComparison.Ordinal)
        || trigger == TriggerType.OnCombatDamageDealt && conditions is [AttachedCombatDamageCondition] && text.Contains(" deals combat damage to a player, ", StringComparison.Ordinal)
        || trigger == TriggerType.OnBecameMonstrous && conditions is [BecameMonstrousAsItselfCondition]
        || trigger == TriggerType.OnUntapped && conditions is [UntappedAsItselfCondition]
        // "Whenever ~ becomes tapped, <single target>": MagicRules.OnCardTapped.
        || trigger == TriggerType.OnTapped && conditions is [TappedAsItselfCondition]
        // "Whenever one or more +1/+1 counters are put on ~, <single target>": MagicRules.OnCountersAdded.
        || trigger == TriggerType.OnCountersPut && conditions is [CountersPutCondition { Subject: CountersPutSubject.Self }]
        // "Whenever ~ blocks, it deals N damage to target attacking creature": MagicRules' blocker collector.
        || trigger == TriggerType.OnBlocks && conditions is [SelfBlockCondition { Partner: null, Attached: false }]
        // "When this Class becomes level N, <single target>": MagicRules.OnCountersAdded (level counters).
        || trigger == TriggerType.OnCountersPut && conditions is [LevelBecomesCondition]
        || trigger == TriggerType.OnChapter && conditions is [LoreCounterAsItselfCondition]
        // "Whenever you sacrifice a ..." / "Whenever a card is put into ... graveyard from anywhere": the move hook's collectors.
        || trigger == TriggerType.OnLeftGraveyard && conditions is [SacrificedCondition or CardPutIntoGraveyardCondition]
        || trigger == TriggerType.OnPlayerAction && conditions is [PlayerActionCondition]
        || trigger is TriggerType.OnLandEntersBattlefield or TriggerType.OnCardDrawn or TriggerType.OnLifeGained && conditions.Count == 0
        || trigger == TriggerType.OnLifeGained && conditions is [FirstLifeGainCondition]
        || trigger == TriggerType.OnLifeLost && conditions is [FirstLifeLossCondition]
        // "Whenever you roll one or more dice, <single target>": MagicRules.OnDiceRolled.
        || trigger == TriggerType.OnDiceRolled && conditions.Count == 0
        || conditions.Count == 0 && ExactStepTrigger.Head(text) is { } step && step.Trigger == trigger
        || trigger == TriggerType.OnSpellCast && conditions.Count > 0
            && conditions.All(ExactCastTrigger.IsRepresentedCondition);

    private static bool IsTargetEffect(IEffect effect) => effect is InterveningIfGate or ModifyStatsEffect or GrantKeywordUntilEndOfTurnEffect
        or CannotBlockUntilEndOfTurnEffect or AddCounterEffect or TapTargetEffect or UntapTargetEffect or DestroyEffect or DetainTargetEffect
        or ExileEffect or RegenerateTargetEffect or CannotBeBlockedThisTurnEffect or SourceFightEffect
        or ReturnToHandEffect or PutPermanentOnOwnersLibraryEffect or DamageTargetEffect or ExileUntilSourceLeavesEffect or SkipTargetsNextUntapEffect or EquipEffect
        or ModularCountersEffect or GainControlUntilEndOfTurnEffect or AddTypeToTargetUntilEndOfTurnEffect or FlickerEffect or GraveyardTargetToLibraryTopEffect or SwitchTargetPowerToughnessEffect
        or AnimateSelfEffect { Target: true } or CreateTokenCopyEffect { Target: true } or LoseTargetKeywordEffect or TargetCanAttackIgnoringDefenderEffect or BasePowerToughnessEffect or GoadEffect or CannotBeBlockedUntilNextTurnEffect or TapOrUntapTargetEffect
        or ChosenColorProtectionEffect { Target: true } or MentorCounterEffect or BackupGrantEffect or MustBlockAttackerEffect or AttacksNextCombatEffect or TapLockedWhileSourceControlledEffect
        or CountersThenAnimateEffect or CountedTargetPumpEffect or OtherAttackersTargetPumpEffect or DoubleCountersOnTargetEffect or DoubleAllCountersOnTargetEffect
        or BecomeSaddledOrArtifactTargetEffect or ManifestTopEffect { Who: ManifestWho.TargetController } or ManifestDreadEffect { Who: ManifestWho.TargetController }
        or MoveCountersToTargetEffect or TerastodonDestroyEffect or ChooseNewTargetsEffect or DestroyTargetGainLifeEffect or EventAmountDamageEffect or DeathObjectDamageTargetEffect
        or AttachTargetEquipmentToSourceEffect or TragicSlipEffect or DispatchEffect or MarkExileAtNextEndStepEffect or SuspectTargetEffect or SuspectOrExileTargetEffect or ExileCreatureForControllerLifeEffect
        || effect is CountedProgramEffect counted && counted.Effects().All(IsTargetEffect);

    private static bool IsPlayerEffect(IEffect effect) => effect is InterveningIfGate or HandPickChoiceEffect or HandPickExileEffect or LookAtTargetPlayerHandEffect or VendilionChooseEffect or DrawTargetPlayerEffect or MillTargetPlayerEffect or DamageTargetEffect or CreateTokenForPlayerEffect or UntapAllCreaturesOfPlayerEffect or CounterEachCreatureOfTargetPlayerEffect or DrawCardsEffect { Who: null } or ChangeLifeEffect { Who: null } or GoadEffect { NeedsPlayerTarget: true }
        or LoseLifeTargetPlayerEffect or GainLifeTargetPlayerEffect or DiscardEffect { Whom: "target player" }
        or TargetLosesEventAmountLifeEffect or EventAmountDamageEffect or DeathObjectDamageTargetEffect or EachPlayerSacrificeEffect { Targeted: true } or TargetPlayerExtraTurnInstruction
        or DiscardAtRandomEffect { Whom: "target player" } or ChangeLifeEffect { Who: null } or LoseHalfLifeEffect { Whom: LoseHalfLifeEffect.Target }
        or PlayersMillEffect { Who: PlayersMillEffect.Target } or ExileTargetPlayerGraveyardEffect or PartnerSearchEffect or HeirloomRevealEffect
        || effect is ConditionalClauseEffect conditional && conditional.Inner.All(inner => IsPlayerEffect(inner) || inner is BecomePreparedEffect)
        || effect is CountedProgramEffect counted && counted.Effects().All(IsPlayerEffect);

    /// <summary>A generic single-target trigger produced by this reader (the shape the protocol places).</summary>
    internal static bool IsGeneric(TriggeredAbility ability) =>
        ability is { Targets: [var spec], Costs.Count: 0 }
        && (ReflexiveTriggerEffect.IsReflexive(ability) || IsSupportedShape(ability.Trigger, ability.Conditions, ability.Text)
            && (ability.Id.Contains(":event", StringComparison.Ordinal) || ability.Step.Length > 0 && ability.Id.Contains(":trigger", StringComparison.Ordinal)))
        // "if <condition>, you may <instruction>": the intervening-if gates, then the optional instruction (OptionalTriggerChoice.Of).
        && (OptionalTriggerChoice.Of(ability) is { Inner: var inner } ? inner
            : ability.Effects is [OptionalPaymentEffect { Unless: false, Cumulative: false, EventPayer: false, Inner: var paid }] ? paid
            : ability.Effects) is { Count: > 0 } effects
        && (spec is EntryPermanentTargetSpec && effects.All(IsTargetEffect)
            || spec is PlayerTargetSpec && effects.All(effect => IsPlayerEffect(effect) || IsControllerRider(effect)) && effects.Any(IsPlayerEffect)
            // "<targeted instruction>. You gain N life." / "... and draw a card": the controller's rider beside the target's.
            || spec is EntryPermanentTargetSpec && effects.All(effect => IsTargetEffect(effect) || IsControllerRider(effect)) && effects.Any(IsTargetEffect)
            || spec is UpToTargetsSpec && effects.All(effect => effect is InterveningIfGate || IsControllerRider(effect)
                    || IsTargetEffect(effect) || effect is EachTargetEffect each && each.Inner.All(IsTargetEffect))
                && effects.Any(effect => IsTargetEffect(effect) || effect is EachTargetEffect)
            || spec is DamageTargetSpec { CreaturesOnly: false } && effects.All(effect => effect is DamageTargetEffect or EventAmountDamageEffect or DeathObjectDamageTargetEffect or InterveningIfGate || IsControllerRider(effect))
                && effects.Any(effect => effect is DamageTargetEffect or EventAmountDamageEffect or DeathObjectDamageTargetEffect)
            || spec is DividedDamageAmongSpec && effects.All(effect => effect is DividedDamageAmongEffect or InterveningIfGate)
            || spec is StackTargetSpec && effects.All(effect => effect is CounterTargetSpellEffect or InterveningIfGate or ManifestDreadEffect { Who: ManifestWho.StackTargetController } or ManifestTopEffect { Who: ManifestWho.StackTargetController } or ChooseNewTargetsEffect or CopyTargetSpellEffect)
            || spec is UpToTargetsSpec && effects.All(effect => effect is InterveningIfGate || effect is EachTargetEffect each && each.Inner.All(IsTargetEffect))
            || IsGraveyardCardSpec(spec) && effects.Where(effect => effect is not InterveningIfGate).ToArray()
                is [ReturnToHandEffect { ToController: true } or ReanimateTargetEffect or GraveyardTargetToLibraryTopEffect or GraveyardTargetToLibraryBottomEffect or GrantFlashbackEffect or EmeriaShepherdReturnEffect]
            || IsAnyGraveyardCardSpec(spec) && effects.Where(effect => effect is not InterveningIfGate && !IsControllerRider(effect)).ToArray()
                is [ExileEffect or ExileGraveyardCardWithGrantEffect or GraveyardTargetToLibraryBottomEffect or ReanimateTargetEffect]
            // A reanimation head with its printed tail on the same target (Puppeteer Clique:
            // haste, then exile at the next end step).
            || IsAnyGraveyardCardSpec(spec) && effects.Where(effect => effect is not InterveningIfGate).ToArray() is [ReanimateTargetEffect, .. var reanimateTail]
                && reanimateTail.All(effect => IsTargetEffect(effect) || effect is MarkExileAtNextEndStepEffect)
            || IsSpellBody(ability));

    // "... and you gain 3 life" / "Draw a card." beside the targeted instruction: the controller's own, independent of the target.
    // A target-stat life change ("You gain life equal to its toughness.") is the controller's rider too.
    private static bool IsControllerRider(IEffect effect) =>
        effect is ChangeLifeEffect { Who: null, Value: StaticValue or TargetPower or TargetToughness or TargetManaValueAmount
            or ScaledValue or NonnegativeValue } or DrawCardsEffect { Who: null } or FourthResolutionTransformEffect;

    /// <summary>A generic trigger whose single target may also be a player ("any target").</summary>
    internal static bool TargetsPlayersToo(TriggeredAbility ability) => ability.Targets is [DamageTargetSpec] && IsGeneric(ability);

    /// <summary>The registered ability is exactly what re-reading its printed sentence gives.</summary>
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        // A "Max speed --" trigger carries MaxSpeedCondition ahead of the stripped sentence's own
        // conditions (OracleInterpreter); the re-read below sees the sentence without that gate.
        if (ability.Conditions.Count > 0 && ability.Conditions[0] is MaxSpeedCondition)
        {
            var strippedText = ability.Text.StartsWith("Max speed -- ", StringComparison.Ordinal) ? ability.Text["Max speed -- ".Length..]
                : ability.Text.StartsWith("Max speed — ", StringComparison.Ordinal) ? ability.Text["Max speed — ".Length..] : ability.Text;
            ability = new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, ability.Targets,
                ability.Effects, strippedText, ability.Conditions.Skip(1).ToArray(), ability.NeedsOnBattlefield, ability.Step);
        }
        if (!IsGeneric(ability)) return false;
        // "target ... that player controls" needs a family that records the event's player.
        if (ability.Targets is [EntryPermanentTargetSpec { ThatPlayer: true }] && !EventPlayer.Supplied(ability)) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        // The attached-attack and attack-count heads are read by their own readers, not the exact fallback.
        if ((ExactTriggerFallback.Read(card, ability.Text, 0) ?? AttachedAttackTriggers.Read(card, ability.Text, 0)
                ?? AttachedCombatDamageTriggers.Read(card, ability.Text, 0)
                ?? (ability.Trigger == TriggerType.OnPutIntoGraveyardFromBattlefield ? BattlefieldToGraveyardTriggers.Read(card, ability.Text, ability.Id) : null)
                ?? (ability.Conditions is [EntryWatchCondition] ? EntryWatcher.Read(card, ability.Text, ability.Id) : null)
                ?? (ability.Conditions is [CycledItselfCondition or DiscardCondition] ? DiscardTriggers.Read(card, ability.Text, 0) : null)
                ?? (ability.Conditions is [SacrificedCondition] ? SacrificeTriggers.Read(card, ability.Text, 0) : null)
                ?? (ability.Conditions is [PlayerActionCondition] ? PlayerActionTriggers.Read(card, ability.Text, 0) : null)
                ?? (ability.Conditions is [CardPutIntoGraveyardCondition] ? GraveyardArrivalTriggers.Read(card, ability.Text, 0) : null)
                ?? AttackCountTriggers.Read(card, ability.Text, 0) ?? DualPart(card, ability)) is not { } again) return false;
        return again.Trigger == ability.Trigger && again.NeedsOnBattlefield == ability.NeedsOnBattlefield && again.Step == ability.Step
            && again.Text == ability.Text && again.Conditions.Count == ability.Conditions.Count
            && again.Conditions.Zip(ability.Conditions).All(pair => pair.First.GetType() == pair.Second.GetType())
            && (again.Targets, ability.Targets) switch
            {
                ([EntryPermanentTargetSpec expected], [EntryPermanentTargetSpec actual]) =>
                    expected.Describe() == actual.Describe() && expected.IsUnqualified && actual.IsUnqualified,
                ([PlayerTargetSpec expected], [PlayerTargetSpec actual]) => expected.OpponentsOnly == actual.OpponentsOnly,
                ([DividedDamageAmongSpec expected], [DividedDamageAmongSpec actual]) => expected.Describe() == actual.Describe(),
                ([StackTargetSpec expected], [StackTargetSpec actual]) => expected.Describe() == actual.Describe(),
                ([UpToTargetsSpec expected], [UpToTargetsSpec actual]) => expected.Describe() == actual.Describe()
                    && expected.Max == actual.Max && expected.Min == actual.Min && expected.ExcludesSource == actual.ExcludesSource,
                ([DamageTargetSpec expected], [DamageTargetSpec actual]) => expected.CreaturesOnly == actual.CreaturesOnly
                    && expected.Describe() == actual.Describe(),
                ([var expected], [var actual]) => (IsSpellBody(ability) || IsGraveyardCardSpec(actual) || IsAnyGraveyardCardSpec(actual))
                    && expected.GetType() == actual.GetType()
                    && expected.Describe() == actual.Describe(),
                _ => false,
            }
            && Same(again.Effects, ability.Effects);
    }

    // "Whenever ~ enters or attacks, <single target>": the part of the dual line (ExactTriggerFallback.ReadDual) for this event.
    private static TriggeredAbility? DualPart(XmageCard card, TriggeredAbility ability) =>
        ExactTriggerFallback.ReadDual(card, ability.Text, 0)?.FirstOrDefault(part => part.Trigger == ability.Trigger) is { } part
            ? new TriggeredAbility(part.Id, part.Name, part.Trigger, part.Costs, part.Targets, part.Effects, ability.Text, part.Conditions,
                part.NeedsOnBattlefield, part.Step)
            : null;

    private static bool Same(IReadOnlyList<IEffect> expected, IReadOnlyList<IEffect> actual) =>
        expected.Count == actual.Count && expected.Zip(actual).All(pair => (pair.First, pair.Second) switch
        {
            (OptionalTriggerEffect e, OptionalTriggerEffect a) => Same(e.Inner, a.Inner),
            (OptionalPaymentEffect e, OptionalPaymentEffect a) => e.CostText == a.CostText && e.Unless == a.Unless
                && e.Cumulative == a.Cumulative && e.EventPayer == a.EventPayer && Same(e.Inner, a.Inner),
            (AddCounterEffect e, AddCounterEffect a) => e.CounterType == a.CounterType && e.Count == a.Count,
            (DamageTargetEffect e, DamageTargetEffect a) => e.Id == a.Id,
            (DiscardEffect e, DiscardEffect a) => e.Count == a.Count && e.Whom == a.Whom,
            (GrantKeywordUntilEndOfTurnEffect e, GrantKeywordUntilEndOfTurnEffect a) => e.Id == a.Id
                && e.Keywords.SequenceEqual(a.Keywords) && e.Subject == a.Subject && e.TargetSlot == a.TargetSlot && e.Duration == a.Duration,
            var (e, a) => e.GetType() == a.GetType() && e.Id == a.Id,
        });
}

/// <summary>A reader-internal carrier for a single-target body; expanded into the ability's target and effects, never resolved.</summary>
internal sealed class TargetedBody(ITargetSpec spec, IReadOnlyList<IEffect> effects, bool FromSpell = false) : EffectComponent
{
    internal bool FromSpell { get; } = FromSpell;
    internal ITargetSpec Spec { get; } = spec;
    internal IReadOnlyList<IEffect> Effects { get; } = effects;
    public override string Id => "targeted-body";
    public override string Describe() => string.Join(", ", Effects.Select(effect => effect.Describe()));
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("A targeted trigger body is expanded by the reader and never resolves.");
}

/// <summary>"tap or untap target permanent": the choice is made on resolution (CR 608.2d), then the ordinary instruction runs.</summary>
internal sealed class TapOrUntapTargetEffect(bool optional) : ResolutionChoiceEffect
{
    internal bool Optional { get; } = optional;

    /// <summary>Instructions that run after the tap/untap choice (Twitch's draw, Jolt's delayed draw).</summary>
    internal IReadOnlyList<IEffect> Tail { get; init; } = Array.Empty<IEffect>();
    public override string Id => "tap-or-untap-target" + (Optional ? ":optional" : "");
    public override string Describe() => (Optional ? "you may " : "") + "tap or untap target permanent";
    internal override string Prompt(MatchState state, PlayerId controller) => "Tap or untap the target?";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Optional ? [new("tap", "Tap it"), new("untap", "Untap it"), new("neither", "Do neither")] : [new("tap", "Tap it"), new("untap", "Untap it")];
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        var head = selected switch
        {
            ["tap"] => new IEffect[] { new TapTargetEffect() },
            ["untap"] => [new UntapTargetEffect()],
            _ => Array.Empty<IEffect>(),
        };
        return [.. head, .. Tail];
    }
}

/// <summary>The targeted battlefield permanent goes on the bottom of its owner's library.</summary>
internal sealed class BattlefieldTargetToLibraryBottomEffect : EffectComponent
{
    public override string Id => "battlefield-target-to-library-bottom";
    public override string Describe() => "put the target permanent on the bottom of its owner's library";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Library, card.Owner));
    }
}

/// <summary>"Untap those creatures." after a pump-all sentence (Gleam of Resistance, War Flare):
/// the controller's creatures, untapped at resolution.</summary>
internal sealed class UntapAllControlledCreaturesEffect : EffectComponent
{
    public override string Id => "untap-all-controlled-creatures";
    public override string Describe() => "untap all creatures you control";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var card in ctx.State.Battlefields
                     .Where(card => card.Controller == ctx.Controller
                         && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).ToArray())
            ctx.Runtime.Untap(card.Id);
    }
}

/// <summary>"Tap all creatures target player controls."</summary>
/// <summary>"Untap all creatures target player controls" (Rustler Rampage's spree mode).</summary>
internal sealed class UntapAllCreaturesOfPlayerEffect : EffectComponent
{
    public override string Id => "untap-all-creatures-of-target-player";
    public override string Describe() => "untap all creatures target player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        foreach (var card in ctx.State.Battlefields
            .Where(card => card.Controller == player.Id && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).ToArray())
            ctx.Runtime.Untap(card.Id);
    }
}

/// <summary>"Put a +1/+1 counter on each creature target player controls" (Requisition Raid's spree mode).</summary>
internal sealed class CounterEachCreatureOfTargetPlayerEffect : EffectComponent
{
    public override string Id => "counter-each-creature-of-target-player";
    public override string Describe() => "put a +1/+1 counter on each creature target player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        foreach (var card in ctx.State.Battlefields
            .Where(card => card.Controller == player.Id && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).ToArray())
            ctx.Runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, 1);
    }
}

internal sealed class TapAllCreaturesOfPlayerEffect : EffectComponent
{
    public override string Id => "tap-all-creatures-of-target-player";
    public override string Describe() => "tap all creatures target player controls";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        foreach (var card in ctx.State.Battlefields
            .Where(card => card.Controller == player.Id && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)).ToArray())
            ctx.Runtime.Tap(card.Id);
    }
}

/// <summary>The targeted card in its owner's graveyard goes on the bottom of its owner's library.</summary>
internal sealed class GraveyardTargetToLibraryBottomEffect : EffectComponent
{
    public override string Id => "graveyard-target-to-library-bottom";
    public override string Describe() => "put the target card on the bottom of its owner's library";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Library, card.Owner));
    }
}

/// <summary>"target creature loses flying until end of turn": the keyword is removed until the turn ends (CR 613.1f, 514.2).</summary>
internal sealed class LoseTargetKeywordEffect(string keyword) : EffectComponent
{
    internal string Keyword { get; } = keyword;
    public override string Id => "lose-target-keyword:" + Keyword;
    public override string Describe() => $"target creature loses {Keyword} until end of turn";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        LoseSourceKeywordEffect.Apply(ctx.State, target, Keyword);
    }
}

/// <summary>The targeted card in its owner's graveyard goes on top of its owner's library.</summary>
internal sealed class GraveyardTargetToLibraryTopEffect : EffectComponent
{
    public override string Id => "graveyard-target-to-library-top";
    public override string Describe() => "put the target card on top of its owner's library";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        ctx.Runtime.MoveCardToLibraryTop(card.Id, card.Owner);
    }
}
