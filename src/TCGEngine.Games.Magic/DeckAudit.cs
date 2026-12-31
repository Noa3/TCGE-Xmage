// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>What a deck can and cannot do, told apart.</summary>
public enum CardSupport
{
    /// <summary>No printed text - a vanilla creature, a basic land. Nothing is missing.</summary>
    Vanilla,

    /// <summary>Printed text that the engine executes. The card does what it says.</summary>
    Supported,

    /// <summary>Printed text the engine cannot execute. The card casts and does nothing.</summary>
    Unimplemented,

    /// <summary>
    /// Printed text the engine did not attempt, because the card is a shape the interpreter has no
    /// model for. Not the same as <see cref="Unimplemented"/>, and reporting it as such would
    /// overstate how much is missing.
    /// </summary>
    Unmodelled,
}

/// <summary>How a deck stands up, counted once per distinct card.</summary>
/// <param name="Name">The deck's name, as the file gives it.</param>
/// <param name="Format">The detected deck format.</param>
/// <param name="Unresolved">Card names or explicitly requested printings the pool cannot resolve.</param>
/// <param name="Supported">Distinct cards whose printed text the engine executes.</param>
/// <param name="Unimplemented">Distinct cards whose printed text the engine cannot execute.</param>
/// <param name="Unmodelled">Distinct cards of a shape the interpreter has no model for.</param>
/// <param name="Vanilla">Distinct cards with no printed text.</param>
/// <param name="MissingCommander">The named commander, when the file names one and the pool lacks it.</param>
public sealed record DeckAudit(
    string Name,
    string Format,
    IReadOnlyList<string> Unresolved,
    IReadOnlyList<string> Supported,
    IReadOnlyList<string> Unimplemented,
    IReadOnlyList<string> Unmodelled,
    IReadOnlyList<string> Vanilla,
    string? MissingCommander)
{
    /// <summary>Unreadable or unsupported input lines; not missing cards or executable-card credit.</summary>
    public IReadOnlyList<string> ParseWarnings { get; init; } = Array.Empty<string>();

    /// <summary>Every distinct card the deck names.</summary>
    public int DistinctCards => Supported.Count + Unimplemented.Count + Unmodelled.Count + Vanilla.Count;

    /// <summary>Cards the engine can actually run.</summary>
    public int Playable => Supported.Count + Vanilla.Count;

    /// <summary>Whether every card the deck names resolves, and the commander with it.</summary>
    /// <remarks>
    /// <para>
    /// A deck with no cards at all is NOT complete. It is a template that was never filled in - two
    /// of the 82 files are exactly that, one of them with a single commander line and no mainboard.
    /// </para>
    /// <para>
    /// Without this check, "Unresolved is empty" was enough, and an empty deck passed: the audit
    /// reported 4 of 82 decks as fully playable and 2 of those 4 held no card anybody could play. The
    /// number was wrong by half in a way that looked correct - every list in the audit was empty, and
    /// an empty list has nothing missing in it.
    /// </para>
    /// <para>
    /// This is the second time the same mistake: an empty collection satisfies "nothing is wrong"
    /// when the question is "is there anything at all". PlayableShare already guarded the division;
    /// this guards the claim.
    /// </para>
    /// </remarks>
    public bool Complete => ParseWarnings.Count == 0 && Unresolved.Count == 0 && MissingCommander is null && DistinctCards > 0;

    /// <summary>Whether every card the deck names resolves and behaves.</summary>
    public bool FullyPlayable => Complete && Unimplemented.Count == 0 && Unmodelled.Count == 0;

    /// <summary>The share of the deck the engine can run.</summary>
    public double PlayableShare => DistinctCards == 0 ? 0 : (double)Playable / DistinctCards;

    /// <summary>One line a player can read before a match starts.</summary>
    public string Summary =>
        $"{Name} [{Format}]: {DistinctCards} Cards, {Playable} spielbar ({PlayableShare:P0}%)"
        + (Unresolved.Count > 0 ? $", {Unresolved.Count} fehlen im Pool" : string.Empty)
        + (ParseWarnings.Count > 0 ? $", {ParseWarnings.Count} parse warning(s)" : string.Empty)
        + (MissingCommander is null ? string.Empty : $", Commander '{MissingCommander}' fehlt")
        + $", {Unimplemented.Count} ohne Effekt, {Unmodelled.Count} unmodelliert";
}

