// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Card data and the format/deck rules that go with it. The pool owns three things the rules
/// module must not own: which cards exist, what they cost and target, and whether a submitted
/// deck is legal for the chosen format.
///
/// This is also the single place a data-driven provider (Scryfall, MTGJSON, a hand-made file)
/// plugs in, so swapping the card source never touches the rules.
/// </summary>
public sealed partial class MagicCardPool : ICardPool
{
    /// <summary>
    /// The starting life total for a Magic lobby.
    /// </summary>
    /// <param name="formatName">The format the lobby named, if any.</param>
    /// <param name="commander">Whether the lobby asked for the Commander rules.</param>
    /// <param name="wunsch">The life total the lobby asked for, or zero for "no opinion".</param>
    /// <remarks>
    /// <para>
    /// One place, because this answer was in two - the server's registration and the registry a
    /// lobby builds for itself - and two answers to one question drift. They had already: one fell
    /// back to Constructed's twenty when the lobby had no opinion and the other did not, so a lobby
    /// with fifteen lives got fifteen on one path and twenty on the other, depending on which
    /// registry it had been handed.
    /// </para>
    /// <para>
    /// CR 907.10b: Commander fixes forty, and the lobby's number does not override it. Everything
    /// else is the lobby's decision - fifteen is a legitimate choice for a six-player game, and a
    /// format rule that overruled it would take that away.
    /// </para>
    /// </remarks>
    public static int Startleben(string? formatName, bool commander, int wunsch)
    {
        // A format from magic.wizards.com/en/formats names its own number (Brawl 25, Commander 1v1 40,
        // Standard 20), and the lobby's number does not override it - the same reasoning as Commander's 40
        // below, which these formats share with Commander rather than with the house formats.
        if (MagicFormat.ByName(formatName) is { OfficialRules: true } official)
            return official.StartingLife;

        if (commander || formatName == MagicFormat.Commander.Name)
            return MagicFormat.Commander.StartingLife;

        return wunsch > 0 ? wunsch : MagicFormat.Constructed.StartingLife;
    }

    private readonly Dictionary<string, CardDefinition> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CardDefinition> _runtimeTokenDefinitions = new(StringComparer.Ordinal);

    /// <summary>
    /// The pool an owned per-match domain was copied from, or null for a pool that owns itself.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Read-only, and only for what the domain did not have when it was taken.</b> An owned domain
    /// is the executable graph one match certified before its first card was dealt; a registration
    /// that arrives on the shared pool afterwards cannot replace an entry the domain copied, because
    /// the copy is what the match reads. The fallback exists for the other direction: a host that
    /// registers a definition after a match started (tests and tooling do this) would otherwise find
    /// its card invisible. Such a card is outside the certified domain, cannot enter a seat's deck or
    /// a restored snapshot, and is refused at token creation - see
    /// <see cref="IsCertified"/>.
    /// </para>
    /// <para>
    /// This is the honest boundary, not a sandbox: an in-process caller that already holds the domain
    /// object can register into it, and nothing here claims otherwise.
    /// </para>
    /// </remarks>
    private MagicCardPool? _inherited;

    /// <summary>The pool an owned domain was copied from, or this pool when it owns itself.</summary>
    /// <remarks>
    /// A rules module can outlive a match - a caller that starts a second engine on it, or a test that
    /// rolls one back - and the second match must certify against the shared pool, not against the
    /// domain the first match took. That is what this answers, and it is why a domain is never reused
    /// as the source of another domain.
    /// </remarks>
    internal MagicCardPool SharedPool => _inherited ?? this;

    /// <summary>What the catalogue import could read of a card, per definition id.</summary>
    private readonly Dictionary<string, CardSemantics> _semantics = new(StringComparer.Ordinal);

    /// <summary>Definitions the match admitted before it started.</summary>
    private readonly HashSet<string> _certified = new(StringComparer.Ordinal);

    /// <summary>Definitions whose executable program this module wrote itself, by id.</summary>
    /// <remarks>
    /// <para>
    /// A recorded fact, not a caller's claim: only module code can add an entry
    /// (<see cref="RegisterModuleCard"/> and <see cref="MarkModuleRecipes"/> are internal), and the
    /// set is a finite table this module owns - <see cref="StarterCards"/> and
    /// <see cref="MagicToken"/>. Admission reads it to tell a module recipe, whose program is in this
    /// assembly and reviewable, from a program some host registered into the pool.
    /// </para>
    /// <para>
    /// It is not a trust label: it says where the program came from, and the audit still refuses a
    /// module recipe whose program is ambivalent - see <see cref="ClosedDomainAdmission"/>.
    /// </para>
    /// </remarks>
    private readonly HashSet<string> _moduleRecipes = new(StringComparer.Ordinal);

    /// <summary>Why a definition was not admitted, for the operator channel only.</summary>
    private readonly Dictionary<string, string> _refusals = new(StringComparer.Ordinal);

    /// <summary>
    /// What a catalogue import read of one card, and the exact program it registered for it.
    /// </summary>
    /// <param name="UnreadableLines">Printed sentences the interpreter could not turn into behaviour.</param>
    /// <param name="Manifest">The manifest the loader found for this printing, when there was one.</param>
    /// <param name="Spell">The spell ability the import registered, or null when it registered none.</param>
    /// <param name="Abilities">The triggered and static abilities the import registered.</param>
    /// <param name="Targets">The target specs the import registered for the spell.</param>
    /// <param name="Costs">The cost list the import registered, when it registered one.</param>
    /// <param name="Definition">The definition the import built, to tell it from one a caller registered over it.</param>
    /// <remarks>
    /// <para>
    /// <b>Written by the importer, never by a caller.</b> The record used to be public and carried
    /// booleans a caller could set: a probe set "manifest applied, zero unread lines" for an unread
    /// card and the match admitted it. A claim about a read is only worth something if the reader
    /// made it, so this is written where the reading happens and is not reachable from outside the
    /// module.
    /// </para>
    /// <para>
    /// <b>The program is part of the record.</b> A card whose text was read completely is still not
    /// the card that was read if the executable program is later replaced - the audit would certify
    /// the text while the game ran something else. Keeping the registered objects lets admission
    /// compare identity against what is in the pool now, and refuse when they disagree.
    /// </para>
    /// <para>
    /// A card with no record was registered directly by code - a hand-written recipe or a token -
    /// and has no imported text it could have been misread from.
    /// </para>
    /// </remarks>
    internal readonly record struct CardSemantics(
        int UnreadableLines,
        CardManifest? Manifest,
        ICardAbility? Spell,
        IReadOnlyList<ICardAbility> Abilities,
        IReadOnlyList<ITargetSpec> Targets,
        IReadOnlyList<ICost> Costs,
        MagicSplitCardFaces? SplitFaces,
        IReadOnlyList<MagicSplitSpellAbility>? SplitPrograms = null,
        CardDefinition? Definition = null)
    {
        /// <summary>Whether a manifest exists for this printing.</summary>
        public bool ManifestPresent => Manifest is not null;
    }
    private readonly Dictionary<string, string> _decks = new(StringComparer.Ordinal);

    /// <summary>Which deck each seat plays. Assigned by match setup, never inferred from seat order.</summary>
    private readonly Dictionary<PlayerId, string> _decksByPlayer = new();
    private readonly Dictionary<string, List<string>> _deckLists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _deckCommanders = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _uploadedCommanders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CardTiming> _timings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ITargetSpec[]> _targets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<ICost>> _costs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ICardAbility> _spells = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<ICardAbility>> _abilities = new(StringComparer.Ordinal);

    /// <summary>
    /// The loyalty a permanent prints, keyed by definition id. Only planeswalkers (and the few other
    /// cards that print a loyalty value) have an entry.
    /// </summary>
    /// <remarks>
    /// Held on the pool rather than on <c>CardDefinition</c> because loyalty is a Magic number: the
    /// core's definition type is shared by every game in this engine, and a field it cannot interpret
    /// would be a rule hiding in the data layer.
    /// </remarks>
    private readonly Dictionary<string, int> _loyalty = new(StringComparer.Ordinal);

    public IReadOnlyCollection<CardDefinition> Definitions =>
        _inherited is null
            ? _definitions.Values
            : _definitions.Values
                .Concat(_inherited.Definitions.Where(definition => !_definitions.ContainsKey(definition.Id)))
                .ToList();

    /// <summary>
    /// Loads every registered definition into a match's card registry. This is the bridge between
    /// the data layer and a running match: the registry owns the mutable instances, the pool owns
    /// the immutable definitions, and neither has a reference to the other.
    /// </summary>
    public void LoadInto(CardRegistry registry)
    {
        foreach (var id in _definitions.Keys.ToList())
        {
            var definition = _definitions[id];
            // Merge for this registry only. Writing back into the reusable pool would
            // append the same registered abilities again on every subsequent match load.
            if (_abilities.TryGetValue(id, out var abilities))
            {
                definition = CloneWithAbilities(
                    definition,
                    definition.Abilities.Concat(abilities).ToList());
            }

            registry.RegisterDefinition(definition);
        }

        foreach (var definition in _runtimeTokenDefinitions.Values)
            registry.RegisterDefinition(definition);
        registry.DeriveDefinitionsWith(SizedTokenOf);

        // Definitions a host registered on the shared pool after this domain was taken. They are
        // outside the certified domain; they still need a registry entry or a card the host placed
        // itself has no name to show.
        if (_inherited is not null)
        {
            foreach (var definition in _inherited.Definitions)
            {
                if (!_definitions.ContainsKey(definition.Id))
                    registry.RegisterDefinition(definition);
            }
        }
    }

    // Derived tokens are runtime dependencies, not cards to offer in a deck or catalogue search.
    internal void RegisterRuntimeToken(CardDefinition definition) => _runtimeTokenDefinitions.TryAdd(definition.Id, definition);

