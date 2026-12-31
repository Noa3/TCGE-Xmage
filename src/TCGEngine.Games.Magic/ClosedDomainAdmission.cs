// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Certifies a match's card domain before the first card is dealt.
/// </summary>
/// <remarks>
/// <para>
/// <b>The question this answers, and the one it does not.</b> It answers "may this match be played
/// from these decks" for the cards the module can demonstrate. It does not answer "is every card in
/// the catalogue implemented": a card is admitted because a code-owned manifest defines its semantics
/// exactly and verifies against this printing, or because the importer read its whole printed text
/// and registered the program this pool still holds - or because the card is a code-authored recipe
/// with no imported text at all. Everything else is refused, and refused before the shuffle.
/// </para>
/// <para>
/// <b>Why a separate reader.</b> <c>ManifestApplied</c>, an empty unreadable list and one reviewed
/// card each prove a card, not a domain. This audit is its own pass over the imported record: it
/// demands the whole printed text was consumed, that no trigger line lost its placement rules, that a
/// present manifest actually verifies against the exact identity, text and program it claims to
/// cover, and that a spell's text produced the runnable program the import registered. Those are
/// conjunctions, and none of them is a claim about semantics the module has not demonstrated - a
/// misread sentence is still invisible here, which is the honest limit of this slice.
/// </para>
/// <para>
/// <b>The domain is copied, not borrowed.</b> The audit certifies inside an owned per-match copy of
/// the pool's executable tables, and the rules module then plays from that copy. A shared registration
/// after the match started cannot replace a program the match already certified.
/// </para>
/// </remarks>
internal static class ClosedDomainAdmission
{
    /// <summary>Either an admitted domain, or the refusal that stopped the match.</summary>
    internal sealed record Result(MagicCardPool? Pool, MatchAdmission Verdict);

    /// <summary>
    /// The sentence a refused client sees: it names no card, no deck and no seat, because a client
    /// that supplied a hidden deck would otherwise learn what the other seat's deck contains.
    /// </summary>
    private const string PublicReason =
        "The match was refused before it started: a deck contains a card this game does not fully implement.";

    /// <summary>How far the dependency walk follows nested effect groups before it stops.</summary>
    /// <remarks>
    /// A group of groups is data, not recursion in the game; eight levels is far past anything a card
    /// prints and keeps an accidental cycle from running forever.
    /// </remarks>
    private const int MaxDependencyDepth = 8;

