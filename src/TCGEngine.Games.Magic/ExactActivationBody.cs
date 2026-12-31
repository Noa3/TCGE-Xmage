// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Short activated-ability bodies the shared spell reader does not know, each read only as the whole sentence:
/// "Target creature gains flying until end of turn.", "Tor Wauki deals 2 damage to target attacking or blocking creature.",
/// "Scry 1.", "Put a +1/+1 counter on Jenara.", "Put a +1/+1 counter on target creature.",
/// "Creatures you control get +1/+0 until end of turn." and "Target creature can't be blocked this turn.".
/// Every instruction is an existing effect; anything else in the sentence leaves the line unread.
/// </summary>
internal static partial class ExactActivationBody
{
    [GeneratedRegex(@"\ATarget creature gains (?<keywords>[a-z ,]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetGains();
    [GeneratedRegex(@"\AIf (?<who>.+?) is suspected, put a \+1/\+1 counter on it\. Otherwise, suspect it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SuspectedOrSuspect();
    [GeneratedRegex(@"\A(?<who>[^.]+?) deals (?<n>\d+) damage to target attacking or blocking creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CombatDamage();
    [GeneratedRegex(@"\AScry (?<n>[123])\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Scry();
    [GeneratedRegex(@"\APut (?<n>a|two|three|four|five) \+1/\+1 counters? on (?<who>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlusOneCounter();
    [GeneratedRegex(@"\ACreatures you control get (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TeamPump();
    [GeneratedRegex(@"\A(?<type>[A-Z][A-Za-z]+?)s you control get (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeTeamPump();
    [GeneratedRegex(@"\A(?<type>[A-Z][A-Za-z-]+?) creatures get (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex GlobalSubtypePump();
    [GeneratedRegex(@"\AAll (?<type>[A-Z][A-Za-z-]*?)s gain (?<keywords>[a-z ,]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllSubtypeGain();
    [GeneratedRegex(@"\ATarget creature can't be blocked this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetUnblockable();
    [GeneratedRegex(@"\ATarget attacking or blocking creature gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CombatPump();
    [GeneratedRegex(@"\A(?<who>[^.]+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) and gains? (?<keywords>[a-z ,]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpAndGains();
    [GeneratedRegex(@"\A(?<who>[^.]+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) and becomes the color of your choice until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPumpAndBecomesColor();
    [GeneratedRegex(@"\A(?<who>[^.]+?) becomes the color of your choice until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfBecomesColor();
    [GeneratedRegex(@"\A(?<who>[^.]+?) gets \+X/\+X until end of turn, where X is its power\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfPowerPump();
    [GeneratedRegex(@"\AYou get an emblem with ""(?<text>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GetEmblem();
    [GeneratedRegex(@"\ATarget opponent gets an emblem with ""(?<text>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetOpponentGetEmblem();
    [GeneratedRegex(@"\ADraw (?<n>a|two|three|four|five) cards[.] You get an emblem with ""(?<text>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawThenGetEmblem();
    [GeneratedRegex(@"\ATarget (?<who>player|opponent) (?:puts the top (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards? of (?:their|his or her) library into (?:their|his or her) graveyard|mills (?<m>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerMill();

    private static int? MillCount(string word) => word switch
    {
        "a" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
        "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : null,
    };

    [GeneratedRegex(@"\AEnchanted creature (?:gets (?<p>[+-]\d{1,3})/(?<t>[+-]\d{1,3})(?: and gains (?<kw>[a-z ,]+?))?|gains (?<kw2>[a-z ,]+?)) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EnchantedPump();

    // "Exile target card from a graveyard. If it was a creature card, put a +1/+1 counter on ~ and you gain 1 life." (Scavenging Ooze).
    [GeneratedRegex(@"\AExile target card from a graveyard\. If it was a creature card, put a \+1/\+1 counter on (?<src>.+?) and you gain (?<n>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExileGraveyardCounterLife();

    // "Exile target card from a graveyard. If a creature card is exiled this way, create a 1/1 black and green Pest creature token." (Feral Appetite).
    [GeneratedRegex(@"\AExile target card from a graveyard\. If a creature card is exiled this way, create a (?<stats>\d+/\d+) (?<cols>[a-z ]+?) (?<subtype>[A-Z][a-z]+) creature token\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExileGraveyardCreateToken();

    // "~ gets +P/+T until end of turn. If this ability has been activated four or more times this turn,
    // sacrifice ~ at the beginning of the next end step." (Dragon Whelp).
    [GeneratedRegex(@"\A(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\. If this ability has been activated (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more times this turn, sacrifice (?<sac>.+?) at the beginning of the next end step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PumpThenCountSacrifice();

    // "Target creature you control with toughness less than Stone Giant's power gains flying until end of
    // turn. Destroy that creature at the beginning of the next end step." (Stone Giant).
    [GeneratedRegex(@"\ATarget creature you control with toughness less than (?<src>.+?)'s power gains (?<kw>[a-z ]+?) until end of turn\. Destroy that creature at the beginning of the next end step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex StoneGiantPump();

    private static int? CountWord(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
    };

    // "Incubate 2." (Elvish Vatkeeper's activation family, CR 701.55a).
    [GeneratedRegex(@"\AIncubate (?<n>\d+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex IncubateActivation();

    // "Look at the top three cards of your library, then put them back in any order."
    // (Sensei's Divining Top): the shared look-and-order resolution choice.
    [GeneratedRegex(@"\ALook at the top (?<n>two|three|four) cards of your library, then put them back in any order\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LookTopOrderActivation();

    // "Prevent the next 2 damage that would be dealt to you this turn." (Conservator).
    [GeneratedRegex(@"\APrevent the next (?<n>\d+) damage that would be dealt to you this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PreventNextToYou();

    // "Prevent the next 2 damage that would be dealt to target creature this turn." (Oasis).
    [GeneratedRegex(@"\APrevent the next (?<n>\d+) damage that would be dealt to (?<who>target (?:artifact |legendary )?creature(?: you control)?|target player|any target|you|.+?) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PreventNextToOther();

    // "Prevent all damage that would be dealt to target creature this turn." (Kaiso) / "... to ~ this turn."
    [GeneratedRegex(@"\APrevent all (?<combat>combat )?damage that would be dealt to (?<who>target (?:artifact |legendary )?creature(?: you control)?|target player|any target|you|.+?) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PreventAllToOther();

    // "Prevent all combat damage that would be dealt to and dealt by ~ / target creature this turn."
    [GeneratedRegex(@"\APrevent all combat damage that would be dealt to and dealt by (?<who>target creature(?: you control)?|.+?) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PreventCombatToAndBy();

    // "Target creature gets +P/+T [and has ...] for as long as ~ remains tapped." (Tawnos's Weaponry, Courier cycle).
    [GeneratedRegex(@"\ATarget (?<subject>(?:[A-Za-z]+ )?creature(?: you control)?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+)(?: and has (?<kw>[a-z ,]+?))? for as long as (?<who>.+?) remains tapped\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WhileTappedBuff();

    // "Prevent all combat damage that would be dealt by target creature this turn." (Horn of Deafening).
    [GeneratedRegex(@"\APrevent all combat damage that would be dealt by (?<who>target (?:attacking or blocking |attacking )?creature) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PreventCombatByTarget();

    // CR 506.4: an attacking creature of the attacking player, or a blocking creature of the defending player.
    internal static TargetSpec AttackingOrBlockingCreature { get; } = new("target attacking or blocking creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && state.PhaseContext is MagicCombatContext combat
        && (card.IsAttacking && combat.OnAttackingSide(card.Controller) && combat.Attackers.Contains(id)
            || combat.OnDefendingSide(card.Controller) && combat.BlockingCreatures?.Contains(id) == true));

    // A legendary card's short name ("Liliana" for "Liliana, Death's Majesty") names the card itself (CR 201.5).
    private static bool IsSelf(string who, string name) => who == name
        || who is "this creature" or "this permanent" or "this artifact" or "this enchantment" or "this land" or "this Vehicle"
        || name.IndexOf(", ", StringComparison.Ordinal) is > 0 and var comma && who == name[..comma];

    [GeneratedRegex(@"(?<=\.)\s*(?:<i>)?\([^()]*\)(?:</i>)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingReminder();

    [GeneratedRegex(@"\A(?<who>.+?) gets \+(?<p>X|0)/\+(?<t>X|0) until end of turn, where X is the number of (?<what>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountedPump();

    [GeneratedRegex(@"\ADestroy each nonland permanent with (?:converted mana cost|mana value) (?<n>\d+) whose controller was dealt (?:combat )?damage by (?<who>.+?) this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DestroyEachDamagedBy();

    /// <summary>The text without reminder text after its last complete sentence (CR 207.2).</summary>
    [GeneratedRegex(@"\AThe next time an? (?:(?<color>white|blue|black|red|green|artifact) )?source of your choice would deal damage to you this turn, prevent that damage\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceShield();

    [GeneratedRegex(@"\A(?<what>Monstrosity|Adapt) (?<n>\d{1,2})\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex MonstrosityOrAdapt();

    private static ITargetSpec? ReadWhileTappedTarget(string subject)
    {
        if (subject.Equals("creature", StringComparison.OrdinalIgnoreCase)) return MagicTargets.Creature;
        if (subject.Equals("creature you control", StringComparison.OrdinalIgnoreCase)) return MagicTargets.CreatureYouControl;
        var words = subject.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2 && words[^1].Equals("creature", StringComparison.OrdinalIgnoreCase))
        {
            var subtype = string.Join(' ', words[..^1]);
            return new TargetSpec($"target {subject}", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && MagicRules.HasCurrentSubtype(state, id, subtype));
        }
        return null;
    }

    private static IReadOnlyList<string>? ReadWhileTappedKeywords(string? text)
    {
        if (text is null) return [];
        IReadOnlyList<string> consumed = [MagicKeywords.Trample, MagicKeywords.Haste, MagicKeywords.Fear, MagicKeywords.Shroud, MagicKeywords.Vigilance];
        return KeywordGrants.Parse(text, consumed);
    }

    private static ITargetSpec? PreventionTarget(string who) => who switch
    {
        "target creature" => MagicTargets.Creature,
        "target creature you control" => MagicTargets.CreatureYouControl,
        "target artifact creature" => new TargetSpec("target artifact creature", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)),
        "target legendary creature" => new TargetSpec("target legendary creature", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && state.Cards.GetDefinition(id).HasType("Legendary")),
        "any target" => MagicTargets.DamageTarget,
        "target player" => new PlayerTargetSpec(),
        _ => null,
    };

    internal static string WithoutReminder(string text) => TrailingReminder().Replace(text.Trim(), string.Empty);

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? Read(string name, string body) =>
        ReadOwn(name, body) ?? ReadSharedDrawOrTapAnother(body) ?? ReadTokenCopyHasHaste(body) ?? ReadBlinkDeckBodies(name, body) ?? ReadCounted(name, body);

    // Fallback: "Draw a card for each ...", one untargeted instruction whose amount is counted as it resolves (CountedAmount).
    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadCounted(string name, string body) =>
        (body.Contains(" for each ", StringComparison.Ordinal) || body.Contains("where X is", StringComparison.Ordinal))
        && CountedAmount.Read(WithoutReminder(body), name, sentence => ReadOwn(name, sentence) is { Targets.Count: 0 } plain ? plain.Effects : null)
            is { } counted ? ([], [counted]) : null;

    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadOwn(string name, string body)
    {
        if (SpellInterpreter.ReadDestroyControllerDamageBody(name, body) is { } destroyDamage) return destroyDamage;
        if (ReadTribalActivation(name, body) is { } tribal) return tribal;
        if (HandWheelText.ReadSelf(body) is { } selfWheel) return ([], [selfWheel]);
        if (SelfDelayedFlicker.Read(name, body) is { } selfFlicker) return ([], [selfFlicker]);
        if (RevealUntilLandMillTargetEffect.ReadActivation(body) is { } revealUntilLand) return revealUntilLand;
        if ((LoseHexproofAndShroudEffect.ReadActivation(body) ?? ExileTopFaceDownUntilEndStepEffect.ReadActivation(body) ?? CaptivatingControlActivation.ReadActivation(body) ?? ExiledWithIt.ReadActivation(body)) is { } exactBody) return exactBody;
        if (HandWheelText.ReadEachPlayerGreatest(body) is { } greatestWheel) return ([], [greatestWheel]);
        var doubledBody = body.Trim();
        if (Regex.Match(doubledBody, @"\ADouble the number of (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on (?<who>.+)\.\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } doubledSelf
            && (doubledSelf.Groups["who"].Value.Equals(name, StringComparison.OrdinalIgnoreCase)
                || doubledSelf.Groups["who"].Value is "~" or "this creature" or "this permanent" or "this artifact" or "this land"
                || name.Contains(',') && doubledSelf.Groups["who"].Value.Equals(name[..name.IndexOf(',')], StringComparison.OrdinalIgnoreCase)))
            return ([], [new DoubleCountersOnSourceEffect(CounterDoubling.Kind(doubledSelf.Groups["kind"].Value))]);
        if (Regex.Match(doubledBody, @"\ADouble the number of each kind of counter on (?<who>.+)\.\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } doubledAllSelf
            && (doubledAllSelf.Groups["who"].Value.Equals(name, StringComparison.OrdinalIgnoreCase)
                || doubledAllSelf.Groups["who"].Value is "~" or "this creature" or "this permanent" or "this artifact" or "this land"
                || name.Contains(',') && doubledAllSelf.Groups["who"].Value.Equals(name[..name.IndexOf(',')], StringComparison.OrdinalIgnoreCase)))
            return ([], [new DoubleCountersOnSourceEffect(null)]);
        if (doubledBody.Equals("Double the number of +1/+1 counters on each creature you control.", StringComparison.OrdinalIgnoreCase))
            return ([], [new DoubleCountersOnControlledCreaturesEffect(MagicCounters.PlusOnePlusOne)]);
        if (FlashPermissions.ReadThisTurnActivation(body) is { } flash) return flash;
        if (WhileTappedBuff().Match(body.Trim()) is { Success: true } tapped
            && int.TryParse(tapped.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var tappedPower)
            && int.TryParse(tapped.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var tappedToughness)
            && (tappedPower != 0 || tappedToughness != 0)
            && (tapped.Groups["who"].Value == name || tapped.Groups["who"].Value is "this artifact" or "this creature" or "this permanent" or "this Vehicle"
                || name.Contains(',') && tapped.Groups["who"].Value == name[..name.IndexOf(',')])
            && ReadWhileTappedKeywords(tapped.Groups["kw"].Success ? tapped.Groups["kw"].Value : null) is { } tappedKeywords
            && ReadWhileTappedTarget(tapped.Groups["subject"].Value) is { } tappedTarget)
            return ([tappedTarget], [new ModifyTargetWhileSourceTappedEffect(tappedPower, tappedToughness, tappedKeywords)]);
        // "Remove all counters from target permanent." (Vampire Hexmage).
        if (body.Trim() == "Remove all counters from target permanent.")
            return ([new TargetSpec("target permanent", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })],
                [new RemoveAllCountersEffect()]);
        if (LookTopOrderActivation().Match(body.Trim()) is { Success: true } lookOrder)
            return ([], [new LookAndOrderTopEffect(lookOrder.Groups["n"].Value switch { "two" => 2, "three" => 3, _ => 4 })]);
        if (PreventNextToYou().Match(body.Trim()) is { Success: true } preventNext
            && int.TryParse(preventNext.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var preventAmount) && preventAmount > 0)
            return ([], [new PreventNextDamageToYouEffect(preventAmount)]);
        if (PreventNextToOther().Match(body.Trim()) is { Success: true } preventOther
            && int.TryParse(preventOther.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var otherAmount) && otherAmount > 0)
        {
            var who = preventOther.Groups["who"].Value.Trim();
            if (who == "you") return ([], [new PreventNextDamageToYouEffect(otherAmount)]);
            if (IsSelf(who, name)) return ([], [new PreventSourceDamageThisTurnEffect(otherAmount)]);
            if (PreventionTarget(who) is { } targetSpec)
                return ([targetSpec], [new PreventDamageUntilEndOfTurnEffect(otherAmount)]);
        }
        if (PreventAllToOther().Match(body.Trim()) is { Success: true } preventAll
            && !preventAll.Groups["combat"].Success)
        {
            var who = preventAll.Groups["who"].Value.Trim();
            if (who == "you") return ([], [new PreventNextDamageToYouEffect(int.MaxValue)]);
            if (IsSelf(who, name)) return ([], [new PreventSourceDamageThisTurnEffect()]);
            if (PreventionTarget(who) is { } targetSpec)
                return ([targetSpec], [new PreventDamageUntilEndOfTurnEffect()]);
        }
        if (PreventCombatToAndBy().Match(body.Trim()) is { Success: true } combatBoth)
        {
            var who = combatBoth.Groups["who"].Value.Trim();
            if (IsSelf(who, name)) return ([], [new PreventSourceCombatDamageToAndByEffect()]);
            if (who == "target creature") return ([MagicTargets.Creature], [new PreventCombatDamageToAndByTargetEffect()]);
            if (who == "target creature you control") return ([MagicTargets.CreatureYouControl], [new PreventCombatDamageToAndByTargetEffect()]);
        }
        if (PreventCombatByTarget().Match(body.Trim()) is { Success: true } combatBy)
        {
            ITargetSpec? spec = combatBy.Groups["who"].Value switch
            {
                "target creature" => MagicTargets.Creature,
                "target attacking creature" => new TargetSpec("target attacking creature", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { IsAttacking: true } && MagicTargets.Creature.IsLegalTarget(state, id, chooser)),
                "target attacking or blocking creature" => AttackingOrBlockingCreature,
                _ => null,
            };
            if (spec is not null) return ([spec], [new PreventCombatDamageByTargetEffect()]);
        }
        // "Destroy target land. Its controller may search their library for a basic land card,
        // put it onto the battlefield, then shuffle their library." (Ghost Quarter; the target
        // land's controller chooses, Assassin's Trophy's follow-up).
        if (body.Trim() is "Destroy target land. Its controller may search their library for a basic land card, put it onto the battlefield, then shuffle their library."
            or "Destroy target land. Its controller may search their library for a basic land card, put it onto the battlefield, then shuffle.")
            return ([new BattlefieldLandTargetSpec()], [new DestroyEffect(), new TrophySearchChoiceEffect()]);
        // Siren Stormtamer: "Counter target spell or ability that targets you or a creature you control." Any of the entry's
        // current targets is the activating player or a creature that player controls (CR 115.1, 115.10a); an ability is an
        // activated or triggered ability on the stack (mana abilities never are, CR 605.3b).
        if (body.Trim() == "Counter target spell or ability that targets you or a creature you control.")
            return ([new StackTargetSpec("target spell or ability that targets you or a creature you control", chooserFilter: (state, chooser, entry) =>
                entry is { Countered: false, Kind: StackItemKind.Spell or StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility }
                && (entry.Resolution.PlayerTargets.Contains(chooser)
                    || entry.Resolution.Targets.Any(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                        && card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))))],
                [new CounterTargetSpellEffect(0)]);
        // Boseiju, Who Endures (channel): "Destroy target artifact, enchantment, or nonbasic land an opponent controls. That player
        // may search their library for a land card with a basic land type, put it onto the battlefield, then shuffle." "That
        // player" is the destroyed permanent's controller (its last controller as it left, CR 608.2h).
        if (body.Trim() == "Destroy target artifact, enchantment, or nonbasic land an opponent controls. That player may search their library for a land card with a basic land type, put it onto the battlefield, then shuffle.")
            return ([new TargetSpec("target artifact, enchantment, or nonbasic land an opponent controls", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } permanent && state.OpponentsOf(chooser).Any(player => player.Id == permanent.Controller)
                && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)
                    || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land) && !MagicRules.HasCurrentSupertype(state, id, "Basic")))],
                [new DestroyEffect(), new TrophySearchChoiceEffect(withBasicLandType: true)]);
        // "Exile target creature that's attacking you or a planeswalker you control." (Soul Snare).
        if (body.Trim() == "Exile target creature that's attacking you or a planeswalker you control.")
            return ([new TargetSpec("target creature that's attacking you or a planeswalker you control",
                (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } attacker
                    && attacker.IsAttacking && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                    && state.PhaseContext is MagicCombatContext combat
                    && (combat.DefenderOf(id) == chooser
                        || MagicRules.AttackedPlaneswalker(state, combat, id) is { } walker
                            && state.Cards.TryGet(walker) is { } defended && defended.Controller == chooser))],
                [new ExileEffect()]);
        // "Copy target triggered ability you control. You may choose new targets for the copy."
        // (Strionic Resonator): the copy keeps the original's targets.
        if (body.Trim() == "Copy target triggered ability you control. You may choose new targets for the copy.")
            return ([new StackTargetSpec("target triggered ability you control", chooserFilter:
                (state, chooser, entry) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false } && entry.Controller == chooser)],
                [new CopyTriggeredAbilityEffect()]);
        // "~ becomes a 2/1 blue Faerie creature with flying until end of turn. It's still a land." (SelfAnimation).
        if (SelfAnimation.Read(body, name) is { } animation) return ([], [new AnimateSelfEffect(animation)]);
        // "Take an extra turn after this one." (Time Vault): scheduled by the turn sequence.
        if (body.Trim() == "Take an extra turn after this one.")
            return ([], [new SelfExtraTurnRecipe.ExtraTurnInstruction()]);
        // "Target Mount you control becomes saddled until end of turn." (Guidelight Matrix).
        if (body.Trim() == "Target Mount you control becomes saddled until end of turn.")
            return ([new EntryPermanentTargetSpec("Mount you control")], [new BecomeSaddledTargetEffect()]);
        // "Target Vehicle you control becomes an artifact creature until end of turn." (Guidelight Matrix).
        if (body.Trim() == "Target Vehicle you control becomes an artifact creature until end of turn.")
            return ([new EntryPermanentTargetSpec("Vehicle you control")], [new BecomeArtifactCreatureTargetEffect()]);
        // "Creatures you control with counters on them gain hexproof and indestructible until end of turn." (Bulwark Ox).
        if (body.Trim() == "Creatures you control with counters on them gain hexproof and indestructible until end of turn.")
            return ([], [new ModifyControlledCreatureStatsEffect(0, 0, ControlledCreatureStatFilter.WithCounters,
                [MagicKeywords.Hexproof, MagicKeywords.Indestructible], excludeOriginal: false)]);
        // "Create X 1/1 colorless Pilot creature tokens, where X is the number of Mounts and/or Vehicles
        // that entered the battlefield under your control this turn. The tokens have \"...\" ." (Cloudspire Coordinator).
        if (body.Trim() == "Create X 1/1 colorless Pilot creature tokens, where X is the number of Mounts and/or Vehicles that entered the battlefield under your control this turn. The tokens have \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\""
            && TokenSentence.Read("Create a 1/1 colorless Pilot creature token with \"This token saddles Mounts and crews Vehicles as though its power were 2 greater.\"") is { } pilot)
            return ([], [new CreateTokenEffect(pilot.TokenDefinitionId, new MountVehicleEntriesCount())]);
        // "Manifest the top card of your library." (Mastery of the Unseen) / "Manifest a card from your hand." (Scroll of Fate).
        if (body.Trim() == "Manifest the top card of your library.")
            return ([], [new ManifestTopEffect(1)]);
        if (body.Trim() == "Manifest a card from your hand.")
            return ([], [new ManifestFromHandEffect()]);
        if (IncubateActivation().Match(body.Trim()) is { Success: true } incubateActivation
            && int.TryParse(incubateActivation.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var incubatedAmount)
            && incubatedAmount > 0)
            return ([], [new IncubateEffect(incubatedAmount)]);
        // Reminder text after a complete sentence has no rules meaning (CR 207.2).
        body = WithoutReminder(body);
        // "Draw a card and reveal it. If it isn't a land card, discard it." (Sindbad, Fa'adiyah Seer).
        if (body.Trim().Equals("Draw a card and reveal it. If it isn't a land card, discard it.",
                StringComparison.OrdinalIgnoreCase))
            return ([], [new DrawRevealDiscardUnlessLandEffect()]);
        // "This creature becomes prepared." (Harmonized Trio's activation).
        if (body.Trim() == "This creature becomes prepared." || body.Trim() == name + " becomes prepared.")
            return ([], [new BecomePreparedEffect()]);
        // "Target instant or sorcery card in your graveyard gains flashback until end of turn. The
        // flashback cost is equal to its mana cost." (Dralnu, Lich Lord's activation).
        if (body.Trim() == "Target instant or sorcery card in your graveyard gains flashback until end of turn. The flashback cost is equal to its mana cost.")
            return ([Flashback.GraveyardSpec("instant or sorcery")], [new GrantFlashbackEffect(freeIfSaddled: false)]);
        // "{2}, {T}: Target player puts the top two cards of their library into their graveyard." / "... mills two cards."
        if (TargetPlayerMill().Match(body) is { Success: true } mill
            && MillCount(mill.Groups["n"].Success ? mill.Groups["n"].Value : mill.Groups["m"].Value) is { } milled)
            return ([new PlayerTargetSpec(mill.Groups["who"].Value == "opponent")], [new EntryPlayerMillEffect(milled)]);
        // "{3}{B}: Destroy enchanted land." (Pooling Venom): destroy the Aura's host.
        if (body == "Destroy enchanted land.")
            return ([], [new DestroyAttachedHostEffect()]);
        // "{1}{W}: Exile enchanted creature." (Redemption Arc): exile the Aura's host.
        if (body == "Exile enchanted creature.")
            return ([], [new ExileEnchantedCreatureEffect()]);
        // An Aura's own activations on its host: "{R}: Enchanted creature gets +1/+0 until end of turn.", "{G}: Regenerate
        // enchanted creature."
        if (body == "Regenerate enchanted creature.")
            return ([], [new EnchantedCreatureEffect(0, 0, [], regenerate: true)]);
        // Jade Monolith: "The next time a source of your choice would deal damage to target
        // creature this turn, that source deals that damage to you instead."
        if (body.Trim() == "The next time a source of your choice would deal damage to target creature this turn, that source deals that damage to you instead.")
            return ([MagicTargets.Creature], [new JadeMonolithChoiceEffect()]);
        // Circle of Protection: "The next time a red source of your choice would deal damage to you this turn, prevent that
        // damage." The source is chosen on resolution (CR 609.7a).
        if (SourceShield().Match(body) is { Success: true } shield)
            return ([], [new ChooseSourceShieldEffect(shield.Groups["color"].Success ? shield.Groups["color"].Value : "any")]);
        if (Cascade.ReadDiscover(body) is { } discover) return ([], [discover]);
        // "{3}, {T}: Search your library for a Rebel permanent card with mana value 2 or less and put it onto the battlefield.
        // Then shuffle.": the bounded library search of an activated ability (its own prompts, EntryLibrarySearchRequest).
        if (body.StartsWith("Search your ", StringComparison.Ordinal) && body.EndsWith('.')
            && (NamedLibrarySearch.Read(body, name, forActivation: true)
                ?? LibrarySearchClause.Read("s" + body[1..^1], forActivation: true)) is { } search)
            return ([], [search]);
        if (ImpulseExileEffect.Read(body) is { } impulse) return ([], [impulse]);
        // "Transform ~." (a transforming double-faced card's own activation).
        if (body == $"Transform {name}." || body == "Transform this creature." || body == "Transform this artifact."
            || name.Contains(',') && body == $"Transform {name[..name.IndexOf(',')]}.")
            return ([], [new TransformSelfEffect()]);
        // Monstrosity N (CR 701.37) and Adapt N (CR 701.46): +1/+1 counters on this creature, once / only without counters.
        if (MonstrosityOrAdapt().Match(body) is { Success: true } grow)
            return ([], [new GrowSourceEffect(grow.Groups["what"].Value == "Monstrosity",
                grow.Groups["n"].Value == "X" ? 0 : int.Parse(grow.Groups["n"].Value, CultureInfo.InvariantCulture))]);
        if (EnchantedPump().Match(body) is { Success: true } host)
        {
            int hostPower = 0, hostToughness = 0;
            if (host.Groups["p"].Success)
            {
                hostPower = int.Parse(host.Groups["p"].Value, CultureInfo.InvariantCulture);
                hostToughness = int.Parse(host.Groups["t"].Value, CultureInfo.InvariantCulture);
            }
            var list = host.Groups["kw"].Success ? host.Groups["kw"].Value : host.Groups["kw2"].Success ? host.Groups["kw2"].Value : null;
            IReadOnlyList<string> hostKeywords = [];
            if (list is not null && (KeywordGrants.Parse(list) is not { Count: > 0 } parsed || !parsed.All(SourceSelfBody.IsGrantable)))
                return null;
            if (list is not null) hostKeywords = KeywordGrants.Parse(list)!;
            return ([], [new EnchantedCreatureEffect(hostPower, hostToughness, hostKeywords, regenerate: false)]);
        }
        // "Target creature [you control] gains protection from the color of your choice until end of turn." / "~ gains ...".
        if (body is "Target creature gains protection from the color of your choice until end of turn.")
            return ([MagicTargets.Creature], [new ChosenColorProtectionEffect(true)]);
        if (body is "Target creature you control gains protection from the color of your choice until end of turn.")
            return ([MagicTargets.CreatureYouControl], [new ChosenColorProtectionEffect(true)]);
        // "Target creature you control can't be blocked by creatures with power 2 or less this turn." (Ghirapur Guide).
        if (body is "Target creature you control can't be blocked by creatures with power 2 or less this turn.")
            return ([MagicTargets.CreatureYouControl], [new GrantLowPowerUnblockableEffect()]);
        // "If ~ is suspected, put a +1/+1 counter on it. Otherwise, suspect it." (Repeat Offender).
        if (SuspectedOrSuspect().Match(body) is { Success: true } conditional
            && IsSelf(conditional.Groups["who"].Value, name))
            return ([], [new SuspectedOrSuspectEffect()]);
        if (body.EndsWith(" gains protection from the color of your choice until end of turn.", StringComparison.Ordinal)
            && IsSelf(body[..^" gains protection from the color of your choice until end of turn.".Length], name))
            return ([], [new ChosenColorProtectionEffect(false)]);
        // "~ gains hexproof until end of turn. Tap it." (Prognostic Sphinx, Dream Trawler).
        const string hexproofTap = " gains hexproof until end of turn. Tap it.";
        if (body.EndsWith(hexproofTap, StringComparison.Ordinal)
            && (IsSelf(body[..^hexproofTap.Length], name) || body[..^hexproofTap.Length] == "This creature"))
            return ([], [new GrantSourceKeywordEffect(MagicKeywords.Hexproof), new TapSourceEffect()]);
        if (SelfGrantThenTap.Read(body, name, IsSelf) is { } grantTap) return grantTap;
        if (TargetGains().Match(body) is { Success: true } gains
            && KeywordGrants.Parse(gains.Groups["keywords"].Value) is { Count: > 0 } keywords
            && keywords.All(SourceSelfBody.IsGrantable))
            return ([MagicTargets.Creature], [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keywords.ToArray())]);
        // "Dragon creatures get +1/+1 until end of turn." / "All Zombies gain menace until end of
        // turn.": every creature of the subtype everywhere, not only the activator's.
        if (GlobalSubtypePump().Match(body) is { Success: true } globalPump
            && CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(globalPump.Groups["type"].Value), out var pumpSubtype)
            && int.TryParse(globalPump.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pumpPower)
            && int.TryParse(globalPump.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pumpToughness))
            return ([], [new GlobalSubtypeTeamEffect(pumpSubtype, pumpPower, pumpToughness, [])]);
        if (AllSubtypeGain().Match(body) is { Success: true } allGain
            && CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(allGain.Groups["type"].Value), out var gainSubtype)
            && KeywordGrants.Parse(allGain.Groups["keywords"].Value) is { Count: > 0 } gainKeywords
            && gainKeywords.All(SourceSelfBody.IsGrantable))
            return ([], [new GlobalSubtypeTeamEffect(gainSubtype, 0, 0, gainKeywords.ToArray())]);
        if (CombatDamage().Match(body) is { Success: true } hit && IsSelf(hit.Groups["who"].Value, name)
            && int.TryParse(hit.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var damage) && damage > 0)
            return ([AttackingOrBlockingCreature], [new DamageTargetEffect(damage)]);
        if (Scry().Match(body) is { Success: true } scry)
            return ([], [new EntryScryEffect(scry.Groups["n"].Value[0] - '0', forActivation: true)]);
        if (body == "Proliferate.")
            return ([], [new ProliferateEffect()]);
        // "Each player draws a card, then discards a card." (Geier Reach Sanitarium):
        // everyone draws first, then everyone is asked for a discard.
        if (body == "Each player draws a card, then discards a card.")
            return ([], [new DrawEachPlayerEffect(1), new EachPlayerDiscardEffect(1)]);
        // "Each player shuffles their hand and graveyard into their library, then draws seven
        // cards. Put a +1/+1 counter on Immortus." (Immortus's Power-up activation; the printed
        // counter subject is the short name, or "~").
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        if (body == $"Each player shuffles their hand and graveyard into their library, then draws seven cards. Put a +1/+1 counter on {shortName}."
            || body == "Each player shuffles their hand and graveyard into their library, then draws seven cards. Put a +1/+1 counter on ~.")
            return ([], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven),
                new PlusOneCounterOnSourceEffect()]);
        if (body is "Surveil 1." or "Surveil 2." or "Surveil 3.")
            return ([], [new SurveilEffect(body[^2] - '0')]);
        if (PlusOneCounter().Match(body) is { Success: true } counter)
        {
            var who = counter.Groups["who"].Value;
            var n = counter.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, _ => 1 };
            if ((n == 1) != (counter.Groups["n"].Value == "a")) return null;
            if (who == "target creature") return ([MagicTargets.Creature], [new AddCounterEffect(MagicCounters.PlusOnePlusOne, n)]);
            if (IsSelf(who, name)) return ([], n == 1 ? [new PlusOneCounterOnSourceEffect()] : [new GrowSourceEffect(false, n) { Always = true }]);
            return null;
        }
        if (TeamPump().Match(body) is { Success: true } team
            && int.TryParse(team.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            && int.TryParse(team.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness)
            && (power != 0 || toughness != 0))
            return ([], [new ModifyControlledCreatureStatsEffect(power, toughness)]);
        // "Dragons you control get +1/+0 until end of turn." (Lathliss): the subtype is read
        // against the CR 205.3m list, so a noncreature-type plural stays unread.
        if (SubtypeTeamPump().Match(body) is { Success: true } sub
            && CreatureTypes.All.Any(t => t == sub.Groups["type"].Value)
            && int.TryParse(sub.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var subPower)
            && int.TryParse(sub.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var subToughness)
            && (subPower != 0 || subToughness != 0))
            return ([], [new ModifyControlledCreatureStatsEffect(subPower, subToughness,
                ControlledCreatureStatFilter.Subtype, [], false, sub.Groups["type"].Value)]);
        if (TargetUnblockable().IsMatch(body))
            return ([MagicTargets.Creature], [new CannotBeBlockedThisTurnEffect()]);
        if (body == "Target creature can't block this turn.")
            return ([MagicTargets.Creature], [new CannotBlockUntilEndOfTurnEffect()]);
        if (body == "Regenerate target creature.")
            return ([MagicTargets.Creature], [new RegenerateTargetEffect()]);
        // "{U}, {T}: Put target creature you control on top of its owner's library." (the guildmages).
        if (body == "Put target creature you control on top of its owner's library.")
            return ([MagicTargets.CreatureYouControl], [new PutCreatureOnOwnersLibraryEffect()]);
        // "Destroy each nonland permanent with converted mana cost N whose controller was dealt combat
        // damage by ~ this turn." (Steel Hellkite; the {X} cost reader substitutes the announced X).
        if (DestroyEachDamagedBy().Match(body) is { Success: true } hellkite
            && int.TryParse(hellkite.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var hellkiteManaValue)
            && IsSelf(hellkite.Groups["who"].Value, name))
            return ([], [new DestroyEachDamagedBySourceEffect(hellkiteManaValue)]);
        // "Choose target creature with a counter on it. When that creature dies this turn, return that card to its owner's hand." (Together Forever).
        if (body == "Choose target creature with a counter on it. When that creature dies this turn, return that card to its owner's hand.")
            return ([new TargetSpec("target creature with a counter on it", (state, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } creature
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && creature.Counters.Any(counter => counter.Amount > 0))],
                [new MarkReturnOnDeathEffect()]);
        // "Target player searches their library for a basic land card and puts it onto the battlefield tapped. Then that player shuffles their library." (Fertilid; newer wordings drop "and"/"that player").
        if (body is "Target player searches their library for a basic land card and puts it onto the battlefield tapped. Then that player shuffles their library."
            or "Target player searches their library for a basic land card, puts it onto the battlefield tapped, then shuffles their library."
            or "Target player searches their library for a basic land card, puts it onto the battlefield tapped, then shuffles.")
            return ([new PlayerTargetSpec()], [new TargetPlayerSearchBasicLandTappedEffect()]);
        // "You may put a creature card from your hand onto the battlefield." (Elvish Piper).
        if (body == "You may put a creature card from your hand onto the battlefield.")
            return ([], [new PutCreatureFromHandEffect()]);
        // "You may put a creature card from your hand onto the battlefield. That creature gains
        // haste. Sacrifice the creature at the beginning of the next end step." (Sneak Attack).
        if (body == "You may put a creature card from your hand onto the battlefield. That creature gains haste. Sacrifice the creature at the beginning of the next end step.")
            return ([], [new SneakPutCreatureEffect()]);
        // "Draw three cards. You get an emblem with \"...\"" (Ral, Crackling Wit's ultimate).
        if (DrawThenGetEmblem().Match(body) is { Success: true } drawnEmblem
            && CountWord(drawnEmblem.Groups["n"].Value) is { } drawnCount
            && Emblems.FunctionsOnEmblem(drawnEmblem.Groups["text"].Value))
            return ([], [new DrawCardsEffect(drawnCount), new GetEmblemEffect(drawnEmblem.Groups["text"].Value, targetOpponent: false)]);
        // "You get an emblem with \"...\"" / "Target opponent gets an emblem with \"...\"" (planeswalker ultimates),
        // claimed only while the emblem's triggers are collected from the command zone.
        if (GetEmblem().Match(body) is { Success: true } emblem && Emblems.FunctionsOnEmblem(emblem.Groups["text"].Value))
            return ([], [new GetEmblemEffect(emblem.Groups["text"].Value, targetOpponent: false)]);
        if (TargetOpponentGetEmblem().Match(body) is { Success: true } foeEmblem && Emblems.FunctionsOnEmblem(foeEmblem.Groups["text"].Value))
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new GetEmblemEffect(foeEmblem.Groups["text"].Value, targetOpponent: true)]);
        // "Draw two cards. Target opponent gains control of ~." (Humble Defector).
        if (body == $"Draw two cards. Target opponent gains control of {name}.")
            return ([new PlayerTargetSpec(opponentsOnly: true)], [new DrawCardsEffect(2), new TargetOpponentGainsControlOfSourceEffect()]);
        // Looting: the discard is chosen by the controller when the ability resolves, after the draw (CR 608.2c).
        if (body == "Draw a card, then discard a card.")
            return ([], [new DrawCardsEffect(1), new DiscardEffect(1)]);
        if (CombatPump().Match(body) is { Success: true } combat
            && int.TryParse(combat.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var combatPower)
            && int.TryParse(combat.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var combatToughness))
            return ([AttackingOrBlockingCreature], [new ModifyStatsEffect(combatPower, combatToughness, "until end of turn")]);
        // "~ gets +X/+0 until end of turn, where X is the number of artifacts you control." / the same for target creature.
        if (CountedPump().Match(body) is { Success: true } counted && ForEachCount.ReadNumberOf(counted.Groups["what"].Value, name) is { } count
            && (counted.Groups["p"].Value, counted.Groups["t"].Value) is var (p, t) && (p == "X" || t == "X") && p is "X" or "0" && t is "X" or "0")
        {
            var (perPower, perToughness) = (p == "X" ? 1 : 0, t == "X" ? 1 : 0);
            var what = counted.Groups["what"].Value;
            if (counted.Groups["who"].Value == "Target creature")
                return ([MagicTargets.Creature], [new CountedTargetPumpEffect(perPower, perToughness, what, count)]);
            if (IsSelf(counted.Groups["who"].Value, name)) return ([], [new CountedSelfPumpEffect(perPower, perToughness, what, count)]);
            return null;
        }
        // "Target creature you control with toughness less than ~'s power gains flying until end of turn.
        // Destroy that creature at the beginning of the next end step." (Stone Giant).
        if (StoneGiantPump().Match(body.Trim()) is { Success: true } giant
            && IsSelf(giant.Groups["src"].Value, name)
            && KeywordGrants.Parse(giant.Groups["kw"].Value) is { Count: > 0 } giantKeywords)
        {
            var sourceName = giant.Groups["src"].Value;
            var spec = new TargetSpec($"target creature you control with toughness less than {sourceName}'s power",
                (state, chooser, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } candidate
                    && candidate.Controller == chooser
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                    && state.Battlefields.Any(source => source.Controller == chooser
                        && state.Cards.GetDefinition(source.Id).Name == sourceName
                        && MagicRules.PowerOf(state, source) > MagicRules.ToughnessOf(state, candidate)));
            return ([spec],
            [
                .. giantKeywords.Select(keyword => (IEffect)new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword)),
                new DelayedDestroyTargetEffect(),
            ]);
        }
        // "Exile target card from a graveyard. If it was a creature card, ..." (Scavenging Ooze / Feral Appetite).
        if (ExileGraveyardCounterLife().Match(body.Trim()) is { Success: true } ooze
            && IsSelf(ooze.Groups["src"].Value, name)
            && int.TryParse(ooze.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var oozeLife))
            return ([MagicTargets.CardInAnyGraveyard], [new ExileGraveyardConditionalEffect(oozeLife, counterOnSource: true)]);
        if (ExileGraveyardCreateToken().Match(body.Trim()) is { Success: true } appetite
            && TokenDefinitionReader.Read($"Create a {appetite.Groups["stats"].Value} {appetite.Groups["cols"].Value} {appetite.Groups["subtype"].Value} creature token.") is { } pest)
            return ([MagicTargets.CardInAnyGraveyard], [new ExileGraveyardConditionalEffect(tokenDefinitionId: pest.DefinitionId)]);
        // "~ gets +P/+T until end of turn. If this ability has been activated four or more times this turn, sacrifice ~ ..."
        if (PumpThenCountSacrifice().Match(body.Trim()) is { Success: true } whelp
            && IsSelf(whelp.Groups["who"].Value, name) && IsSelf(whelp.Groups["sac"].Value, name)
            && CountWord(whelp.Groups["n"].Value) is { } whelpThreshold
            && int.TryParse(whelp.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whelpPower)
            && int.TryParse(whelp.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whelpToughness))
            return ([], [new ModifySourceStatsEffect(whelpPower, whelpToughness), new ActivationCountSacrificeEffect(whelpThreshold)]);
        if (SelfPumpAndGains().Match(body) is { Success: true } both && IsSelf(both.Groups["who"].Value, name)
            && int.TryParse(both.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var selfPower)
            && int.TryParse(both.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var selfToughness)
            && KeywordGrants.Parse(both.Groups["keywords"].Value) is { Count: > 0 } granted && granted.All(SourceSelfBody.IsGrantable))
            return ([], [new ModifySourceStatsEffect(selfPower, selfToughness), .. granted.Select(keyword => new GrantSourceKeywordEffect(keyword))]);
        // "Wild Mongrel gets +1/+1 and becomes the color of your choice until end of turn."
        if (SelfPumpAndBecomesColor().Match(body) is { Success: true } mongrel && IsSelf(mongrel.Groups["who"].Value, name)
            && int.TryParse(mongrel.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var mongrelPower)
            && int.TryParse(mongrel.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var mongrelToughness)
            && (mongrelPower != 0 || mongrelToughness != 0))
            return ([], [new ModifySourceStatsEffect(mongrelPower, mongrelToughness), new BecomeChosenColorSourceEffect()]);
        // "Spiritmonger becomes the color of your choice until end of turn."
        if (SelfBecomesColor().Match(body) is { Success: true } becomes && IsSelf(becomes.Groups["who"].Value, name))
            return ([], [new BecomeChosenColorSourceEffect()]);
        // "Chameleon Colossus gets +X/+X until end of turn, where X is its power."
        if (SelfPowerPump().Match(body) is { Success: true } powerPump && IsSelf(powerPump.Groups["who"].Value, name))
            return ([], [new SelfPowerPumpEffect()]);
        // "Creatures your opponents control attack this turn if able." (Bident of Thassa).
        if (body.Trim() == "Creatures your opponents control attack this turn if able.")
            return ([], [new OpponentsAttackThisTurnEffect()]);
        // "Reveal the top card of your library. You may play that card without paying its mana
        // cost. If you don't, exile it." (Djinn of Wishes).
        if (body.Trim() == "Reveal the top card of your library. You may play that card without paying its mana cost. If you don't, exile it.")
            return ([], [new DjinnWishEffect()]);
        // "Search your library for a red or white instant card with converted mana cost 4 or less
        // and cast that card without paying its mana cost. Then shuffle your library." (Sunforger).
        if (body.Trim() == "Search your library for a red or white instant card with converted mana cost 4 or less and cast that card without paying its mana cost. Then shuffle your library.")
            return ([], [new SunforgerEffect()]);
        return null;
    }
}

/// <summary>"Put a +1/+1 counter on this creature": nothing once the source has left the battlefield.</summary>
/// <summary>"sacrifice ~": the source, if it is still on the battlefield under the controller's control (CR 701.17a).</summary>
/// <summary>An Aura's activation on the creature it enchants: a pump and keywords until end of turn, or a regeneration shield.</summary>
internal sealed class EnchantedCreatureEffect(int power, int toughness, IReadOnlyList<string> keywords, bool regenerate) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal IReadOnlyList<string> Keywords { get; } = keywords;
    internal bool Regenerate { get; } = regenerate;

    public override string Id => Regenerate ? "enchanted:regenerate"
        : $"enchanted:{Power:+#;-#;0}/{Toughness:+#;-#;0}" + (Keywords.Count > 0 ? ":" + string.Join("+", Keywords) : "");

    public override string Describe() => Regenerate ? "regenerate enchanted creature"
        : $"enchanted creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0}"
          + (Keywords.Count > 0 ? " and gains " + string.Join(" and ", Keywords) : "") + " until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } hostId }
            || ctx.State.Cards.TryGet(hostId) is not { Zone.Kind: ZoneKind.Battlefield } host
            || !MagicRules.HasCurrentType(ctx.State, host.Id, MagicCardTypes.Creature)) return;
        if (Regenerate)
        {
            RegenerateTargetEffect.GrantShield(ctx.State, host);
            return;
        }
        var source = ctx.Resolution.Source.ToString();
        if (Power != 0) ctx.Runtime.AddCounterModifier(host.Id, new StatModifier("power", Power, source, ctx.State.TurnNumber));
        if (Toughness != 0) ctx.Runtime.AddCounterModifier(host.Id, new StatModifier("toughness", Toughness, source, ctx.State.TurnNumber));
        foreach (var keyword in Keywords)
            host.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(keyword), keyword, ctx.State.TurnNumber));
        ctx.Log($"{MagicCardNames.Name(ctx, host)} {Describe().Replace("enchanted creature ", string.Empty)}.");
    }
}

/// <summary>"Exile enchanted creature." (Redemption Arc): exile the Aura's host.</summary>
internal sealed class ExileEnchantedCreatureEffect : EffectComponent
{
    public override string Id => "exile-enchanted-creature";
    public override string Describe() => "exile enchanted creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } hostId }
            || ctx.State.Cards.TryGet(hostId) is not { Zone.Kind: ZoneKind.Battlefield } host) return;
        ctx.Runtime.MoveCard(host.Id, ZoneId.Of(ZoneKind.Exile, host.Owner));
        ctx.Log($"Exiled {MagicCardNames.Name(ctx, host)}.");
    }
}

internal sealed class SacrificeSourceEffect : EffectComponent
{
    public override string Id => "sacrifice-source";
    public override string Describe() => "sacrifice this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && source.Controller == context.Controller)
            Sacrifices.One(context.Runtime, source.Id);
    }
}

/// <summary>"return ~ to its owner's hand": only from the battlefield (the reminder "Return it only if it's on the battlefield").</summary>
internal sealed class ReturnSourceToHandEffect : EffectComponent
{
    public override string Id => "return-source-to-hand";
    public override string Describe() => "return this permanent to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Hand, source.Owner));
        // "When ~ is put into a graveyard from the battlefield, return ~ to its owner's hand.": a leaves-the-battlefield
        // ability finds the card in the graveyard it went to (CR 603.10a, 400.7).
        else if (context.Resolution.Ability is TriggeredAbility { Trigger: TriggerType.OnDestroyed }
                 && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Graveyard } dead)
            context.Runtime.MoveCard(dead.Id, ZoneId.Of(ZoneKind.Hand, dead.Owner));
    }
}

/// <summary>"put N +1/+1 counters on enchanted (equipped) creature": the permanent the source is attached to.</summary>
internal sealed class HostCountersEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"host-counters:+1/+1:{Count}";
    public override string Describe() => $"put {Count} +1/+1 counter(s) on the creature this is attached to";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(context.State, host, MagicCardTypes.Creature))
            context.Runtime.AddCounter(host, MagicCounters.PlusOnePlusOne, Count);
    }
}

/// <summary>"Tap it": the ability's own source (Prognostic Sphinx, Dream Trawler).</summary>
internal sealed class TapSourceEffect : EffectComponent
{
    public override string Id => "tap-source";
    public override string Describe() => "tap this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } source)
            context.Runtime.Tap(source.Id);
    }
}

/// <summary>"tap enchanted creature": the permanent the source Aura is attached to.</summary>
internal sealed class TapEnchantedCreatureEffect : EffectComponent
{
    public override string Id => "tap-enchanted-creature";
    public override string Describe() => "tap enchanted creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } creature)
            context.Runtime.Tap(creature.Id);
    }
}

/// <summary>"untap the creature" in an Aura's upkeep trigger (Paralyze): untap the host.</summary>
internal sealed class UntapEnchantedCreatureEffect : EffectComponent
{
    public override string Id => "untap-enchanted-creature";
    public override string Describe() => "untap enchanted creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } creature)
            context.Runtime.Untap(creature.Id);
    }
}

internal sealed class PlusOneCounterOnSourceEffect : EffectComponent
{
    public override string Id => "counter-source:+1/+1";
    public override string Describe() => "put a +1/+1 counter on this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, 1);
    }
}

/// <summary>
/// "Monstrosity N." (CR 701.37a): if this permanent isn't monstrous, put N +1/+1 counters on it and it becomes monstrous (a
/// card tag). "Adapt N." (CR 701.46a): if it has no +1/+1 counters on it, put N +1/+1 counters on it.
/// </summary>
internal sealed class GrowSourceEffect(bool monstrosity, int amount) : EffectComponent
{
    internal const string MonstrousTag = "magic.monstrous";
    internal bool Monstrosity { get; } = monstrosity;
    internal int Amount { get; } = amount;

    /// <summary>"Put N +1/+1 counters on this creature.": the counters without the adapt condition.</summary>
    internal bool Always { get; init; }
    public override string Id => Always ? "counters-source:+1/+1x" + Amount.ToString(CultureInfo.InvariantCulture)
        : (Monstrosity ? "monstrosity:" : "adapt:") + Amount.ToString(CultureInfo.InvariantCulture);
    public override string Describe() => Always ? $"put {Amount} +1/+1 counters on this permanent"
        : (Monstrosity ? "monstrosity " : "adapt ") + Amount.ToString(CultureInfo.InvariantCulture);

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (Monstrosity)
        {
            if (source.Tags.Contains(MonstrousTag)) return;
            if (Amount > 0) context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, Amount);
            source.Tags.Add(MonstrousTag);
            source.Tags.Add(MonstrousTriggers.PendingTag);
            context.Log($"{MagicCardNames.Name(context, source)} becomes monstrous.");
            return;
        }
        if (!Always && source.CounterTotal(MagicCounters.PlusOnePlusOne) > 0 || Amount <= 0) return;
        context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, Amount);
    }
}
