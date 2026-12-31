// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Loads xmage's card catalogue into a card pool.
///
/// </summary>
/// <remarks>
/// <para>
/// This makes the printed game real: every card xmage knows, with its real cost, its real type line
/// and its real rules text, in a pool a deck list can draw from. What it does not do is make every
/// card <em>work</em> - the ability text is carried, not compiled. That split is deliberate and is
/// the honest state of the project: a catalogue and an engine are separate things, and a pool that
/// held 65,000 pretend-implemented cards would be a lie a player finds out about mid-match.
/// </para>
/// <para>
/// Timing is derived from the type line rather than from a hand-written list, because the type line
/// is the printed fact and a list would have to be maintained against every new creature.
/// </para>
/// </remarks>
public static class XmageCatalogLoader
{
    /// <summary>How many cards one call loads. A log line is printed every so often, not every card.</summary>
    private const int ProgressEvery = 10_000;

    /// <summary>
    /// Adds every card from the parsed catalogue to the pool.
    /// </summary>
    /// <param name="pool">The pool to fill. Left as it was found, so a caller can add its own cards first.</param>
    /// <param name="cards">The parsed catalogue.</param>
    /// <param name="rulesVersion">Stamped on every definition, so a replay knows what it was played with.</param>
    /// <param name="log">Receives progress. Optional, because a server start should not print 65,000 lines.</param>
    /// <returns>How many cards were added.</returns>
    public static int Load(MagicCardPool pool, IReadOnlyList<XmageCard> cards, string rulesVersion, Action<string>? log = null)
        => Load(pool, cards, rulesVersion, log: log, manifests: CardManifestLoader.EmbeddedManifests);

    /// <summary>
    /// Adds every card from the parsed catalogue to a pool.
    /// </summary>
    /// <param name="manifests">
    /// Manifests keyed by identity. Until per-printing semantic evidence is validated, matching
    /// manifests are reported as gaps and the interpreter's reading is retained.
    /// </param>
    public static int Load(
        MagicCardPool pool,
        IReadOnlyList<XmageCard> cards,
        string rulesVersion,
        Action<string>? log,
        IReadOnlyDictionary<string, CardManifest>? manifests)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(cards);

        var report = new Report();
        if (ReferenceEquals(manifests, CardManifestLoader.EmbeddedManifests))
            foreach (var problem in CardManifestLoader.EmbeddedProblems)
                report.ManifestGaps.Add(new CardManifestRegistry.Gap("embedded-resource", problem));
        var added = 0;

        // Split cards printed as separate a/b rows (Dragon's Maze fuse pairs) never synthesize the
        // combined "A // B" card the split readers expect, so the separate-half suppression below
        // would leave both halves uncastable forever: register each half as its own spell instead
        // (fused casts stay with combined-row printings).
        var pairedHalfIds = PairedHalfIds(cards);