    /// <summary>
    /// Whether this pool already holds an exact runtime-token dependency for planning. This is
    /// metadata availability, not match certification, and never exposes tokens through deck lookup.
    /// </summary>
    public bool HasRuntimeTokenDefinition(string definitionId) =>
        _runtimeTokenDefinitions.ContainsKey(definitionId) || SizedTokenOf(definitionId) is not null;

    internal CardDefinition? RuntimeTokenDefinitionOf(string definitionId) =>
        _runtimeTokenDefinitions.GetValueOrDefault(definitionId) ?? SizedTokenOf(definitionId) ?? _inherited?.RuntimeTokenDefinitionOf(definitionId);

    // "Create an X/X green Ooze creature token": one token for every X, each with the id its size gives it.
    private readonly Dictionary<string, TokenDefinitionSpec> _sizedTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CardDefinition?> _sizedDefinitions = new(StringComparer.Ordinal);

    [GeneratedRegex(@"\A(?<head>token:[^:]+:)(?<size>\d{1,9})/\k<size>(?<rest>:.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex SizedTokenId();

    internal void RegisterSizedToken(TokenDefinitionSpec spec)
    {
        if (SizedTokenId().Match(spec.DefinitionId) is { Success: true } id)
            _sizedTokens.TryAdd(id.Groups["head"].Value + id.Groups["rest"].Value, spec);
    }

    private CardDefinition? SizedTokenOf(string definitionId) => _sizedTokens.Count == 0 ? null : _sizedDefinitions.GetOrAdd(definitionId, asked =>
    {
        if (SizedTokenId().Match(asked) is not { Success: true } id
            || !_sizedTokens.TryGetValue(id.Groups["head"].Value + id.Groups["rest"].Value, out var spec)) return null;
        var size = int.Parse(id.Groups["size"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var sized = spec with { Power = size, Toughness = size };
        return sized.DefinitionId == asked ? TokenRegistry.DefinitionOf(sized) : null;
    });

    /// <summary>The runtime token whose (quoted) abilities include this one: a token's dies trigger outlives the token (CR 603.10a).</summary>
    internal CardDefinition? RuntimeTokenWithAbility(ICardAbility ability) =>
        _runtimeTokenDefinitions.Values.FirstOrDefault(token => token.Abilities.Contains(ability)) ?? _inherited?.RuntimeTokenWithAbility(ability);

    /// <summary>
    /// Registers a definition whose program this module wrote, and records that it did.
    /// </summary>
    /// <remarks>
    /// Internal on purpose. Admission has to be able to tell a module recipe from a program a host
    /// registered, and a public way to say "this one is mine" would be exactly the caller label the
    /// audit is not allowed to accept. Only code in this assembly can make the statement.
    /// </remarks>
    internal void RegisterModuleCard(CardDefinition definition, CardTiming timing)
    {
        Register(definition, timing);
        _moduleRecipes.Add(definition.Id);
    }

    /// <summary>
    /// Records that this module wrote the programs of these definitions.
    /// </summary>
    /// <remarks>
    /// For a module-owned builder that registers a table in several steps - a card, then its ability,
    /// then its spell. <see cref="StarterCards.Build"/> registers a fresh pool it fully owns, so the
    /// set it marks is exactly the starter table and nothing a caller added afterwards.
    /// </remarks>
    internal void MarkModuleRecipes(IEnumerable<string> definitionIds)
    {
        ArgumentNullException.ThrowIfNull(definitionIds);

        foreach (var id in definitionIds)
            _moduleRecipes.Add(id);
    }

    // A public recipe builder must never certify an existing or orphaned caller program.
    // Owned domains also have inherited state, so only an unoccupied shared pool is safe.
    internal void RequireUnoccupiedRecipeId(string id)
    {
        if (_inherited is not null || _definitions.ContainsKey(id) || _runtimeTokenDefinitions.ContainsKey(id)
            || _spells.ContainsKey(id) || _abilities.ContainsKey(id) || _targets.ContainsKey(id)
            || _costs.ContainsKey(id) || _timings.ContainsKey(id) || _loyalty.ContainsKey(id)
            || _semantics.ContainsKey(id) || _moduleRecipes.Contains(id) || _certified.Contains(id)
            || _refusals.ContainsKey(id) || _importedTriggeredCards.Contains(id)
            || _incompleteImportedTriggerText.Contains(id) || _incompleteImportedFearText.Contains(id)
            || _incompleteImportedIntimidateText.Contains(id) || _incompleteImportedEvasionText.Contains(id))
            throw new InvalidOperationException($"Cannot register a module recipe over existing card state: {id}.");
    }

    /// <summary>Copy of a definition with a different ability set. Shared with the data loader.</summary>
    public static CardDefinition CloneWithAbilities(CardDefinition source, IReadOnlyList<ICardAbility> abilities) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            OracleText = source.OracleText,
            RulesText = source.RulesText,
            Types = source.Types,
            Keywords = source.Keywords,
            Tags = source.Tags,
            Stats = source.Stats,
            Costs = source.Costs,
            Abilities = abilities,
            ManaValue = source.ManaValue,
            ManaColors = source.ManaColors,
            PrintedManaCost = source.PrintedManaCost,
            SetCode = source.SetCode,
            CollectorNumber = source.CollectorNumber,
            Rarity = source.Rarity,
            RulesVersion = source.RulesVersion,
            Extra = source.Extra,
            LocalizedNames = source.LocalizedNames,
        };

    /// <summary>
    /// Card definitions by id, so a match can be seeded without knowing the concrete pool type.
    /// </summary>
    public IReadOnlyCollection<string> DefinitionIds =>
        _inherited is null
            ? _definitions.Keys
            : _definitions.Keys
                .Concat(_inherited.DefinitionIds.Where(id => !_definitions.ContainsKey(id)))
                .ToList();

    /// <summary>
    /// Registers a card. Returns the pool, not the definition, so registrations can be chained
    /// with WithCosts/WithTargets/RegisterSpell in one expression.
    /// </summary>
    public MagicCardPool Register(CardDefinition definition, CardTiming timing)
    {
        _nameIndex = null;

        if (string.IsNullOrWhiteSpace(definition.Id))
            throw new ArgumentException("Card definition needs an id.", nameof(definition));

        _definitions[definition.Id] = definition;
        _timings[definition.Id] = timing;
        _targets[definition.Id] = Array.Empty<ITargetSpec>();
        _costs[definition.Id] = definition.Costs.ToList();
        // A caller replacing a known id must not inherit that id's module-owned program claim.
        // Internal builders explicitly mark their completed recipes after registration.
        _moduleRecipes.Remove(definition.Id);
        _splitSpells.Remove(definition.Id);
        return this;
    }

    public void RegisterDeck(string deckId, params string[] cardIds) =>
        RegisterDeck(deckId, (IReadOnlyList<string>)cardIds);

    /// <summary>
    /// Registers a deck from a list. This overload exists so a data file can register a deck
    /// without flattening it into params, and so an unknown card is reported rather than thrown,
    /// which keeps a bad data file from taking down the caller.
    /// </summary>
    public void RegisterDeck(string deckId, IReadOnlyList<string> cardIds)
    {
        if (cardIds.Count == 0)
            throw new ArgumentException($"Deck '{deckId}' is empty.", nameof(deckId));

        foreach (var id in cardIds)
        {
            if (DefinitionEntry(id) is null)
                throw new ArgumentException($"Deck '{deckId}' references unknown card '{id}'.", nameof(cardIds));
        }

        _decks[deckId] = deckId;
        _deckLists[deckId] = cardIds.ToList();
        _deckCommanders.Remove(deckId);
        ForgetDeckSignatureSpell(deckId);
        ForgetDeckPartner(deckId);
    }

    /// <summary>Registers an explicit single legendary-creature commander without inferring one from the deck.</summary>
    /// <remarks>
    /// A legendary planeswalker is registered too, for Brawl (magic.wizards.com/en/formats/brawl). Which kind a
    /// format accepts is the format's question, asked where the deck is validated
    /// (<see cref="CommanderDeckLegality"/>): <c>commander</c> still refuses a planeswalker there.
    /// </remarks>
    public void RegisterDeck(string deckId, IReadOnlyList<string> cardIds, string? commanderDefinitionId)
    {
        if (commanderDefinitionId is not null
            && (!_definitions.TryGetValue(commanderDefinitionId,out var definition)
                || !IsRegistrableCommander(definition)
                || cardIds.Count(id=>id==commanderDefinitionId)!=1))
            throw new ArgumentException("Only one explicitly designated legendary creature commander is currently supported.",nameof(commanderDefinitionId));
        RegisterDeck(deckId,cardIds);
        if (commanderDefinitionId is not null) _deckCommanders[deckId]=commanderDefinitionId;
    }

    /// <summary>Preserves private deck setup metadata without registering or publishing its card list.</summary>
    public void RegisterUploadedCommander(string deckId, IReadOnlyList<string> cards, string? commanderDefinitionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deckId);
        if (commanderDefinitionId is null) { _uploadedCommanders.TryRemove(deckId, out _); return; }
        if (!_definitions.TryGetValue(commanderDefinitionId, out var definition)
            || !IsRegistrableCommander(definition)
            || cards.Count(id => id == commanderDefinitionId) != 1)
            throw new ArgumentException("Only one explicitly designated legendary creature commander is currently supported.", nameof(commanderDefinitionId));
        _uploadedCommanders[deckId] = commanderDefinitionId;
    }

    /// <summary>A legendary creature, or a legendary planeswalker for the formats that allow one (Brawl).</summary>
    private static bool IsRegistrableCommander(CardDefinition definition) =>
        definition.HasType("Legendary") && (definition.HasType("Creature") || definition.HasType("Planeswalker"));

    public string? GetCommanderDefinitionId(string deckId) => _uploadedCommanders.GetValueOrDefault(deckId) ?? _deckCommanders.GetValueOrDefault(deckId);

    /// <summary>Every card currently in the pool. Used by the data loader and the deck builder UI.</summary>
    public IReadOnlyList<CardDefinition> GetAllDefinitions() => Definitions.ToList();

    private Dictionary<string, string>? _nameIndex;

    /// <summary>
    /// Finds a card by the name a player or a deck file uses.
    /// </summary>
    /// <remarks>
    /// A deck list names cards the way they are printed ("Serra Avatar") while the pool addresses
    /// them by id ("serra-avatar"), so anything that reads a deck - the loader, the auditor, the
    /// builder - has to bridge the two. It lives here rather than in the loader because three things
    /// now need it and a copy of it per caller is three places for the answer to drift.
    ///
    /// The id is tried first, then the printed name, then a punctuation-free form, so a deck that
    /// writes "Juzám Djinn" still finds the card whose name uses different punctuation. Collisions
    /// go to the last definition registered, because that is the one the caller loaded most recently
    /// and therefore meant.
    /// </remarks>
    public CardDefinition? Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        // A catalogue id ("card|set") is no printed name and no punctuation-free form of one, so the index has nothing to
        // add - and a match, which names its cards by id, does not need one of its own.
        if (name.Contains('|') && _definitions.TryGetValue(name, out var exact))
            return exact;

        _nameIndex ??= BuildNameIndex();

        if (!_nameIndex.TryGetValue(name, out var id) && !_nameIndex.TryGetValue(Normalise(name), out id))
            return null;

        return DefinitionEntry(id);
    }

    /// <summary>
    /// Builds the name to definition id map.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A name can hold several printings, and the most playable one has to win.</b>
    /// xmage's catalogue carries a row per printing, and the rows are not the same card: Alloy Myr
    /// from 2015 prints <c>{tap}: Add one mana of any color</c> and the Jumpstart reprint prints
    /// <c>{T}: ...</c>, and only the second is in the engine's ability table. A deck lists the
    /// NAME, so whichever row this loop happens to see last decides - and a deck of entirely
    /// playable cards came back with "Alloy Myr is unimplemented", which is not a statement about
    /// the deck.
    /// </para>
    /// <para>
    /// <b>Why "supported" is the right tie-break and not "newest".</b> A player asking a pool for
    /// a card wants a card the engine can run, and the audit reports on exactly that. Newest is
    /// not available - the catalogue row carries a set code, not a date - and it is not the
    /// question being asked anyway.
    /// </para>
    /// <para>
    /// <b>Two passes on purpose.</b> The first records every name; the second is allowed to
    /// overwrite, but only with a row the engine can actually run. A name therefore never points
    /// at an unplayable printing while a playable one exists, and a name whose printings are all
    /// unplayable keeps the row it already had - which is what the audit should then report.
    /// </para>
    /// </remarks>
    private Dictionary<string, string> BuildNameIndex()
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Pass one: every name, set-only. An unconditional index[Name] assignment here means the
        // LAST printing of a name wins - xmage carries 448 rows called Forest - and no later pass
        // can undo that, because by then the name already points at the wrong row.
        foreach (var definition in Definitions)
        {
            if (!seen.Add(definition.Id))
                continue;

            index[definition.Id] = definition.Id;
            if (PrepareSpells.IsInset(definition))
                continue;
            index.TryAdd(definition.Name, definition.Id);
            index.TryAdd(Normalise(definition.Name), definition.Id);
        }

        // Pass two: a printing the engine can run takes the name over, but only when it brings
        // something the row that is already there does not.
        foreach (var definition in _definitions.Values)
        {
            if (PrepareSpells.IsInset(definition))
                continue;

            if (index.TryGetValue(definition.Name, out var bisherId)
                && DefinitionEntry(bisherId) is { } bisher
                && !BringtMehr(definition, bisher))
            {
                continue;
            }

            // Asked last because it reads the whole card: most printings bring nothing the kept one does not.
            if (!IsSupported(definition))
                continue;

            index[definition.Name] = definition.Id;
            index[Normalise(definition.Name)] = definition.Id;
        }


        return index;
    }

