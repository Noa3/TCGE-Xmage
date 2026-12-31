// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Momir Vig, Simic Visionary Avatar's one ability, exactly as its Oracle text reads (Scryfall, 2026-12-07):
/// "{X}, Discard a card: Create a token that's a copy of a creature card with mana value X chosen at random.
/// Activate only as a sorcery and only once each turn."
/// </summary>
/// <remarks>
/// <para>
/// <b>Activation</b> (<see cref="MagicRules"/>, Vanguard partial). The ability functions from the command zone
/// (CR 902.7, 113.6p) and only its owner controls it (CR 902.6). X is announced as the ability is activated
/// (CR 602.2b, 601.2b; <c>x:N</c> in the activation's choices, any N from 0 up), then the costs are paid: X
/// generic mana and one card discarded from the activating player's hand (CR 601.2h). "Activate only as a
/// sorcery" is CR 602.5d / 307.1 (own main phase, empty stack); "only once each turn" is CR 602.5b. The
/// ability uses the stack (CR 602.2e) and is independent of its source (CR 113.7a).
/// </para>
/// <para>
/// <b>Resolution.</b> The creature card is chosen at random as the ability resolves (CR 608.2), uniformly
/// among the distinct creature cards (by English name) with mana value X that this match's certified domain
/// holds (<see cref="MomirCreaturePool"/>), with the match's seeded random source - so a replay of the same
/// seed copies the same cards. The token is created on the battlefield under the ability's controller
/// (CR 111.2) as a copy of that card (CR 707.2: its copiable values are the card's printed characteristics).
/// When no creature card has mana value X the ability does as much as it can, which is nothing (CR 609.3):
/// the costs stay paid and no token is created.
/// </para>
/// <para>
/// <b>What "a creature card" is here.</b> The Oracle text draws from every creature card Magic has printed;
/// a match can only put into play what the module certifies (<see cref="MagicRules.AdmitsCardDefinition"/>),
/// so the pool is the certified creature cards of the match's domain - the brief's decision, stated in
/// the report with the count per mana value - in paper Magic: Alchemy rebalanced cards and printings of digital-only
/// sets are left out (<see cref="MomirCreaturePool.IsPaperPrinting"/>, the owner's decision). The front face decides
/// (CR 712.8a): a back face is never a candidate, and a token or a vanguard definition is not a card a deck can hold.
/// </para>
/// </remarks>
internal static class MomirVigAbility
{
    internal static ActivatedAbility Create(string definitionId, string text) => new(
        definitionId + ":ability",
        VanguardImplementation.MomirVig,
        new ICost[] { new XManaCost(1), new DiscardCost(1) },
        Array.Empty<ITargetSpec>(),
        new IEffect[] { MomirVigTokenEffect.Unbound },
        text,
        canActivateOnSelf: true,
        activation: new ICondition[] { SorceryTimingCondition.Instance, new ActivationsPerTurnLimit(1, text) });

    /// <summary>Whether this is Momir Vig's ability (the registered object, as a restored stack entry holds it too).</summary>
    internal static bool Is(ICardAbility? ability) =>
        ability is ActivatedAbility { Effects: [MomirVigTokenEffect] } activated
        && activated.Id.StartsWith(VanguardAvatars.IdPrefix, StringComparison.Ordinal);

    /// <summary>The once-each-turn limit of the ability (CR 602.5b).</summary>
    internal static ActivationsPerTurnLimit LimitOf(ActivatedAbility ability) =>
        ability.Activation.OfType<ActivationsPerTurnLimit>().Single();
}

/// <summary>
/// "Create a token that's a copy of a creature card with mana value X chosen at random." The candidates are
/// supplied by the rules that resolve the ability, because they are the match's certified domain - a fact
/// of one match, not of the card.
/// </summary>
internal sealed class MomirVigTokenEffect : EffectComponent
{
    private readonly Func<int, IReadOnlyList<MomirCandidate>>? _candidates;

    private MomirVigTokenEffect(Func<int, IReadOnlyList<MomirCandidate>>? candidates) => _candidates = candidates;

    /// <summary>The effect the registered ability carries; it refuses to resolve without the match's pool.</summary>
    internal static MomirVigTokenEffect Unbound { get; } = new(null);

    /// <summary>The effect a resolving ability runs, bound to the match's certified creature cards.</summary>
    internal static MomirVigTokenEffect BoundTo(Func<int, IReadOnlyList<MomirCandidate>> candidates) =>
        new(candidates ?? throw new ArgumentNullException(nameof(candidates)));

    public override string Id => "vanguard-momir-vig-token";

    public override string Describe() => "create a token that's a copy of a creature card with mana value X chosen at random";

    public override void Resolve(EffectContext ctx)
    {
        if (_candidates is null)
            throw new InvalidOperationException(
                "Momir Vig, Simic Visionary Avatar's ability resolves through the Magic rules, which supply the match's certified creature cards.");
        if (!XValue.TryRead(ctx.Resolution.ChosenModes, out var x))
            throw new InvalidOperationException("Momir Vig, Simic Visionary Avatar's ability resolved without an announced X.");

        var candidates = _candidates(x);
        if (candidates.Count == 0)
        {
            // CR 609.3: an effect that attempts to do something impossible does only as much as possible.
            ctx.Log($"There is no creature card with mana value {x}, so no token is created.");
            return;
        }

        // CR 608.2: chosen as the ability resolves, from the match's seeded stream - never at activation, when
        // the players could still respond to a known result.
        var chosen = candidates[ctx.Runtime.Rng.NextUnbiasedInt(candidates.Count)];
        ctx.Runtime.CreateToken(chosen.DefinitionId, ctx.Controller, ZoneId.Battlefield);
        ctx.Log($"Momir Vig, Simic Visionary Avatar creates a token that's a copy of {chosen.Name}.");
    }
}

