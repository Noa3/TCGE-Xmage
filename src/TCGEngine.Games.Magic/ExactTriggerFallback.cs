// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A triggered ability the shared reader could not read, read as an event head about the card itself plus a body that
/// <see cref="ExactTriggerBody"/> names clause by clause: "When &lt;this&gt; enters (the battlefield), ...",
/// "When &lt;this&gt; dies, ..." and "Whenever &lt;this&gt; attacks, ...". The ability has the shape the shared reader gives
/// these events, so the existing admissions (generic entry, own death, self attack) and collectors apply unchanged.
/// </summary>
internal static partial class ExactTriggerFallback
{
    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingReminder();

    /// <summary>The card's own name, its legendary short name, and the "this ..." subjects.</summary>
    private static IEnumerable<string> SubjectsOf(string name) =>
        name.Contains(',') ? Subjects.Prepend(name[..name.IndexOf(',')]).Prepend(name) : Subjects.Prepend(name);

    private static readonly string[] Subjects = ["this creature", "this artifact", "this enchantment", "this Aura", "this land", "this permanent",
        "this Vehicle", "this Equipment", "this Saga", "this Spacecraft", "this Class", "this token"];

    [GeneratedRegex(@"\AProwess(?:\s*(?:&gt;)?\s*(?:<i>)?\(Whenever you cast a noncreature spell, this creature gets \+1/\+1 until end of turn\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Prowess();

    [GeneratedRegex(@"\AAfterlife (?<n>[1-3])(?:\s*(?:<i>)?\(When this creature dies, create (?:a|one|two|three) 1/1 white and black Spirit creature tokens? with flying\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Afterlife();

    [GeneratedRegex(@"\ASoulshift (?<n>\d{1,2})(?:\s*(?:<i>)?\(When this creature dies, you may return target Spirit card with (?:converted mana cost|mana value) \d{1,2} or less from your graveyard to your hand\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Soulshift();

    [GeneratedRegex(@"\AFabricate (?<n>[1-5])(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Fabricate();

    [GeneratedRegex(@"\ARenown (?<n>[1-6])(?:\s*(?:<i>)?\(When this creature deals combat damage to a player, if it isn't renowned, put (?:a|one|two|three|four|five|six) \+1/\+1 counters? on it and it becomes renowned\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Renown();

    internal static bool SupportsRenown(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Effects: [RenownEffect effect] }
        && Renown().Match(ability.Text) is { Success: true } match && match.Groups["n"].Value[0] - '0' == effect.Amount
        && definition.OracleText.Split('$').Any(line => line.Trim() == ability.Text);

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        TargetedTriggerBody.Expand(ReadCore(card, line, index));

    /// <summary>
    /// "When ~ enters [the battlefield] or dies, X", "Whenever ~ enters [the battlefield] or attacks, X" and "Whenever ~ attacks or
    /// blocks, X" are two triggered
    /// abilities with one body (CR 603.2): each event is read as its own exact sentence, and both must be read.
    /// </summary>
    internal static TriggeredAbility[]? ReadDual(XmageCard card, string line, int index)
    {
        var text = PrintedEntities.Fold(line.Trim());
        // "When you cycle ~ or it dies, X": the cycled card's own trigger (DiscardTriggers) and its death trigger.
        foreach (var cycled in new[] { $"When you cycle {card.Name} or it dies, ", "When you cycle this card or it dies, " })
            if (text.StartsWith(cycled, StringComparison.Ordinal))
            {
                var body = text[cycled.Length..];
                var own = DiscardTriggers.Read(card, $"When you cycle {card.Name}, {body}", index);
                var death = Read(card, $"When {card.Name} dies, {body}", index + 1);
                return own is not null && death is not null ? [own, death] : null;
            }
        // "Whenever another creature dies, or a creature card is put into a graveyard from anywhere
        // other than the battlefield, or a creature card leaves your graveyard, X" (Syr Konrad):
        // three watcher triggers sharing one body, each read as its own exact sentence.
        const string konradHead = "Whenever another creature dies, or a creature card is put into a graveyard from anywhere other than the battlefield, or a creature card leaves your graveyard, ";
        if (text.StartsWith(konradHead, StringComparison.Ordinal))
        {
            var body = text[konradHead.Length..];
            var death = Read(card, $"Whenever another creature dies, {body}", index);
            var arrival = GraveyardArrivalTriggers.Read(card,
                $"Whenever a creature card is put into a graveyard from anywhere other than the battlefield, {body}", index + 1);
            var departure = Read(card, $"Whenever a creature card leaves your graveyard, {body}", index + 2);
            return death is not null && arrival is not null && departure is not null ? [death, arrival, departure] : null;
        }
        // The short name of a legendary card ("Whenever Phlage enters or attacks") names it too.
        foreach (var subject in card.Name.Contains(',') ? new[] { card.Name, "this creature", "this permanent", card.Name[..card.Name.IndexOf(',')] } : new[] { card.Name, "this creature", "this permanent" })
            foreach (var (head, second) in new[]
                     {
                         ($"When {subject} enters the battlefield or dies, ", $"When {subject} dies, "),
                         ($"When {subject} enters or dies, ", $"When {subject} dies, "),
                         ($"Whenever {subject} enters the battlefield or attacks, ", $"Whenever {subject} attacks, "),
                         ($"Whenever {subject} enters or attacks, ", $"Whenever {subject} attacks, "),
                         ($"Whenever {subject} enters the battlefield or deals combat damage to a player, ", $"Whenever {subject} deals combat damage to a player, "),
                         ($"Whenever {subject} attacks or blocks, ", $"Whenever {subject} blocks, "),
                         ($"When {subject} enters the battlefield or leaves the battlefield, ", $"When {subject} leaves the battlefield, "),
                         ($"When {subject} enters or leaves the battlefield, ", $"When {subject} leaves the battlefield, "),
                         ($"When {subject} enters the battlefield or is put into a graveyard from the battlefield, ",
                             $"When {subject} is put into a graveyard from the battlefield, "),
                         // "When ~ enters and whenever it attacks while saddled, ..." (Autarch Mammoth).
                         ($"When {subject} enters and whenever it attacks while saddled, ",
                             $"Whenever {subject} attacks while saddled, "),
                         ($"When {subject} enters and whenever it deals combat damage to a player, ",
                             $"Whenever {subject} deals combat damage to a player, "),
                         ($"When {subject} enters the battlefield and whenever it deals combat damage to a player, ",
                             $"Whenever {subject} deals combat damage to a player, "),
                     })
            {
                if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
                var body = text[head.Length..];
                var entry = Read(card, head.Contains(" attacks or blocks, ", StringComparison.Ordinal)
                    ? $"Whenever {subject} attacks, {body}" : $"When {subject} enters the battlefield, {body}", index);
                var other = Read(card, second + body, index + 1);
                return entry is not null && other is not null ? [entry, other] : null;
            }
        foreach (var subject in new[] { "enchanted creature", "equipped creature" })
            if (text.StartsWith($"Whenever {subject} attacks or blocks, ", StringComparison.Ordinal))
            {
                var body = text[$"Whenever {subject} attacks or blocks, ".Length..];
                var first = Read(card, $"Whenever {subject} attacks, {body}", index);
                var second = Read(card, $"Whenever {subject} blocks, {body}", index + 1);
                return first is not null && second is not null ? [first, second] : null;
            }
        foreach (var subject in card.Name.Contains(',') ? new[] { card.Name, "this creature", "this permanent", card.Name[..card.Name.IndexOf(',')] } : new[] { card.Name, "this creature", "this permanent" })
            if (text.StartsWith($"When {subject} attacks or blocks, ", StringComparison.Ordinal))
            {
                var body = text[$"When {subject} attacks or blocks, ".Length..];
                var first = Read(card, $"When {subject} attacks, {body}", index);
                var second = Read(card, $"When {subject} blocks, {body}", index + 1);
                return first is not null && second is not null ? [first, second] : null;
            }
        return null;
    }

    internal static TriggeredAbility? ReadAnyTargetCombatHit(XmageCard card, string text, string id)
    {
        foreach (var subject in SubjectsOf(card.Name))
        {
            var head = $"Whenever {subject} deals combat damage to a player or planeswalker, ";
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            var body = text[head.Length..];
            if (Body(card, body) is not { } hit || hit.Any(effect => effect is IEventPlayerEffect)) return null;
            return new TriggeredAbility(id, $"Whenever {subject} deals combat damage to a player or planeswalker",
                TriggerType.OnCombatDamageDealt, [], [], hit, text, [], needsOnBattlefield: true, step: "");
        }
        return null;
    }

    internal static bool SupportsAnyTargetCombatHit(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
                NeedsOnBattlefield: true, Step.Length: 0 }) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return ReadAnyTargetCombatHit(card, ability.Text, ability.Id) is { } again
            && again.Effects.Count == ability.Effects.Count
            && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }

    private static TriggeredAbility? ReadCore(XmageCard card, string line, int index)
    {
        line = PrintedEntities.Fold(line);
        if (ReadAnyTargetCombatHit(card, line, $"{card.Id}:event{index}") is { } anyTargetHit) return anyTargetHit;
        if (AttachedAttackTriggers.Read(card, line, index) is { } attachedAttack) return attachedAttack;
        if (System.Text.RegularExpressions.Regex.Match(line.Trim(), @"\AAt the beginning of your upkeep, tap (?<self>.+) unless you pay (?<life>\d+) life\.?\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant) is { Success: true } tapLife
            && int.TryParse(tapLife.Groups["life"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var tapLifeAmount)
            && (tapLife.Groups["self"].Value == card.Name || tapLife.Groups["self"].Value is "this creature" or "this permanent" or "this artifact" or "this enchantment"
                || (card.Name.Contains(',') && tapLife.Groups["self"].Value == card.Name[..card.Name.IndexOf(',')])))
            return new TriggeredAbility($"{card.Id}:event{index}", "At the beginning of your upkeep", TriggerType.OnTurnStart, [], [],
                [new TapSelfUnlessPayLifeUpkeepEffect(tapLifeAmount)], line.Trim(), step: "Upkeep");
        // Host creatures (Unstable) merge their entry text with an Augment card; that layout is not modelled.
        if (card.Types.Any(type => type.StartsWith("Host", StringComparison.Ordinal))) return null;
        // Echo (CR 702.30): an upkeep payment trigger owed once per controller.
        if (Echo.Read(card, line, index) is { } echo) return echo;
        if (CumulativeUpkeep.Read(card, line, index) is { } cumulative) return cumulative;
        if (NetherShadowTriggers.Read(card, line, index) is { } shadow) return shadow;
        // Recover (CR 702.79): the reminder parenthetical below would be stripped as trailing
        // reminder text, so this reads the raw line before that point.
        if (RecoverTriggers.Read(card, line, index) is { } recover) return recover;
        if (Ward.Read(card, line, index) is { } ward) return ward;
        // Living weapon (CR 702.92): an own entry trigger that makes a Germ and equips it.
        if (LivingWeapon.Read(card, line, index) is { } livingWeapon) return livingWeapon;
        // Job select: an own entry trigger that makes a Hero token and equips it.
        if (JobSelect.Read(card, line, index) is { } jobSelect) return jobSelect;
        // Renown N (CR 702.112): an own combat-damage trigger with an intervening "if it isn't renowned".
        if (Renown().Match(line.Trim()) is { Success: true } renown)
            return new TriggeredAbility($"{card.Id}:event{index}", "Renown " + renown.Groups["n"].Value, TriggerType.OnCombatDamageDealt, [], [],
                [new RenownEffect(renown.Groups["n"].Value[0] - '0')], line.Trim(), [], needsOnBattlefield: true, step: "");
        if (Mentor.Read(card, line, index) is { } mentor) return mentor;
        if (Backup.Read(card, line, index) is { } backup) return backup;
        if (PartnerWith.Read(card, line, index) is { } partner) return partner;
        // Afterlife N (CR 702.135): "When this creature dies, create N 1/1 white and black Spirit creature tokens with flying."
        if (Afterlife().Match(line.Trim()) is { Success: true } afterlife)
        {
            var n = afterlife.Groups["n"].Value[0] - '0';
            return Read(card, $"When {card.Name} dies, create {(n switch { 1 => "a", 2 => "two", _ => "three" })} 1/1 white and black Spirit creature token{(n == 1 ? "" : "s")} with flying.", index);
        }
        // Keyword triggers spelled out in their reminder's terms (KeywordTriggers): Dethrone, Training, Ingest.
        if (ProvokeTriggers.Read(card, line, index) is { } provoke) return provoke;
        if (KeywordTriggers.Read(card, line, index) is { } keywordTrigger) return keywordTrigger;
        // Fabricate N (CR 702.123): an entry trigger choosing counters on itself or that many Servos.
        if (Fabricate().Match(line.Trim()) is { Success: true } fabricate)
        {
            var n = fabricate.Groups["n"].Value;
            var word = n switch { "1" => "a", "2" => "two", "3" => "three", "4" => "four", "5" => "five", _ => n };
            return Read(card, $"When {card.Name} enters, put {word} +1/+1 counter{(n == "1" ? "" : "s")} on it or create {word} 1/1 colorless Servo artifact creature token{(n == "1" ? "" : "s")}.", index);
        }
        // Fading N / Vanishing N: the upkeep half of the keyword (its counters enter through PrintedEntryCounterSentence).
        if (FadingVanishing.UpkeepText(card.Name, line) is { } fadingUpkeep) return Read(card, fadingUpkeep, index);
        // Soulshift N (CR 702.46): "When this creature dies, you may return target Spirit card with mana value N or less from your
        // graveyard to your hand."
        if (Soulshift().Match(line.Trim()) is { Success: true } soulshift)
            return Read(card, $"When {card.Name} dies, you may return target Spirit card with mana value {soulshift.Groups["n"].Value} or less from your graveyard to your hand.", index);
        // Prowess (CR 702.108): "Whenever you cast a noncreature spell, this creature gets +1/+1 until end of turn."
        if (Prowess().IsMatch(line.Trim()))
            return Read(card, $"Whenever you cast a noncreature spell, {card.Name} gets +1/+1 until end of turn.", index);
        var text = AbilityWords.Strip(line.Trim());
        while (TrailingReminder().Match(text) is { Success: true } reminder && reminder.Index > 0) text = text[..reminder.Index].TrimEnd();
        // Magecraft: "Whenever you cast or copy an instant or sorcery spell, ...". This engine creates no spell copies, so the
        // cast event is every event the sentence names; a future copy effect must raise the same trigger.
        const string castOrCopy = "Whenever you cast or copy an instant or sorcery spell, ";
        if (text.StartsWith(castOrCopy, StringComparison.Ordinal))
            return Read(card, "Whenever you cast an instant or sorcery spell, " + text[castOrCopy.Length..], index);
        // Battalion (MagicRules collects the attack event with every declared attacker).
        if (BattalionTriggers.Read(card, text, $"{card.Id}:event{index}") is { } battalion) return battalion;
        // "Whenever one or more suspected creatures you control attack, ..." (Clandestine Meddler).
        if (SuspectedAttackersTrigger.Read(card, text, $"{card.Id}:event{index}") is { } suspectedAttack) return suspectedAttack;
        if (OdricTriggers.Read(card, text, $"{card.Id}:event{index}") is { } odric) return odric;
        // "Whenever a creature you control with a +1/+1 counter on it attacks, ..." (Elite Scaleguard).
        if (CounterAttackTriggers.Read(card, text, $"{card.Id}:event{index}") is { } counterAttacker) return counterAttacker;
        // "When ~ enters, target creature you control deals damage equal to its power to target creature you don't control."
        // (Hunter's Talent): a two-target entry trigger the one-question placement flow cannot ask.
        if (PowerFightTriggers.Read(card, text, index) is { } powerFight) return powerFight;
        // "Whenever you discard a card, ..." (MagicRules.OnCardDiscarded): the discard watcher family.
        if (DiscardTriggers.Read(card, text, index) is { } discardTrigger) return discardTrigger;
        // "Whenever you sacrifice a permanent, ...": the sacrifice watcher family (MagicRules.CollectSacrificeTriggers).
        if (SacrificeTriggers.Read(card, text, index) is { } sacrificeTrigger) return sacrificeTrigger;
        // "Whenever a saddled creature you control attacks, ..." (Jandor): per saddled attacker.
        if (JandorWatcher.Read(card, text, $"{card.Id}:event{index}") is { } saddledWatcher) return saddledWatcher;
        // "When Bloodtracker leaves the battlefield, draw a card for each +1/+1 counter on it." (BloodtrackerTriggers).
        if (SengirAutocratTriggers.Read(card, text, index) is { } sengir) return sengir;
        if (BloodtrackerTriggers.Read(card, text, index) is { } bloodtracker) return bloodtracker;
        if (ChasmSkulkerTriggers.Read(card, text, index) is { } skulker) return skulker;
        if (SandstoneOracleTriggers.Read(card, text, index) is { } sandstone) return sandstone;
        if (DiscipleOfBolasTriggers.Read(card, text, index) is { } disciple) return disciple;
        if (PlaguecrafterTriggers.Read(card, text, index) is { } plague) return plague;
        if (VeteranExplorerTriggers.Read(card, text, index) is { } veteran) return veteran;
        if (SunderingTitanTriggers.Read(card, text, index) is { } sundering) return sundering;
        if (CataclysmicGearhulkTriggers.Read(card, text, index) is { } gearhulk) return gearhulk;
        if (HuntedWumpusTriggers.Read(card, text, index) is { } wumpus) return wumpus;
        // "Whenever ~ becomes untapped, ..." (Inspired; MagicRules.OnCardUntapped).
        if (UntappedTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } untapped) return untapped;
        foreach (var subject in SubjectsOf(card.Name))
        {
            foreach (var head in (string[])[$"When {subject} enters the battlefield, ", $"When {subject} enters, "])
                if (text.StartsWith(head, StringComparison.Ordinal) && Body(card, text[head.Length..]) is { } entry)
                    return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield,
                        [], [], entry, text, []);
            // Old printings omit the comma before the token instruction ("When Pia and Kiran Nalaar enters
            // the battlefield put 2 1/1 ... tokens ... onto the battlefield.").
            var legacyHead = $"When {subject} enters the battlefield put ";
            if (text.StartsWith(legacyHead, StringComparison.Ordinal)
                && Body(card, "put " + text[legacyHead.Length..]) is { } legacyEntry)
                return new TriggeredAbility($"{card.Id}:event{index}", $"When {subject} enters the battlefield",
                    TriggerType.OnEnterBattlefield, [], [], legacyEntry, text, []);
            if (text.StartsWith($"When {subject} is put into a graveyard from the battlefield, ", StringComparison.Ordinal)
                && Body(card, text[$"When {subject} is put into a graveyard from the battlefield, ".Length..], deathLki: true) is { } departure)
                return new TriggeredAbility($"{card.Id}:event{index}", $"When {subject} is put into a graveyard from the battlefield",
                    TriggerType.OnDestroyed, [], [], departure, text, [new DiesAsItselfCondition()]);
            // "When ~ leaves the battlefield, ...": queued as the source departs (MagicRules.CollectSelfDeparture).
            if (text.StartsWith($"When {subject} leaves the battlefield, ", StringComparison.Ordinal)
                && Body(card, text[$"When {subject} leaves the battlefield, ".Length..]) is { } leaving)
                return new TriggeredAbility($"{card.Id}:event{index}", $"When {subject} leaves the battlefield", TriggerType.OnLeavesBattlefield,
                    [], [], leaving, text, [SelfDeparture.Condition], needsOnBattlefield: false, step: "");
            // Absolving Lammasu's compound own-death body (gain life + targeted suspect) before
            // the generic untargeted/single-target own-death readers below.
            if (SuspectDeathTrigger.Read(card, text, index) is { } suspectDeath) return suspectDeath;
            // "When" and "Whenever" are the same trigger word (CR 603.1); a token's quoted ability prints either
            // ("Whenever this creature dies, it deals 1 damage to any target.").
            foreach (var word in (string[])["When", "Whenever"])
                if (text.StartsWith($"{word} {subject} dies, ", StringComparison.Ordinal)
                    && Body(card, text[$"{word} {subject} dies, ".Length..], deathLki: true) is { } death)
                    return new TriggeredAbility($"{card.Id}:event{index}", $"{word} {subject} dies", TriggerType.OnDestroyed,
                        [], [], death, text, [new DiesAsItselfCondition()]);
            // "Whenever ~ becomes saddled (for the first time each turn), ...": collected when the
            // saddled status is gained (Saddle.CollectSaddledTriggers).
            if (text.StartsWith($"Whenever {subject} becomes saddled for the first time each turn, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} becomes saddled for the first time each turn, ".Length..]) is { } becameFirst)
            {
                var firstTime = new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} becomes saddled for the first time each turn", TriggerType.OnSaddled,
                    [], [], becameFirst, text, [new SaddledItselfCondition()]);
                TriggerOncePerTurn.Mark(firstTime);
                return firstTime;
            }
            if (text.StartsWith($"Whenever {subject} becomes saddled, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} becomes saddled, ".Length..]) is { } became)
                return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} becomes saddled", TriggerType.OnSaddled,
                    [], [], became, text, [new SaddledItselfCondition()]);
            // "Whenever ~ attacks while saddled, ...": gated on the saddled status at declaration (Saddle).
            if (text.StartsWith($"Whenever {subject} attacks while saddled, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} attacks while saddled, ".Length..]) is { } saddledAttack)
                return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} attacks while saddled", TriggerType.OnAttacks,
                    [], [], saddledAttack, text, [new SaddledAttackerCondition()]);
            if (ExactSelfAttackTrigger.Read(card, text, $"{card.Id}:event{index}") is { } firstAttack)
                return firstAttack;
            if (ExactSelfAttackTrigger.ReadOpponentAttack(card, text, $"{card.Id}:event{index}") is { } opponentAttack)
                return opponentAttack;
            if (text.StartsWith($"Whenever {subject} attacks, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} attacks, ".Length..]) is { } attack)
                return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} attacks", TriggerType.OnAttacks,
                    [], [], attack, text, [new BattleCryRecipe.SelfDeclaredAttackCondition()]);
            // Collected only for the creature that dealt the combat damage (MagicRules.CollectOwnCombatHit).
            // A body about "that player" is PlayerDamageTriggers' (the damaged player is that event's player).
            if (text.StartsWith($"Whenever {subject} deals combat damage to a player, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} deals combat damage to a player, ".Length..]) is { } hit
                && !hit.Any(effect => effect is IEventPlayerEffect))
                return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} deals combat damage to a player",
                    TriggerType.OnCombatDamageDealt, [], [], hit, text, [], needsOnBattlefield: true, step: "");
        }
        // "..., if it doesn't have the same name as another creature you control or a creature card in your graveyard, ..." (Guardian Project).
        if (ArrivalNameTriggers.Read(card, text, $"{card.Id}:event{index}") is { } uniqueName) return uniqueName;
        if (EntryWatcher.Read(card, text, $"{card.Id}:event{index}") is { } watcher) return watcher;
        // "Whenever one or more <subject> enter, ...": the group-entry watcher (Caretaker's Talent).
        if (GroupEntryTriggers.Read(card, text, index) is { } groupEntry) return groupEntry;
        // "Whenever another creature dies, ...": observed before the move, queued at the graveyard move (MagicRules.DeathWatchers).
        if (DeathWatcher.Read(card, text, $"{card.Id}:event{index}") is { } deathWatcher) return deathWatcher;
        // "Whenever one or more cards leave your graveyard, ...": queued as cards leave (MagicRules.OnCardZoneChanged).
        if (GraveyardDepartureTriggers.Read(card, text, index) is { } yardDeparture) return yardDeparture;
        // "Whenever ~ deals damage to a player, ..." and combat "that player discards ..." (MagicRules.ApplyPlayerDamage).
        if (PlayerDamageTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } playerDamage)
            return playerDamage;
        // "Whenever a creature you control attacks alone, <it ...>" (collected with the attack declaration).
        if (AttacksAloneTriggers.Read(card, text, $"{card.Id}:event{index}") is { } alone) return alone;
        if (CreatureAttackTriggers.Read(card, text, $"{card.Id}:event{index}") is { } perAttacker) return perAttacker;
        // "Whenever an opponent attacks you and/or one or more planeswalkers you control, ..." (Cunning Rhetoric).
        if (CreatureAttackTriggers.ReadOpponentAttacks(card, text, $"{card.Id}:event{index}") is { } opponentAttacks) return opponentAttacks;
        // "Whenever a creature you control attacks, if it enlisted a creature this combat, ..." (Aradesh).
        if (EnlistedAttackTriggers.Read(card, text, $"{card.Id}:event{index}") is { } enlistedAttack) return enlistedAttack;
        // "Whenever ~ enlists a creature, you get a one-time boon ..." (Benalish Knight-Counselor).
        if (EnlistedBoonTriggers.Read(card, text, $"{card.Id}:event{index}") is { } enlistBoon) return enlistBoon;
        // "Whenever a creature you control attacks, up to one target creature blocks it this combat if able." (Fighter Class).
        if (ForcedBlockTriggers.Read(card, text, index) is { } forcedBlock) return forcedBlock;
        if (BattlefieldToGraveyardTriggers.Read(card, text, $"{card.Id}:event{index}") is { } putIntoGraveyard) return putIntoGraveyard;
        if (CombatBatchTriggers.Read(card, text, $"{card.Id}:event{index}") is { } combatBatch) return combatBatch;
        if (SelfCastTriggers.Read(card, text, $"{card.Id}:event{index}") is { } selfCast) return selfCast;
        // "Whenever ~ / enchanted permanent becomes tapped, ..." (MagicRules.OnCardTapped).
        if (TappedTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } tapped)
            return tapped;
        // "Whenever one or more +1/+1 counters are put on ~, ..." (MagicRules.OnCountersAdded).
        if (CountersPutTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } countersPut)
            return countersPut;
        // "When the twelfth hour counter is put on ~, ..." (Midnight Clock; MagicRules.OnCountersAdded).
        if (MidnightClockTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } twelfthHour)
            return twelfthHour;
        // Clockworks: "At end of combat, if ~ attacked or blocked ..., remove a counter" and the older
        // "Whenever ~ attacks or blocks, remove ... at end of combat" (MagicRules.CollectClockworkEndOfCombatTriggers).
        if (ClockworkEndOfCombat.Read(card, text, $"{card.Id}:event{index}") is { } clockwork)
            return clockwork;
        // The Wretched: "At end of combat, gain control of all creatures blocking ~..."
        // (MagicRules.CollectWretchedEndOfCombatTriggers).
        if (TheWretchedRecipe.Read(card, text, $"{card.Id}:event{index}") is { } wretched)
            return wretched;
        // "When this Class becomes level N, ..." (MagicRules.OnCountersAdded, level counters).
        if (ClassEnchantment.ReadBecomes(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } becomesLevel)
            return becomesLevel;
        // "Annihilator N": an own-attack trigger, the defending player sacrifices N permanents.
        if (MyrBattlesphereTriggers.Read(card, text, index) is { } battlesphere) return battlesphere;
        if (Annihilator.Read(card, line, $"{card.Id}:event{index}") is { } annihilator)
            return annihilator;
        // "When ~ leaves the battlefield, return the exiled card ..." linked to its entry exile (MagicRules.CollectLinkedExileDeparture).
        if (Hideaway.ReadLeavesToHand(card, line, $"{card.Id}:event{index}") is { } hiddenToHand) return hiddenToHand;
        if (LinkedExile.Read(card, line, $"{card.Id}:event{index}") is { } linkedExile)
            return linkedExile;
        // Saga chapter abilities "I, II — ..." (MagicRules.CollectChapterTriggers).
        if (Saga.Read(card, line.Trim(), $"{card.Id}:event{index}", body => Body(card, body)) is { } chapter)
            return chapter;
        // "When ~ becomes monstrous, ..." (MagicRules.CollectMonstrousTriggers).
        if (MonstrousTriggers.Read(card, line.Trim(), $"{card.Id}:event{index}", body => Body(card, body)) is { } monstrous)
            return monstrous;
        // "When ~ is turned face up, ..." (MagicRules.OnTurnedFaceUp).
        if (TurnedFaceUpTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } faceUp)
            return faceUp;
        // "Whenever ~ / enchanted creature deals damage, ..." and "Whenever ~ is dealt damage, ..." (MagicRules.DamageEvents).
        if (DamageEventTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } damageEvent)
            return damageEvent;
        // "Whenever ~ blocks / becomes blocked by a creature, <something about that creature>".
        if (CombatPartnerTriggers.Read(card, text, $"{card.Id}:event{index}") is { } partnerTrigger)
            return partnerTrigger;
        // "Whenever a creature dealt damage by ~ this turn dies, ...": collected when such a creature dies.
        if (DamagedDeathTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body, deathLki: true)) is { } damagedDeath)
            return damagedDeath;
        // "Whenever ~ becomes blocked, ...", "... blocks or becomes blocked, ...", Bushido N, Rampage N.
        if (UnblockedTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } unblocked) return unblocked;
        if (CreatureDamageTriggers.Read(card, text, $"{card.Id}:event{index}") is { } creatureDamage) return creatureDamage;
        if (BlockedTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } blocked)
            return blocked;
        // "When ~ becomes the target of a spell or ability, ...": collected with state-based actions.
        if (TargetedTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } targeted)
            return targeted;
        // "When you control no Islands, sacrifice ~.": a state trigger, collected with state-based actions.
        if (StateTriggers.Read(card, text, $"{card.Id}:event{index}", body => Body(card, body)) is { } stateTrigger)
            return stateTrigger;
        // "Whenever a land enters the battlefield under your control, ..." (landfall): collected by MagicRules.CollectLandEntryTriggers.
        if (LandfallHeads.FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } landfall
            && Body(card, text[landfall.Length..]) is { } landed)
            return new TriggeredAbility($"{card.Id}:event{index}", landfall.TrimEnd(' ', ','), TriggerType.OnLandEntersBattlefield, [], [],
                landed, text, [], needsOnBattlefield: true, step: "");
        // "Whenever a land enters the battlefield under an opponent's control, ...": the land's controller is the event's player.
        if (OpponentLandfallHeads.FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } opponentLandfall
            && Body(card, text[opponentLandfall.Length..]) is { } opponentLanded && opponentLanded is not [TargetedBody])
            return new TriggeredAbility($"{card.Id}:event{index}", opponentLandfall.TrimEnd(' ', ','), TriggerType.OnLandEntersBattlefield, [], [],
                opponentLanded, text, [OpponentLandfallCondition.Instance], needsOnBattlefield: true, step: "");
        // "Whenever you draw a card, ...": collected by MagicRules.OnCardDrawn for the permanents of the player who drew.
        if ((text.StartsWith(DrawHead, StringComparison.Ordinal) ? text[DrawHead.Length..]
                : text.StartsWith(DrawHeadTypo, StringComparison.Ordinal) ? text[DrawHeadTypo.Length..] : null) is { } drawBody
            && Body(card, drawBody) is { } drawn)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you draw a card", TriggerType.OnCardDrawn, [], [], drawn, text, [],
                needsOnBattlefield: true, step: "");
        // "Whenever a player draws a card, ..." (emblem texts): collected by MagicRules.OnCardDrawn for every emblem.
        if (text.StartsWith(AnyDrawHead, StringComparison.Ordinal) && Body(card, text[AnyDrawHead.Length..]) is { } anyDrawn)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever a player draws a card", TriggerType.OnCardDrawn, [], [], anyDrawn, text, [],
                needsOnBattlefield: true, step: "");
        // "Whenever an opponent draws a card, ...": collected by MagicRules.OnCardDrawn for the drawer's opponents.
        if (text.StartsWith(OpponentDrawHead, StringComparison.Ordinal) && Body(card, text[OpponentDrawHead.Length..]) is { } opponentDrew
            && opponentDrew is not [TargetedBody])
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever an opponent draws a card", TriggerType.OnCardDrawn, [], [],
                opponentDrew, text, [new OpponentDrewCondition()], needsOnBattlefield: true, step: "");
        // "Whenever an opponent draws their second card each turn, ...": collected for the drawer's opponents
        // (MagicRules.CollectSecondDrawTriggers), with the drawer as the event's player ("that player").
        if (text.StartsWith(OpponentSecondDrawHead, StringComparison.Ordinal) && Body(card, text[OpponentSecondDrawHead.Length..]) is { } opponentSecond
            && opponentSecond is not [TargetedBody])
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever an opponent draws their second card each turn", TriggerType.OnCardDrawn,
                [], [], opponentSecond, text, [new OpponentSecondDrawCondition()], needsOnBattlefield: true, step: "");
        // "Whenever you draw your second card each turn, ...": collected by MagicRules.CollectSecondDrawTriggers.
        if (text.StartsWith(SecondDrawHead, StringComparison.Ordinal) && Body(card, text[SecondDrawHead.Length..]) is { } second)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you draw your second card each turn", TriggerType.OnCardDrawn, [], [],
                second, text, [new SecondDrawCondition()], needsOnBattlefield: true, step: "");
        // "Whenever you gain life for the first time each turn, ...": collected by MagicRules.OnLifeGained.
        if (text.StartsWith(FirstLifeGainHead, StringComparison.Ordinal) && Body(card, text[FirstLifeGainHead.Length..]) is { } firstGained)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you gain life for the first time each turn", TriggerType.OnLifeGained, [], [], firstGained, text, [new FirstLifeGainCondition()],
                needsOnBattlefield: true, step: "");
        // "Whenever you gain life, ...": collected by MagicRules.OnLifeGained for the permanents of the player who gained it.
        if (text.StartsWith(LifeGain, StringComparison.Ordinal) && Body(card, text[LifeGain.Length..]) is { } gained)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you gain life", TriggerType.OnLifeGained, [], [], gained, text, [],
                needsOnBattlefield: true, step: "");
        // "Whenever you activate an ability, if it isn't a mana ability, ...": collected in
        // MagicRules.ActivateAbility for the activator's own permanents (Rings of Brighthearth).
        if (RingsTriggers.Read(card, text, index) is { } rings) return rings;
        // "Whenever you roll one or more dice, ...": collected by MagicRules.OnDiceRolled for the permanents of the roller.
        if (DiceRollTriggers.Read(card, text, index) is { } diceRoll) return diceRoll;
        // "Whenever you complete a dungeon, ...": collected by MagicRules.OnDungeonCompleted (also from the graveyard).
        if (text.StartsWith(CompleteDungeonHead, StringComparison.Ordinal) && Body(card, text[CompleteDungeonHead.Length..]) is { } completed)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you complete a dungeon", TriggerType.OnDungeonCompleted, [], [],
                completed, text, [], needsOnBattlefield: false, step: "");
        // "Whenever you lose life for the first time each turn, ...": collected by MagicRules.OnLifeLost.
        if (text.StartsWith(FirstLifeLossHead, StringComparison.Ordinal) && Body(card, text[FirstLifeLossHead.Length..]) is { } firstLost)
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you lose life for the first time each turn", TriggerType.OnLifeLost, [], [], firstLost, text,
                [new FirstLifeLossCondition()], needsOnBattlefield: true, step: "");
        // "Whenever you / an opponent / a player loses life, ...": collected by MagicRules.OnLifeLost (CR 120.3, 603.2).
        foreach (var (head, who) in LifeLossHeads)
            if (text.StartsWith(head, StringComparison.Ordinal) && Body(card, text[head.Length..]) is { } lost && lost is not [TargetedBody])
                return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnLifeLost, [], [], lost, text,
                    who == LifeLossWho.You ? [] : [new LifeLossCondition(who)], needsOnBattlefield: true, step: "");
        // "Whenever you cast a/an <kind> spell, ..." and "Whenever you cast a spell, ...": the caster and the kind are the event's
        // conditions, as for the shared reader's kinded cast triggers.
        // "Whenever you cast a spell, if mana from a Treasure was spent to cast it, ..." (Alchemist's Talent).
        if (TreasureCastTriggers.Read(card, text, index) is { } treasureCast) return treasureCast;
        // Path of Ancestry's spent-mana rider sits in the tap-ability field, after the mana sentence.
        if (PathManaTriggers.Read(card, text, index) is { } pathTrigger) return pathTrigger;
        if (ExactCastTrigger.Head(text) is { } cast && Body(card, text[cast.Header.Length..]) is { } castEffects)
            return new TriggeredAbility($"{card.Id}:event{index}", cast.Header.TrimEnd(' ', ','), TriggerType.OnSpellCast, [], [],
                castEffects, text, cast.Conditions, needsOnBattlefield: true, step: "");
        // "Whenever <this> blocks, ...": collected after blockers are declared with the blockers as the event's subjects.
        foreach (var subject in SubjectsOf(card.Name))
            if (text.StartsWith($"Whenever {subject} blocks, ", StringComparison.Ordinal)
                && Body(card, text[$"Whenever {subject} blocks, ".Length..]) is { } block)
                return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} blocks", TriggerType.OnBlocks,
                    [], [], block, text, [new SelfBlockCondition()]);
        foreach (var subject in SubjectsOf(card.Name))
            foreach (var keyword in ExactSelfBlockTrigger.Keywords)
                if (text.StartsWith($"Whenever {subject} blocks a creature with {keyword}, ", StringComparison.Ordinal)
                    && Body(card, text[$"Whenever {subject} blocks a creature with {keyword}, ".Length..]) is { } keyed)
                    return new TriggeredAbility($"{card.Id}:event{index}", $"Whenever {subject} blocks a creature with {keyword}",
                        TriggerType.OnBlocks, [], [], keyed, text, [new SelfBlocksKeywordCondition(keyword)]);
        // "At the beginning of your upkeep / end step, ...": the step trigger shape the shared reader builds.
        if (ExactStepTrigger.Head(text) is { } step && Body(card, text[step.Header.Length..]) is { } stepEffects)
            return new TriggeredAbility($"{card.Id}:trigger{index}", "Triggered ability", step.Trigger, [], [], stepEffects, text, [],
                step: step.Phase);
        return null;
    }

    private const string LifeGain = "Whenever you gain life, ";
    private const string FirstLifeGainHead = "Whenever you gain life for the first time each turn, ";
    private const string FirstLifeLossHead = "Whenever you lose life for the first time each turn, ";

    private static readonly (string Head, LifeLossWho Who)[] LifeLossHeads =
    [
        ("Whenever you lose life, ", LifeLossWho.You),
        ("Whenever an opponent loses life, ", LifeLossWho.Opponent),
        ("Whenever a player loses life, ", LifeLossWho.Any),
    ];

    internal static bool SupportsLifeLoss(CardDefinition definition, TriggeredAbility ability, LifeLossWho who)
    {
        if (ability is not { Trigger: TriggerType.OnLifeLost, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 })
            return false;
        // The collector's predicate sees the unstripped ability (a Class band condition may lead).
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        if (who == LifeLossWho.You && conds is [FirstLifeLossCondition])
        {
            if (!ability.Text.StartsWith(FirstLifeLossHead, StringComparison.Ordinal)) return false;
            if (ability.Targets.Count > 0)
            {
                var stripped = conds.Count == ability.Conditions.Count ? ability
                    : new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, ability.Targets,
                        ability.Effects, ability.Text, conds, ability.NeedsOnBattlefield, ability.Step);
                return TargetedTriggerBody.Supports(definition, stripped);
            }
            return ExactTriggerBody.Matches(ability.Text[FirstLifeLossHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
        }
        return ability.Targets.Count == 0
            && (who == LifeLossWho.You ? conds.Count == 0 : conds is [LifeLossCondition condition] && condition.Who == who)
            && LifeLossHeads.FirstOrDefault(entry => entry.Who == who) is { Head: { } head }
            && ability.Text.StartsWith(head, StringComparison.Ordinal)
            && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }

    /// <summary>
    /// The body of "When ~ dies, ..." or "When ~ is put into a graveyard from the battlefield, ..." for this card, and whether
    /// the sentence is "dies" (a creature only, CR 700.4).
    /// </summary>
    internal static (string Body, bool Dies)? OwnGraveyardBody(string name, string text)
    {
        foreach (var subject in SubjectsOf(name))
        {
            foreach (var word in (string[])["When", "Whenever"])
                if (text.StartsWith($"{word} {subject} dies, ", StringComparison.Ordinal))
                    return (text[$"{word} {subject} dies, ".Length..].Trim(), true);
            if (text.StartsWith($"When {subject} is put into a graveyard from the battlefield, ", StringComparison.Ordinal))
                return (text[$"When {subject} is put into a graveyard from the battlefield, ".Length..].Trim(), false);
        }
        return null;
    }

    internal static bool SupportsLifeGain(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnLifeGained, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 })
            return false;
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        if (conds is [FirstLifeGainCondition])
            return ability.Text.StartsWith(FirstLifeGainHead, StringComparison.Ordinal)
                && ExactTriggerBody.Matches(ability.Text[FirstLifeGainHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
        return conds.Count == 0
            && ability.Text.StartsWith(LifeGain, StringComparison.Ordinal)
            && ExactTriggerBody.Matches(ability.Text[LifeGain.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }

    private const string CompleteDungeonHead = "Whenever you complete a dungeon, ";

    internal static bool SupportsDungeonCompleted(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDungeonCompleted, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, Step.Length: 0 }
        && ability.Text.StartsWith(CompleteDungeonHead, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[CompleteDungeonHead.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    private const string DrawHead = "Whenever you draw a card, ";
    private const string DrawHeadTypo = "Whenever you draw card, ";
    internal const string AnyDrawHead = "Whenever a player draws a card, ";
    private const string SecondDrawHead = "Whenever you draw your second card each turn, ";
    private const string OpponentSecondDrawHead = "Whenever an opponent draws their second card each turn, ";

    internal static bool SupportsOpponentSecondDrawTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentSecondDrawCondition] }
        && ability.Text.StartsWith(OpponentSecondDrawHead, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[OpponentSecondDrawHead.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    private const string OpponentDrawHead = "Whenever an opponent draws a card, ";

    internal static bool SupportsOpponentDrawTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentDrewCondition] }
        && ability.Text.StartsWith(OpponentDrawHead, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[OpponentDrawHead.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    internal static bool SupportsSecondDrawTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: > 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [SecondDrawCondition] }
        && ability.Text.StartsWith(SecondDrawHead, StringComparison.Ordinal) && TargetedTriggerBody.Supports(definition, ability)
        || ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [SecondDrawCondition] }
        && ability.Text.StartsWith(SecondDrawHead, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[SecondDrawHead.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    private static readonly Lazy<TokenDefinitionSpec?> AfterlifeSpirit =
        new(() => TokenDefinitionReader.Read("Create a 1/1 white and black Spirit creature token with flying."));

    /// <summary>The Spirit token an Afterlife keyword creates, for token registration.</summary>
    internal static TokenDefinitionSpec? AfterlifeToken(CardDefinition definition) =>
        definition.OracleText.Contains("Afterlife ", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => Afterlife().IsMatch(line.Trim())) ? AfterlifeSpirit.Value : null;

    private static readonly string[] LandfallHeads =
    [
        "Whenever a land enters the battlefield under your control, ", "Whenever a land you control enters, ",
        "Whenever land enters the battlefield under your control, ",
        "Whenever a land enters under your control, ",
    ];

    private static readonly string[] OpponentLandfallHeads =
    [
        "Whenever a land enters the battlefield under an opponent's control, ", "Whenever a land an opponent controls enters, ",
        "Whenever a land enters under an opponent's control, ",
    ];

    internal static bool SupportsOpponentLandfall(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLandEntersBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Conditions: [OpponentLandfallCondition] }
        && OpponentLandfallHeads.FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);

    internal static bool SupportsLandfall(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLandEntersBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Conditions.Count: 0 }
        && LandfallHeads.FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    internal static bool SupportsDrawTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Conditions.Count: 0 }
        && (ability.Text.StartsWith(DrawHead, StringComparison.Ordinal) ? DrawHead
            : ability.Text.StartsWith(DrawHeadTypo, StringComparison.Ordinal) ? DrawHeadTypo : null) is { } head
        && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
        // Emblem form ("Whenever a player draws a card, ..." collected from the command zone).
        || ability is { Trigger: TriggerType.OnCardDrawn, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Conditions.Count: 0 }
        && ability.Text.StartsWith(AnyDrawHead, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[AnyDrawHead.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    private static IReadOnlyList<IEffect>? Body(XmageCard card, string body, bool deathLki = false)
    {
        // A keyword action followed by its reminder ("bolster 1 (Choose ...)") loses the reminder without
        // leaving a final period; the clause readers require the terminated sentence.
        var sentence = body.Trim();
        if (sentence.Length > 0 && char.IsLetterOrDigit(sentence[^1])) sentence += ".";
        return ExactTriggerBody.Read(sentence, card.Name, deathLki) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects) ? effects
            // A single-target body travels as one carrier; Read expands it into the ability's target, or refuses the ability.
            : TargetedTriggerBody.Read(sentence, card.Name, another: true) is { } targeted ? [targeted] : null;
    }
}

/// <summary>"Whenever you gain life for the first time each turn": the gain-event count on the player's resources is 1.</summary>
internal sealed class FirstLifeGainCondition : ICondition
{
    public bool IsMet(EffectContext context) =>
        context.State.Player(context.Controller).Resources[InterveningIfGate.LifeGainEventsKey] == 1;
    public string Describe() => "you gained life for the first time this turn";
}

/// <summary>"Whenever you lose life for the first time each turn": the loss-event count on the player's resources is 1.</summary>
internal sealed class FirstLifeLossCondition : ICondition
{
    public bool IsMet(EffectContext context) =>
        context.State.Player(context.Controller).Resources[InterveningIfGate.LifeLostEventsKey] == 1;
    public string Describe() => "you lost life for the first time this turn";
}

/// <summary>Marks the "second card each turn" draw trigger; MagicRules counts the draws.</summary>
/// <summary>Marks "an opponent draws their second card each turn"; the drawer is the event's player.</summary>
internal sealed class OpponentSecondDrawCondition : ICondition, IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "an opponent drew their second card this turn";
}

internal sealed class SecondDrawCondition : ICondition
{
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "you drew your second card this turn";
}

/// <summary>Marks an opponent's landfall: collected for the opponents of the land's controller (MagicRules.CollectLandEntryTriggers).</summary>
internal sealed class OpponentLandfallCondition : ICondition, IEventPlayerCondition
{
    internal static readonly OpponentLandfallCondition Instance = new();
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "a land entered the battlefield under an opponent's control";
}