    /// <summary>
    /// Whether this printing carries something the kept one does not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Prefer additional executable behavior, or complete nonland cost metadata on an equal
    /// behavior tie. Otherwise keep the existing row, including the stable starter-land choice;
    /// this is not a last-printing-wins policy.
    /// </para>
    /// <para>
    /// <b>Why this is needed at all.</b> The starter pool registers "Adaptive Automaton" with
    /// its ETB ability, and so do two of its three printings. The third says "choose a creature
    /// type" in a form the engine does not read, and a name that resolves to that printing reports
    /// a card the engine can run as unimplemented.
    /// </para>
    /// </remarks>
    private bool BringtMehr(CardDefinition kandidat, CardDefinition bisher)
    {
        var neu = FaehigkeitsUmfang(kandidat);
        var alt = FaehigkeitsUmfang(bisher);

        // Strictly more. A tie is not a gain, and with 448 printings of the same land a tie is
        // the normal case, not an edge case.
        if (neu > alt)
            return true;

        // Imported printed costs distinguish actual symbol requirements from legacy starter data.
        // Keep land production metadata and explicit-ID lookups unaffected by this tie-break.
        if (neu == alt && !kandidat.HasType(MagicCardTypes.Land) && !bisher.HasType(MagicCardTypes.Land)
            && kandidat.PrintedManaCost is not null && bisher.PrintedManaCost is null)
            return true;

        // A vanilla row is replaced by one that says something, even at equal ability count:
        // a printing whose text the engine reads is worth more than one it cannot.
        return alt == 0 && neu > 0 && kandidat.OracleText.Length > bisher.OracleText.Length;
    }

    /// <summary>How much this printing can actually do, as one comparable number.</summary>
    private int FaehigkeitsUmfang(CardDefinition definition) =>
        GetAbilities(definition).Count
        + GetActivatedAbilities(definition).Count
        + GetTriggeredAbilities(definition).Count
        + (HasSpell(definition.Id) ? 1 : 0);

    /// <summary>
    /// Whether the engine can actually run this printing.
    /// </summary>
    /// <remarks>
    /// The same test <see cref="DeckAuditor.Classify"/> applies, and it is asked here rather than
    /// reimplemented: a second version of "supported" is a second version that will disagree, and
    /// an index that disagrees with the audit is worse than no index at all.
    /// </remarks>
    private bool IsSupported(CardDefinition definition) =>
        DeckAuditor.Classify(this, definition) == CardSupport.Supported;

    private static string Normalise(string value) =>
        new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>
    /// Adds a card, or replaces an existing one. The loader needs this because a data file may
    /// legitimately update a card that the built-in starter set already defined.
    /// </summary>
    public MagicCardPool RegisterOrReplace(CardDefinition definition, CardTiming timing)
    {
        _definitions[definition.Id] = definition;
        _nameIndex = null;
        _timings[definition.Id] = timing;

        // Only default the collections the caller did not set, so reloading does not wipe a target
        // specification that was registered earlier for the same card.
        _targets.TryAdd(definition.Id, Array.Empty<ITargetSpec>());
        _costs[definition.Id] = definition.Costs.ToList();

        if (_spells.Remove(definition.Id))
            _spells.Remove(definition.Id);

        if (_abilities.TryGetValue(definition.Id, out var abilities))
            _abilities[definition.Id] = abilities.ToList();

        // Replacing a definition can introduce caller-owned costs and embedded abilities, just as
        // Register can. Never retain the old module recipe's provenance for that new definition.
        _moduleRecipes.Remove(definition.Id);
        return this;
    }

    /// <summary>
    /// The deck a player is playing, resolved from the deck id their config named.
    ///
    /// This used to index the registered decks by seat number, which silently ignored
    /// <see cref="PlayerConfig.DeckListId"/> entirely: in a four-player game every seat was dealt
    /// whichever deck happened to sit at that index, so a player who asked for a file-loaded
    /// decklist got somebody else's cards. The config is the only authority on what a seat plays.
    /// </summary>
    public IReadOnlyList<string> GetDeck(MatchState state, PlayerId player)
    {
        var deckId = _decksByPlayer.GetValueOrDefault(player);
        if (deckId is not null)
            return GetDeckById(deckId);

        throw new InvalidOperationException(
            $"No deck assigned to seat {player}. The match setup must record each player's deck id.");
    }

    /// <summary>Records which deck a seat plays. Called by match setup before the first draw.</summary>
    public void AssignDeck(MatchState state, PlayerId player, string deckId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(deckId);

        if (DeckListEntry(deckId) is null)
            throw new KeyNotFoundException($"Cannot assign unknown deck '{deckId}' to seat {player}.");

        _decksByPlayer[player] = deckId;
    }

    /// <summary>The deck id a seat plays, or null if setup has not assigned one.</summary>
    public string? DeckIdFor(MatchState state, PlayerId player) => _decksByPlayer.GetValueOrDefault(player);

    public IReadOnlyList<string> GetDeckById(string deckId) =>
        DeckListEntry(deckId) ?? throw new KeyNotFoundException($"Unknown deck '{deckId}'.");

    /// <summary>
    /// The cards this pool holds under a deck id, when it holds one.
    /// </summary>
    /// <remarks>
    /// Asked before a match is certified: the pool's own list is the list the game will deal, so a
    /// caller that supplied something else for the same id has to be refused rather than audited.
    /// </remarks>
    public bool TryGetDeck(string deckId, out IReadOnlyList<string> cards)
    {
        if (DeckListEntry(deckId) is { } entry)
        {
            cards = entry;
            return true;
        }

        cards = Array.Empty<string>();
        return false;
    }