/// <summary>One creature card Momir Vig's ability can copy: its English name, the printing the token copies and its mana value.</summary>
public sealed record MomirCandidate(string Name, string DefinitionId, int ManaValue);

/// <summary>
/// The creature cards of a certified match domain by mana value, one entry per English name (see
/// <see cref="MomirVigAbility"/> for what counts).
/// </summary>
/// <remarks>
/// <b>Paper Magic only</b> (the owner's decision for Momir Basic): an Alchemy rebalanced card (its name begins
/// <see cref="AlchemyRebalancedPrefix"/>) and a printing of a digital-only set (<see cref="MagicDigitalSets"/>) are
/// not candidates, and neither is a printing of XMage's own custom sets (<see cref="NotMagicProducts"/>). A card
/// name with at least one other printing in the domain stays a candidate, copied from that printing.
/// </remarks>
internal static class MomirCreaturePool
{
    /// <summary>The prefix of an Alchemy rebalanced card's name: the digital-only version of another card.</summary>
    internal const string AlchemyRebalancedPrefix = "A-";

    /// <summary>
    /// Set names of the bundled catalogue that are no Magic product at all: XMage's own custom cards, which Scryfall
    /// does not list either.
    /// </summary>
    internal static readonly IReadOnlySet<string> NotMagicProducts = new HashSet<string>(StringComparer.Ordinal) { "Star Wars" };

    /// <summary>Whether this printing may be a Momir candidate: a paper Magic printing of a non-Alchemy card.</summary>
    internal static bool IsPaperPrinting(CardDefinition definition) =>
        !definition.Name.StartsWith(AlchemyRebalancedPrefix, StringComparison.Ordinal)
        && !MagicDigitalSets.IsDigitalOnly(definition.SetCode)
        && !(definition.SetCode is { } set && NotMagicProducts.Contains(set));

    /// <summary>Candidates by mana value; each list sorted by name (ordinal), so a seed always picks the same card.</summary>
    internal static IReadOnlyDictionary<int, IReadOnlyList<MomirCandidate>> Build(MagicCardPool domain) => Build(domain, certifiedOnly: true);

    /// <summary>
    /// The same pool for rules that were never admitted to a match: no domain was certified, and everything the
    /// pool holds counts as admitted (<see cref="MagicRules.AdmitsCardDefinition"/>).
    /// </summary>
    internal static IReadOnlyDictionary<int, IReadOnlyList<MomirCandidate>> BuildUnadmitted(MagicCardPool pool) => Build(pool, certifiedOnly: false);

    private static IReadOnlyDictionary<int, IReadOnlyList<MomirCandidate>> Build(MagicCardPool domain, bool certifiedOnly)
    {
        ArgumentNullException.ThrowIfNull(domain);
        var creatures = domain.Definitions.Where(definition => IsCreatureCard(domain, definition) && IsPaperPrinting(definition)).ToArray();
        // Half the catalogue, and no deck names most of it: the domain judges these together rather than one question at a time.
        if (certifiedOnly)
            domain.JudgeAll(creatures.Select(definition => definition.Id));

        var byName = new Dictionary<string, List<CardDefinition>>(StringComparer.Ordinal);
        foreach (var definition in creatures)
        {
            if (certifiedOnly && !domain.IsCertified(definition.Id))
                continue;
            if (!byName.TryGetValue(definition.Name, out var printings))
                byName[definition.Name] = printings = new List<CardDefinition>();
            printings.Add(definition);
        }

        var candidates = new List<MomirCandidate>(byName.Count);
        foreach (var (name, printings) in byName)
        {
            // The printing a deck naming this card would get (MagicCardPool.Find prefers one the engine runs),
            // when it is certified; otherwise the first certified printing by id. Printings of one name share
            // their Oracle characteristics, so the choice changes no copiable value - only which art is shown.
            var preferred = domain.Find(name) is { } found && printings.Any(printing => printing.Id == found.Id)
                ? found
                : printings.OrderBy(printing => printing.Id, StringComparer.Ordinal).First();
            candidates.Add(new MomirCandidate(name, preferred.Id, ManaValueOf(preferred)));
        }

        return candidates
            .GroupBy(candidate => candidate.ManaValue)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<MomirCandidate>)group.OrderBy(candidate => candidate.Name, StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// The card's mana value (CR 202.3), read from its printed mana cost with X as zero (CR 202.3e) - the module's
    /// one reading of it (<see cref="MagicPermanentManaValue.OfDefinition"/>). Not
    /// <see cref="CardDefinition.ManaValue"/>: in this module that field is the generic part of the cost the
    /// payment model charges, which is one short of the mana value for Llanowar Elves ({G}).
    /// </summary>
    private static int ManaValueOf(CardDefinition definition) =>
        (int)Math.Clamp(MagicPermanentManaValue.OfDefinition(definition), int.MinValue, int.MaxValue);

    /// <summary>
    /// A creature card (CR 205.2a) a deck could hold: its front face (CR 712.8a) has the creature type, and it is
    /// neither a token definition nor the back face of a double-faced card.
    /// </summary>
    private static bool IsCreatureCard(MagicCardPool domain, CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
        && !domain.HasRuntimeTokenDefinition(definition.Id)
        && !IsTokenDefinition(definition)
        && domain.FrontFaceOf(definition) is null
        && ManaValueOf(definition) >= 0;

    private static bool IsTokenDefinition(CardDefinition definition) =>
        definition.Id.StartsWith("token/", StringComparison.Ordinal)
        || definition.Extra.TryGetValue("token", out var token) && token.ValueKind == System.Text.Json.JsonValueKind.String
            && token.GetString() == "true";
}