        // Reading a text is a pure function of the card and nearly all of the work, so the texts are read on several
        // threads. Registering is not: it stays here, in catalogue order, and the pool is the same as from one thread.
        foreach (var printed in OrderedWork.Run(cards.Count, index => ReadPrinted(pool, cards[index], rulesVersion, pairedHalfIds)))
        {
            if (printed is null)
            {
                report.ExcludedCustomSetCards++;
                continue;
            }

            var (card, timing, read, definition, splitFaces, splitPrograms, ownSpell) = printed;
            if (splitPrograms is not null)
                report.WithSpells++;
            pool.RegisterOrReplace(definition, timing);
            pool.RegisterSplitSpells(definition.Id, splitPrograms);

            // Prepare (CR 722): the inset spell is a separate definition whose copy is cast from exile
            // while the permanent is prepared. Registered only when its program reads; otherwise its
            // lines stay unreadable below.
            string[]? prepareUnreadable = null;
            if (PrepareSpells.Read(definition) is { } prepareSegment)
            {
                var prepareDefinition = PrepareSpells.ToDefinition(definition, prepareSegment);
                pool.RegisterOrReplace(prepareDefinition, timing);
                var prepareProgram = AnnouncedXSpell.ReadInOrder(prepareDefinition, pool.GetManaCost(prepareDefinition));
                if (prepareProgram is not null)
                {
                    pool.RegisterSpell(prepareDefinition.Id, prepareProgram);
                    if (prepareProgram.Targets.Count > 0)
                        pool.WithTargets(prepareDefinition.Id, prepareProgram.Targets.ToArray());
                    pool.RegisterPrepareSpell(definition.Id, prepareDefinition.Id);
                }
                else
                    prepareUnreadable = [.. prepareSegment.Lines];
            }

            // Loyalty is the one printed number a permanent carries as counters rather than as a stat,
            // and it has to be registered here: the rules read the counters when a planeswalker
            // arrives (CR 602.12b) and again when they decide whether it has died (CR 704.5i). A
            // planeswalker whose printed loyalty never reached the pool enters with no counters and is
            // in its owner's graveyard at the first state-based-action check.
            if (card.Loyalty is { } loyalty)
                pool.WithLoyalty(definition.Id, loyalty);
            // Admission is shared with direct callers; a rejected printing retains the interpreter.
            var manifest = CardManifestLoader.Resolve(manifests, card);
            var hadManifest = manifests is not null && manifests.ContainsKey(XmageCard.Slug(card.Name));

            // The printed text becomes runnable abilities here, not at import: a card pool that holds
            // 65,706 cards which all do nothing is a text file with an index. Lands are where this
            // pays off first, because a deck cannot cast anything until it has mana.
            // Manifest abilities and interpreter abilities are alternatives, not cumulative fragments.
            var manifestApplied = false;

            if (EquipmentAttachment.ReadAbility(definition) is { } equip)
                pool.WithAbilities(definition.Id, [equip, .. EquipmentAttachment.ReadQualifiedAbilities(definition)]);

            // A spell needs its own registration, not just an ability on the card: the pool's
            // fallback for a spell it has not read gives it an empty effect, so an unread spell is
            // castable and does nothing. Registering the read one is what makes it work.
            var spell = PermanentSpellText.WithoutAbilityEffects(definition, ownSpell);
            // CR 202.1: a printed cost that is not a run of braced symbols ("{2{B}{B}") has no verified price, so the spell is not offered.
            if (!string.IsNullOrWhiteSpace(card.ManaCost) && !System.Text.RegularExpressions.Regex.IsMatch(card.ManaCost.Trim(), @"^(\{[^{}]+\})+$")) spell = null;
            if (BundledMagicCatalogue.HasSeparateHalf(card.SetName, card.CollectorNumber) && card.OracleText.Trim().Length > 0
                && !pairedHalfIds.Contains(card.Id)
                && !Adventure.IsAdventurer(card.Name, card.Types, card.SetName, card.CollectorNumber)
                && !ModalDoubleFaced.IsFace(card.Name, card.SetName, card.CollectorNumber)
                && !Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber)) spell = null;
            // CR 715: the Adventure half printed on the same card is a second, separately castable program.
            if (Adventure.FaceOf(definition) is { } adventureFace && Adventure.ProgramOf(adventureFace, pool.GetManaCost(adventureFace)) is { } adventure)
                pool.RegisterAdventure(definition.Id, adventureFace, adventure);
            // A GenericAura is cast only when every other field was read as an ability of the permanent: a half-read Aura
            // must not become castable. (A plain sacrifice additional cost is paid by the cast machinery, not an
            // ability of the Aura, so it does not count against the Aura here.)
            if (spell is null && splitPrograms is null
                && (read.Unreadable.Count == 0 || read.Unreadable.All(line => CastSacrifice.IsPlainLine(line, definition.Name)))
                && GenericAura.Of(definition) is { } genericAura)
                spell = GenericAura.Spell(definition, genericAura, pool.GetManaCost(definition));

            if (spell is not null)
            {
                pool.RegisterSpell(definition.Id, spell);

                if (spell.Targets.Count > 0)
                    pool.WithTargets(definition.Id, spell.Targets.ToArray());

                report.WithSpells++;
            }

            if (manifest is not null)
            {
                if (CardManifestLoader.Apply(pool, manifest, definition, report.ManifestGaps))
                {
                    manifestApplied = true;
                    report.ManifestApplied++;
                }
            }
            else if (hadManifest)
                report.ManifestGaps.Add(new CardManifestRegistry.Gap(definition.Id,
                    "Manifest coverage is unverified for this printing: printing restriction."));

            if (!manifestApplied)
                foreach (var ability in read.Abilities)
                    pool.WithAbilities(definition.Id, ability);