    /// <summary>
    /// Builds the match's own executable domain, certifies it against the seats' decks, and follows
    /// every card those decks can bring in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Audited here are the cards the decks name, everything those cards can bring in, and every
    /// definition a caller registered. The reachable set is walked from the dealt cards, so a generator
    /// whose token is not part of the domain is refused here rather than in the middle of a paid
    /// resolution.
    /// </para>
    /// <para>
    /// The rest of the catalogue is not the whole ingress either: a snapshot may carry a card no deck
    /// lists. It is audited by the domain itself when the match first asks for it, with the verdict it
    /// would have been given here (MagicCardPool.Verdicts.cs).
    /// </para>
    /// </remarks>
    public static Result Certify(MagicCardPool pool, MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(seats);

        var domain = pool.CreateOwnedDomain();

        // The tokens this domain's cards can create are part of the domain, derived from the same
        // printed text that produced the effects - not from a hand-written list and not from whatever
        // the shared pool registers later. A generator whose token no admitted card mentions stays
        // outside the domain and is refused below, before anything is paid.
        TokenRegistry.RegisterAll(domain);
        UndercityRules.RegisterTokens(domain);
        DungeonRules.RegisterTokens(domain);
        PlanechaseRules.RegisterCards(domain);
        // The implemented vanguard cards (CR 902): module-owned, never a deck card, certified with the tokens.
        VanguardAvatars.Register(domain);
        // CR 904: an Archenemy match's schemes and their tokens are code-owned runtime definitions.
        if (MagicArchenemy.IsArchenemyFormat(config.Options.GetValueOrDefault("format")))
            ArchenemySchemes.Register(domain);
        foreach (var token in domain.RuntimeTokenIds)
            domain.Certify(token);

        // A definition a caller registered is judged now, also when it carries a token's id, because its lists may still be in
        // that caller's hands: an admitted one is copied before the match exists. An imported one can wait for its question.
        domain.JudgeWith(Inspect);
        foreach (var definition in pool.Definitions)
            if (!pool.IsAsImported(definition) || domain.HasRuntimeTokenDefinition(definition.Id))
                domain.JudgeAnew(definition.Id);
        domain.JudgeAll(seats.SelectMany(seat => seat.Cards));

        var diagnostics = new List<MatchAdmissionDiagnostic>();

        foreach (var seat in seats)
        {
            foreach (var cardId in seat.Cards)
            {
                if (domain.IsCertified(cardId))
                {
                    // Certifying also covers the token definitions the pool derives for itself:
                    // they are part of the domain without appearing in the deck catalogue.
                }
                else if (pool.Find(cardId) is null)
                {
                    diagnostics.Add(Detail(seat, $"card id '{cardId}' is not in the card pool"));
                    continue;
                }
                else
                {
                    diagnostics.Add(Detail(
                        seat,
                        $"card '{cardId}' is outside the admitted domain "
                        + $"({domain.RefusalReasonOf(cardId) ?? "no admission record"})"));
                    continue;
                }

                // What this card can bring into the game, before it is paid for. A generator whose
                // dependency is not part of the domain is refused now; its effect would otherwise
                // throw after the mana was spent and the earlier effects of the same spell had run.
                foreach (var dependency in Reachable(pool, cardId))
                {
                    if (domain.IsCertified(dependency))
                        continue;

                    diagnostics.Add(Detail(
                        seat,
                        pool.Find(dependency) is null
                            ? $"card '{cardId}' can bring in card '{dependency}', which the card pool does not hold"
                            : $"card '{cardId}' can bring in card '{dependency}', which is outside the admitted domain"));
                }
            }
        }

        if (diagnostics.Count > 0)
            return new Result(null, MatchAdmission.Refuse(PublicReason, diagnostics.ToArray()));

        domain.StartMatch();
        return new Result(domain, MatchAdmission.Accept);
    }

    /// <summary>
    /// Everything of a match's configuration <see cref="Certify"/> can read, as one key: every option, ordered by name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The certified domain depends on the seats' decks and on the configuration: which runtime cards are registered
    /// before certification follows the format (an Archenemy format registers its schemes and their tokens), and the
    /// variant options (Planechase, Archenemy, Vanguard) say which variant cards a match can meet. A preflight cached
    /// under the seats alone handed a later configuration with the same seats a domain certified for another one.
    /// </para>
    /// <para>
    /// <b>Every option, not a list of the ones read today.</b> A cache that names the options it thinks matter goes
    /// stale the day a registration reads one more; with all of them the cost of an unrelated option is one more
    /// certification, never a wrong one. The room hands the same configuration object to the preflight and to the
    /// engine's admission, so the usual pair still shares one certification.
    /// </para>
    /// </remarks>
    internal static string DomainKey(MatchConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return string.Join("\n", config.Options.OrderBy(option => option.Key, StringComparer.Ordinal)
            .Select(option => $"{option.Key.Length}:{option.Key}={option.Value.Length}:{option.Value}"));
    }

    internal static MatchAdmission? RefuseNamedFormatBans(MagicCardPool pool, MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        if (MagicFormat.ByName(config.Options.GetValueOrDefault("format")) is not { BannedCards.Count: > 0 } format)
            return null;

        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        {
            var names = seat.Cards.Select(id => pool.Find(id)?.Name ?? id).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
                if (format.ValidateNamedBan(name) is { } ban)
                    diagnostics.Add(Detail(seat, ban));
        }

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck contains a card banned in this format.", diagnostics.ToArray());
    }