/// <summary>
/// Checks a deck against the pool and the interpreter, and says what is missing.
/// </summary>
/// <remarks>
/// This is a reporting tool, not a gate. It never refuses to load a deck: a player is allowed to play
/// a deck with cards the engine cannot run, and refusing would be worse than saying so. It exists so
/// that "the deck loads" and "the deck plays" are two different, both true, separately checkable
/// statements - because they are not the same statement, and a tool that only answers the first one
/// is a tool that says the wrong thing is fine.
/// </remarks>
public static class DeckAuditor
{
    /// <summary>
    /// The shapes the interpreter has no model for.
    /// </summary>
    /// <remarks>
    /// These are not "missing" in the sense of a text pattern nobody has written yet. A split card's
    /// halves are defined in terms of each other; a modal spell offers a choice the engine has no
    /// place to put; a card with an X cost needs the amount chosen at cast time. Calling these
    /// unimplemented would say the gap is smaller than it is.
    /// </remarks>
    /// <summary>
    /// Which unmodelled-shape marker this text carries, or null when it carries none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Public and separate from <see cref="Classify"/> so the marker list can be checked on its own.
    /// A test that re-implements the list to check the list is testing a copy, and the copy is what
    /// drifts - the marker can be removed from the source and the test keeps passing against its own
    /// stale enumeration.
    /// </para>
    /// <para>
    /// <b>A marker is not a verdict.</b> It says the text contains a shape this engine once had no
    /// model for, and that is only interesting for a card the engine still cannot run. For a card it
    /// can run, the marker is a leftover - see the veto this used to be in
    /// <see cref="Classify"/>.
    /// </para>
    /// </remarks>
    public static string? MarkerOf(string text) =>
        UnmodelledMarkers.FirstOrDefault(m => text.Contains(m, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] UnmodelledMarkers =
    {
        " // ", "—choose", "--choose", "choose one", "choose two", "choose x", "as x",
        "{x}", "enters the battlefield with x", "where x is", "x is the",
    };

    /// <summary>Audits a deck file's text against the pool.</summary>
    public static DeckAudit Audit(MagicCardPool pool, string text, string fallbackName = "Imported deck")
    {
        ArgumentNullException.ThrowIfNull(pool);

        var parsed = DeckFormats.WithWholeCards(DeckFormats.Read(text, fallbackName), pool.Find);

        var unresolved = new List<string>();
        var supported = new List<string>();
        var unimplemented = new List<string>();
        var unmodelled = new List<string>();
        var vanilla = new List<string>();

        DeckPrintingLookup? printings = null;
        // Resolve every requested printing before deduplicating report labels. A readable copy
        // cannot hide an unavailable printing with the same name elsewhere in the file.
        foreach (var entry in parsed.Cards)
        {
            var name = entry.Name;
            var qualified = entry.SetCode is not null || entry.CollectorNumber is not null;
            var definition = qualified ? (printings ??= new DeckPrintingLookup(pool.GetAllDefinitions(), MagicSetCodes.NamesFor)).FindOrStandIn(name, entry.SetCode, entry.CollectorNumber,
                (card, sameSet) => MagicDeckSource.StandIn(pool, card, sameSet), out _) : pool.Find(name);

            if (definition is null)
            {
                Add(unresolved, qualified
                    ? $"Unavailable or ambiguous printing: {name} ({entry.SetCode}) {entry.CollectorNumber}" : name);
                continue;
            }

            switch (Classify(pool, definition))
            {
                case CardSupport.Vanilla: Add(vanilla, name); break;
                case CardSupport.Supported: Add(supported, name); break;
                case CardSupport.Unimplemented: Add(unimplemented, name); break;
                default: Add(unmodelled, name); break;
            }
        }

        string? missingCommander = null;

        if (!string.IsNullOrWhiteSpace(parsed.Commander) && pool.Find(parsed.Commander) is null)
            missingCommander = parsed.Commander;

        return new DeckAudit(
            parsed.Name,
            parsed.Format,
            unresolved,
            supported,
            unimplemented,
            unmodelled,
            vanilla,
            missingCommander) { ParseWarnings = parsed.Warnings };
    }

    /// <summary>Audits every deck file under a directory, recursively.</summary>
    public static IReadOnlyList<DeckAudit> AuditDirectory(MagicCardPool pool, string directory, string pattern = "*.dck")
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        if (!Directory.Exists(directory))
            throw new DirectoryNotFoundException($"No deck directory at '{directory}'.");

        // Recursive on purpose: a player's Commander decks are in subfolders, and a tool that only
        // reads the top level reports "everything loads" for a collection that does not.
        return Directory
            .EnumerateFiles(directory, pattern, SearchOption.AllDirectories)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Select(path => Audit(pool, File.ReadAllText(path), Path.GetFileNameWithoutExtension(path)))
            .ToList();
    }