            // An Overload line is skipped by the reader for a one-permanent-target spell; it is read only when the overloaded
            // program can be built from the registered spell (Overload.Program).
            IReadOnlyList<string> unreadable = read.Unreadable;
            if (Overload.CostOf(definition) is not null && Overload.Program(definition, spell) is null
                && !read.Unreadable.Any(Overload.IsLine))
                unreadable = [.. read.Unreadable, definition.OracleText.Split('$').First(Overload.IsLine).Trim()];
            // A prepare segment whose spell did not read stays unreadable as a whole.
            if (prepareUnreadable is not null)
                unreadable = [.. unreadable, .. prepareUnreadable.Where(line => !unreadable.Contains(line))];

            foreach (var line in splitPrograms is null ? unreadable : Enumerable.Empty<string>())
            {
                report.Unreadable.Add(new UnreadableAbility(definition.Id, definition.Name, line));

                if (XmageCatalogLoader.IsLand(card))
                    report.UnreadableOnLands++;
            }

            if (read.Abilities.Count > 0)
                report.WithAbilities++;

            if (read.Keywords.Count > 0)
                report.WithKeywords++;

            // What the import could read of this card, kept for the pre-match admission audit. It is
            // a record of the read, not a verdict: the audit decides, and it is deliberately a
            // separate reader so "ManifestApplied" or "no unread lines" cannot certify anything alone.
            pool.RecordImportedSemantics(definition, splitPrograms is null ? unreadable.Count : 0, manifest,
                splitFaces);
            pool.RecordImportedTriggerAvailability(definition, read, manifestApplied);
            pool.RecordImportedIntimidateAvailability(definition, read);
            pool.RecordImportedFearAvailability(definition, read);
            pool.RecordImportedEvasionAvailability(definition, splitPrograms is null ? unreadable.Count : int.MaxValue);
            added++;