    /// <summary>
    /// The table and commander rules of a format from magic.wizards.com/en/formats, before any seed is drawn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The seat count is the format's.</b> Standard, Commander 1v1, Brawl and the other one-on-one formats
    /// are refused at a table of three - here for every ingress (a room, a direct engine, a replay), and earlier
    /// at the lobby for a room. The older formats keep Magic's two-to-six window and are not asked.
    /// </para>
    /// <para>
    /// <b>The commander rules of the new Commander variants</b> (kind of commander, colour identity) are
    /// checked here as well, because a room that does not require uploaded decks never calls the upload check:
    /// without this, a Brawl deck outside its commander's colours would start whenever it was a registered
    /// deck rather than an upload. <c>commander</c>, <c>commander-teams</c>, Archenemy Commander and a Commander game
    /// without a named format only get the commander-kind check the pool's registration used to make
    /// (<see cref="RefuseCommanderKind"/>); everything else about them is as before.
    /// </para>
    /// </remarks>
    internal static MatchAdmission? RefuseNamedFormatRules(MagicCardPool pool, MatchConfig config, IReadOnlyList<SeatDeck> seats,
        bool commanderGame = false)
    {
        var named = MagicFormat.ByName(config.Options.GetValueOrDefault("format"));
        // Oathbreaker's Signature Spell is a designation only that format reads: a deck that carries one anywhere else
        // would be dealt without it, so it is refused instead.
        if (named?.HasSignatureSpell != true && RefuseSignatureSpellsOutsideOathbreaker(pool, seats) is { } signatureRefusal)
            return signatureRefusal;
        if (named is not { OfficialRules: true } format)
            return RefuseCommanderKind(pool, seats, named is { CommanderMaxCopies: not null } ? named : commanderGame ? MagicFormat.Commander : null);

        var players = config.Players.Count;
        if (!format.AllowsPlayers(players))
        {
            return format.MinPlayers == format.MaxPlayers
                ? MatchAdmission.Refuse($"The match was refused before it started: {format.DisplayName} is played by exactly {format.MinPlayers} players, and this match has {players}.")
                : MatchAdmission.Refuse($"The match was refused before it started: {format.DisplayName} is played by {format.MinPlayers} to {format.MaxPlayers} players, and this match has {players}.");
        }

        if (format.CommanderMaxCopies is null)
            return null;

        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        {
            var cards = seat.Cards.GroupBy(id => id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            if (CommanderDeckLegality.Check(pool, format, cards, pool.GetCommanderDefinitionId(seat.DeckId),
                    pool.GetSignatureSpellDefinitionId(seat.DeckId), pool.GetPartnerDefinitionId(seat.DeckId)) is { } issue)
                diagnostics.Add(Detail(seat, issue.Message));
        }

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck breaks the commander rules of this format.", diagnostics.ToArray());
    }

    /// <summary>
    /// The older Commander formats' guarantee that a registered commander is of a kind they allow (<see cref="CommanderDeckLegality.IsCommanderKind"/>).
    /// </summary>
    /// <remarks>
    /// The pool used to refuse any other commander when a deck was registered. It now registers a legendary
    /// planeswalker as well, for Brawl, so <c>commander</c>, <c>commander-teams</c> and a Commander game without a
    /// named format refuse it here, in the format's sentence - a deck without a registered commander starts as it always did.
    /// </remarks>
    private static MatchAdmission? RefuseCommanderKind(MagicCardPool pool, IReadOnlyList<SeatDeck> seats, MagicFormat? format)
    {
        if (format is null)
            return null;

        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        {
            if (pool.GetCommanderDefinitionId(seat.DeckId) is { } id && pool.Find(id) is { } card
                && !CommanderDeckLegality.IsCommanderKind(format, card))
                diagnostics.Add(Detail(seat, CommanderDeckLegality.CommanderRefusal(format)));
        }

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck breaks the commander rules of this format.", diagnostics.ToArray());
    }

    /// <summary>A diagnostic that names the seat and deck whose contents it reveals.</summary>
    private static MatchAdmissionDiagnostic Detail(SeatDeck seat, string detail) =>
        MatchAdmissionDiagnostic.ForDeck(
            seat.Seat, seat.DeckId, $"{seat.Seat} ({seat.DisplayName}) deck '{seat.DeckId}': {detail}");

    /// <summary>Seats whose deck names a Signature Spell in a match whose format has none (only Oathbreaker has one).</summary>
    private static MatchAdmission? RefuseSignatureSpellsOutsideOathbreaker(MagicCardPool pool, IReadOnlyList<SeatDeck> seats)
    {
        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
            if (pool.GetSignatureSpellDefinitionId(seat.DeckId) is { } spell)
                diagnostics.Add(Detail(seat, $"The deck names {pool.Find(spell)?.Name ?? spell} as its Signature Spell, and only an Oathbreaker match plays one."));
        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck names a Signature Spell, which only Oathbreaker plays.", diagnostics.ToArray());
    }

    /// <summary>Why one definition is not part of a match's domain, or null when it is.</summary>
    private static string? Inspect(MagicCardPool pool, CardDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.Id) || string.IsNullOrWhiteSpace(definition.Name))
            return "the definition has no id or name";