    /// <summary>Which bucket a card belongs in.</summary>
    /// <remarks>
    /// The question is "does this card do anything when it is on the battlefield or cast", and the
    /// pool is the only thing that can answer it. Reading <see cref="CardDefinition.Abilities"/>
    /// instead gives the wrong answer for every land: a Forest's mana ability lives in the pool's
    /// ability table, not on the definition, so a check of the definition says 30 lands do nothing -
    /// and lands are the most-played cards in the game.
    /// </remarks>
    /// <summary>
    /// What the engine can do with one card, and why.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Public because this is the audit's whole truth, and a report whose number cannot be
    /// re-derived is a number nobody can check. It was private until a measurement contradicted it,
    /// and the contradiction turned out to be in the second measurement - but a private decision
    /// cannot be checked at all, which is the worse position to be in.
    /// </para>
    /// <para>
    /// The order matters and is the whole design: a card that has a shape the rules have no model for
    /// is "unmodelled" even if it also has a keyword, because a card that is a Saga is unimplemented
    /// whatever else it says. Keywords come next, because a card whose only printed rule is "Flying"
    /// does exactly that and nothing more. Abilities next. Last the rules the module applies without
    /// an ability of its own - an attack tax, a cost reduction - which a reader looking only for
    /// abilities cannot see.
    /// </para>
    /// </remarks>
    public static CardSupport Classify(MagicCardPool pool, CardDefinition definition) => Classify(pool, definition, face: false);

    /// <summary>How one face of a two-faced card would classify on its own (the two-part gate is the caller's job).</summary>
    internal static CardSupport ClassifyFace(MagicCardPool pool, CardDefinition definition) => Classify(pool, definition, face: true);

    private static CardSupport Classify(MagicCardPool pool, CardDefinition definition, bool face) =>
        ClassifyCore(pool, definition, face) is var support && support == CardSupport.Supported && !QuotedTokensSupported(pool, definition)
            ? CardSupport.Unimplemented : support;

    // A token with quoted abilities ("with \"This creature can't block.\"") is only as supported as those abilities: the card
    // that creates it is admitted when the token's own definition is (TokenRegistry reads the quoted text as its rules text).
    private static bool QuotedTokensSupported(MagicCardPool pool, CardDefinition definition) =>
        TokenRegistry.QuotedTokensOf(definition).All(spec => pool.RuntimeTokenDefinitionOf(spec.DefinitionId) is { } token
            && ClassifyToken(pool, token) is CardSupport.Supported or CardSupport.Vanilla
            && TokenTriggersPlaceable(pool, token));

    // CR 603.3: a token's triggered ability has to be put on the stack when it triggers; one the placement refuses is skipped in
    // cleanup (MagicRules.ForgetUnplaceableCleanupTriggers) and does nothing, so the card that makes the token is not admitted.
    private static bool TokenTriggersPlaceable(MagicCardPool pool, CardDefinition token) =>
        pool.GetAbilities(token).OfType<TriggeredAbility>().All(trigger => MagicRules.SupportsAutomaticTrigger(token, trigger));

    private static CardSupport ClassifyToken(MagicCardPool pool, CardDefinition token) => ClassifyCore(pool, token, face: true);

    private static CardSupport ClassifyCore(MagicCardPool pool, CardDefinition definition, bool face)
    {
        // Readable effects or an empty text box do not make an unmodeled cost payable.
        // A back face is never cast; its missing mana cost is not an unmodelled one.
        if (!face && !MagicPrintedManaCost.IsSupported(definition))
            return CardSupport.Unmodelled;


        // A Saga is an unmodelled FORM, decided by its type rather than by one sentence: "Chapter
        // I/II/III" is a chapter boundary only on a Saga. This check must run BEFORE the coverage
        // gate below, because Accept() answers a question about unreadable LINES and reports
        // Unimplemented - so a Saga whose chapter text the reader cannot execute was classified as
        // an unknown sentence rather than an unknown card type. The documented intent sat in dead
        // code: no Saga ever reached it while the gate came first.
        // Sagas with chapter lines are read as chapter abilities (Saga); anything else on a Saga stays unmodelled.
        if (Saga.IsSaga(definition) && Saga.FinalChapter(definition) == 0)
            return CardSupport.Unmodelled;

        // An "at end of combat" ability created by an instruction nested in another, or by an ability the card grants another
        // object, cannot be bound to its source as the end of combat step needs (EndOfCombatDelayed.UnboundCreators): refused.
        if (EndOfCombatDelayed.UnboundCreators(pool, definition).Count > 0)
            return CardSupport.Unimplemented;

        // The exact cast program is available for controlled tests, but an over-cap pile
        // can still stop combat. Do not let registration or stripped text admit the printing.
        if (CamouflageRecipe.IsAlphaCandidate(definition))
            return CardSupport.Unimplemented;

        // Like entry counters, unconditional tapped entry is implemented without a stack ability.
        if (PlainTappedCreatureRecipe.Knows(definition.Name))
            return PlainTappedCreatureRecipe.Accept(pool, definition) ? CardSupport.Supported : CardSupport.Unimplemented;

        if (pool.SemanticsOf(definition.Id) is { Manifest: null } imported
            && !ImportedTextCoverage.Accept(pool, definition, imported.UnreadableLines))
            return CardSupport.Unimplemented;

        // Joined only when both are there: string.Join over two empty strings is "\n", a line
        // break, and a card with no text at all then reads as a card with text it cannot execute.
        // Every vanilla creature in the game would be reported as broken.
        var text = definition.OracleText.Length == 0
            ? definition.RulesText
            : definition.RulesText.Length == 0
                ? definition.OracleText
                : string.Join('\n', definition.OracleText, definition.RulesText);

        // An instant or sorcery with no rules text at all is a card whose text was lost, not a vanilla card: it would be cast
        // and do nothing. Only permanents can be vanilla.
        if (text.Trim().Length == 0)
            return definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)
                ? CardSupport.Unimplemented : CardSupport.Vanilla;