    /// <summary>
    /// Every deck a player may choose at a table.
    /// </summary>
    /// <remarks>
    /// <b>Teaching decks are not in here.</b> A lesson deck is deliberately smaller than the
    /// Constructed minimum - that is what makes it short - so listing it beside the real decks
    /// would offer a player something the format rules reject. It is registered, so
    /// <see cref="GetDeckById"/> finds it, and it is offered by the tutorial, which is the only
    /// place that is allowed to.
    /// </remarks>
    public IReadOnlyCollection<string> DeckIds =>
        (_inherited is null
                ? _deckLists.Keys
                : _deckLists.Keys.Concat(_inherited.DeckIds.Where(id => !_deckLists.ContainsKey(id))))
            .Where(id => !_teachingDecks.Contains(id))
            .ToList();

    /// <summary>
    /// Registers a deck that only the tutorial may use.
    /// </summary>
    /// <remarks>
    /// The separation exists because a lesson deck breaks a format rule on purpose. Keeping it in
    /// the ordinary list would either make a rule test fail for no reason or make the rule stop
    /// applying to it, and both are worse than saying plainly that this deck is not a playable deck.
    /// </remarks>
    public MagicCardPool RegisterTeachingDeck(string deckId, params string[] cardIds)
    {
        RegisterDeck(deckId, cardIds);

        _teachingDecks.Add(deckId);

        return this;
    }

    private readonly HashSet<string> _teachingDecks = new(StringComparer.Ordinal);

    public CardTiming GetTiming(CardDefinition def) => SelectedSplitProgram(def) is not null || SelectedAdventureProgram(def) is not null
        ? InferTiming(def) : TimingEntry(def.Id) ?? InferTiming(def);

    /// <summary>Fallback for cards loaded without explicit timing metadata.</summary>
    private static CardTiming InferTiming(CardDefinition def)
    {
        if (def.HasType(MagicCardTypes.Instant))
            return CardTiming.Instant;
        if (def.HasType(MagicCardTypes.Sorcery) || def.HasType(MagicCardTypes.Artifact) ||
            def.HasType(MagicCardTypes.Enchantment) || def.HasType(MagicCardTypes.Land) ||
            def.HasType(MagicCardTypes.Creature) || def.HasType(MagicCardTypes.Battle))
        {
            return CardTiming.MainPhase;
        }

        return CardTiming.Any;
    }

    public IReadOnlyList<ITargetSpec> GetTargetSpecs(CardDefinition def) =>
        SelectedSplitProgram(def)?.Targets ?? SelectedModalProgram(def)?.Targets ?? SelectedAdventureProgram(def)?.Targets
        ?? TargetEntry(def.Id) ?? Array.Empty<ITargetSpec>();

    /// <summary>Attaches target specs to a card. A card with targets must not be cast without them.</summary>
    public MagicCardPool WithTargets(string cardId, params ITargetSpec[] targets)
    {
        _targets[cardId] = targets;
        _moduleRecipes.Remove(cardId);
        return this;
    }

    public MagicCardPool WithCosts(string cardId, params ICost[] costs)
    {
        _costs[cardId] = costs.ToList();
        _moduleRecipes.Remove(cardId);
        return this;
    }

    /// <summary>
    /// Records the loyalty a planeswalker prints, so that entering the battlefield can seed it
    /// (CR 602.12b).
    /// </summary>
    /// <remarks>
    /// A non-positive value is not recorded: "the data said nothing" and "the card prints zero" are
    /// the same answer here, and both mean the importer must not invent counters the rules would then
    /// treat as a permanent that cannot die.
    /// </remarks>
    public MagicCardPool WithLoyalty(string cardId, int loyalty)
    {
        if (loyalty > 0)
            _loyalty[cardId] = loyalty;
        return this;
    }

    /// <summary>The loyalty a definition prints, or null when nothing stated one.</summary>
    public int? PrintedLoyaltyOf(string cardId) => LoyaltyEntry(cardId);

    /// <summary>Wraps a card's effect components into the spell ability the stack uses.</summary>
    public ICardAbility AsSpellAbility(CardDefinition def) =>
        SelectedSplitProgram(def) is { } face ? face : SelectedModalProgram(def) is { } mode ? mode
        : SelectedAdventureProgram(def) is { } adventure ? adventure : SpellEntry(def.Id) is { } spell
            ? spell
            : new ActivatedAbility(
                $"{def.Id}:spell",
                $"Cast {def.Name}",
                Array.Empty<ICost>(),
                GetTargetSpecs(def),
                new IEffect[] { new CompositeEffect(Array.Empty<IEffect>()) },
                def.OracleText);

    /// <summary>
    /// Copies this pool's executable tables into a per-match owned domain.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a copy and not a check.</b> A pre-match check over a shared pool certifies what the
    /// pool said at that moment; the match then executes whatever the pool says later. A caller that
    /// replaces a spell after the match started - another room importing a deck, a host registering
    /// its own fixture - changed the program under a game that had already certified it. The measured
    /// case is a paid Lightning Bolt that spent its red mana and left the creature alive after the
    /// pool's spell was swapped for an empty one.
    /// </para>
    /// <para>
    /// The copy is a copy of the containers, not of the effect graph: dictionaries, ability lists,
    /// target arrays and cost lists are duplicated, while the ability and effect objects themselves
    /// are shared. That is the boundary this engine can honestly enforce. Effect objects are treated
    /// as immutable programs, lists are not, and a caller that mutates an effect's own internals is
    /// outside this guarantee - the same trust boundary the rest of the module has always had.
    /// </para>
    /// <para>
    /// Definitions are copied when <see cref="Certify"/> admits them, so the clones are bounded by what
    /// the decks can reach rather than by the catalogue's size. Every other printing stays the shared
    /// reference: readable, and judged when the match first asks (MagicCardPool.Verdicts.cs).
    /// </para>
    /// </remarks>
    public MagicCardPool CreateOwnedDomain()
    {
        if (_inherited is not null)
        {
            throw new InvalidOperationException(
                "An owned domain cannot take a second copy of itself; certify from the shared pool.");
        }

        var domain = new MagicCardPool { _inherited = this };

        foreach (var pair in _definitions)
            domain._definitions[pair.Key] = pair.Value;

        foreach (var pair in _runtimeTokenDefinitions)
            domain._runtimeTokenDefinitions[pair.Key] = pair.Value;
        foreach (var pair in _sizedTokens)
            domain._sizedTokens[pair.Key] = pair.Value;

        foreach (var pair in _spells)
            domain._spells[pair.Key] = pair.Value;
        foreach (var pair in _splitSpells)
            domain._splitSpells[pair.Key] = pair.Value;
        CopyAdventuresTo(domain);

        foreach (var pair in _abilities)
            domain._abilities[pair.Key] = pair.Value.ToArray();

        foreach (var pair in _targets)
            domain._targets[pair.Key] = pair.Value.ToArray();

        foreach (var pair in _costs)
            domain._costs[pair.Key] = pair.Value.ToArray();

        foreach (var pair in _timings)
            domain._timings[pair.Key] = pair.Value;

        foreach (var pair in _loyalty)
            domain._loyalty[pair.Key] = pair.Value;

        foreach (var pair in _deckLists)
            domain._deckLists[pair.Key] = pair.Value.ToList();

        foreach (var pair in _decks)
            domain._decks[pair.Key] = pair.Value;

        foreach (var pair in _deckCommanders)
            domain._deckCommanders[pair.Key] = pair.Value;

        foreach (var pair in _uploadedCommanders)
            domain._uploadedCommanders[pair.Key] = pair.Value;
        CopySignatureSpellsTo(domain);
        CopyPartnersTo(domain);

        foreach (var deck in _teachingDecks)
            domain._teachingDecks.Add(deck);

        foreach (var pair in _semantics)
            domain._semantics[pair.Key] = pair.Value;

        foreach (var id in _moduleRecipes)
            domain._moduleRecipes.Add(id);
        CopyImportGapsTo(domain);
        // The same cards under the same names. An index is never changed after it is built, only dropped by a registration.
        domain._nameIndex = _nameIndex;

        // Derived tokens are code-owned characteristics registered by the token reader: a finite,
        // declared set with no printed program of its own, so they are part of the domain as soon as
        // it exists rather than waiting for a deck to name one.
        foreach (var token in _runtimeTokenDefinitions.Keys)
            domain._certified.Add(token);

        return domain;
    }

    /// <summary>
    /// Records what the catalogue import read of one card, together with the program it registered.
    /// </summary>
    /// <remarks>
    /// Module-internal on purpose. It is a statement about a read, and only the reader may make it:
    /// a public version was measured certifying an unread card because a caller asserted the read had
    /// gone well. Nothing outside this module states facts about an import; tests that need one go
    /// through <see cref="XmageCatalogLoader"/>.
    /// </remarks>
    internal void RecordImportedSemantics(CardDefinition definition, int unreadableLines, CardManifest? manifest,
        MagicSplitCardFaces? splitFaces = null) =>
        _semantics[definition.Id] = new CardSemantics(
            unreadableLines,
            manifest,
            SpellEntry(definition.Id),
            _abilities.TryGetValue(definition.Id, out var abilities)
                ? abilities.ToArray()
                : Array.Empty<ICardAbility>(),
            _targets.TryGetValue(definition.Id, out var targets) ? targets.ToArray() : Array.Empty<ITargetSpec>(),
            _costs.TryGetValue(definition.Id, out var costs) ? costs.ToArray() : Array.Empty<ICost>(),
            splitFaces,
            SplitSpellsEntryOf(definition.Id),
            definition);

    /// <summary>Imported face layout for the current printed definition; not an admission verdict.</summary>
    public MagicSplitCardFaces? GetSplitFaces(string definitionId)
    {
        // Absence is part of the domain's captured read too. A later shared import must not
        // supply metadata that this domain did not own when its definition tables were copied.
        var faces = _semantics.TryGetValue(definitionId, out var semantics) ? semantics.SplitFaces : null;
        return faces is not null && Find(definitionId) is { } definition && faces.Matches(definition)
            ? faces : null;
    }

