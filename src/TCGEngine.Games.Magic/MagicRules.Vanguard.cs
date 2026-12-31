// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Vanguard variant (CR 902) in the match: the avatar in the command zone, its life and hand modifiers,
/// and its abilities (CR 902.7) - Momir Vig, Simic Visionary Avatar's (<see cref="MomirVigAbility"/>) and the
/// activated abilities the module's card reader reads for the other implemented avatars (<see cref="VanguardAvatars"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Everything is read from the state.</b> Which seat plays which avatar is the card in that seat's command
/// zone; the once-each-turn mark is a turn-bound mark on that card; X is the activation's choice. Nothing of
/// the variant lives in a field of this object except a cache of the certified creature cards, which is a
/// pure function of the match's admitted domain - so a snapshot, a rollback and a replay carry the variant
/// without new counters.
/// </para>
/// <para>
/// <b>Hooks in shared files</b> (one line each): <c>Setup</c> calls <see cref="SetupVanguard"/> and deals
/// <see cref="StartingHandSizeOf"/> cards; <c>BeginOpeningHands</c> uses the same size for a mulligan;
/// <c>MaximumHandSizeOf</c> asks <see cref="MaximumHandSizeWithoutEffects"/>; <c>ValidateActivate</c>,
/// <c>ActivateAbility</c>, <c>GetAbilityActions</c> and <c>ResolveTopOfStack</c> route a vanguard card's
/// activated ability here; <c>TriggerEngine.Collect</c> walks the vanguard cards in the command zones beside the
/// battlefield, so their triggered abilities trigger and are placed like a permanent's (CR 603.3b ordering included);
/// <c>StaticCreatureGrants.Sources</c> and <c>AdditionalBlocks.Capacity</c> read their static abilities
/// (<see cref="VanguardStatics"/>).
/// </para>
/// <para>
/// <b>Not built</b> (exact or absent): Vanguard together with Commander, Two-Headed Giant or Archenemy - each gives a
/// starting life total of its own (CR 903.7, 810.4, 904.5) and no rule says which wins - is refused; the Vanguard rules
/// for subgames (CR 729.2b, 729.5b) are not reachable because the engine has no subgame.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The highest X the legal-action list offers for an avatar; any X the player can pay is accepted.</summary>
    private const int MaxOfferedVanguardX = 20;

    private IReadOnlyDictionary<int, IReadOnlyList<MomirCandidate>>? _momirCandidates;
    private MagicCardPool? _momirCandidatesDomain;

    /// <summary>
    /// The creature cards Momir Vig's ability can copy in this match, by mana value - the certified creature
    /// cards of the admitted domain, one per English name (<see cref="MomirVigAbility"/>).
    /// </summary>
    /// <remarks>
    /// Before a match is admitted this answers for the pool the rules were built with, where everything a deck
    /// could hold counts as admitted (<see cref="AdmitsCardDefinition"/>); after admission, for the domain.
    /// </remarks>
    public IReadOnlyDictionary<int, IReadOnlyList<MomirCandidate>> MomirCandidatesByManaValue()
    {
        if (_momirCandidates is null || !ReferenceEquals(_momirCandidatesDomain, _pool))
        {
            _momirCandidates = _admitted ? MomirCreaturePool.Build(_pool) : MomirCreaturePool.BuildUnadmitted(_pool);
            _momirCandidatesDomain = _pool;
        }
        return _momirCandidates;
    }

    private IReadOnlyList<MomirCandidate> MomirCandidates(int manaValue) =>
        MomirCandidatesByManaValue().TryGetValue(manaValue, out var candidates) ? candidates : Array.Empty<MomirCandidate>();

    // ------------------------------------------------------------------ setup (CR 902.3-902.5)

    /// <summary>
    /// Why this match cannot be played as configured for Vanguard, or null (see <see cref="MagicVanguard.ValidateRoom"/>).
    /// </summary>
    private string? VanguardRefusal(MatchConfig config) =>
        MagicVanguard.ValidateRoom(
            MagicVanguard.IsEnabled(config.Options),
            config.Options.GetValueOrDefault(MagicVanguard.AvatarOptionKey),
            config.Options.GetValueOrDefault("format"),
            Commander is not null || LobbyWillCommander,
            config.Players.Count,
            MagicVanguard.ParseSeats(config.Options.GetValueOrDefault(MagicVanguard.SeatsOptionKey)),
            sharedTeamTurns: TeamTurns is not null);

    /// <summary>
    /// The admission refusal of a Vanguard configuration the rules cannot play, before any seed or card exists - so
    /// a room answers its host with the sentence instead of failing inside setup.
    /// </summary>
    private MatchAdmission? RefuseVanguard(MatchConfig config) =>
        VanguardRefusal(config) is { } refusal ? MatchAdmission.Refuse(refusal) : null;

    /// <summary>
    /// Puts each player's vanguard card into their command zone and sets their starting life (CR 902.3, 902.4),
    /// when the match plays Vanguard - the <see cref="MagicVanguard.OptionKey"/> option, or Momir Basic.
    /// </summary>
    /// <remarks>
    /// Called after the format's starting life is set and before the decks are dealt, so the opening hand
    /// (<see cref="StartingHandSizeOf"/>) already sees the avatar. A match without Vanguard returns at the first
    /// line and draws nothing from the random source: its game is the one it always was. A seat whose avatar
    /// nobody named draws one from the match seed, in seat order; a named seat draws nothing.
    /// </remarks>
    private void SetupVanguard(MatchState state, MatchConfig config, IRandomSource rng, IEffectRuntime runtime)
    {
        var momirBasic = MagicMomirBasic.Is(Format);
        var enabled = momirBasic || MagicVanguard.IsEnabled(config.Options);
        var chosen = config.Options.GetValueOrDefault(MagicVanguard.AvatarOptionKey);
        // Admission refused all of these already (RefuseVanguard); a setup driven without an engine meets them here.
        if (VanguardRefusal(config) is { } refusal)
            throw new NotSupportedException(refusal);
        if (!enabled)
            return;

        var fixedAvatar = momirBasic ? MagicMomirBasic.Avatar : string.IsNullOrEmpty(chosen) ? null : chosen;
        var seats = MagicVanguard.ParseSeats(config.Options.GetValueOrDefault(MagicVanguard.SeatsOptionKey));
        // A seat dealt at random draws only an avatar this table can play (a two-seat table: every implemented one).
        var dealable = MagicVanguard.ImplementedAt(state.Players.Count, TeamTurns is not null);
        var momirVig = false;
        for (var seat = 0; seat < state.Players.Count; seat++)
        {
            var player = state.Players[seat];
            var named = seat < seats.Count && seats[seat].Length > 0 ? seats[seat] : null;
            // Dealt from the match seed when nobody named one: one card per seat, in seat order.
            var name = fixedAvatar ?? named ?? dealable[rng.NextUnbiasedInt(dealable.Count)];
            momirVig |= name == MagicVanguard.MomirVig;
            var definition = VanguardAvatars.DefinitionOf(name);
            if (!state.Cards.TryGetDefinition(definition.Id, out _))
                state.Cards.RegisterDefinition(definition); // rules driven without an engine: no admitted domain loaded it.

            var commandZone = ZoneId.Of(ZoneKind.CommandZone, player.Id);
            // CR 902.6: the owner is the player who started the game with it; its controller is its owner.
            var card = new CardInstance(new CardInstanceId(state.NextCardInstanceId()), definition.Id, commandZone, player.Id, player.Id);
            state.Cards.Add(card);
            state.Zone(commandZone).InsertAtTop(card.Id);

            // CR 902.4: 20 plus or minus the life modifier - the player's starting life total, whatever the table said.
            var life = Math.Min(MagicVanguard.StartingLife(VanguardAvatars.PrintedOf(definition)), MagicScoreSystem.MaximumLife);
            player.Life = life;
            player.StartingLife = life;
            runtime.Log($"{player.DisplayName} plays the vanguard {definition.Name} and starts at {life} life.");
        }

        // The creatures its ability can copy are collected while the table is being set up, not at the first activation.
        if (momirVig && _admitted)
            MomirCandidatesByManaValue();
    }

    /// <summary>The player's vanguard card in their command zone (CR 902.3), or null when the match plays none.</summary>
    public static CardInstance? VanguardOf(MatchState state, PlayerId player)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.TryGetPlayer(player, out _))
            return null;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.CommandZone, player)).Order)
        {
            if (state.Cards.TryGet(id) is { } card && card.Owner == player
                && state.Cards.TryGetDefinition(card.DefinitionId, out var definition) && VanguardAvatars.IsVanguard(definition))
                return card;
        }
        return null;
    }

    /// <summary>The printed vanguard card the player plays, with its modifiers, or null.</summary>
    public static VanguardCard? VanguardCardOf(MatchState state, PlayerId player) =>
        VanguardOf(state, player) is { } card ? VanguardAvatars.PrintedOf(state.Cards.GetDefinition(card.Id)) : null;

    /// <summary>
    /// CR 902.5 / 902.5a: how many cards the player draws for the opening hand and for each mulligan - the table's
    /// number (normally seven) as modified by their vanguard's hand modifier.
    /// </summary>
    private static int StartingHandSizeOf(MatchState state, PlayerId player, int configured) =>
        VanguardCardOf(state, player) is { } avatar ? MagicVanguard.StartingHandSize(avatar, configured) : configured;

    /// <summary>
    /// CR 402.2 / 902.5b: the maximum hand size before any "no maximum hand size" effect - seven, as modified by
    /// the player's vanguard's hand modifier.
    /// </summary>
    private static int MaximumHandSizeWithoutEffects(MatchState state, PlayerId player) =>
        VanguardCardOf(state, player) is { } avatar ? MagicVanguard.MaximumHandSize(avatar) : MagicVanguard.BaseHandSize;

    // ------------------------------------------------------------------ the avatar's abilities (CR 902.7)

    /// <summary>Whether an activation names a vanguard card in a command zone, which this partial validates and runs.</summary>
    private static bool IsVanguardActivation(MatchState state, ActivateAbilityAction action) =>
        state.Cards.TryGet(action.Card) is { Zone.Kind: ZoneKind.CommandZone } card
        && state.Cards.TryGetDefinition(card.DefinitionId, out var definition) && VanguardAvatars.IsVanguard(definition);

    private ActionResult ValidateVanguardActivation(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        if (state.PriorityPlayer != action.Player)
            return ActionResult.Rejected($"It is {state.PriorityPlayer}'s priority.");

        var definition = state.Cards.GetDefinition(card.Id);
        // CR 902.6: the controller of a face-up vanguard card is its owner, and only they may activate it (CR 602.2).
        if (card.Owner != action.Player || card.Controller != action.Player)
            return ActionResult.Rejected("Only the owner of a vanguard card can activate its abilities (CR 902.6).");
        if (definition.Abilities.OfType<ActivatedAbility>().FirstOrDefault(candidate => candidate.Id == action.AbilityId) is not { } ability)
            return ActionResult.Rejected($"'{definition.Name}' has no activated ability '{action.AbilityId}'.");
        // CR 602.2: every other avatar's ability is the reader's program, with its printed costs, targets and limits checked
        // as a permanent's are - the command zone is where it functions (CR 902.7), nothing else differs.
        if (!MomirVigAbility.Is(ability))
            return ValidateActivationCostsAndTargets(state, action, card, definition, ability);
        if (action.Targets.Count != 0 || action.StackTargets.Count != 0 || action.PlayerTargets.Count != 0)
            return ActionResult.Rejected($"The ability of {definition.Name} has no targets.");
        if (!XValue.TryRead(action.ChosenModes, out var x))
            return ActionResult.Rejected("Choose a value for X.");

        // CR 602.5d / 307.1: "Activate only as a sorcery" - own main phase, empty stack, holding priority.
        if (!IsSorceryActivationWindow(state, action.Player))
            return ActionResult.Rejected($"Activate {definition.Name} only as a sorcery.");
        // CR 602.5b: "only once each turn" - the mark of an earlier activation this turn is on the card.
        var limit = MomirVigAbility.LimitOf(ability);
        if (limit.Count(state, card) >= limit.Maximum)
            return ActionResult.Rejected($"Activate {definition.Name} only once each turn.");

        // CR 601.2h: "Discard a card" - exactly one card from the activating player's hand.
        if (action.ChosenCostCards is not [var discard]
            || state.Cards.TryGet(discard) is not { } discarded
            || discarded.Zone != ZoneId.Of(ZoneKind.Hand, action.Player) || discarded.Controller != action.Player)
            return ActionResult.Rejected("Choose exactly one card in your hand to discard as an activation cost.");

        MagicMana.ManaCost manaCost;
        try { manaCost = MagicCardPool.AbilityManaCost(ability, action.ChosenModes); }
        catch (Exception error) when (error is OverflowException or ArgumentException)
        {
            return ActionResult.Rejected("The ability mana cost is invalid or exceeds the supported amount.");
        }
        using (MagicMana.ForAbility(definition))
            if (MagicMana.CanPay(state, action.Player, manaCost) is { } manaError)
                return ActionResult.Rejected($"Not enough mana to pay X = {x}: {manaError}");

        return ActionResult.AcceptedResult;
    }

    /// <summary>
    /// Activates a vanguard card's ability: announce X, pay {X} and the discard, mark the turn, put the ability on
    /// the stack (CR 602.2), and give its controller priority again (CR 117.3c).
    /// </summary>
    private void ActivateVanguardAbility(MatchState state, ActivateAbilityAction activate, IEffectRuntime runtime)
    {
        var card = state.Cards.Get(activate.Card);
        var definition = state.Cards.GetDefinition(card.Id);
        var ability = definition.Abilities.OfType<ActivatedAbility>().First(candidate => candidate.Id == activate.AbilityId);
        if (!MomirVigAbility.Is(ability))
        {
            ActivateVanguardProgram(state, activate, card, definition, ability, runtime);
            return;
        }
        XValue.TryRead(activate.ChosenModes, out var x);

        var resolution = new AbilityResolution(
            new AbilityInstanceId(_nextAbilityId++),
            ability,
            card.Id,
            activate.Player,
            activate.Targets,
            activate.ChosenModes,
            activate.StackTargets,
            activate.PlayerTargets);

        // CR 601.2h: the total cost is X generic mana and one discarded card.
        var manaCost = MagicCardPool.AbilityManaCost(ability, activate.ChosenModes);
        if (manaCost.TotalRequired > 0)
        {
            using var restricted = MagicMana.ForAbility(definition);
            MagicMana.Pay(state, activate.Player, manaCost, MagicMana.FirstPayment(state, activate.Player, manaCost), runtime);
        }
        var discarded = state.Cards.Get(activate.ChosenCostCards[0]);
        runtime.MoveCard(discarded.Id, ZoneId.Of(ZoneKind.Graveyard, discarded.Owner));
        runtime.Log("A card was discarded as an activation cost.");

        // A command-zone object never meets the battlefield's cleanup sweep (CR 514.2 is about permanents), so the
        // marks of earlier turns are dropped here instead of accumulating on the card for the whole game.
        var limit = MomirVigAbility.LimitOf(ability);
        card.TurnBound.RemoveAll(mark => mark.Kind == limit.Kind && mark.ExpiresOnTurn != state.TurnNumber);
        ActivationsPerTurnLimit.Record(state, card, ability);

        var entry = new StackEntry(
            new StackItemId(_nextStackId++),
            card.Id,
            resolution.Id,
            FormattableString.Invariant($"Activate {ability.Name} (X = {x})"),
            activate.Player,
            resolution,
            StackItemKind.ActivatedAbility);

        state.PriorityPassedTwice = false;
        state.PriorityChainStart = state.PriorityPlayer;
        state.PushStack(entry);
        runtime.Emit(new AbilityActivatedEvent(activate.Player, resolution.Id, card.Id));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
    }

    /// <summary>
    /// Activates an avatar's reader-built ability the way <c>ActivateAbility</c> activates a permanent's (CR 602.2): targets
    /// are announced first and locked to their objects, then every cost is paid - mana, and a sacrifice whose creature
    /// dies and triggers what watches it (CR 700.4) - then the ability goes on the stack.
    /// </summary>
    private void ActivateVanguardProgram(MatchState state, ActivateAbilityAction activate, CardInstance card, CardDefinition definition,
        ActivatedAbility ability, IEffectRuntime runtime)
    {
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), ability, card.Id, activate.Player,
            activate.Targets, activate.ChosenModes, activate.StackTargets, activate.PlayerTargets);

        // Targets are chosen before costs; a sacrifice cost may itself retire the target object. The selected-sacrifice
        // bookkeeping is the battlefield path's (ActivateAbility), so a cost behaves the same whatever its source's zone.
        RecordBattlefieldTargetLock(state, resolution, definition);
        var victim = MagicActivationCardCosts.SelectsSacrifice(ability) ? state.Cards.Get(activate.ChosenCostCards[0]) : null;
        var dead = victim is not null && HasCurrentType(state, victim.Id, MagicCardTypes.Creature) ? victim : null;
        var victimController = victim?.Controller ?? card.Controller;
        var victimWasFaceDown = victim?.IsFaceDown ?? false;
        _pool.PayAbilityCosts(state, card, activate.Player, ability, runtime, activate.ChosenCostCards, activate.ChosenModes);
        ActivationsPerTurnLimit.Record(state, card, ability);
        ActivateOnlyOnce.Record(card, ability);
        if (dead is { Zone.Kind: ZoneKind.Graveyard })
        {
            // CR 700.4: a creature sacrificed as a cost died; what watches deaths and its own sentence trigger.
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDestroyed,
                         "A creature was sacrificed as an activation cost.", new[] { dead.Id }))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
            foreach (var pending in victimWasFaceDown ? [] : _triggers.CollectSelfDeath(state, runtime,
                         dead.Id, victimController, "A creature was sacrificed as an activation cost."))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }

        var entry = new StackEntry(new StackItemId(_nextStackId++), card.Id, resolution.Id, $"Activate {ability.Name}", activate.Player,
            resolution, StackItemKind.ActivatedAbility);
        state.PriorityPassedTwice = false;
        state.PriorityChainStart = state.PriorityPlayer;
        state.PushStack(entry);
        runtime.Emit(new AbilityActivatedEvent(activate.Player, resolution.Id, card.Id));
        runtime.Emit(new StackItemPushedEvent(entry.Id, entry.Description));
    }

    /// <summary>
    /// The avatar activations this player may make now. Momir Vig: one per X from 0 up to the mana in their pool (at
    /// most <see cref="MaxOfferedVanguardX"/>), and per kind of card in hand to discard. Every other avatar: one per
    /// target choice and cost choice, enumerated as a permanent's abilities are (<c>GetAbilityActions</c>).
    /// </summary>
    /// <remarks>
    /// Cards with the same definition are interchangeable as a discard, so one of each is offered; a client
    /// may still submit any card of its hand, and any payable X, and is judged by the same validation.
    /// </remarks>
    private IEnumerable<LegalAction> GetVanguardActions(MatchState state, PlayerId player)
    {
        if (VanguardOf(state, player) is not { } avatar)
            yield break;
        // Cheap gate first: this runs for every legal-action list of the match.
        if (state.PriorityPlayer != player)
            yield break;

        var definition = state.Cards.GetDefinition(avatar.Id);
        foreach (var ability in definition.Abilities.OfType<ActivatedAbility>().Where(candidate => !MomirVigAbility.Is(candidate)))
            foreach (var offer in GetVanguardProgramActions(state, player, avatar, definition, ability))
                yield return offer;

        if (!IsSorceryActivationWindow(state, player))
            yield break;
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Select(state.Cards.Get)
            .Where(card => card.Controller == player)
            .GroupBy(card => card.DefinitionId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToArray();
        if (hand.Length == 0)
            yield break;

        var budget = (int)Math.Clamp(MagicMana.Total(state, player), 0, MaxOfferedVanguardX);
        foreach (var ability in definition.Abilities.OfType<ActivatedAbility>().Where(MomirVigAbility.Is))
        {
            for (var x = 0; x <= budget; x++)
            {
                foreach (var discard in hand)
                {
                    var action = new ActivateAbilityAction
                    {
                        Player = player,
                        Card = avatar.Id,
                        AbilityId = ability.Id,
                        ChosenModes = [XValue.Choice(x)],
                        ChosenCostCards = [discard.Id],
                    };
                    if (!Validate(state, action).Accepted)
                        continue;
                    var discardName = state.Cards.GetDefinition(discard.Id).Name;
                    yield return new LegalAction(action,
                        FormattableString.Invariant($"{ability.Name}: X = {x}, discard {discardName}"), definition.Name);
                }
            }
        }
    }

    /// <summary>One avatar ability's offers: each legal target combination, cost choice and announced X.</summary>
    private IEnumerable<LegalAction> GetVanguardProgramActions(MatchState state, PlayerId player, CardInstance avatar, CardDefinition definition,
        ActivatedAbility ability)
    {
        var bare = new ActivateAbilityAction { Player = player, Card = avatar.Id, AbilityId = ability.Id };
        var targeted = ability.Targets.Count == 0
            ? [bare]
            : EnumerateTargetCombinations(state, ability.Targets, Teams, avatar.Id).Select(combination => bare with
            {
                Targets = combination.Cards,
                StackTargets = combination.Stack,
                PlayerTargets = combination.Players,
            });
        foreach (var target in targeted)
        foreach (var costChoice in MagicActivationCardCosts.Choices(state, ability, target))
        foreach (var choice in XCostActivation.Expand(state, ability, costChoice))
            if (Validate(state, choice).Accepted)
                yield return new LegalAction(choice, ability.Name, definition.Name) { PresentationHint = AbilityPresentationHint(ability) };
    }

    /// <summary>
    /// The program a resolving Momir Vig ability runs, bound to this match, or null for every other stack item (the other
    /// avatars' abilities resolve their read program like a permanent's).
    /// </summary>
    private IEffect? VanguardResolutionEffect(StackEntry entry) =>
        entry.Kind == StackItemKind.ActivatedAbility && MomirVigAbility.Is(entry.Resolution.Ability)
            ? MomirVigTokenEffect.BoundTo(MomirCandidates)
            : null;

    /// <summary>Debug aid for reports: the candidate count per mana value, ascending.</summary>
    public string DescribeMomirCandidates() =>
        string.Join(", ", MomirCandidatesByManaValue().OrderBy(pair => pair.Key)
            .Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}:{pair.Value.Count}")));
}