        var semantics = pool.SemanticsOf(definition.Id);

        // No import record: the definition was registered by code, not read from a catalogue row.
        if (semantics is null)
            return CertifyCodeAuthored(pool, definition);

        var record = semantics.Value;

        if (!SameProgram(pool, definition.Id, record))
            return "its executable program changed after the card was imported";

        if (record.Manifest is { } manifest)
        {
            // A manifest exists for this identity. Whether it covers this printing is re-derived here
            // from the manifest itself: the exact identity, printed text, characteristics and recipe
            // have to match. A recorded "was applied" flag would only repeat what the importer said,
            // and a caller could say it.
            return CardManifestAdmission.Accept(manifest, definition, out var gap) && gap.Length == 0
                ? null
                : "its manifest does not cover this printing's exact identity, text and program";
        }

        // An unbounded text is outside a closed domain by construction, whatever the interpreter made
        // of it: the card brings in a definition no deck, no closure walk and no snapshot can name.
        if (TextOf(definition).Contains("outside the game", StringComparison.OrdinalIgnoreCase))
            return "its text draws from outside the closed card domain";

        // Everything else - partial reads, trigger placement, evasion, an Equipment without a whole
        // equip program, a spell whose text produced nothing - is the question the module already
        // answers for a player who asks whether a card works: <see cref="DeckAuditor.Classify"/>.
        // Classification rejects partial permanent imports and independently checks its finite
        // complete-program cases. Other spell readers retain their existing policy: this is not
        // a universal proof that every accepted sentence has exactly the printed semantics.
        var support = DeckAuditor.Classify(pool, definition);

