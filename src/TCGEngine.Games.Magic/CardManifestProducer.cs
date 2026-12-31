// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Producer A: reads a card's printed rules text and emits a behavior manifest, for the identities
/// whose WHOLE text decomposes into sentences the registry binds.
/// </summary>
/// <remarks>
/// <para>
/// This is the interpreter demoted from executor to producer (architecture plan D2): the value it
/// produces is data, checked by the validator and shipped in a file, not a live parse at load
/// time. It replaces the interpreter's reading for an identity only when it can account for every
/// ability block of the printed text - a card with one unreadable line stays the interpreter's
/// card entirely, because a manifest that covers half a sentence is the R-6 failure this
/// repository made a discipline out of refusing.
/// </para>
/// <para>
/// The sentence forms below were chosen from the measured B3 clause families (the
/// destroy/return/exile/counter/damage/cantrip mass, audit report §2.3) and from what
/// <see cref="CardManifestVocabulary"/> binds. The semantics are the library's, not a private
/// reading: each sentence compiles to the same effect classes and the same current-characteristics
/// predicates the hand-written families use, so a produced manifest and the interpreter's lambda
/// for the same sentence answer target legality identically, face-down permanents included
/// (CR 707.7).
/// </para>
/// <para>
/// Rejection is the common path and it is counted, not hidden: printings whose text disagrees,
/// sentences with a word the composer cannot answer (up to, may, with power, snow, unless, X), and
/// anything a guard cannot prove uniform across the identity's printings. Those rows keep the
/// interpreter's reading and stay visible in the unread telemetry.
/// </para>
/// </remarks>
public static partial class CardManifestProducer
{
    /// <summary>One produced manifest plus the exact text blocks it claims to cover - the pair the
    /// validator cross-checks (an ability that covers no printed line is invented behavior).</summary>
    public sealed record Product(CardManifest Manifest, IReadOnlyList<string> Blocks);

    /// <summary>The run's outcome, in the order the catalogue presented the identities.</summary>
    public sealed class Report
    {
        public int IdentitiesSeen { get; internal set; }
        public List<Product> Produced { get; } = [];
        public Dictionary<string, int> RejectedByReason { get; } = new(StringComparer.Ordinal);
        public List<(string Name, string Reason)> Rejects { get; } = [];

        internal void Reject(string name, string reason)
        {
            RejectedByReason[reason] = RejectedByReason.GetValueOrDefault(reason) + 1;
            if (Rejects.Count < 500)
                Rejects.Add((name, reason));
        }

        /// <summary>Names that were already on disk before this run - the manual and certified rows
        /// a producer must never overwrite.</summary>
        public int SkippedExisting { get; internal set; }
    }

    /// <summary>
    /// Runs the grammar over the catalogue rows.
    /// </summary>
    /// <param name="rows">Every printing; identities are built by grouping on the card name.</param>
    /// <param name="existingSlugs">Slugs already claimed on disk (hand-written manifests); those
    /// identities are skipped, not overwritten.</param>
    public static Report Produce(IReadOnlyList<XmageCard> rows, IReadOnlySet<string>? existingSlugs = null)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var report = new Report();