    /// <summary>The import record for a definition, or null for a card code registered directly.</summary>
    internal CardSemantics? SemanticsOf(string definitionId) =>
        _semantics.TryGetValue(definitionId, out var semantics)
            ? semantics
            : _inherited?.SemanticsOf(definitionId);

    /// <summary>
    /// The spell ability in the pool now, for comparing it with the one the import registered.
    /// </summary>
    internal ICardAbility? SpellEntryOf(string definitionId) => SpellEntry(definitionId);

    /// <summary>
    /// The triggered and static abilities in the pool now, for comparing them with the imported ones.
    /// </summary>
    internal IReadOnlyList<ICardAbility> AbilitiesEntryOf(string definitionId) =>
        _abilities.TryGetValue(definitionId, out var abilities) ? abilities : Array.Empty<ICardAbility>();

    /// <summary>The target specs and cost list the pool holds for a definition now.</summary>
    internal IReadOnlyList<ITargetSpec> TargetsEntryOf(string definitionId) =>
        _targets.TryGetValue(definitionId, out var targets) ? targets : Array.Empty<ITargetSpec>();

    internal IReadOnlyList<ICost> CostsEntryOf(string definitionId) =>
        _costs.TryGetValue(definitionId, out var costs) ? costs : Array.Empty<ICost>();

    /// <summary>
    /// Every effect this definition's registered programs can resolve, so admission can follow the
    /// cards they name before the match starts.
    /// </summary>
    /// <remarks>
    /// A card's printed text is not the whole of what a match can reach: an effect that creates,
    /// fetches or reveals another card pulls a definition in that no deck named. Those references are
    /// the finite closure the admission audit follows. It is a graph walk over the registered
    /// programs, not a reading of their text.
    /// </remarks>
    internal IEnumerable<IEffect> ProgramEffects(string definitionId)
    {
        if (SplitSpellsEntryOf(definitionId) is { } faces)
            foreach (var face in faces)
                foreach (var effect in face.Effects)
                    yield return effect;
        if (SpellEntry(definitionId) is { } spell)
        {
            foreach (var effect in spell.Effects)
                yield return effect;
        }

        foreach (var ability in AbilitiesEntryOf(definitionId))
        {
            foreach (var effect in ability.Effects)
                yield return effect;
        }
    }

    /// <summary>
    /// Admits one definition into this owned domain: it may be dealt, restored or generated, and the
    /// match takes its own copy of the definition's containers so a later mutation of the shared one
    /// cannot reach the game.
    /// </summary>
    public void Certify(string definitionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionId);

        if (_inherited is null)
            throw new InvalidOperationException("Only an owned per-match domain certifies cards.");

        if (DefinitionEntry(definitionId) is { } definition)
            _definitions[definitionId] = DomainDefinition(definition);