        // Only one half of an Adventure or Omen card: the other half cannot be cast from this card.
        // Bonus-sheet numbering collisions (Virtue of Knowledge sharing Wilds of Eldraine 76
        // with the unrelated Vantress Visions adventure) are not pairs: only a creature
        // permanent or an actual half is gated here, other permanents fall through to their
        // own support gates below.
        if (!face && BundledMagicCatalogue.HasSeparateHalf(definition.SetCode, definition.CollectorNumber)
            && (definition.HasType(MagicCardTypes.Creature) || Adventure.IsHalf(definition.Types)
            // An artifact, enchantment or land that is the permanent half of an Adventure card (its Adventure row is in the list).
            || Adventure.HasAdventurePartner(definition.Name, definition.Types, definition.SetCode, definition.CollectorNumber)
                || definition.Types.Contains("Omen", StringComparer.OrdinalIgnoreCase))
            && pool.AdventureOf(definition) is null && pool.PlayableLandBackOf(definition) is null
            && pool.PlayableTransformBackOf(definition) is null
            // A paired separate half registered as its own spell (loader pairing) is castable as printed.
            && !pool.HasSpell(definition.Id))
            return CardSupport.Unimplemented;
        // A flip card is admitted by its unflipped half, and only when its flipped half is supported too (CR 710). The flipped
        // half's own row keeps the verdict it had before flip cards existed (not narrowed here).
        if (!face && FlipCards.IsFace(definition) && !FlipCards.IsBack(definition) && pool.PlayableFlipBackOf(definition) is null)
            return CardSupport.Unimplemented;
        // A transforming card is admitted by its front, and only when the face it transforms into is supported too.
        if (!face && Transforming.IsFace(definition.Name, definition.SetCode, definition.CollectorNumber)
            && (Transforming.IsBack(definition) || pool.PlayableTransformBackOf(definition) is null))
            return CardSupport.Unimplemented;
        // A registered fragment cannot certify a card whose triggers cannot enter the normal stack path.
        if (pool.HasUnavailableImportedTriggers(definition) || pool.HasUnavailableImportedIntimidateText(definition)
            || pool.HasUnavailableImportedFearText(definition))
            return CardSupport.Unimplemented;

        if (pool.HasUnavailableImportedEvasionText(definition))
            return CardSupport.Unimplemented;

        // The Battle for Zendikar duals get their mana abilities from their land types at runtime,
        // so they do not have a separately registered ability for the generic heuristic to count.
        if (BattleLandRecipe.Knows(definition.Name))
            return BattleLandRecipe.Accept(pool, definition) ? CardSupport.Supported : CardSupport.Unimplemented;
        if (TurbulentLandRecipe.Knows(definition.Name))
            return TurbulentLandRecipe.Accept(pool, definition) ? CardSupport.Supported : CardSupport.Unimplemented;
        if (SurveilLandRecipe.Knows(definition.Name))
            return SurveilLandRecipe.Accept(pool, definition) ? CardSupport.Supported : CardSupport.Unimplemented;

        // A single registered fragment never certifies a two-face physical card.
        if (definition.Name.Contains(" // ", StringComparison.Ordinal))
            return pool.SemanticsOf(definition.Id)?.SplitFaces?.Matches(definition) == true
                && pool.GetSplitSpellPrograms(definition.Id) is not null
                ? CardSupport.Supported : CardSupport.Unimplemented;

        // An instant or sorcery is cast only with its registered spell program (MagicRules refuses the cast otherwise), so no
        // keyword, other-zone ability or rules-module sentence beside an unread program admits it.
        if (!face && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            && !MagicCardTypes.IsPermanent(definition.Types) && !pool.HasSpell(definition.Id))
            return UnmodelledMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                ? CardSupport.Unmodelled : CardSupport.Unimplemented;