            if (log is not null && added % ProgressEvery == 0)
                log($"{added} cards loaded");
        }

        log?.Invoke($"{added} cards loaded");
        if (report.ExcludedCustomSetCards > 0)
            log?.Invoke($"{report.ExcludedCustomSetCards} custom-set cards excluded (XMage SWS).");

        if (log is not null)
        {
            // Split, because one number would hide the shape of the gap. Almost all of the unreadable
            // lines are on creatures and spells, and saying "8,137 abilities are missing" without
            // saying where would read as a land problem and send the next person at the wrong code.
            log($"{report.WithAbilities} cards got a runnable ability, {report.WithKeywords} got a keyword.");
            log($"{report.WithSpells} spells resolve to a real effect.");
            log($"{report.UnreadableOnLands} unreadable ability lines are on lands, {report.Unreadable.Count} in total.");
        }

        // Parsed token effects must have their definitions before a match loads this pool.
        TokenRegistry.RegisterAll(pool);
        LastReport = report;
        return added;
    }

    /// <summary>What the readers make of one printing, before anything of it is registered.</summary>
    private sealed record PrintedCard(XmageCard Card, CardTiming Timing, OracleInterpreter.Result Read, CardDefinition Definition,
        MagicSplitCardFaces? SplitFaces, IReadOnlyList<MagicSplitSpellAbility>? SplitPrograms, ICardAbility? Spell);

    /// <summary>Reads one printing, or null for a custom card that is no Magic printing.</summary>
    /// <remarks>
    /// Runs on several threads at once: it may ask <paramref name="pool"/> only what depends on the definition handed in
    /// (<see cref="MagicCardPool.GetManaCost(CardDefinition)"/>, <see cref="MagicCardPool.ReadSplitSpells"/>), never what is
    /// registered in it.
    /// </remarks>
    private static PrintedCard? ReadPrinted(MagicCardPool pool, XmageCard card, string rulesVersion, HashSet<string> pairedHalfIds)
    {
        // XMage's 2016 SWS expansion is explicitly CUSTOM_SET, not an official Magic printing.
        // Do not exclude unfamiliar crossover themes: official sets use the same import path.
        if (string.Equals(card.SetName, "Star Wars", StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.SetName, "SWS", StringComparison.OrdinalIgnoreCase))
            return null;

        // The timing comes from the type line, so a card that xmage lists as an Instant is castable
        // at the right moment without anybody maintaining a list of 65,000 cards.
        var timing = TimingOf(card.Types);

        // The catalogue stores a colour as the printed letter - "R" - while a hand-written card
        // stores the enum's name - "Red". Left as two spellings, the same colour would parse two
        // ways and a card loaded from either source would not match the other. The loader
        // normalises to the name, which is what the engine already reads everywhere.
        var read = OracleInterpreter.Read(card);
        // A legendary card that calls itself by its short name is read with its full name when that reads more of it
        // (XmageCardText.WithFullLegendaryName); a card already read whole keeps its printed text.
        if (read.Unreadable.Count > 0 && XmageCardText.WithFullLegendaryName(card) is { } named
            && OracleInterpreter.Read(named) is { } namedRead && namedRead.Unreadable.Count < read.Unreadable.Count)
        {
            card = named;
            read = namedRead;
        }
        // An older printing is read in current Oracle wording when that reads more of it (XmageCardText.WithModernWording).
        if (read.Unreadable.Count > 0 && XmageCardText.WithModernWording(card) is { } modern
            && OracleInterpreter.Read(modern) is { } modernRead
            && (modernRead.Unreadable.Count < read.Unreadable.Count
                // An instant or sorcery is read by the spell reader: the modern text is kept when only it reads.
                || modernRead.Unreadable.Count == read.Unreadable.Count
                && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery))
                && !ReadsAsSpell(XmageCardText.ToDefinition(card, rulesVersion, NormaliseColours(card.ManaColors), read.Keywords))
                && ReadsAsSpell(XmageCardText.ToDefinition(modern, rulesVersion, NormaliseColours(modern.ManaColors), modernRead.Keywords))))
        {
            card = modern;
            read = modernRead;
        }

        // Keywords land on the definition, not on an ability: the combat rules read them off
        // the card, and a keyword carried as an effect would be a no-op that merely looked
        // handled. Only the keywords the rules module actually honours are set.
        var definition = XmageCardText.ToDefinition(
            card,
            rulesVersion,
            NormaliseColours(card.ManaColors),
            read.Keywords);

        // A paired separate half (PairedHalfIds) is read as a face of a printed two-face
        // row: the stamp admits it through the printed-row-or-mode gate the way a combined
        // row's faces are admitted (MagicCardPool.SplitSpells). Standalone halves have no
        // split-program entry, so face selection falls through to their own spell entry.
        if (pairedHalfIds.Contains(card.Id)
            && (definition.Types.Contains(MagicCardTypes.Instant) || definition.Types.Contains(MagicCardTypes.Sorcery)))
            definition = WithSelectedFaceKey(definition);

        var splitFaces = MagicSplitCardFaces.Read(card);
        var splitPrograms = pool.ReadSplitSpells(definition, splitFaces);
        if (splitPrograms is not null)
            definition = MagicCardPool.CombineSplitDefinition(definition, splitFaces!);

        return new PrintedCard(card, timing, read, definition, splitFaces, splitPrograms,
            splitPrograms is null ? AnnouncedXSpell.ReadInOrder(definition, pool.GetManaCost(definition)) : null);
    }

    /// <summary>One printed line the interpreter could not read, kept so the gap is countable.</summary>
    public readonly record struct UnreadableAbility(string CardId, string CardName, string Text);

    /// <summary>
    /// What the last load actually managed to do.
    /// </summary>
    /// <remarks>
    /// Kept rather than logged away because "the catalogue imported" says nothing about how much of
    /// it works. A count of unreadable lines is the honest measure, and it belongs where a caller can
    /// assert on it.
    /// </remarks>
    public sealed class Report
    {
        public List<UnreadableAbility> Unreadable { get; } = new();

        /// <summary>Cards whose abilities came from a manifest instead of the interpreter.</summary>
        public int ManifestApplied { get; set; }

        /// <summary>Manifests that named something unbound, and the name that stopped each one.</summary>
        public List<CardManifestRegistry.Gap> ManifestGaps { get; } = new();

        /// <summary>Confirmed unofficial set rows omitted before registering definitions or effects.</summary>
        public int ExcludedCustomSetCards { get; set; }

        /// <summary>How many cards came out with at least one runnable ability.</summary>
        public int WithAbilities { get; set; }

        /// <summary>How many cards came out with at least one honoured keyword.</summary>
        public int WithKeywords { get; set; }

        /// <summary>How many spells came out with a runnable effect.</summary>
        public int WithSpells { get; set; }

        /// <summary>How many of the unreadable lines belong to lands.</summary>
        /// <remarks>
        /// The land abilities are the ones the engine could plausibly have run, so a count of their
        /// failures is a direct measure of the interpreter. The rest are creature and spell text that
        /// needs an effect library, not a better parser.
        /// </remarks>
        public int UnreadableOnLands { get; set; }

        /// <summary>How many unreadable lines in total.</summary>
        public int UnreadableCount => Unreadable.Count;
    }

    /// <summary>The report from the most recent <see cref="Load"/> on this thread.</summary>
    /// <summary>
    /// The report of the last load <b>on this thread</b>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Thread-local, and that is a correction rather than a refinement. It was a plain static field,
    /// which means two loads running at the same time - which the test suite does on every run,
    /// because xUnit runs test classes in parallel - overwrote each other's report. A test that read
    /// <c>LastReport</c> after its own load then got a count from a different load, and the
    /// assertion it made was about a run that had not happened.
    /// </para>
    /// <para>
    /// It failed roughly one run in three, which is the worst kind: the test passes, so the number
    /// is believed, until the run that does not pass. Nothing about the failure said "someone else
    /// was here" - it said "lands got neither an ability nor a report", which reads like a gap in the
    /// interpreter and was not one.
    /// </para>
    /// <para>
    /// A return value would be the better shape - 47 call sites, and the report belongs to a call
    /// rather than to the class. Until then the thread-local is what stops the number from lying.
    /// </para>
    /// </remarks>
    public static Report LastReport
    {
        // ThreadLocal<T>.Value ist nullable, weil ein Thread, in dem noch nie gesetzt wurde, keinen
        // Wert hat. Das ist hier kein "kann nicht passieren": ein Thread, der zum Beispiel nur
        // OracleInterpreter.Read aufruft, liest LastReport und bekommt nichts. Der Leerbericht
        // ist die richtige Antwort - er sagt "hier wurde nichts geladen", und das ist eine
        // Tatsache ueber diesen Thread und keine ueber den Katalog.
        get => _lastReport.Value ?? new Report();
        private set => _lastReport.Value = value;
    }

    private static bool ReadsAsSpell(CardDefinition definition)
    {
        var zero = new MagicMana.ManaCost(0, Array.Empty<MagicColors>());
        return AnnouncedXSpell.ReadInOrder(definition, zero) is not null;
    }

    private static readonly ThreadLocal<Report?> _lastReport = new(() => null);

    /// <summary>
    /// When a card may be played, from its printed type line.
    /// </summary>
    /// <remarks>
    /// Only instants differ from the default, because that is the only timing the engine expresses:
    /// an instant can be cast with priority in any phase, and everything else waits for the main
    /// phase. Lands are not "played" at all - they are dropped, which the land-drop rule handles by
    /// type rather than by timing - so they get the default too rather than a value nothing reads.
    /// <summary>Printed colour letters as the colour names the engine stores.</summary>
    internal static IReadOnlyList<string> NormaliseColours(IReadOnlyList<string> letters)
    {
        if (letters.Count == 0)
            return Array.Empty<string>();

        var names = new List<string>(letters.Count);

        foreach (var letter in letters)
        {
            var found = false;

            foreach (var candidate in Enum.GetValues<MagicColors>())
            {
                if (char.ToUpperInvariant(candidate.Letter()) != char.ToUpperInvariant(letter[0]))
                    continue;

                names.Add(candidate.ToString());
                found = true;
                break;
            }

            // An unknown symbol is kept as printed rather than dropped: losing a colour would turn a
            // two-colour cost into a one-colour cost and make the card castable when it is not.
            if (!found)
                names.Add(letter);
        }

        return names;
    }

    /// </remarks>
    public static CardTiming TimingOf(IReadOnlyList<string> types)
    {
        ArgumentNullException.ThrowIfNull(types);

        if (Has(types, "Instant"))
            return CardTiming.Instant;

        return CardTiming.MainPhase;
    }

    /// <summary>
    /// True when a type line contains a type, ignoring case.
    /// </summary>
    /// <remarks>
    /// The type line holds phrases like "Creature - Bird Wizard" as one entry, so a substring match
    /// is what answers "is this a creature". Comparing whole strings would only ever be true for a
    /// bare type, which is the minority of cards.
    /// </remarks>
    private static bool Has(IReadOnlyList<string> types, string type)
    {
        var needle = type.AsSpan();
        for (var index = 0; index < types.Count; index++)
        {
            var t = types[index];
            if (t.Equals(type, StringComparison.OrdinalIgnoreCase))
                return true;

            if (t.Length <= needle.Length)
                continue;

            // "Instant/Sorcery" is xmage's combined type for cards that are both.
            if (t[t.Length - needle.Length - 1] == '/'
                && t.AsSpan().EndsWith(needle, StringComparison.OrdinalIgnoreCase))
                return true;

            // A split type line keeps the supertype whole and the subtype as one entry, so a dual
            // land's types are ["Land", "Forest Island"] and a basic land's are ["Land", "Forest"].
            // Comparing for equality would call every one of them "not a land" - which is why a
            // whole-type check here is wrong and a prefix check is not.
            // Compare the existing separator boundary without allocating concatenated patterns.
            if (t.AsSpan().StartsWith(needle, StringComparison.OrdinalIgnoreCase)
                && t[needle.Length] is '/' or ' ' or '-')
                return true;
        }

        return false;
    }

    private static CardDefinition WithSelectedFaceKey(CardDefinition definition) => new()
    {
        Id = definition.Id, Name = definition.Name, OracleText = definition.OracleText,
        RulesText = definition.RulesText, Types = definition.Types, Keywords = definition.Keywords,
        Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
        Abilities = definition.Abilities, ManaValue = definition.ManaValue,
        ManaColors = definition.ManaColors, PrintedManaCost = definition.PrintedManaCost,
        SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
        Rarity = definition.Rarity, RulesVersion = definition.RulesVersion,
        LocalizedNames = definition.LocalizedNames,
        Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(definition.Extra)
        {
            [MagicCardPool.SelectedSplitFaceKey] = JsonSerializer.SerializeToElement(0),
        }),
    };

    /// <summary>True when a card is a land, by its printed type line.</summary>
    /// <summary>Ids of split-card halves printed as separate a/b rows with no combined row in this load.</summary>
    private static HashSet<string> PairedHalfIds(IReadOnlyList<XmageCard> cards)
    {
        var groups = new Dictionary<(string Set, string Base), List<XmageCard>>();
        foreach (var card in cards)
        {
            if (card.Types.Count != 1 || card.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery)) continue;
            var collector = card.CollectorNumber;
            if (collector.Length < 2 || collector[^1] is not ('a' or 'b')) continue;
            var key = (card.SetName, collector[..^1]);
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = [];
            list.Add(card);
        }
        var paired = new HashSet<string>(StringComparer.Ordinal);
        foreach (var list in groups.Values)
        {
            if (list.Count != 2 || list.Any(c => c.Name.Contains(" // ", StringComparison.Ordinal))) continue;
            if (list.Select(c => c.CollectorNumber[^1]).ToHashSet().SetEquals(new[] { 'a', 'b' }))
                foreach (var card in list) paired.Add(card.Id);
        }
        // Halves printed as separate rows sharing one collector number with no a/b suffix:
        // Ravnica split cards (Incubation // Incongruity both at 226) and adventure/omen
        // faces beside their creature (Boulder Rush // Rimrock Knight at 137). A combined
        // "A // B" row at the same number makes three rows and keeps the old suppression.
        var byNumber = new Dictionary<(string Set, string Number), List<XmageCard>>();
        foreach (var card in cards)
        {
            if (card.CollectorNumber.Length == 0 || card.CollectorNumber[^1] is 'a' or 'b') continue;
            var key = (card.SetName, card.CollectorNumber);
            if (!byNumber.TryGetValue(key, out var list)) byNumber[key] = list = [];
            if (!list.Any(c => c.Id == card.Id)) list.Add(card);
        }
        foreach (var list in byNumber.Values)
        {
            if (list.Count != 2 || list.Any(c => c.Name.Contains(" // ", StringComparison.Ordinal))) continue;
            var splitPair = list.All(c => c.Types.Count == 1 && c.Types[0] is MagicCardTypes.Instant or MagicCardTypes.Sorcery);
            // The permanent half need not be a creature (The Arkenstone pairs its adventure
            // with an artifact), mirroring Adventure.IsAdventurer's permanent-half test.
            var adventurePair = list.Any(c => c.Types.Contains("Adventure") || c.Types.Contains("Omen"))
                && list.Any(c => MagicCardTypes.IsPermanent(c.Types) && !c.Types.Contains(MagicCardTypes.Land));
            if (splitPair || adventurePair)
                foreach (var card in list) paired.Add(card.Id);
        }
        return paired;
    }

    public static bool IsLand(XmageCard card) => Has(card.Types, "Land");

    /// <summary>True when a card has a creature type line, and so has power and toughness.</summary>
    public static bool IsCreature(XmageCard card)
    {
        foreach (var t in card.Types)
        {
            if (t.StartsWith("Creature", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