        _certified.Add(definitionId);
        _refusals.Remove(definitionId);
        // A modal double-faced card can show its land back face (CR 712.12), which is part of the same physical card.
        if (DefinitionEntry(definitionId) is { } front && (PlayableLandBackOf(front) ?? PlayableTransformBackOf(front)) is { } back
            && !_certified.Contains(back.Id))
            Certify(back.Id);
    }

    /// <summary>Records why a definition is not part of this match's domain. Never shown to a client.</summary>
    public void RefuseEntry(string definitionId, string reason)
    {
        _refusals[definitionId] = reason;
        _certified.Remove(definitionId);
    }

    /// <summary>Whether the definition belongs to the domain this match took before it started.</summary>
    /// <remarks>
    /// <para>
    /// <b>This is the whole answer, with no door left open.</b> The certified set is the domain the
    /// match took before its first card was dealt: every definition the audit admits, plus the token
    /// definitions the pool derives from its own cards' printed text, which admission derives inside
    /// the domain and certifies with it. A definition registered anywhere afterwards answers false. The
    /// audit of a printing no deck reaches runs at the first question, with the answer it would have
    /// given at the start (MagicCardPool.Verdicts.cs).
    /// </para>
    /// <para>
    /// <b>Why the shared pool is not consulted any more.</b> It used to be, for the runtime-token
    /// table only, on the argument that a token created during play had to be findable. That argument
    /// held while token registration happened at play time; it is now a hole instead, because
    /// <see cref="TokenRegistry.RegisterAll"/> can be called on the shared pool at any moment and a
    /// definition it registers there would have been admitted by the fallback rather than by the
    /// match. Every token an admitted card's text mentions is already certified inside the domain by
    /// admission, so a token that reaches this method uncertified is one the match never audited - a
    /// caller-registered program, not a card's own token. Refusing it is the same rule the decks get.
    /// </para>
    /// </remarks>
    public bool IsCertified(string definitionId)
    {
        // Every size of a domain card's own X/X token, derived here like the tokens certified with the domain.
        if (!_definitions.ContainsKey(definitionId) && SizedTokenOf(definitionId) is not null) return true;
        lock (_verdicts)
        {
            Judge(definitionId);
            return _certified.Contains(definitionId);
        }
    }

    /// <summary>Whether this module wrote the definition's executable program itself.</summary>
    /// <remarks>
    /// Read by the admission audit to separate a module recipe from a program a host registered into
    /// the pool. See <see cref="_moduleRecipes"/> for why the record cannot be forged from outside.
    /// </remarks>
    internal bool IsModuleRecipe(string definitionId) =>
        _moduleRecipes.Contains(definitionId) || (_inherited?.IsModuleRecipe(definitionId) ?? false);

    /// <summary>Why a definition was refused, for the operator channel.</summary>
    public string? RefusalReasonOf(string definitionId)
    {
        lock (_verdicts)
        {
            Judge(definitionId);
            return _refusals.TryGetValue(definitionId, out var reason) ? reason : null;
        }
    }

    /// <summary>Every definition this match admits, in no particular order. Judges the whole domain.</summary>
    public IReadOnlyCollection<string> CertifiedIds
    {
        get
        {
            JudgeAll(_definitions.Keys);
            return _certified;
        }
    }

    /// <summary>
    /// The token definitions this pool derives for itself, by id.
    /// </summary>
    /// <remarks>
    /// Tokens are definitions the rules manufacture rather than cards a deck lists, so they live in
    /// their own table. The admission audit certifies them with the domain and needs to see them.
    /// </remarks>
    internal IReadOnlyCollection<string> RuntimeTokenIds => _runtimeTokenDefinitions.Keys;

    /// <summary>Copy of a definition whose containers the match owns.</summary>
    /// <remarks>
    /// Shallow in exactly one place on purpose: the ability, cost and effect objects are shared
    /// program objects, and cloning them would mean interpreting arbitrary delegates. The lists that
    /// hold them are copied, because a list is what a caller mutates by accident.
    /// </remarks>
    private static CardDefinition DomainDefinition(CardDefinition source) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            OracleText = source.OracleText,
            RulesText = source.RulesText,
            Types = source.Types.ToArray(),
            Keywords = source.Keywords.ToArray(),
            Tags = source.Tags.ToArray(),
            Stats = source.Stats,
            Costs = source.Costs.ToArray(),
            Abilities = source.Abilities.ToArray(),
            ManaValue = source.ManaValue,
            ManaColors = source.ManaColors.ToArray(),
            PrintedManaCost = source.PrintedManaCost,
            SetCode = source.SetCode,
            CollectorNumber = source.CollectorNumber,
            Rarity = source.Rarity,
            RulesVersion = source.RulesVersion,
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(source.Extra, StringComparer.Ordinal),
            LocalizedNames = new Dictionary<string, string>(source.LocalizedNames, StringComparer.Ordinal),
        };

    private CardDefinition? DefinitionEntry(string id) =>
        _definitions.TryGetValue(id, out var definition) ? definition : _inherited?.DefinitionEntry(id);

    /// <summary>The program a spell of this card resolves (its registered spell entry, else its text), for the Oathbreaker gate.</summary>
    internal ICardAbility SpellProgramFor(CardDefinition def) => SpellEntry(def.Id) ?? AsSpellAbility(def);

    private ICardAbility? SpellEntry(string id) =>
        _spells.TryGetValue(id, out var spell) ? spell : _inherited?.SpellEntry(id);

    private IReadOnlyList<ICardAbility>? AbilityEntry(string id) =>
        _abilities.TryGetValue(id, out var abilities) ? abilities : _inherited?.AbilityEntry(id);

    private ITargetSpec[]? TargetEntry(string id) =>
        _targets.TryGetValue(id, out var targets) ? targets : _inherited?.TargetEntry(id);

    private CardTiming? TimingEntry(string id) =>
        _timings.TryGetValue(id, out var timing) ? timing : _inherited?.TimingEntry(id);

    private int? LoyaltyEntry(string id) =>
        _loyalty.TryGetValue(id, out var loyalty) ? loyalty : _inherited?.LoyaltyEntry(id);

    private List<string>? DeckListEntry(string id) =>
        _deckLists.TryGetValue(id, out var deck) ? deck : _inherited?.DeckListEntry(id);

    /// <summary>Whether a card has a spell ability the engine will actually run.</summary>
    /// <remarks>
    /// A spell's effect lives here rather than on the definition, because the effect is built from
    /// the definition's targets and the definition does not know its own effect. A caller asking
    /// "does this card do anything" has to ask the pool: Lightning Bolt's definition has no
    /// abilities at all, and reading the definition alone says the most familiar burn spell in the
    /// game does nothing when cast.
    /// </remarks>
    public bool HasSpell(string cardId) => SpellEntry(cardId) is not null || GetSplitSpellPrograms(cardId) is not null;

    public MagicCardPool RegisterSpell(string cardId, ICardAbility ability)
    {
        _spells[cardId] = ability;
        _moduleRecipes.Remove(cardId);
        return this;
    }

    /// <summary>The printed mana cost of a card, derived from its definition.</summary>
    public MagicMana.ManaCost GetManaCost(CardDefinition def) =>
        // A color indicator is not a cost symbol: an explicitly printed {0} still costs no mana.
        // Snow symbols ride in ManaColors as "S" entries (XmageCardText.TryColour) and become the
        // cost's Snow count instead of a colour (CR 107.4a).
        def.PrintedManaCost == "{0}" ? new(0, Array.Empty<MagicColors>())
            : new(def.ManaValue,
                ParseColors(def.ManaColors.Where(name => !IsSnowColorName(name)).ToArray()),
                def.ManaColors.Count(IsSnowColorName));

    private static bool IsSnowColorName(string name) =>
        name.Equals("S", StringComparison.OrdinalIgnoreCase) || name.Equals("Snow", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Parses colour names as stored on a definition. Lands store their producing colour here so
    /// their mana ability and their identity cannot drift apart.
    /// </summary>
    private static IReadOnlyList<MagicColors> ParseColors(IReadOnlyList<string> names) =>
        names
            .Select(n => Enum.TryParse<MagicColors>(n, ignoreCase: true, out var parsed) ? parsed : (MagicColors?)null)
            .Where(c => c.HasValue)
            .Select(c => c!.Value)
            .ToList();

    /// <summary>
    /// Validates that a player can pay a card's cost with the mana currently in their pools.
    /// Returns null when legal, otherwise the shortfall as the rules would report it.
    /// </summary>
    /// <summary>
    /// The effects a card's printed text produces, without a running match.
    /// </summary>
    /// <remarks>
    /// A cost is paid before a spell resolves, so a card that reduces its own cost has to be read
    /// before anything has happened - and the same reader runs at resolution, so the two cannot
    /// disagree about what the card does.
    /// </remarks>
    public static IReadOnlyList<IEffect> StaticEffectsOf(CardDefinition def)
    {
        if (def.Id.Length == 0)
            return Array.Empty<IEffect>();

        // Der partielle Weg, und der Grund ist der Unterschied zwischen einem Zauber und einem
        // Permanent: ein Zauber, der nur die Haelfte seines Textes laeuft, ist schlimmer als einer,
        // der nichts tut, weil der Spieler nicht unterscheiden kann, welchen er hat. Ein Permanent
        // hat diese Eigenschaft nicht - Bear Umbras "+2/+2" ist eine wahre Aussage ueber das Brett,
        // egal ob sein "has Whenever this creature attacks" verstanden ist.
        //
        // Was das NICHT tut: die Karte spielbar machen. Der Deck-Audit zaehlt eine Karte nur dann
        // als unterstuetzt, wenn alles auf ihr gelesen ist, und daran aendert sich nichts - eine
        // Shiny Impetus, deren Treasure-Ausloeser nicht gelesen ist, macht weiterhin weniger als
        // ihre Karte verspricht.
        //
        // Read once per definition: the reader tries every recipe it knows on the text, and the board asks for these
        // effects at every type, statistics and legality check - it was more than half of a match's running time. A
        // definition never changes after it is built (a changed one is another object), and its effects hold no state.
        return StaticEffects.GetValue(def, SpellInterpreter.ReadPartial);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardDefinition, IReadOnlyList<IEffect>> StaticEffects = new();

    /// <summary>
    /// What a card costs this player right now, after any cost reduction they hold.
    /// </summary>
    /// <remarks>
    /// Asked in both the check and the payment, and deliberately in one place so the two cannot
    /// disagree: a card the check accepted and then charged full is a card whose legality depends on
    /// how fast the server is.
    /// </remarks>
    public MagicMana.ManaCost CostFor(MatchState state, CardDefinition def, PlayerId player) =>
        MagicMana.Reduced(state, player, GetManaCost(def));

    public string? ValidateManaCost(MatchState state, CardDefinition def, PlayerId player)
    {
        // Restricted mana that may pay for this spell counts (CR 106.6).
        using var restricted = MagicMana.ForSpell(def);
        return MagicPrintedManaCost.IsSupported(def)
            ? MagicMana.CanPay(state, player, CostFor(state, def, player))
            : "This card's printed mana cost is not supported.";
    }

    /// <summary>Registers the activated abilities a card owns (lands' tap-for-mana, artifacts, ...).</summary>
    public MagicCardPool WithAbilities(string cardId, params ICardAbility[] abilities)
    {
        if (_abilities.TryGetValue(cardId, out var existing))
            _abilities[cardId] = existing.Concat(abilities).ToList();
        else
            _abilities[cardId] = abilities.ToList();

        _moduleRecipes.Remove(cardId);
        return this;
    }

    public IReadOnlyList<ICardAbility> GetAbilities(CardDefinition def) =>
        AbilityEntry(def.Id) ?? def.Abilities;

    /// <summary>Abilities of a card definition that live in the pool rather than on the definition.</summary>
    public IReadOnlyList<ActivatedAbility> GetActivatedAbilities(CardDefinition def) =>
        GetAbilities(def).OfType<ActivatedAbility>().ToList();

    /// <summary>
    /// Triggered abilities of a card, which the rules module fires when their event happens.
    /// </summary>
    /// <remarks>
    /// A separate accessor because a trigger is never a legal action. A player chooses when to
    /// activate something; a trigger chooses for itself when the game reaches its condition, and
    /// offering it in the legal-action list would let a player fire a triggered ability at will -
    /// which for "whenever you draw a card" is a way to draw the whole deck.
    /// </remarks>
    public IReadOnlyList<TriggeredAbility> GetTriggeredAbilities(CardDefinition def) =>
        GetAbilities(def).OfType<TriggeredAbility>().ToList();

    /// <summary>
    /// The printed mana cost as it appears on the card, e.g. "{2}{G}". Lands and cards with no
    /// cost print nothing, which is what the client shows next to a card name.
    /// </summary>
    public string ManaCostText(CardDefinition def)
    {
        var cost = GetManaCost(def);
        if (cost.Value == 0 && cost.Colors.Count == 0)
            return "no cost";

        return cost.Describe();
    }

    /// <summary>
    /// Pays a card's printed mana cost from the controller's pools.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The choice arrives with the action, and this is the fallback for a caller that has
    /// none.</b> <see cref="PlayCardAction.ChosenPayment"/> carries what the player picked; a
    /// caller that has no action - a module paying a cost it created itself - gets the first
    /// option. Passing the choice through rather than re-deriving it here is what makes the
    /// replay say what the player did instead of what the rules would have done.
    /// </para>
    /// <para>
    /// <b>The caller must have validated affordability first.</b> A shortfall here means the
    /// rules and the pool disagree, and the exception is the honest report of that.
    /// </para>
    /// </remarks>
    public void PayManaCost(
        MatchState state,
        CardDefinition def,
        PlayerId player,
        IEffectRuntime runtime,
        IReadOnlyList<(string ResourceKey, int Amount)>? chosen = null)
    {
        var cost = CostFor(state, def, player);
        using var restricted = MagicMana.ForSpell(def);
        var payment = Auswahl(state, player, cost, chosen);

        MagicMana.Pay(state, player, cost, payment, runtime);
    }

    /// <summary>
    /// Turns the choice an action carried into a payment, or names the fallback.
    /// </summary>
    /// <remarks>
    /// A choice that is empty means "the player did not choose", which is a different thing from
    /// a choice that is wrong. An unpayable choice is refused here rather than at
    /// <see cref="MagicMana.Pay"/>, so the message names the payment instead of the pool.
    /// </remarks>
    internal static ManaPayment Auswahl(
        MatchState state,
        PlayerId player,
        MagicMana.ManaCost cost,
        IReadOnlyList<(string ResourceKey, int Amount)>? chosen)
    {
        if (chosen is null || chosen.Count == 0)
            return MagicMana.FirstPayment(state, player, cost);

        var mana = new List<(MagicColors, int)>();

        foreach (var (key, amount) in chosen)
        {
            if (amount <= 0)
                continue;

            // The action speaks in resource keys so the core never learns a colour. The module
            // is where a key becomes a colour, and an unknown key is refused here rather than
            // paid as nothing.
            var color = MagicColorExtensions.FromResourceKey(key);

            if (color is null)
            {
                throw new InvalidOperationException(
                    $"'{key}' is not a mana resource key, so it cannot pay {cost.Describe()}.");
            }

            mana.Add((color.Value, amount));
        }

        return new ManaPayment(mana);
    }

    /// <summary>
    /// Pays an activated ability's costs: mana first, then the structural costs (tapping the
    /// source, paying life). Order follows the printed cost as closely as the model allows.
    /// </summary>
    public void PayAbilityCosts(
        MatchState state,
        CardInstance source,
        PlayerId player,
        ActivatedAbility ability,
        IEffectRuntime runtime,
        IReadOnlyList<CardInstanceId>? chosenCostCards = null) =>
        PayAbilityCosts(state, source, player, ability, runtime, chosenCostCards, null);

    /// <summary>
    /// The player may pay the parts of a cost in any order (CR 601.2h, 602.2b). What is taken from the source itself (counters,
    /// its attachment) is paid before the source leaves: "Remove three quest counters from ~ and sacrifice it" cannot find the
    /// counters on a card that already lies in the graveyard. Every other cost keeps its printed place.
    /// </summary>
    internal static IReadOnlyList<ICost> InPayingOrder(IReadOnlyList<ICost> costs)
    {
        static bool TakesFromSource(ICost cost) => cost is RemoveCountersCost or RemovePlusOneCounterCost or RemoveChargeCounterCost
            or RemoveMiningCounterCost or RemoveDepletionCounterCost or AnnouncedCountersCost or UnattachSourceCost or PutSelfCounterCost or LoyaltyCost;
        static bool SourceLeaves(ICost cost) => cost is SacrificeCost or ExileSourceActivationCost or ExileSelfFromGraveyardCost or DiscardSelfCost;

        var leaves = -1;
        for (var i = 0; i < costs.Count && leaves < 0; i++) if (SourceLeaves(costs[i])) leaves = i;
        if (leaves < 0 || !costs.Skip(leaves + 1).Any(TakesFromSource)) return costs;
        return [.. costs.Take(leaves), .. costs.Skip(leaves).Where(TakesFromSource), .. costs.Skip(leaves).Where(cost => !TakesFromSource(cost))];
    }

    internal void PayAbilityCosts(MatchState state, CardInstance source, PlayerId player,
        ActivatedAbility ability, IEffectRuntime runtime, IReadOnlyList<CardInstanceId>? chosenCostCards,
        IReadOnlyList<string>? chosenModes)
    {
        var cards = chosenCostCards ?? Array.Empty<CardInstanceId>();
        if (MagicActivationCardCosts.Error(state, player, source.Id, ability, cards) is { } error)
            throw new InvalidOperationException(error);
        var manaCost = ActivatedAbilityTax.Increased(state, source, ability, ActivationCostReductionForEach.Reduced(state, source, ability,
            EquipCostReduction.Reduced(state, ability, player, AbilityManaCost(ability, chosenModes))));
        if (manaCost.TotalRequired > 0)
        {
            using var restricted = MagicMana.ForAbility(state.Cards.GetDefinition(source.Id));
            MagicMana.Pay(state, player, manaCost, MagicMana.FirstPayment(state, player, manaCost), runtime);
        }

        foreach (var cost in InPayingOrder(ability.Costs))
        {
            switch (cost)
            {
                case TapCost:
                    runtime.Tap(source.Id);
                    break;
                case UntapSourceCost:
                    runtime.Untap(source.Id);
                    break;
                case ExertSourceCost:
                    // CR 701.43a/b: payable whether or not the permanent is tapped or already exerted.
                    NextUntapRestriction.Apply(source, player);
                    runtime.Log($"{player} exerts {state.Cards.GetDefinition(source.Id).Name}.");
                    runtime.ReportPlayerAction(player, Exert.Action);
                    break;
                case CrewCost:
                    // Stamp the crewed Vehicle on each rider before tapping it, so a
                    // "whenever this creature crews a Vehicle during your main phase"
                    // trigger (Canyon Vaulter) can name it when it resolves.
                    foreach (var member in cards)
                    {
                        var rider = state.Cards.Get(member);
                        var crewedMark = CrewedVehicleMark.For(source.Id, state.TurnNumber);
                        if (!rider.TurnBound.Contains(crewedMark)) rider.TurnBound.Add(crewedMark);
                        runtime.Tap(member);
                    }
                    break;
                case StationCost:
                    foreach (var member in cards) runtime.Tap(member);
                    break;
                case SelectedCardsCost selected:
                    selected.Pay(state, cards, runtime);
                    break;
                case DiscardSelfCost:
                    // CR 702.29a: discarding this card is part of paying the cost, so the ability resolves without it. A cycled card
                    // carries the mark through its move so cycle triggers see it (DiscardTriggers, CR 702.29c).
                    if (CyclingRecipe.IsCycling(ability))
                    {
                        source.Tags.Add(DiscardTriggers.CycledTag);
                        // "Cycling {X}{2}{W}": the announced X rides along for the cycle trigger.
                        if (XCostActivation.TryRead(chosenModes, out var cycledX))
                            source.Tags.Add(DiscardTriggers.CycledXTagPrefix + cycledX.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                    runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Graveyard, source.Owner));
                    source.Tags.Remove(DiscardTriggers.CycledTag);
                    runtime.Log("Cycling: the card was discarded as an activation cost.");
                    break;
                case ExileSelfFromGraveyardCost:
                    runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Exile, source.Owner));
                    break;
                case ExileSourceActivationCost:
                    // This is a cost, not a resolving effect or a sacrifice. The pending ability
                    // and any earlier entry trigger keep their own stack objects.
                    runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Exile, source.Owner));
                    break;
                case RemoveDepletionCounterCost:
                    RemoveDepletionCounterCost.Pay(source);
                    break;
                case RemoveChargeCounterCost:
                    RemoveChargeCounterCost.Pay(source);
                    break;
                case RemoveMiningCounterCost:
                    RemoveMiningCounterCost.Pay(source);
                    break;
                case RemovePlusOneCounterCost:
                    RemovePlusOneCounterCost.Pay(source);
                    break;
                case RemoveCountersCost counters:
                    counters.Pay(source);
                    break;
                case UnattachSourceCost unattach:
                    unattach.Pay(source);
                    break;
                case PutSelfCounterCost putCounter:
                    putCounter.Pay(state, source, runtime);
                    break;
                case AnnouncedCountersCost announced:
                    announced.Pay(source, chosenModes);
                    break;
                case LoyaltyCost loyalty:
                    loyalty.Pay(source, runtime);
                    break;
                case RandomDiscardCost:
                    RandomDiscardCost.Pay(state, runtime, player);
                    break;
                case EnergyCost energy:
                    if (!Energy.TryPay(state, runtime, player, energy.Count))
                        throw new InvalidOperationException("The energy must be available before paying this cost.");
                    break;
                case DiscardCost:
                    var discarded = state.Cards.Get(cards[0]);
                    runtime.MoveCard(discarded.Id, ZoneId.Of(ZoneKind.Graveyard, discarded.Owner));
                    runtime.Log("A card was discarded as an activation cost.");
                    break;
                case DiscardHandCost:
                    foreach (var heldId in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
                        if (state.Cards.TryGet(heldId) is { } held && held.Controller == player)
                            runtime.MoveCard(held.Id, ZoneId.Of(ZoneKind.Graveyard, held.Owner));
                    runtime.Log("The hand was discarded as an activation cost.");
                    break;
                case MillCost mill:
                    // The top cards of the payer's library (Order[0] is the top) go to their graveyard.
                    foreach (var milled in state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(mill.Count).ToArray())
                        runtime.MoveCard(milled, ZoneId.Of(ZoneKind.Graveyard, player));
                    runtime.Log($"Milled {mill.Count} card(s) as an activation cost.");
                    break;
                case LifeCost life:
                    runtime.LoseLife(player, life.LifeAmount);
                    break;
                case CommanderColorLifeCost colorLife:
                    runtime.LoseLife(player, colorLife.AmountFor(state, player));
                    break;
                case SacrificeCreatureActivationCost:
                case SacrificeSubtypeActivationCost:
                case SacrificeDesertActivationCost:
                case SacrificeLandActivationCost:
                case SacrificeArtifactActivationCost:
                    var victim = state.Cards.Get(cards[0]);
                    Sacrifices.One(runtime, victim.Id);
                    runtime.Log(cost is SacrificeCreatureActivationCost ? "A creature was sacrificed as an activation cost."
                        : "A permanent was sacrificed as an activation cost.");
                    break;
                case SacrificeCost:
                    // "Sacrifice Misty Rainforest" - the permanent that is paying. Only the source,
                    // because every card that prints this cost names itself: a fetch land says
                    // "Sacrifice <this card>" and nothing else. Paying some other permanent would be
                    // a card the rules do not have.
                    //
                    // Not paid when the source is already gone: the cost is paid as part of
                    // activating, and an ability whose source has left never gets that far.
                    var card = state.Cards.Get(source.Id);

                    if (card.Zone.Kind == ZoneKind.Battlefield)
                    {
                        // CR 701.21a: sacrifice is owner-graveyard movement, not destruction.
                        Sacrifices.One(runtime, source.Id);
                        runtime.Log("A permanent was sacrificed as an activation cost.");
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Additional in-match restriction on playing a land. Returns null when legal.
    ///
    /// CR 305.2a–b compares actual plays this turn with the current allowance, not with the
    /// number of lands on the battlefield or the maximum allowance previously held this turn.
    /// </summary>
    public string? GetRestriction(MatchState state, CardInstance card, PlayerId player) => GetRestriction(state, card, player, 0);

    internal string? GetRestriction(MatchState state, CardInstance card, PlayerId player, long turnLandPlayBonus)
    {
        var def = state.Cards.GetDefinition(card.Id);

        if (!def.HasType(MagicCardTypes.Land))
            return null;
        return LandPlayRestriction(state, player, turnLandPlayBonus);
    }

    internal string? LandPlayRestriction(MatchState state, PlayerId player, long turnLandPlayBonus)
    {
        // Solfatara: "Target player can't play lands this turn."
        if (state.Player(player).Resources[CantPlayLandsThisTurnEffect.ResourceKey] == state.TurnNumber)
            return "That player can't play lands this turn.";
        var played = LandsPlayedThisTurn(state, player);
        if (played > 0 && played >= LandPlayAllowance(state, player, turnLandPlayBonus))
            return "You have already played a land this turn.";

        return null;
    }

    internal const string LastLandPlayTurnResource = "magic.land-play.turn";
    internal const string AdditionalLandPlaysResource = "magic.land-play.additional";

    private static long LandPlayAllowance(MatchState state, PlayerId player, long turnLandPlayBonus)
    {
        long allowance = 1 + turnLandPlayBonus;
        foreach (var card in state.Battlefields)
        {
            if (card.IsFaceDown) continue;
            if (card.Controller != player)
            {
                allowance += StaticEffectsOf(state.Cards.GetDefinition(card.Id)).Count(effect => effect is AdditionalLandPlayEachPlayerEffect);
                continue;
            }
            var definition = state.Cards.GetDefinition(card.Id);
            foreach (var effect in StaticEffectsOf(definition))
            {
                if (effect is AdditionalLandPlayEachPlayerEffect) allowance++;
                if (effect is UnlimitedLandPlayEffect) return long.MaxValue;
                // A Class band's extra land play holds only at its band (Druid Class level 2).
                if (effect is AdditionalLandPlayEffect permission
                    && card.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition,
                        permission.Amount == 1 ? AdditionalLandPlayEffect.One : AdditionalLandPlayEffect.Two))
                    allowance += permission.Amount;
            }
        }
        return allowance;
    }

    internal static bool RecordLandPlay(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        var prior = LandsPlayedThisTurn(state, player);
        // The existing turn stamp already represents the first play. Do not introduce a new
        // resource in games that have only used the default allowance.
        if (prior > 0 || resources.Amounts.ContainsKey(AdditionalLandPlaysResource))
            resources.Set(AdditionalLandPlaysResource, checked((int)prior));
        resources.Set(LastLandPlayTurnResource, state.TurnNumber);
        return prior > 0;
    }

    internal static bool TryValidateLandPlayLedger(MatchSnapshot.SnapshotState state, out string? error)
    {
        foreach (var player in state.Players)
        {
            var extra = player.Resources.Where(entry => entry.Key.Equals(AdditionalLandPlaysResource, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (extra.Length == 0) continue;
            var stamps = player.Resources.Where(entry => entry.Key.Equals(LastLandPlayTurnResource, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (extra is not [{ Key: AdditionalLandPlaysResource, Value: >= 0 }]
                || stamps is not [{ Key: LastLandPlayTurnResource, Value: var turn }]
                || turn <= 0 || turn > state.TurnNumber)
            {
                error = "The Magic snapshot contains an invalid land-play ledger.";
                return false;
            }
        }
        error = null;
        return true;
    }

    /// <summary>
    /// Actual land plays this turn, including a played land that has since left the battlefield.
    /// Effect-driven arrivals are not plays (CR 305.4), and land plays do not use the stack.
    /// </summary>
    private static long LandsPlayedThisTurn(MatchState state, PlayerId player)
    {
        // Event snapshots retain fingerprints, not typed events. The existing per-player module
        // resource channel preserves this turn stamp without relying on a land remaining in play.
        var resources = state.Player(player).Resources;
        if (resources.Amounts.TryGetValue(LastLandPlayTurnResource, out var turn))
            return turn > 0 && turn == state.TurnNumber ? 1L + resources[AdditionalLandPlaysResource] : 0;
        // Pre-ledger snapshots keep their original conservative arrival/stack restriction.
        // New matches initialize an explicit zero, so a fetched land never enters this fallback.
        return state.Battlefields.Count(card => card.Controller == player && card.TurnEnteredPlay == state.TurnNumber
                && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land))
            + state.Stack.Count(entry => entry.Controller == player
                && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
                && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Land));
    }

    /// <summary>
    /// The effects a stack item resolves with.
    ///
    /// The resolution already carries the ability that was activated, so its effects must come
    /// from there. Falling back to the card's spell is only correct for a card that was cast,
    /// because a land's tap-for-mana ability is an activated ability with no spell entry - reading
    /// only the spell table silently resolved such an ability to nothing.
    /// </summary>
    public IEffect SpellEffectsFor(MatchState state, CardInstance card, AbilityResolution resolution)
    {
        var fromResolution = resolution.Ability?.Effects;
        IEffect[] effects;
        if (fromResolution is { Count: > 0 })
        {
            effects = fromResolution.ToArray();
        }
        else
        {
            var def = state.Cards.GetDefinition(card.Id);
            var spell = SpellEntry(def.Id) ?? AsSpellAbility(def);
            effects = spell.Effects.ToArray();
        }
        // Splice (CR 702.47): the revealed card's program runs after this spell's own.
        if (Splice.TryChosen(resolution.ChosenModes, out var spliceCard)
            && state.Cards.TryGet(spliceCard) is { } spliced
            && (SpellEntry(state.Cards.GetDefinition(spliced.Id).Id) ?? AsSpellAbility(state.Cards.GetDefinition(spliced.Id))) is { } splicedSpell)
            effects = [.. effects, .. splicedSpell.Effects];
        return new CompositeEffect(effects);
    }

    /// <summary>
    /// Applies a player's answer to a decision the engine asked.
    /// </summary>
    /// <remarks>
    /// Routed by what asked, not by what was chosen: the request says which effect owns the answer,
    /// and the effect says what a valid answer means. A request from a card effect is answered here
    /// and never by the client, and a request the engine has no handler for is refused rather than
    /// acknowledged - a decision that resolves into a log line and no game change is a game that
    /// appears to work and does not.
    /// </remarks>
    public DecisionValidation ApplyDecision(
        MatchState state,
        DecisionRequest request,
        DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        if (AsEntersLifePayment.IsQuestion(request))
            return AsEntersLifePayment.Apply(state, request, answer, runtime);
        if (AsEntersReveal.IsQuestion(request))
            return AsEntersReveal.Apply(state, request, answer, runtime);
        if (AsEntersColorChoice.IsQuestion(request))
            return AsEntersColorChoice.Apply(state, request, answer, runtime);
        if (AsEntersBasicLandTypeChoice.IsQuestion(request))
            return AsEntersBasicLandTypeChoice.Apply(state, request, answer, runtime);
        if (SyphonMindEffect.IsQuestion(request))
            return SyphonMindEffect.Apply(state, request, answer, runtime);
        if (Soulbond.IsQuestion(request))
            return Soulbond.Apply(state, request, answer, runtime);
        if (OptionalUntapChoice.IsQuestion(request))
            return OptionalUntapChoice.Apply(state, request, answer, runtime);
        if (TimeVaultSkip.IsQuestion(request))
            return TimeVaultSkip.Apply(state, request, answer, runtime);
        if (AsEntersCreatureTypeChoice.IsQuestion(request))
            return AsEntersCreatureTypeChoice.Apply(state, request, answer, runtime);
        if (PrimalClayForms.IsQuestion(request))
            return PrimalClayForms.Apply(state, request, answer, runtime);
        if (EntryCounterChoice.IsQuestion(request))
            return EntryCounterChoice.Apply(state, request, answer, runtime);
        if (Devour.IsQuestion(request))
            return Devour.Apply(state, request, answer, runtime);

        if (SearchRequest.IsSearch(request))
            return SearchRequest.Apply(state, request, answer, runtime);

        if (SacrificeRequest.IsSacrifice(request))
            return SacrificeRequest.Apply(state, request, answer, runtime);

        if (DiscardRequest.IsDiscard(request))
            return DiscardRequest.Apply(state, request, answer, runtime);

        if (HandPickDiscardRequest.IsPick(request))
            return HandPickDiscardRequest.Apply(state, request, answer, runtime);

        if (HandLibraryTopRequest.IsChoice(request))
            return HandLibraryTopRequest.Apply(state, request, answer, runtime);

        if (OptionalLandRequest.IsLand(request))
            return OptionalLandRequest.Apply(state, request, answer, runtime);

        if (LibraryPickBottomRequest.IsPick(request))
            return LibraryPickBottomRequest.Apply(state, request, answer, runtime);

        if (CreatureTypeDrawRequest.IsChoice(request))
            return CreatureTypeDrawRequest.Apply(state, request, answer, runtime);

        if (ChosenTypeTopCardRequest.IsLook(request))
            return ChosenTypeTopCardRequest.Apply(state, request, answer, runtime);

        if (ChosenTypeEntry.IsChoice(request))
            return ChosenTypeEntry.Apply(state, request, answer, runtime);
        if (AsEntersCopy.IsChoice(request))
            return AsEntersCopy.Apply(state, request, answer, runtime);

        if (ChosenTypeWarpEntry.IsChoice(request))
            return ChosenTypeWarpEntry.Apply(state, request, answer, runtime);

        if (SelfMillTwoRequest.IsMill(request))
            return SelfMillTwoRequest.Apply(state, request, answer, runtime);

        if (TargetPlayerMillRequest.IsMill(request))
            return TargetPlayerMillRequest.Apply(state, request, answer, runtime);

        if (SurveilOneRequest.IsSurveil(request))
            return SurveilOneRequest.Apply(state, request, answer, runtime);

        if (ScryOneRequest.IsScry(request))
            return ScryOneRequest.Apply(state, request, answer, runtime);

        if (ScryTwoRequest.IsScry(request))
            return ScryTwoRequest.Apply(state, request, answer, runtime);

        if (EntryScryRequest.IsScry(request))
            return EntryScryRequest.Apply(state, request, answer, runtime);

        // CR 117.12: die Antwort auf eine Zahlungsfrage ist "bezahlt" oder "nicht bezahlt", und
        // danach geht die Karte weiter oder nicht. Beides ist Sache des Zustands und nicht des
        // Effekts, weil ein Rewind die Frage wiederherstellt und die Karte nicht.
        if (state.TakePayment(request.Id) is { } payment)
        {
            var validation = PaymentResult(request, answer);

            if (!validation.Success)
                return validation;

            var paid = answer.SelectedOptionIds.Contains("pay");

            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));

            runtime.Log(paid
                ? $"Payment: {payment.Player} paid {payment.Amount} ({payment.Description})."
                : $"Payment: {payment.Player} did not pay {payment.Amount} ({payment.Description}).");

            state.RecordPaymentAnswer(request.Id, paid);

            return DecisionValidation.Ok;
        }

        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    /// <summary>
    /// Whether an answer to a payment question is a legal one (CR 117.12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The player either pays or the condition fails. There is no third answer and no partial
    /// payment - so the two options the question offered are the only legal answers, and a rule
    /// engine that invented a middle amount would be a rule engine making cards cost what nobody
    /// printed on them.
    /// </para>
    /// <para>
    /// Which means this can refuse, and it does: an answer that names an option the question did
    /// not offer is not a decline, it is a malformed message, and treating it as a decline would
    /// take a card's effect away from a player who tried to pay for it. A player whose network
    /// sends nonsense gets an error and the question stays open.
    /// </para>
    /// </remarks>
    private static DecisionValidation PaymentResult(DecisionRequest request, DecisionAnswer answer)
    {
        foreach (var choice in answer.SelectedOptionIds)
        {
            if (choice is not ("pay" or DecisionOptions.Decline))
                return DecisionValidation.Fail($"'{choice}' is not an answer to a payment question.");
        }

        return DecisionValidation.Ok;
    }
}