        return support is CardSupport.Supported or CardSupport.Vanilla
            ? null
            : $"the module classifies it as {support}, so its printed text is not fully implemented";
    }

    /// <summary>
    /// Why a code-registered definition is or is not part of the domain.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two things can be demonstrated about a definition no importer read, and neither is a
    /// label.</b> One is that this module wrote its program: <see cref="MagicCardPool.IsModuleRecipe"/>
    /// reads a record only code in this assembly can write, and the tables it covers -
    /// <see cref="StarterCards"/> and <see cref="MagicToken"/> - are finite and in review. The other
    /// is that there is no program at all: no spell, no ability, no target list and no cost list, and
    /// no printed text for a runtime reader (<see cref="EquipmentAttachment"/>,
    /// <see cref="AuraAttachment"/>, the keyword and mana-ability readers) to interpret at play time.
    /// A card whose whole semantics is the characteristics the domain copied is certified by copying
    /// it; a caller that hangs a program on it is refused.
    /// </para>
    /// <para>
    /// <b>Why the conjunction, and not either half.</b> Empty printed text by itself says nothing: a
    /// definition can carry an effects array with no text at all. Conversely a program-free
    /// definition with text is what a partially implemented card looks like, and the readers above
    /// would run on that text during the match. Requiring both means the audit admits only a
    /// definition that cannot do anything the match has not seen.
    /// </para>
    /// <para>
    /// <b>What stays outside.</b> A host that registers its own spell or ability on the shared pool -
    /// the shape every test fixture that invents a card has - is an arbitrary program: finite
    /// dependency declarations and a plausible shape are properties a wrong program shares with a
    /// right one, so they prove nothing here. It is refused, and the diagnostic says which card.
    /// </para>
    /// </remarks>
    private static string? CertifyCodeAuthored(MagicCardPool pool, CardDefinition definition)
    {
        if (pool.IsModuleRecipe(definition.Id))
            return null;

        if (TextOf(definition).Trim().Length != 0)
            return "it was registered by a caller, and its printed text was never read by the importer";

        if (pool.SpellEntryOf(definition.Id) is not null
            || definition.Abilities.Count != 0
            || pool.AbilitiesEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.CostsEntryOf(definition.Id).Count != 0)
            return "it was registered by a caller with a program no manifest and no module recipe certifies";

        return null;
    }

    /// <summary>The printed text a definition carries, oracle first.</summary>
    private static string TextOf(CardDefinition definition) =>
        definition.OracleText.Length == 0 ? definition.RulesText : definition.OracleText;

    /// <summary>
    /// Whether the pool still holds the exact objects the import registered for this definition.
    /// </summary>
    /// <remarks>
    /// This is what binds the certificate to what the match will execute. A card whose text was read
    /// completely is not the card that was read if its spell, its abilities, its targets or its cost
    /// list were replaced afterwards - the audit would certify one program and the game would run
    /// another.
    /// </remarks>
    private static bool SameProgram(MagicCardPool pool, string definitionId, MagicCardPool.CardSemantics record)
    {
        if (!ReferenceEquals(pool.SplitSpellsEntryOf(definitionId), record.SplitPrograms))
            return false;
        if (!ReferenceEquals(pool.SpellEntryOf(definitionId), record.Spell))
            return false;

        var abilities = pool.AbilitiesEntryOf(definitionId);
        if (abilities.Count != record.Abilities.Count)
            return false;

        for (var i = 0; i < abilities.Count; i++)
        {
            if (!ReferenceEquals(abilities[i], record.Abilities[i]))
                return false;
        }

        var targets = pool.TargetsEntryOf(definitionId);
        if (targets.Count != record.Targets.Count)
            return false;

        for (var i = 0; i < targets.Count; i++)
        {
            if (!ReferenceEquals(targets[i], record.Targets[i]))
                return false;
        }

        var costs = pool.CostsEntryOf(definitionId);
        if (costs.Count != record.Costs.Count)
            return false;

        for (var i = 0; i < costs.Count; i++)
        {
            if (!ReferenceEquals(costs[i], record.Costs[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Every card a definition's programs can name, followed transitively through those cards.
    /// </summary>
    /// <remarks>
    /// <b>A graph walk, not a text search.</b> Effects that carry a definition id say so through
    /// <see cref="IDeclaresCardDependency"/>, and an effect that groups others is followed into. What
    /// this cannot see is an effect object outside the module whose internals name a card - that is an
    /// opaque program, and the honest statement is that its dependencies are not certified rather than
    /// that they do not exist.
    /// </remarks>
    private static IEnumerable<string> Reachable(MagicCardPool pool, string definitionId)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(definitionId);

        while (pending.Count > 0)
        {
            foreach (var effect in pool.ProgramEffects(pending.Pop()))
            {
                foreach (var dependency in Declared(effect, 0))
                {
                    if (!seen.Add(dependency))
                        continue;

                    yield return dependency;
                    pending.Push(dependency);
                }
            }
        }
    }

    /// <summary>The definition ids one effect names, following nested effect groups.</summary>
    private static IEnumerable<string> Declared(IEffect effect, int depth)
    {
        if (depth > MaxDependencyDepth)
            yield break;

        if (effect is IDeclaresCardDependency declares)
        {
            foreach (var id in declares.DefinitionIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    yield return id;
            }
        }

        // Composites and every other carrier of nested instructions ("you may", payments, modes, each target).
        foreach (var nested in NestedEffects.Of(effect))
        {
            foreach (var id in Declared(nested, depth + 1))
                yield return id;
        }
    }
}