        // Epic copies keep the original's targets, which are not recorded: only epic spells without targets are admitted.
        if (!face && Epic.Has(definition) && pool.GetTargetSpecs(definition).Count > 0)
            return CardSupport.Unimplemented;
        // A spell keyword no module implements (Storm, Rebound, Retrace, ...) is not ignored beside a readable program.
        if (!face && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            && !MagicCardTypes.IsPermanent(definition.Types) && UnimplementedSpellKeywords.Has(definition))
            return CardSupport.Unimplemented;

        // A keyword seen inside "equipped creature has ..." is not whole Equipment support.
        // Match cast refusal instead of counting the generic empty-artifact fallback as playable.
        // Runtime tokens are never cast: an Equipment token (Blacksmith's Sword) is admitted by its
        // own equip program instead of a spell program it cannot have.
        if (EquipmentAttachment.IsEquipment(definition) && pool.RuntimeTokenDefinitionOf(definition.Id) is null
            && (!pool.HasSpell(definition.Id) || !(ImportedTextCoverage.AcceptEquipmentProgram(pool, definition) || GoadingEquipment.Accept(pool, definition))))
            return CardSupport.Unimplemented;

        // The entry replacement is applied by the rules module, not registered on the stack.
        if (RaidEntryRecipe.EntersWithCounter(pool, definition))
            return CardSupport.Supported;
        // A creature whose only printed ability is Dash: the dashed cast is offered by the rules module.
        if (((Dash.CostOf(definition) ?? Morph.CostOf(definition)) is not null || (Escape.CostOf(definition) is not null || Warp.CostOf(definition) is not null
                || Impending.CostOf(definition) is not null
                || definition.OracleText.Split('$').Any(line => ConditionalAlternativeCost.IsLine(line) || Mayhem.IsLine(line) || Assist.IsLine(line) || Sneak.IsLine(line) || Emerge.IsLine(line) || WebSlinging.IsLine(line) || BorderpostAltCost.IsLine(line) || Disturb.IsLine(line) || Bargain.IsLine(line) || CastSacrifice.IsLine(line, definition.Name) || CastSacrifice.IsPlainLine(line, definition.Name) || ExileCastCost.IsLine(line, definition.Name) || CastOnlyIfAnotherSpellThisTurnStatics.IsLine(definition.Name, line)))
                && MagicCardTypes.IsPermanent(definition.Types))
            && pool.SemanticsOf(definition.Id) is { Manifest: null })
            return CardSupport.Supported;

        // A changeling keyword or a Cycling ability does not certify the spell it sits next to: an instant or sorcery still needs
        // its own registered spell program, or the card could be cycled (or carry changeling) but not be cast.
        if (!MagicCardTypes.IsPermanent(definition.Types) && !pool.HasSpell(definition.Id)
            && (definition.HasKeyword(MagicKeywords.Changeling) || pool.GetActivatedAbilities(definition).Any(CyclingRecipe.IsCycling)))
            return UnmodelledMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                ? CardSupport.Unmodelled : CardSupport.Unimplemented;

        // Soulbond permanents whose whole program is the pairing choice and its live grants (Soulbond):
        // Flowering Lumberknot carries no keyword line in this catalogue, so the keyword shortcut misses it.
        if (Soulbond.HasSoulbond(definition) && Soulbond.Accept(pool, definition))
            return CardSupport.Supported;

        // Tetsuko Umezawa's whole text is one evasion static the keyword shortcut misses.
        if (TetsukoStatics.IsSource(definition) && TetsukoStatics.Accept(pool, definition))
            return CardSupport.Supported;

        // Aegis of the Gods' whole text is one player-hexproof static.
        if (PlayerHexproofStatics.IsSource(definition) && PlayerHexproofStatics.Accept(pool, definition))
            return CardSupport.Supported;

        // Ivory Mask's whole text is one player-shroud static.
        if (PlayerShroudStatics.IsSource(definition) && PlayerShroudStatics.Accept(pool, definition))
            return CardSupport.Supported;

        // Sunglasses of Urza's whole text is its white-as-red spend static.
        if (SunglassesStatics.IsSource(definition) && SunglassesStatics.Accept(pool, definition))
            return CardSupport.Supported;

        // Primal Clay's whole text is its as-enters form choice.
        if (PrimalClayForms.Of(definition) && PrimalClayForms.Accept(pool, definition))
            return CardSupport.Supported;

        if (definition.Keywords.Count > 0)
            return CardSupport.Supported;

        if (pool.GetAbilities(definition).Count > 0
            || pool.GetActivatedAbilities(definition).Count > 0
            || pool.GetTriggeredAbilities(definition).Count > 0
            || pool.HasSpell(definition.Id))
        {
            return CardSupport.Supported;
        }