        // The same custom-set exclusion XmageCatalogLoader applies before a card ever reaches a
        // manifest: a Star Wars row that disagrees with the official printings must not veto the
        // identity, because no match will ever see that row.
        var official = rows
            .Where(card => !string.Equals(card.SetName, "Star Wars", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(card.SetName, "SWS", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var group in official.GroupBy(card => card.Name, StringComparer.Ordinal))
        {
            var name = group.Key;
            report.IdentitiesSeen++;

            if (existingSlugs is not null && existingSlugs.Contains(XmageCard.Slug(name)))
            {
                report.SkippedExisting++;
                continue;
            }

            if (ProduceIdentity(group.ToList(), out var product, out var reason))
                report.Produced.Add(product!);
            else
                report.Reject(name, reason!);
        }

        return report;
    }

    private static bool ProduceIdentity(
        IReadOnlyList<XmageCard> printings,
        out Product? product,
        out string? reason)
    {
        product = null;
        reason = null;

        // One identity, one behavior (architecture plan §1.2). The catalogue keeps PRINTED text per
        // set, so a name with an errata or a template change prints two texts across its rows. A
        // name-keyed manifest would serve both from one artifact - "one card, two rules" is the
        // failure the plan names. The plan's release valve is forPrintings: the manifest is emitted
        // for the majority text family and lists exactly the rows it was read from; the minority
        // rows resolve to no manifest (CardManifestLoader.Resolve) and keep the interpreter path,
        // which reads their text per row. The claim is only honest if the listed rows really share
        // the read text - the audit below compiles against exactly these rows, and the validator
        // re-checks the list against the catalogue.
        var families = printings
            .GroupBy(p => p.OracleText.Trim(), StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        var included = families[0].ToList();
        var text = families[0].Key;
        var forPrintings = families.Count == 1
            ? null
            : included.Select(p => p.Id).ToArray();

        if (text.Length == 0)
        {
            reason = "no rules text";
            return false;
        }

        // A spell ability only exists while the timing rules agree: every serving printing must be
        // a spell if the block is one, and never a spell if it is not. A name printed both as an
        // instant and as, say, a creature (the DFCS and their frames) would cast on one row and
        // enter as a permanent on another, under one manifest.
        var spellness = included.Select(IsInstantOrSorcery).Distinct().ToList();
        if (spellness.Count != 1)
        {
            reason = "spell timing varies across printings";
            return false;
        }

        var isSpellIdentity = spellness[0];
        var blocks = XmageCardText.SplitAbilities(text);
        if (blocks.Count == 0)
        {
            reason = "no ability blocks";
            return false;
        }

        // Which keyword blocks need no ability at all: the catalogue loader honours the
        // interpreter's keyword pass onto the card DEFINITION before any manifest is consulted, so
        // a manifested "Flying" is as real as an interpreted one. The set is taken from the
        // interpreter itself - running it, not copying its keyword list - because a copied list
        // drifts and a manifest that trusts a drifted list ships a dead keyword as a covered one.
        var honoured = new HashSet<string>(OracleInterpreter.Read(included[0]).Keywords, StringComparer.OrdinalIgnoreCase);
        foreach (var printing in included)
            honoured.IntersectWith(OracleInterpreter.Read(printing).Keywords);

        var abilities = new List<ManifestAbility>();
        var coveredKeywords = new List<string>();
        var sawSpell = false;
        var sawActivated = false;
        var triggerEvents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var block in blocks)
        {
            if (!block.Contains(':') && IsKeywordBlock(block, honoured))
            {
                coveredKeywords.Add(block);
                continue;
            }

            ManifestAbility? ability;
            if (TriggerBlock().Match(block) is { Success: true } trigger)
            {
                if (!triggerEvents.Add(nameof(TriggerType.OnEnterBattlefield)))
                {
                    // Two abilities with one event share the registry's one id per event; a second
                    // ETB trigger would be an ability the trigger engine can collect but a player
                    // cannot see separately. Until ids carry an index, refuse the card.
                    reason = "more than one enter-the-battlefield trigger";
                    return false;
                }
                ability = ReadTrigger(trigger, printings[0].Name, block, ref reason);
            }
            else if (block.Contains(':'))
            {
                if (sawActivated)
                {
                    // The registry's activated abilities carry one id per card; two of them would
                    // collide, and a second ":activated" would be an ability a player cannot select
                    // separately. Until the id carries an index, an identity with two activations
                    // stays the interpreter's.
                    reason = "more than one activated ability";
                    return false;
                }
                ability = ReadActivated(block, printings[0].Name, ref reason);
                if (ability is not null)
                    sawActivated = true;
            }
            else if (isSpellIdentity)
            {
                if (sawSpell)
                {
                    reason = "more than one spell block";
                    return false;
                }
                ability = ReadSpellBlock(block, ref reason);
                if (ability is not null)
                    sawSpell = true;
            }
            else
            {
                reason = $"unrecognized block: {Summarize(block)}";
                return false;
            }

            if (ability is null)
                return false;
            abilities.Add(ability with { Covers = block });
        }

        // A manifest with no abilities is not a smaller card - the loader rejects it, and for good
        // reason: an identity whose whole text is keywords is already served by the definition
        // without any manifest, and claiming a manifest file for it would move it OFF the
        // interpreter path for nothing. Such identities are refused, so they stay interpreted.
        if (abilities.Count == 0)
        {
            reason = "only keyword coverage; nothing to manifest";
            return false;
        }

        // The whole manifest must compile against EVERY serving printing - the registry refuses any
        // name it has not bound, and a manifest that fails to build on a serving row would serve the
        // interpreter on that row while serving itself on another: one card, two behaviors. With
        // forPrintings the serving set is exactly the listed rows, which is what `included` is.
        var registry = new CardManifestRegistry();
        var manifest = new CardManifest
        {
            Name = printings[0].Name,
            Source = new ManifestSource { Producer = "interpreter", Certified = "telemetry" },
            Abilities = abilities,
            ForPrintings = forPrintings,
            DefinitionKeywords = coveredKeywords.Count > 0 ? coveredKeywords : null,
        };

        foreach (var printing in included)
        {
            if (registry.Build(manifest, XmageCardText.ToDefinition(printing, "producer-check"), out var gap) is null)
            {
                reason = $"registry gap: {gap}";
                return false;
            }
        }

        product = new Product(manifest, blocks);
        return true;
    }

    private static bool IsInstantOrSorcery(XmageCard card) =>
        card.Types.Any(t => t.Equals(MagicCardTypes.Instant, StringComparison.OrdinalIgnoreCase))
        || card.Types.Any(t => t.Equals(MagicCardTypes.Sorcery, StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------------------------------------
    // Blocks
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// "When/Whenever &lt;own name&gt; enters the battlefield, &lt;body&gt;." - the ETB mass of B5/B6.
    /// A trigger that names another permanent ("When another creature enters...") needs object
    /// binding the trigger model does not carry yet, so the name equality is required here, at the
    /// grammar, not approximated later.
    /// </summary>
    [GeneratedRegex(
        @"^(?<kind>When|Whenever) (?<name>.+) enters the battlefield, (?<body>.+)\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TriggerBlock();

    private static ManifestAbility? ReadTrigger(
        Match trigger, string cardName, string block, ref string? reason)
    {
        if (!trigger.Groups["name"].Value.Trim().Equals(cardName, StringComparison.OrdinalIgnoreCase))
        {
            reason = "trigger references another permanent";
            return null;
        }

        if (!ReadBody(trigger.Groups["body"].Value + ".", cardName, out var targets, out var effects, out var tailReason))
        {
            reason = tailReason;
            return null;
        }

        _ = block;
        return new ManifestAbility
        {
            Kind = "triggered",
            Trigger = new ManifestTrigger { Event = nameof(TriggerType.OnEnterBattlefield) },
            Targets = targets,
            Effects = effects,
        };
    }

    private static ManifestAbility? ReadActivated(string block, string cardName, ref string? reason)
    {
        var colon = block.IndexOf(':');
        var costText = block[..colon];
        var bodyText = block[(colon + 1)..].Trim();

        if (ReadCostBlock(costText, cardName) is not { Count: > 0 } costs)
        {
            reason = $"unreadable cost block: {Summarize(costText)}";
            return null;
        }

        if (!ReadBody(bodyText, cardName, out var targets, out var effects, out var tailReason))
        {
            reason = tailReason;
            return null;
        }

        return new ManifestAbility
        {
            Kind = "activated",
            Costs = costs,
            Targets = targets,
            Effects = effects,
        };
    }

    private static ManifestAbility? ReadSpellBlock(string block, ref string? reason)
    {
        if (!ReadBody(block, cardName: null, out var targets, out var effects, out var why, isSpell: true))
        {
            reason = why;
            return null;
        }

        return new ManifestAbility { Kind = "spell", Targets = targets, Effects = effects };
    }

    // ---------------------------------------------------------------------------------------------
    // Sentences
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads "MAIN. TAIL. TAIL." as one ability: a main verb sentence plus the tails the vocabulary
    /// carries. A sentence that is not the main form or a known tail rejects the whole card - this
    /// is the R-6 invariant in the producer's own words.
    /// </summary>
    private static bool ReadBody(
        string body,
        string? cardName,
        out IReadOnlyList<ManifestTarget> targets,
        out IReadOnlyList<ManifestEffect> effects,
        out string? reason,
        bool isSpell = false)
    {
        targets = Array.Empty<ManifestTarget>();
        effects = Array.Empty<ManifestEffect>();
        reason = null;

        var sentences = SplitSentences(body);
        if (sentences.Count == 0)
        {
            reason = "empty ability body";
            return false;
        }

        var collectedEffects = new List<ManifestEffect>();
        var collectedTargets = new List<ManifestTarget>();
        var mainSeen = false;
        string? mainVerb = null;

        foreach (var sentence in sentences)
        {
            if (!mainSeen)
            {
                if (!ReadMain(sentence, cardName, collectedTargets, collectedEffects, out mainVerb, out var mainReason))
                {
                    reason = mainReason;
                    return false;
                }
                mainSeen = true;
                continue;
            }

            if (!ReadTail(sentence, mainVerb, collectedEffects, out var tailReason))
            {
                reason = tailReason;
                return false;
            }
        }

        _ = isSpell;
        targets = collectedTargets;
        effects = collectedEffects;
        return true;
    }

    [GeneratedRegex(@"(?<=\.)(?:\s+)(?=[A-Z(])", RegexOptions.CultureInvariant)]
    private static partial Regex SentenceBoundary();

    private static IReadOnlyList<string> SplitSentences(string text) =>
        SentenceBoundary().Split(text.Trim())
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToArray();

    private static bool ReadMain(
        string sentence,
        string? cardName,
        List<ManifestTarget> targets,
        List<ManifestEffect> effects,
        out string? verb,
        out string? reason)
    {
        verb = null;
        reason = null;

        // The words the composer has no leaf for, in any position. Cheap and total: "up to" and
        // "may" change which choices are legal (CR 118.4), "unless" is a replacement, "with power"
        // names a numeric filter, "snow" a supertype, "an additional"/"You may cast" alternate
        // costs. None of them exist in the vocabulary, and a sentence carrying one of them is not
        // the sentence the vocabulary binds.
        //
        // The two controller clauses the grammar DOES read are lifted before the check, because
        // "opponent" is itself a refusing word - a sentence that says only "an opponent controls"
        // says nothing the composer cannot answer, and a sentence that says it anywhere else than
        // as the proven suffix still trips the check on the residue.
        if (RefusingWords().IsMatch(StripKnownControllerClause(sentence)))
        {
            reason = $"refusing word: {Summarize(sentence)}";
            return false;
        }

        if (DestroyText().Match(sentence) is { Success: true } destroy)
        {
            if (!ReadTargetSubject(destroy.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("destroy-target"));
            verb = "destroy";
            return true;
        }

        if (ExileText().Match(sentence) is { Success: true } exile)
        {
            if (!ReadTargetSubject(exile.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("exile-target"));
            verb = "exile";
            return true;
        }

        if (ReturnText().Match(sentence) is { Success: true } bounce)
        {
            if (!ReadTargetSubject(bounce.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);

            // "to its owner's hand" and "to its controller's hand" are different cards the moment a
            // permanent is controlled by someone other than its owner; the engine's executor
            // carries the distinction as a flag, so the wording that printed it sets the flag.
            effects.Add(bounce.Groups["controller"].Success
                ? Effect("return-to-hand", ("to-controller", true))
                : Effect("return-to-hand"));
            verb = "return";
            return true;
        }

        if (CounterText().Match(sentence) is { Success: true } counter)
        {
            var qualifier = counter.Groups["q"].Value.Trim();
            var filter = qualifier.ToLowerInvariant() switch
            {
                "" => null,
                "creature" => Node("is-a", new[] { "creature" }),
                "noncreature" => NotNode(Node("is-a", new[] { "creature" })),
                _ => null,
            };

            if (qualifier.Length > 0 && filter is null)
            {
                reason = $"counter qualifier: {Summarize(sentence)}";
                return false;
            }

            targets.Add(new ManifestTarget { Zone = "stack", Controller = "any", Count = 1, Filter = filter });
            effects.Add(Effect("counter-spell"));
            verb = "counter";
            return true;
        }

        if (DamageText().Match(sentence) is { Success: true } damage)
        {
            if (!int.TryParse(damage.Groups["n"].Value, out var amount) || amount <= 0)
            {
                reason = $"damage amount: {Summarize(sentence)}";
                return false;
            }

            if (!ReadTargetSubject(damage.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("damage-target", ("amount", amount)));
            verb = "damage";
            return true;
        }

        if (DrawText().Match(sentence) is { Success: true } draw)
        {
            if (NumberWord(draw.Groups["n"].Value) is not { } count)
            {
                reason = $"draw count: {Summarize(sentence)}";
                return false;
            }
            effects.Add(Effect("draw", ("amount", count)));
            verb = "draw";
            return true;
        }

        if (GainLifeText().Match(sentence) is { Success: true } life)
        {
            if (!int.TryParse(life.Groups["n"].Value, out var amount) || amount <= 0)
            {
                reason = $"life amount: {Summarize(sentence)}";
                return false;
            }
            effects.Add(Effect("gain-life", ("amount", amount)));
            verb = "gain";
            return true;
        }

        if (cardName is not null && SelfPumpText(cardName).Match(sentence) is { Success: true } pump)
        {
            if (!int.TryParse(pump.Groups["p"].Value, out var power)
                || !int.TryParse(pump.Groups["t"].Value, out var toughness)
                || (power == 0 && toughness == 0))
            {
                reason = $"pump numbers: {Summarize(sentence)}";
                return false;
            }
            effects.Add(Effect("pump-self", ("power", power), ("toughness", toughness)));
            verb = "pump";
            return true;
        }

        // "Target creature gets +3/+3 until end of turn." - Giant Growth and its whole family. The
        // SELF pump above modifies the ability's source; this one modifies a TARGET, which is a
        // different executor (ModifyStatsEffect reads ctx.TargetOrNull) and a different card.
        // The duration is not decoration: ModifyStatsEffect expires the modifier exactly when
        // DurationText is "until end of turn", so the grammar admits ONLY that boundary - "until
        // end of turn." is the whole printed tail, and "until end of next turn" / "for as long as"
        // fall to the refusal because the duration argument would lie. Signs are required, as on
        // the card: "+2/+2", "+2/-1", "-1/-1"; a bare "3/3" is not "gets" wording.
        if (TargetPumpText().Match(sentence) is { Success: true } targetPump)
        {
            if (!int.TryParse(targetPump.Groups["p"].Value, out var power)
                || !int.TryParse(targetPump.Groups["t"].Value, out var toughness)
                || (power == 0 && toughness == 0))
            {
                reason = $"pump numbers: {Summarize(sentence)}";
                return false;
            }
            if (!ReadTargetSubject(targetPump.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("pump-target",
                ("power", power), ("toughness", toughness), ("duration", "until end of turn")));
            verb = "pump";
            return true;
        }

        // "Tap target creature." / "Untap target permanent." - the tap as an EFFECT, not a cost
        // (the tap as a cost is the cost block above; this is the verb in the body). The two
        // executors exist and treat "another" inside the effect, so the grammar keeps "another" as
        // the refusing word it already is and binds only the plain form; an "Untap another target
        // creature" identity stays the interpreter's until the flag path is wired end to end.
        if (TapTargetText().Match(sentence) is { Success: true } tapEffect)
        {
            if (!ReadTargetSubject(tapEffect.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("tap-target"));
            verb = "tap";
            return true;
        }

        if (UntapTargetText().Match(sentence) is { Success: true } untapEffect)
        {
            if (!ReadTargetSubject(untapEffect.Groups["subj"].Value, out var target, out reason))
                return false;
            targets.Add(target);
            effects.Add(Effect("untap-target"));
            verb = "untap";
            return true;
        }

        reason = $"unrecognized sentence: {Summarize(sentence)}";
        return false;
    }

    private static bool ReadTail(
        string sentence, string? mainVerb, List<ManifestEffect> effects, out string? reason)
    {
        // Each tail mutates the main effect it was printed with, or adds a trailing executor. The
        // pairing is checked, not assumed: "It can't be regenerated." after an exile is a card the
        // grammar did not read, because exile does not have a regeneration clause to flag.
        reason = null;

        if (RegenerateTail().IsMatch(sentence))
        {
            if (mainVerb != "destroy")
            {
                reason = $"regenerate tail without destroy: {Summarize(sentence)}";
                return false;
            }
            effects[^1] = Effect("destroy-target", ("no-regenerate", true));
            return true;
        }

        if (CannotPreventTail().IsMatch(sentence))
        {
            if (mainVerb != "damage" || effects[^1].Kind != "damage-target")
            {
                reason = $"prevention tail without damage: {Summarize(sentence)}";
                return false;
            }
            effects[^1] = Effect("damage-target",
                ("amount", effects[^1].Args!["amount"].GetInt32()),
                ("cannot-be-prevented", true));
            return true;
        }

        if (GainLifeText().Match(sentence) is { Success: true } life)
        {
            if (!int.TryParse(life.Groups["n"].Value, out var amount) || amount <= 0)
            {
                reason = $"gain tail amount: {Summarize(sentence)}";
                return false;
            }
            effects.Add(Effect("gain-life", ("amount", amount)));
            return true;
        }

        if (DrawText().Match(sentence) is { Success: true } draw)
        {
            if (NumberWord(draw.Groups["n"].Value) is not { } count)
            {
                reason = $"draw tail count: {Summarize(sentence)}";
                return false;
            }
            effects.Add(Effect("draw", ("amount", count)));
            return true;
        }

        reason = $"unrecognized tail: {Summarize(sentence)}";
        return false;
    }

    // ---------------------------------------------------------------------------------------------
    // Subjects
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads "nonartifact, nonblack creature" / "nonblack creature you control" /
    /// "artifact or land" into a composed filter plus its controller restriction. Restriction words
    /// map onto leaves; a word the composer has no leaf for refuses the card rather than dropping
    /// the condition - a filter that quietly loses "nonblack" is a card that targets black
    /// creatures, the exact fail-open the registry header refuses.
    /// </summary>
    private static bool ReadTargetSubject(string subject, out ManifestTarget target, out string? reason)
    {
        target = new ManifestTarget();
        reason = null;

        subject = subject.Trim();
        if (subject.EndsWith(".", StringComparison.Ordinal))
            subject = subject[..^1].Trim();

        // Controller phrases come off first; they answer TargetController, not a predicate.
        var controller = "any";
        var lower = subject.ToLowerInvariant();
        if (lower.EndsWith(" you control", StringComparison.Ordinal))
        {
            controller = "you";
            subject = subject[..^" you control".Length].Trim();
        }
        else if (lower.EndsWith(" an opponent controls", StringComparison.Ordinal))
        {
            controller = "opponent";
            subject = subject[..^" an opponent controls".Length].Trim();
        }
        else if (lower.EndsWith(" opponent controls", StringComparison.Ordinal))
        {
            controller = "opponent";
            subject = subject[..^" opponent controls".Length].Trim();
        }
        else if (lower.Contains("you control") || lower.Contains("controls") || lower.Contains("controller"))
        {
            // A controller clause in any shape the tail form does not cover ("that you control",
            // "you control and") - grammar not proven; refuse rather than read an ownership clause
            // as prose.
            reason = $"controller clause: {Summarize(subject)}";
            return false;
        }

        // Nouns are the trailing base-type words, with the printed union form "artifact or land"
        // read right to left. "permanent" and "player" are not base types here: a filter over every
        // object and a player arrow are different bindings ("target creature or player" is the old
        // wording of any-target), so the walk stops at anything that is not a base noun and the
        // head it leaves behind is refused by the strict restriction parser below.
        var tokens = subject.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var nouns = new List<string>();
        var cursor = tokens.Length;
        while (cursor > 0)
        {
            if (!IsBaseTypeWord(TrimPlural(tokens[cursor - 1]), out var baseType))
                break;
            nouns.Insert(0, baseType!);
            cursor--;
            if (cursor > 0 && tokens[cursor - 1] is "or" or "and")
                cursor--;
        }

        if (nouns.Count == 0)
        {
            reason = $"no known noun: {Summarize(subject)}";
            return false;
        }

        var leaves = new List<ManifestPredicate>();

        if (nouns.Count == 1)
            leaves.Add(Node("is-a", nouns));
        else
            leaves.Add(new ManifestPredicate
            {
                Any = nouns.Select(noun => Node("is-a", new[] { noun })).ToArray(),
            });

        var restrictionText = string.Join(' ', tokens[..cursor]);
        if (restrictionText.Trim().Length > 0)
        {
            var pieces = restrictionText
                .Split([", ", " and ", ","], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var piece in pieces)
            {
                var pieceLower = piece.ToLowerInvariant();
                switch (pieceLower)
                {
                    case "nonartifact":
                        leaves.Add(NotNode(Node("is-a", new[] { "artifact" })));
                        continue;
                    case "noncreature":
                        leaves.Add(NotNode(Node("is-a", new[] { "creature" })));
                        continue;
                    case "nonenchantment":
                        leaves.Add(NotNode(Node("is-a", new[] { "enchantment" })));
                        continue;
                    case "nonland":
                        leaves.Add(NotNode(Node("is-a", new[] { "land" })));
                        continue;
                    case "nonplaneswalker":
                        leaves.Add(NotNode(Node("is-a", new[] { "planeswalker" })));
                        continue;
                }

                if (NegativeColor(pieceLower) is { } nonColor)
                {
                    leaves.Add(NotNode(Node("is-color", new[] { nonColor })));
                    continue;
                }
                if (PositiveColor(pieceLower) is { } color)
                {
                    leaves.Add(Node("is-color", new[] { color }));
                    continue;
                }

                // Subtype words. Oracle prints them capitalised ("Human creature", "non-Elf
                // creature"); the registry binds creature subtypes only, so a subtype word outside
                // a creature noun is refused rather than answered through the creature word list
                // for a noncreature subject.
                if (nouns.Contains("creature"))
                {
                    if (pieceLower.StartsWith("non-", StringComparison.Ordinal) && pieceLower.Length > 4)
                    {
                        var subtype = Capitalize(pieceLower[4..]);
                        if (IsPlausibleSubtypeWord(subtype))
                        {
                            leaves.Add(NotNode(Node("is-subtype", new[] { subtype })));
                            continue;
                        }
                    }
                    else if (piece.Length >= 3 && char.IsUpper(piece[0]) && char.IsLower(piece[1])
                             && piece.All(c => char.IsLetter(c)))
                    {
                        leaves.Add(Node("is-subtype", new[] { piece }));
                        continue;
                    }
                }

                reason = $"restriction word: {Summarize(restrictionText)}";
                return false;
            }
        }

        target = new ManifestTarget
        {
            Object = "permanent",
            Zone = "battlefield",
            Controller = controller,
            Count = 1,
            Filter = leaves.Count == 1 ? leaves[0] : new ManifestPredicate { All = leaves },
        };
        return true;
    }

    // ---------------------------------------------------------------------------------------------
    // Costs
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// The activation cost block, mirrored from <c>OracleInterpreter.ReadCostBlock</c>: mana pips
    /// (generic and coloured), one tap, one life payment, a self-sacrifice. A token the mirror does
    /// not answer refuses the card; no cost is ever dropped, because a dropped cost prints a card
    /// strictly better than the real one.
    /// </summary>
    private static List<ManifestCost>? ReadCostBlock(string costText, string cardName)
    {
        var costs = new List<ManifestCost>();

        var text = costText.Trim();
        var mana = ActivationMana().Match(text);
        if (mana.Success)
        {
            var generic = 0;
            var colors = new List<string>();

            // The repeated group retains every pip in Captures; Value alone is only the last pip.
            foreach (Capture symbol in mana.Groups["generic"].Captures)
            {
                var value = symbol.Value[1..^1];
                if (value.Length == 1 && "WUBRGC".Contains(char.ToUpperInvariant(value[0])))
                {
                    // {C} requires colorless mana; generic mana can be paid with any color.
                    // The manifest cost compiler cannot represent this distinction yet.
                    if (char.ToUpperInvariant(value[0]) == 'C')
                        return null;
                    colors.Add(char.ToUpperInvariant(value[0]).ToString());
                }
                else if (int.TryParse(value, out var amount) && amount >= 0 && amount <= int.MaxValue - generic)
                    generic += amount;
                else
                    return null; // unsupported symbol or unrepresentable generic sum
            }
            // The engine's payment contract stores generic plus coloured pips in an Int32.
            if (generic > int.MaxValue - colors.Count)
                return null;
            if (generic > 0 || colors.Count > 0)
                costs.Add(new ManifestCost
                {
                    Kind = "mana",
                    Amount = generic,
                    Colors = colors.Count > 0 ? colors : null,
                });
            text = mana.Groups["rest"].Value;
        }

        // No early bail on a leading "{...}": {T} and any symbol the mana reader passed over is
        // caught by the residue check below, which is the only complete one. An early check here
        // was measured rejecting every plain "{T}: ..." activation (829 identity rejects) because
        // the tap pip it never got to read already looked like an unconsumed symbol.
        var taps = TapPip().Matches(text);
        if (taps.Count > 1)
            return null;
        if (taps.Count == 1)
        {
            costs.Add(new ManifestCost { Kind = "tap" });
            text = TapPip().Replace(text, " ");
        }

        var life = PayLife().Match(text);
        if (life.Success)
        {
            if (!int.TryParse(life.Groups["count"].Value, out var paid) || paid <= 0)
                return null;
            costs.Add(new ManifestCost { Kind = "life", Amount = paid });
            text = PayLife().Replace(text, " ");
        }

        var sacrifice = SacrificeSource().Match(text);
        if (sacrifice.Success)
        {
            var subject = sacrifice.Groups["subject"].Value.Trim().ToLowerInvariant();
            if (subject is not ("this creature" or "this land" or "this permanent" or "this artifact"
                    or "this enchantment")
                && !subject.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                return null; // sacrificing something other than the source is a different cost
            costs.Add(new ManifestCost { Kind = "sacrifice-self" });
            text = SacrificeSource().Replace(text, " ");
        }

        if (text.Any(c => !char.IsWhiteSpace(c) && c != ','))
            return null; // residue after the recognized costs - an unread cost, refuse the card

        return costs.Count > 0 ? costs : null;
    }

    // ---------------------------------------------------------------------------------------------
    // Patterns and helpers
    // ---------------------------------------------------------------------------------------------

    [GeneratedRegex(@"^Destroy target (?<subj>.+?)\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DestroyText();

    /// <summary>
    /// True when the block is nothing but printed keywords that the ENGINE carries on the card
    /// definition ("Flying", "Defender (This creature can't attack.)", "Flying, vigilance"). A
    /// reminder parenthetical is not rules text; anything with a period, a colon, or a word the
    /// honoured set does not contain is not a keyword block. The honoured set comes from running
    /// the interpreter over the serving printings, so a keyword the engine ignores can never be
    /// "covered" by this path - it falls through to the refusal, which is where an unimplemented
    /// keyword belongs.
    /// </summary>
    private static bool IsKeywordBlock(string block, HashSet<string> honoured)
    {
        if (block.Contains(':') || block.Contains('.'))
            return false;
        var stripped = ReminderText().Replace(block, " ");
        if (!stripped.Trim().All(c => char.IsLetter(c) || char.IsWhiteSpace(c) || c == ','))
            return false;
        var parts = stripped.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;
        return parts.All(part => KeywordWord().IsMatch(part) && honoured.Contains(part));
    }

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex ReminderText();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z ]*$")]
    private static partial Regex KeywordWord();

    [GeneratedRegex(@"^Exile target (?<subj>.+?)\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExileText();

    [GeneratedRegex(@"^Return target (?<subj>.+?) to its (?<controller>controller's|owner's) hand\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReturnText();

    [GeneratedRegex(@"^Counter target (?<q>creature |noncreature )?spell\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CounterText();

    [GeneratedRegex(@"^Deal (?<n>\d+) damage to target (?<subj>.+?)\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DamageText();

    [GeneratedRegex(@"^Draw (?<n>a|one|two|three|four|five|[1-9]) cards?\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawText();

    [GeneratedRegex(@"^You gain (?<n>\d+) life\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GainLifeText();

    [GeneratedRegex(@"^It can't be regenerated\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegenerateTail();

    [GeneratedRegex(@"^This damage can't be prevented\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotPreventTail();

    [GeneratedRegex(@"^(?<generic>\{[0-9]+\}|\{[WUBRGC]\})*(?<rest>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex ActivationMana();

    [GeneratedRegex(@"\{(?:T|tap)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TapPip();

    [GeneratedRegex(@"Pay (?<count>\d+) life", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PayLife();

    [GeneratedRegex(@"Sacrifice (?<subject>[^,]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeSource();

    /// <summary>
    /// Words no sentence containing them may be trusted to mean what the vocabulary binds: a
    /// refusal list checked before any pattern, so a partial read ("Destroy target up to one
    /// creature" would match the destroy pattern AND silently lose its "up to") is impossible by
    /// construction rather than by pattern hygiene.
    /// </summary>
    [GeneratedRegex(
        @"\bup to\b|\bmay\b|\bunless\b|\bsnow\b|\bnonbasic\b|\banother\b|\bother\b|\badditional\b|\bif\b|\bthat\b|\bwith\b|\beach\b|\bplayer\b|\bopponent\b|\bpermanent\b|\bsacrific\w*\b|\bdiscard\w*\b|\bwhilst\b|\{X\}|\bx\b|\buntil\b(?!\send\sof\sturn\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RefusingWords();

    private static Regex SelfPumpText(string cardName) =>
        new($@"^{Regex.Escape(cardName)} gets \+(?<p>\d+)/\+(?<t>\d+) until end of turn\.$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(
        @"^(?<subj>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPumpText();

    [GeneratedRegex(@"^Tap target (?<subj>.+?)\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TapTargetText();

    [GeneratedRegex(@"^Untap target (?<subj>.+?)\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UntapTargetText();

    private static readonly string[] BaseTypeWords =
        ["creature", "artifacts", "artifact", "enchantments", "enchantment", "lands", "land",
         "planeswalkers", "planeswalker"];

    private static bool IsBaseTypeWord(string word, out string? type)
    {
        word = word.ToLowerInvariant();
        type = word switch
        {
            "creature" => "creature",
            "artifact" or "artifacts" => "artifact",
            "enchantment" or "enchantments" => "enchantment",
            "land" or "lands" => "land",
            "planeswalker" or "planeswalkers" => "planeswalker",
            _ => null,
        };
        return type is not null;
    }

    private static string TrimPlural(string token) =>
        token.EndsWith('s') && token.Length > 3 && !token.EndsWith("ss", StringComparison.Ordinal)
            ? token[..^1]
            : token;

    private static string? NegativeColor(string piece)
    {
        if (!piece.StartsWith("non", StringComparison.Ordinal) || piece.Length <= 3)
            return null;
        var rest = piece[3..];
        return rest.ToLowerInvariant() switch
        {
            "black" => "black", "white" => "white", "blue" => "blue", "red" => "red", "green" => "green",
            _ => null,
        };
    }

    private static string? PositiveColor(string piece) => piece.ToLowerInvariant() switch
    {
        "black" => "black", "white" => "white", "blue" => "blue", "red" => "red", "green" => "green",
        _ => null,
    };

    private static bool IsPlausibleSubtypeWord(string word) =>
        word.Length >= 3 && char.IsUpper(word[0]) && word.All(c => char.IsLetter(c) || c == '-');

    private static string Capitalize(string word) =>
        word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();

    private static int? NumberWord(string value) => value.ToLowerInvariant() switch
    {
        "a" or "one" => 1,
        "two" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        "six" => 6,
        "seven" => 7,
        "eight" => 8,
        _ => int.TryParse(value, out var n) && n > 0 ? n : null,
    };

    private static ManifestPredicate Node(string leafName, IEnumerable<string> values)
    {
        var list = values.ToArray();
        return leafName switch
        {
            "is-a" => new ManifestPredicate { IsA = list },
            "is-color" => new ManifestPredicate { IsColor = list },
            "is-subtype" => new ManifestPredicate { IsSubtype = list },
            _ => new ManifestPredicate(), // unreachable through the calls above; empty nodes are gaps
        };
    }

    private static ManifestPredicate NotNode(ManifestPredicate inner) =>
        new() { Not = inner };

    private static ManifestEffect Effect(string kind, params (string Key, object Value)[] args)
    {
        if (args.Length == 0)
            return new ManifestEffect { Kind = kind };

        var map = new Dictionary<string, System.Text.Json.JsonElement>();
        // Serialize, do not interpolate: an interpolated string arg ("duration":"until...") builds
        // invalid JSON the moment an arg is text, and a hand-quoted interpolation is an escape bug
        // waiting in the argument that first contains a quote.
        using var document = System.Text.Json.JsonDocument.Parse(
            "{" + string.Join(",", args.Select(a => $"\"{a.Key}\":{System.Text.Json.JsonSerializer.Serialize(a.Value)}")) + "}");
        foreach (var property in document.RootElement.EnumerateObject())
            map[property.Name] = property.Value.Clone();
        return new ManifestEffect { Kind = kind, Args = map };
    }

    private static string Summarize(string text) =>
        text.Length <= 60 ? text : text[..57] + "...";

    /// <summary>The proven controller suffixes blanked out for the refusing-word probe only.</summary>
    private static string StripKnownControllerClause(string sentence)
    {
        foreach (var clause in new[] { " you control", " an opponent controls", " opponent controls" })
        {
            if (sentence.EndsWith(clause + ".", StringComparison.OrdinalIgnoreCase))
                return sentence[..^(clause.Length + 1)] + ".";
        }
        return sentence;
    }
}