        // A permanent whose whole printed text is its self-cost rule (Marshmist Titan, Shadow of
        // Mortality, Fungal Colossus) does something without a keyword or an ability; the "where X
        // is" marker must not classify a fully read self-cost card as unmodelled.
        if (MagicCardTypes.IsPermanent(definition.Types)
            && definition.OracleText.Split('$').Any(line => line.Trim().Length > 0)
            && definition.OracleText.Split('$').Where(line => line.Trim().Length > 0)
                .All(line => SelfCostCounting.Read(definition.Name, line.Trim()) is not null))
            return CardSupport.Supported;

        // Der Marker erst NACH der Faehigkeits-Tabelle, und das ist eine Korrektur, keine Reihenfolge.
        //
        // "where X is" stand ueber der Tabelle und wurde deshalb zu einem Veto: 1852 Karten tragen den
        // Satz, und 74 davon liest der Interpreter heute vollstaendig - darunter Esper Sentinel, dessen
        // Zahlungspreis genau aus "where X is Esper Sentinel's power" gelesen wird. Ein Textmarker, der
        // eine Faehigkeit NICHT ausschliesst, ist keine Klassifikation, sondern eine Verweigerung, und
        // sie meldete 180 Karten als unlesbar, die laufen.
        //
        // Die Reihenfolge ist damit umgekehrt und die richtige Reihenfolge: was der Engine kann, ist
        // unterstuetzt; was uebrig bleibt und einen Marker traegt, ist eine Form, die sie nicht kennt.
        if (UnmodelledMarkers.Any(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            return CardSupport.Unmodelled;

        // A card whose whole printed text is a rule the rules module applies without a Fähigkeit
        // does something, and a card that does something the audit cannot see is a card the report
        // calls broken when it is not. Same question as the ability tables above, one more place the
        // answer can live: Propaganda's attack tax and Herald's Horn's cost reduction are both read
        // by the rules module rather than resolved from a Fähigkeit.
        if (OracleInterpreter.ReadAttackTax(definition.OracleText) is not null
            || OracleInterpreter.CreatureTypeCostReductionOf(definition.OracleText) > 0
            || CountingCharacteristics.Of(definition) is not null
            // "Hotshot Mechanic crews Vehicles as though its power were 2 greater." (Crew.BonusOf):
            // the whole text is one such line, and the bonus is read when a crew is counted.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$')
                .Where(line => line.Trim().Length > 0).All(line => Crew.IsBonusLine(line, definition.Name))
            || MagicCardTypes.IsPermanent(definition.Types) && KindCostReduction.Of(definition.OracleText).Count > 0
            || MagicCardTypes.IsPermanent(definition.Types) && KindCostReduction.IncreasesOf(definition.OracleText).Count > 0
            || MagicCardTypes.IsPermanent(definition.Types) && SelfCostCounting.Of(definition).Count > 0
            || definition.HasType(MagicCardTypes.Creature) && definition.OracleText.Split('$').Any(line => PoisonDamage.ReadToxic(line) is not null)
            || MagicCardTypes.IsPermanent(definition.Types) && (PrintedEntryCounterSentence.Of(definition).Count > 0
                || PrintedEntryCounterSentence.DeathCountEntryOf(definition) is not null
                || PrintedEntryCounterSentence.GraveyardCountEntryOf(definition) is not null)
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(PrintedEntryCounterSentence.IsGroupEntryLine)
            || MagicCardTypes.IsPermanent(definition.Types) && CastSpentEntryCounters.Has(definition)
            || StaticCreatureGrants.ProgramsOf(definition).Count > 0
            || definition.HasType(MagicCardTypes.Creature) && AttackLandRequirement.Of(definition) is not null
            || definition.HasType(MagicCardTypes.Creature) && AttackConditionStatics.Of(definition) is not null
            || definition.HasType(MagicCardTypes.Creature) && AttackSetConditionStatics.Of(definition) is not null
            || definition.HasType(MagicCardTypes.Creature) && BlockConditionStatics.Has(definition)
            || AdditionalBlocks.Of(definition) is not null
            || CombatDamageStatics.Has(definition)
            // Muldrotha, the Gravetide: the graveyard plays are offered where cards are played (MuldrothaPermission).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(MuldrothaPermission.IsLine)
            // Worship / Ali from Cairo: the life-total floor the damage path reads (LifeFloorStatics).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => LifeFloorStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && ManaRetention.HasStatic(definition)
            // Furnace of Rath / Dictate of the Twin Gods: the damage-doubling replacement (DamageDoublingStatics).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => DamageDoublingStatics.IsLine(line))
            // Veteran Bodyguard: the unblocked-damage redirection (VeteranBodyguardStatics).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => VeteranBodyguardStatics.IsLine(line))
            // Evil Eye: "Non-Eye creatures you control can't attack" (EvilEyeStatics, in CanAttack).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => EvilEyeStatics.IsLine(line))
            // Akron Legionnaire: restricted attack permission (AkronLegionnaireStatics, in CanAttack).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => AkronLegionnaireStatics.IsLine(line))
            // Bedlam: "Creatures can't block." static block restriction.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => BedlamStatics.IsLine(line))
            // Razorjaw Oni: black creatures can't block.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => RazorjawOniStatics.IsLine(line))
            // Moat: creatures without flying can't attack.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => MoatStatics.IsLine(line))
            // Magistrate's Veto: white and blue creatures can't block.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => MagistratesVetoStatics.IsLine(line))
            // Light of Day: black creatures can't attack or block.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => LightOfDayStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => SongOfSerenityStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => KulrathKnightStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => SpittingDilophosaurusStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => NamedCreatureCombatBanStatics.IsLine(line))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => OpponentDamageStaysStatics.IsLine(line))
            // Bower Passage: flying creatures can't block creatures you control.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => BowerPassageStatics.IsLine(line))
            // Frenetic Raptor: Beasts can't block.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => FreneticRaptorStatics.IsLine(line))
            // Blazing Archon: Creatures can't attack you.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => BlazingArchonStatics.IsLine(line))
            // Peacekeeper: Creatures can't attack.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => PeacekeeperStatics.IsLine(line))
            // Reverence: Creatures with power 2 or less can't attack you.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => ReverenceStatics.IsLine(line))
            // Silent Arbiter: one attacker / one blocker per combat.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => SilentArbiterStatics.IsLine(line))
            || UnblockedDamageAssignment.Has(definition)
            || LureRequirement.Has(definition) || LureRequirement.HasMustBeBlocked(definition)
            || DoesNotUntapSentence.Has(definition)
            || MagicCardTypes.IsPermanent(definition.Types) && Kicker.EntryCountersOf(definition) > 0
            || MagicCardTypes.IsPermanent(definition.Types) && Multikicker.EntryCounterKindOf(definition) is not null
            || definition.HasType(MagicCardTypes.Creature) && MagicRules.BloodthirstOf(definition) is not null
            || definition.HasType(MagicCardTypes.Creature) && AttackRequirement.Of(definition)
            || definition.HasType(MagicCardTypes.Creature) && AloneRestriction.Has(definition)
            || definition.HasType(MagicCardTypes.Creature) && SelfEvasion.Of(definition).Count > 0
            // Cast and entry rules the rules module applies to the card itself: Convoke/Improvise/Delve (Convoke), Riot/Unleash
            // (EntryCounterChoice), Sunburst and "enters with a counter for each color spent" (SpentManaEntry).
            || MagicCardTypes.IsPermanent(definition.Types) && Convoke.Has(definition)
            || definition.HasType(MagicCardTypes.Creature) && EntryCounterChoice.Of(definition) is not null
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(EntryCounterChoice.IsGrantLine)
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(ChosenColorLandManaBonus.IsLine)
            || Devour.Of(definition) is not null
            || definition.OracleText.Split('$').Any(line => Devour.IsDevouredFlyingTrampleLine(definition.Name, line))
            || MagicCardTypes.IsPermanent(definition.Types) && AsEntersCopy.Of(definition) is not null
            || ShuffleInsteadOfGraveyard.Has(definition) || ExileInsteadOfGraveyard.Has(definition)
            || ZoneChangeReplacements.Has(definition)
            // A land whose printed basic land types supply its mana abilities (CR 305.6, MagicRules' intrinsic land abilities) and
            // whose only text is reminder text (Dryad Arbor).
            || definition.HasType(MagicCardTypes.Land) && definition.Types.Any(type => type.Split(' ').Any(word =>
                word is "Plains" or "Island" or "Swamp" or "Mountain" or "Forest"))
                // A land creature printing without printed toughness would be a 0/0 (a catalogue gap, not the card).
                && (!definition.HasType(MagicCardTypes.Creature) || definition.Stats.Toughness > 0)
            // A leveler's bands (LevelUp): base power and toughness and conditioned statics.
            || LevelUp.Of(definition.OracleText) is { } leveler && StaticCreatureGrants.ReadsLevelBands(leveler, definition.Name)
            || Station.Of(definition.OracleText) is { } craft && StaticCreatureGrants.ReadsBandLines(craft.Bands.SelectMany(band => band.Lines), definition.Name,
                line => line.Contains(':') || Station.IsImpliedCombatTrigger(craft, line, definition.Name))
            // A permanent whose whole text is reminder parentheticals (Icehide Golem's "{S} can be paid
            // with one mana from a snow permanent.") does everything its type line says.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Length > 0
                && definition.OracleText.Split('$').All(field => field.Trim().StartsWith('('))
            // "~ can't be countered." and "Creature spells you control can't be countered." (UncounterableSentence).
            || MagicCardTypes.IsPermanent(definition.Types) && (UncounterableSentence.Of(definition)
                || definition.OracleText.Split('$').Any(line => UncounterableSentence.ReadStatic(line) is not null))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line =>
                SpentManaEntry.IsLine(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, line))
            // Rules-module statics read from the printed line without a registered ability.
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line =>
                GrantedAbilities.IsLine(line) || FlashPermissions.IsLine(definition.Name, line)
                || SelfDamagePrevention.IsLine(line, definition.Name) || DamagePreventionStatics.IsLine(definition, line)
                || OriginSpellDiscounts.IsNonHandLine(line) || OriginSpellDiscounts.IsFirstArtifactLine(line)
                || OriginSpellDiscounts.IsSecondSpellLine(line) || NoncombatDamageBonus.IsLine(line)
                || DiceRollTriggers.IsReplacementLine(line) || MagicLossProtection.IsStaticProtectionLine(line)
                || line.Trim() == "You have no maximum hand size."
                || PreventCombatDamageToAndByTargetEffect.IsStaticLine(line, definition.Name) is not null)
            // Replacements and permissions the rules module reads from the printed line (CounterReplacement, LifeGainReplacement,
            // TargetedSpellTax, LandPlayPermissionLines).
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => Devotion.IsLine(line) || CounterReplacement.IsLine(line) || CounterReplacementStatics.IsLine(line)
                || LifeGainReplacement.Read(line) is not null || LifeGainReplacement.IsPreventionLine(line) || DrawDoublingStatics.IsLine(line) || TokenDoublingStatics.IsLine(line) || TargetedSpellTax.Read(definition.Name, line) is not null
                || LandPlayPermissionLines.Read(line) is not null || OpponentEntryTapped.Read(line) is not null || CastRestrictions.IsLine(line)
                || UntapStepRules.IsLine(line) || OthersUntapStep.IsLine(line) || KeywordAttackGate.IsLine(line) || GlobalLandTypeStatics.IsLine(line) || AllCreaturesBlockRule.IsLine(line, definition.Name) || DrawStepRules.IsStaticLine(line) || OptionalUntapChoice.IsLine(line, definition.Name) || TimeVaultSkip.IsLine(line) || Saddle.IsLine(line) || OracleInterpreter.ReadAttackTax(line) is not null || OtherZoneLandPlays.IsLine(line) || LibraryTopPermissions.IsLine(line)
                || OpeningHandPermanents.IsLine(line, definition.Name))
            || MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => BlockPermissionStatics.IsLine(definition.Name, line))
            // A prepared permanent whose whole printed ability is "enters prepared" and whose inset prepare spell is a
            // registered, supported spell: the entry hook marks it prepared and creates the castable copy in exile.
            || MagicCardTypes.IsPermanent(definition.Types) && PrepareSpells.Read(definition) is not null
                && pool.PrepareDefinitionOf(definition.Id) is { } preparedSpell && pool.HasSpell(preparedSpell.Id)
            || (definition.HasType(MagicCardTypes.Creature) || definition.HasType("Vehicle")) && (PrintedRestrictions.CannotBlock(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotBeBlocked(definition.OracleText, definition.Name)
                || PrintedRestrictions.CanBlockOnlyFlying(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotBlockCreatureSubtype(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBlockCreatureQuality(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBlockCreaturesWithPowerOrGreater(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBlockCreatureQualityWithPowerOrGreater(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBlockOrBeBlockedByPowerOrGreater(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBeBlockedByPowerOrGreater(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBeBlockedByPowerAtMost(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBeBlockedByNonSubtype(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBeBlockedByTwoSubtypes(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBeBlockedByTokens(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotBeBlockedByEnchantedOrEnchantmentCreatures(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotBeBlockedByNamelessCreatures(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotBeBlockedBySubtypes(definition.OracleText, definition.Name) is not null
                || PrintedRestrictions.CannotBlockCreaturesWithPowerGreaterThanOwnPower(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotAttackOrBlockIfEnchantmentOnBattlefield(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotAttackDuringExtraTurns(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotAttackIfAttackedDuringYourLastTurn(definition.OracleText, definition.Name)
                || PrintedRestrictions.CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPower(definition.OracleText, definition.Name) is not null))
        {
            return CardSupport.Supported;
        }

        return CardSupport.Unimplemented;
    }

    private static void Add(List<string> bucket, string name)
    {
        if (!bucket.Contains(name, StringComparer.OrdinalIgnoreCase))
            bucket.Add(name);
    }
}
