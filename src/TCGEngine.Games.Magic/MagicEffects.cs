// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reusable Magic effect components. Cards are composed from these instead of per-card
/// <c>if (cardId == ...)</c> branches, so one implementation serves thousands of cards.
/// Every effect mutates state exclusively through <see cref="EffectContext.Runtime"/>.
/// </summary>
public sealed class DrawCardsEffect : EffectComponent
{
    internal const string EventPlayer = "event-player";
    public DrawCardsEffect(int count, string? who = null)
        : this(new StaticValue(count), who)
    {
    }

    public DrawCardsEffect(IDynamicValue count, string? who = null)
    {
        ArgumentNullException.ThrowIfNull(count);
        Value = count;
        Who = who;
    }

    /// <summary>The fixed count, or zero for a dynamic instruction; use Value during resolution.</summary>
    public int Count => Value is StaticValue fixedValue ? fixedValue.Value : 0;

    public IDynamicValue Value { get; }

    /// <summary>Null = the ability's controller; "opponent" = the other player.</summary>
    public string? Who { get; }

    public override string Id => Value is StaticValue ? $"draw{Count}" : $"draw:{Value.Describe()}";

    public override string Describe() => $"draw {Value.Describe()} card(s)";

    public override void Resolve(EffectContext ctx)
    {
        var player = Who switch
        {
            "opponent" when ctx.State.Players.Count == 2 => ctx.State.OpponentOf(ctx.Controller).Id,
            "opponent" => throw new InvalidOperationException(
                $"'{Describe()}' targets an opponent, but a game with {ctx.State.Players.Count} players has more " +
                "than one. A card like this needs an explicit target in a free-for-all or a team game."),
            EventPlayer => ctx.Resolution.EventController?.Player
                ?? throw new InvalidOperationException("This draw requires a captured event player."),
            _ => ctx.Controller,
        };
        // CR 608.2h: determine the count once for this instruction, not once per individual draw.
        var count = Math.Max(0, Value.Amount(ctx.State, ctx.Resolution));
        // This instruction can fail or be replaced; successful draws have their own runtime events.
        ctx.Log($"{player} is instructed to draw {count} card(s).");
        ctx.Runtime.DrawCard(player, count);
    }
}

/// <summary>
/// Adds mana of a colour to the controller's pool (CR 107.1a). This is the effect behind every
/// basic land's "{T}: Add {G}." and behind mana dorks, so it must be a reusable component
/// rather than per-land code.
/// </summary>
public sealed class AddManaEffect : EffectComponent
{
    public AddManaEffect(MagicColors color, int amount = 1)
    {
        Color = color;
        Amount = amount;
    }

    public MagicColors Color { get; }

    public int Amount { get; }

    public override string Id => $"mana:{Color}";

    public override string Describe() => $"add {Amount} {{{Color.Letter()}}}";

    public override void Resolve(EffectContext ctx)
    {
        // Added basic land types supply separate tap abilities, not a recoloring of this one.
        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, Color, Amount, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {Amount} {{{Color.Letter()}}} mana.");
    }
}

/// <summary>
/// Adds one mana, in whichever of two colours the controller chose: a dual land.
/// </summary>
/// <remarks>
/// The choice is read from the resolution rather than taken from the order the two colours happen to
/// appear in. "Add {W} or {U}" is a decision the player makes when they tap, and an effect that
/// always produced the first colour would make half of every dual land in the game wrong - a card the
/// rules module would happily let the engine play, silently against the printed text.
/// </remarks>
public sealed class AddManaOfEitherEffect : EffectComponent
{
    public AddManaOfEitherEffect(MagicColors first, MagicColors second)
    {
        First = first;
        Second = second;
    }

    public MagicColors First { get; }

    public MagicColors Second { get; }

    /// <summary>The two letters, as a player would see them offered.</summary>
    public string ChoiceKey => $"{First.Letter()}/{Second.Letter()}";

    public override string Id => $"mana_either:{First}:{Second}";

    public override string Describe() => $"add one mana of either {{{First.Letter()}}} or {{{Second.Letter()}}}";

    public override void Resolve(EffectContext ctx)
    {
        var chosen = ctx.ChosenModeOrEmpty(0);

        // No choice means the action came from somewhere that does not collect one - a bot choosing
        // for itself, a replay of an old file. The first colour is the printed default, and it is
        // logged so the log shows what actually happened instead of looking like a bug.
        var colour = Chosen(chosen) ?? First;

        if (chosen.Length > 0 && Chosen(chosen) is null)
            ctx.Log($"Unreadable mana choice '{chosen}'; produced {{{colour.Letter()}}}.");

        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, colour, 1, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {{{colour.Letter()}}} mana.");
    }

    private MagicColors? Chosen(string value)
    {
        if (value.Length == 0)
            return null;

        if (value.Equals(ChoiceKey, StringComparison.OrdinalIgnoreCase))
            return First;

        foreach (var colour in new[] { First, Second })
        {
            if (value.Equals(colour.ToString(), StringComparison.OrdinalIgnoreCase)
                || value.Equals(colour.Letter().ToString(), StringComparison.OrdinalIgnoreCase))
                return colour;
        }

        return null;
    }
}

/// <summary>
/// Adds a positive quantity of mana in the single colour the controller names.
/// </summary>
/// <remarks>
/// Any color means the five colors, not colorless (CR 105.1/106.1b). A printed restricted list
/// offers only its members; its legacy default remains the first printed member.
/// </remarks>
public sealed class AddAnyManaEffect : EffectComponent
{
    /// <summary>Every colour a player may name, in the order the rules list them.</summary>
    public static readonly IReadOnlyList<MagicColors> AllColours = new[]
    {
        MagicColors.White, MagicColors.Blue, MagicColors.Black, MagicColors.Red, MagicColors.Green,
    };

    public AddAnyManaEffect(IReadOnlyList<MagicColors>? choices = null) : this(1, choices) { }

    /// <summary>One color choice produces the entire positive quantity, never independent choices.</summary>
    public AddAnyManaEffect(int amount, IReadOnlyList<MagicColors>? choices = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        Amount = amount;
        // A restricted list is the printed text: Crumbling Necropolis says "add {U}, {B}, or {R}" and
        // offers exactly those three. Empty means "any colour", which is what the untethered form
        // says. A land that silently offered a colour it does not print would be a land the player
        // cannot predict, and one that refused a colour it does print would lose a game.
        Choices = choices is { Count: > 0 } ? choices.ToArray() : AllColours;
    }

    /// <summary>The colours this card's own text offers.</summary>
    public IReadOnlyList<MagicColors> Choices { get; }

    public int Amount { get; }

    public override string Id => (Choices.Count == AllColours.Count ? "mana_any" : "mana_choice")
        + (Amount == 1 ? "" : FormattableString.Invariant($"_{Amount}"));

    public override string Describe() => Choices.Count == AllColours.Count
        ? $"add {(Amount == 1 ? "one" : Amount.ToString())} mana of any colour"
        : $"add {(Amount == 1 ? "one" : Amount.ToString())} mana of " + string.Join(" or ", Choices.Select(c => $"{{{c.Letter()}}}"));

    public override void Resolve(EffectContext ctx)
    {
        var chosen = ctx.ChosenModeOrEmpty(0);
        var colour = Parse(chosen);

        if (colour is null)
        {
            // No usable choice. The first is the fallback and the log says so, so a match with a
            // bot that does not choose is visibly different from one where the player did.
            colour = Choices[0];
            ctx.Log(chosen.Length > 0
                ? $"Unreadable mana choice '{chosen}'; produced {{{colour.Value.Letter()}}}."
                : $"No colour chosen; produced {{{colour.Value.Letter()}}} mana.");
        }

        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, colour.Value, Amount, ctx.Runtime);
        // Mana from a Treasure is marked for Alchemist's Talent: the source here is the Treasure itself
        // (already sacrificed to the graveyard as the cost, its printed types still name it).
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } sourceCard
            && ctx.State.Cards.GetDefinition(sourceCard.Id).HasType("Treasure"))
            MagicMana.CreditTreasureMana(ctx.State, ctx.Controller, Amount, ctx.Runtime);
        ctx.Log(Amount == 1 ? $"{ctx.Controller} adds {{{colour.Value.Letter()}}} mana."
            : $"{ctx.Controller} adds {Amount} {{{colour.Value.Letter()}}} mana.");
    }

    private MagicColors? Parse(string value)
    {
        if (value.Length == 0)
            return null;

        foreach (var colour in Choices)
        {
            if (value.Equals(colour.ToString(), StringComparison.OrdinalIgnoreCase)
                || value.Equals(colour.Letter().ToString(), StringComparison.OrdinalIgnoreCase))
                return colour;
        }

        return null;
    }

    /// <summary>The colour a chosen-mode label names, or null (TreasureManaEffect shares the choice).</summary>
    internal static MagicColors? ParseChosen(string value)
    {
        foreach (var colour in AllColours)
        {
            if (value.Equals(colour.ToString(), StringComparison.OrdinalIgnoreCase)
                || value.Equals(colour.Letter().ToString(), StringComparison.OrdinalIgnoreCase))
                return colour;
        }
        return null;
    }
}

// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5:
//   Mage/src/main/java/mage/abilities/effects/common/DamageTargetEffect.java
// The original takes a DynamicValue rather than an int, which is what lets one class serve both
// "Lightning Bolt" and "damage equal to the number of Goblins you control".

/// <summary>Deals damage to a target. Lethal damage then triggers state-based actions.</summary>
public sealed class DamageTargetEffect : EffectComponent
{
    public DamageTargetEffect(IDynamicValue amount, bool preventable = true, string sourceName = "{this}")
    {
        Amount = amount;
        Preventable = preventable;
        SourceName = sourceName;
    }

    public DamageTargetEffect(int amount, bool preventable = true, string sourceName = "{this}")
        : this(new StaticValue(amount), preventable, sourceName)
    {
    }

    /// <summary>How much damage, computed when the effect resolves rather than when it was built.</summary>
    public IDynamicValue Amount { get; }

    /// <summary>Whether this effect's permanent damage can be prevented by a shield or by protection.</summary>
    public bool Preventable { get; }
    internal int? UnpreventableAtX { get; init; }
    internal IReadOnlyList<string>? BoundSourceColors { get; init; }

    /// <summary>Whose name goes on the damage, for a log a player can read.</summary>
    public string SourceName { get; }

    public override string Id => $"damage:{Amount.Describe()}";

    public override string Describe() => $"deal {Amount.Describe()} damage";

    public override void Resolve(EffectContext ctx) => Deal(ctx);

    internal int Deal(EffectContext ctx)
    {
        if (ctx.Resolution.Ability.Targets is [DamageTargetSpec or PlayerTargetSpec]
            && ctx.PlayerTargetOrNull(0) is { HasLost: false } player)
        {
            var playerAmount = Amount.Amount(ctx.State, ctx.Resolution);
            if (playerAmount <= 0) return 0;
            var dealtToPlayer = ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player.Id, playerAmount));
            if (dealtToPlayer > 0) ctx.Log($"Deal {dealtToPlayer} damage to {player.Id}.");
            return dealtToPlayer;
        }
        var target = ctx.TargetOrNull(0);
        if (target is null)
        {
            ctx.Log("Damage effect had no legal target.");
            return 0;
        }

        // Computed here, from the board as it is now: a card that counts creatures must count them
        // before the damage lands, or the answer includes whatever the damage killed.
        var amount = Amount.Amount(ctx.State, ctx.Resolution);

        if (amount <= 0)
        {
            ctx.Log($"{MagicCardNames.Name(ctx, target)} was dealt no damage.");
            return 0;
        }

        var dealt = MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime,
            ctx.Resolution.Source, target.Id, amount, this.Describe(),
            preventable: Preventable && !(UnpreventableAtX is { } threshold && amount >= threshold), sourceColors: BoundSourceColors);
        if (dealt > 0)
            ctx.Log($"Deal {dealt} damage to {MagicCardNames.Name(ctx, target)}.");
        return dealt;
    }
}

/// <summary>Destroys a target permanent outright.</summary>
public sealed class DestroyEffect : EffectComponent
{
    public DestroyEffect(bool noRegeneration = false) => NoRegeneration = noRegeneration;

    /// <summary>
    /// Whether the target cannot be regenerated, as the card's text says.
    /// </summary>
    /// <remarks>
    /// Honored by the runtime for this destruction instruction; it does not prevent shield creation.
    /// </remarks>
    public bool NoRegeneration { get; }

    public override string Id => NoRegeneration ? "destroy_no_regen" : "destroy";

    public override string Describe() => NoRegeneration ? "destroy target; it can't be regenerated" : "destroy target";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
        {
            ctx.Log("Destroy effect had no legal target.");
            return;
        }
        var name = MagicCardNames.Name(ctx, target);
        ctx.Runtime.DestroyPermanent(target.Id, this.Describe(), !NoRegeneration);
        ctx.Log(ctx.State.Cards.TryGet(target.Id) is { Zone.Kind: ZoneKind.Battlefield }
            ? "The target permanent was not destroyed."
            : $"Destroy {name}.");
    }
}

/// <summary>Exiles a target card from the game.</summary>
/// <summary>
/// Sacrifice a permanent: send it to its owner's graveyard, choosing it for that owner.
/// </summary>
/// <remarks>
/// <para>
/// <b>Graveyard, not exile.</b> The two look alike in a rulebook and are not the same: an exiled
/// card has left the game (CR 702.143), a sacrificed one has left the battlefield and is in a zone
/// the card can come back from. Getting this wrong loses a card that should have been recurable and
/// keeps one that should have been gone.
/// </para>
/// <para>
/// <b>Chosen by the owner of the sacrificed permanent, not by whoever paid.</b> CR 701.7a: the
/// player who owns the sacrificed permanent chooses it. That is not a detail when a player has two
/// copies of the same card and one copy is the better one to lose, and reading it as "the player
/// who cast this" would quietly take the wrong copy.
/// </para>
/// <para>
/// <b>Name or target.</b> Cards print both: "sacrifice Sorcer's Strongbox" names the card itself,
/// "sacrifice target artifact" points at something on the board. Naming is the commoner form in
/// this branch and the harder one, because a name is a lookup and a lookup can fail.
/// </para>
/// </remarks>
/// <summary>
/// Sacrifice a permanent. The player chooses it (CR 701.7a), and it may be limited by type.
/// </summary>
/// <remarks>
/// <para>
/// <b>The player chooses, always.</b> CR 701.7a: the player who owns the sacrificed permanent
/// chooses it. This is not a detail - "sacrifice a creature" with two creatures on the field is a
/// question, and an engine that answers it for the player is taking a turn away from them.
/// </para>
/// <para>
/// <b>Two forms, and the commonest has no target at all.</b> 4543 catalogue sentences are "sacrifice
/// a creature", "sacrifice an artifact", "sacrifice a nontoken artifact" - a type and a word, not a
/// pointer. Only 240 name the card outright. A type filter is what makes those work, and it is why
/// this is not a target effect: there is nothing on the board the card points at.
/// </para>
/// <para>
/// <b>"another" is a restriction, not a synonym.</b> "Whenever you sacrifice a creature" means any;
/// "sacrifice another creature" means one that is not the card doing the sacrificing. Treating them
/// as the same lets a card sacrifice itself when it means it cannot.
/// </para>
/// </remarks>
/// <param name="typeFilter">
/// The type or trait the permanent must have, or null for any permanent. Case-insensitive, and
/// matched against the whole type line so "a creature" finds "Creature - Goblin".
/// </param>
/// <param name="cardName">The printed name, or null when the card names a type instead.</param>
/// <param name="mustBeAnother">
/// Whether the permanent must not be the one doing the sacrificing. Empty for a card that names its
/// own name, because "sacrifice Illusory Demon" plainly means that card and not another one.
/// </param>
/// <summary>
/// Move a card from the hand to somewhere else, tapped if the card says so.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not a discard, and not a cast.</b> "Put a creature card from your hand onto the battlefield"
/// moves the card and nothing else - it costs no mana, has no stack and no targets, and the card does
/// not resolve. A discard moves it to the graveyard, a cast goes through the stack. Three sentences
/// that all begin with a card in the hand and end somewhere different.
/// </para>
/// <para>
/// <b>The player chooses, and the zone depends on the sentence.</b> "on the bottom of your library"
/// is not "onto the battlefield" and reading it as a fetch would shuffle a card in that the player
/// wanted counted. So the destination is a parameter and not a guess.
/// </para>
/// <para>
/// <b>Tapped or face up on arrival, if the card says so.</b> 209 catalogue sentences use this shape
/// and most of them say "tapped" or "face up"; the zone change and the orientation are one outcome
/// and asking about the orientation afterwards would be a second question the card never asked.
/// </para>
/// </remarks>
/// <param name="destination">Where the card goes.</param>
/// <param name="typeFilter">
/// The card type required, or null for any card. "a creature card from your hand" is a filter and
/// not a target - there is nothing on the board to point at.
/// </param>
/// <param name="tapped">Whether it arrives tapped.</param>
/// <param name="faceUp">Whether it arrives face up.</param>
public sealed class PutFromHandEffect : EffectComponent
{
    public PutFromHandEffect(
        FetchDestination destination,
        string? typeFilter = null,
        bool tapped = false,
        bool faceUp = true)
    {
        Destination = destination;
        TypeFilter = typeFilter;
        Tapped = tapped;
        FaceUp = faceUp;
    }

    /// <summary>Where the card goes.</summary>
    public FetchDestination Destination { get; }

    /// <summary>The card type required, or null for any card.</summary>
    public string? TypeFilter { get; }

    /// <summary>Whether it arrives tapped.</summary>
    public bool Tapped { get; }

    /// <summary>Whether it arrives face up.</summary>
    public bool FaceUp { get; }

    /// <summary>The question this opened, or zero when it asked nothing.</summary>
    public long OpenQuestion { get; private set; }

    public override string Id =>
        $"put-from-hand:{Destination}:{TypeFilter ?? "any"}{(Tapped ? ":tapped" : "")}";

    public override string Describe() => Destination switch
    {
        FetchDestination.Battlefield => TypeFilter is null
            ? "put a card from your hand onto the battlefield"
            : $"put a {TypeFilter} card from your hand onto the battlefield",
        FetchDestination.Library => "put a card from your hand into your library",
        _ => "put a card from your hand into your hand",
    };

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        var hand = ZoneId.Of(ZoneKind.Hand, ctx.Controller);
        var zone = ctx.State.Zone(hand);
        var optionen = new List<DecisionOption>();

        foreach (var id in zone.Order)
        {
            var definition = ctx.State.Cards.GetDefinition(id);

            if (TypeFilter is not null && !definition.HasType(TypeFilter))
                continue;

            optionen.Add(new DecisionOption(id.Value.ToString(), definition.Name, id));
        }

        if (optionen.Count == 0)
        {
            ctx.Log($"Nothing in hand fits '{Describe()}'.");
            return;
        }

        OpenQuestion = ctx.Runtime.NewDecisionId().Value;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            new DecisionId(OpenQuestion),
            ctx.Controller,
            DecisionKind.ChooseCard,
            Describe(),
            optionen,
            1,
            1,
            PutFromHandEffect.KeyFor(ctx))
        {
            MoveToZone = Destination == FetchDestination.Battlefield
                ? ZoneId.Battlefield
                : ZoneId.Of(ZoneKind.Library, ctx.Controller),
        });

        // "tapped" und "face up" sind Teil desselben Ergebnisses wie der Zonenwechsel - danach zu
        // fragen waere eine zweite Frage, die die Karte nie gestellt hat.
        if (Tapped || !FaceUp)
        {
            ctx.Runtime.Log(
                Destination == FetchDestination.Battlefield
                    ? $"It arrives {(Tapped ? "tapped" : "untapped")} and {(FaceUp ? "face up" : "face down")}."
                    : "It enters the library that way.");
        }
    }

    /// <summary>Per-resolution key, so two of these on one card are two questions.</summary>
    public static string KeyFor(EffectContext ctx) =>
        "put-from-hand:" + ctx.Resolution.Id.Value;
}

public sealed class SacrificeEffect : EffectComponent
{
    public SacrificeEffect(
        string? typeFilter = null, string? cardName = null, bool mustBeAnother = false)
    {
        TypeFilter = typeFilter;
        CardName = cardName;
        MustBeAnother = mustBeAnother;
    }

    /// <summary>The type or trait required, or null for any permanent.</summary>
    public string? TypeFilter { get; }

    /// <summary>The printed name required, or null when the card names a type instead.</summary>
    public string? CardName { get; }

    /// <summary>Whether the permanent must not be the source of the ability.</summary>
    public bool MustBeAnother { get; }

    /// <summary>The question this opened, or zero when it asked nothing.</summary>
    public long OpenQuestion { get; private set; }

    public override string Id =>
        $"sacrifice:{CardName ?? TypeFilter ?? "any"}{(MustBeAnother ? ":another" : "")}";

    public override string Describe()
    {
        if (CardName is not null)
            return $"sacrifice {CardName}";

        return (TypeFilter, MustBeAnother) switch
        {
            (null, true) => "sacrifice another permanent",
            (null, false) => "sacrifice a permanent",
            (var t, true) => $"sacrifice another {t}",
            (var t, false) => $"sacrifice a {t}",
        };
    }

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        var optionen = BuildOptions(ctx);

        if (optionen.Count == 0)
        {
            ctx.Log($"Nothing to sacrifice for '{Describe()}'.");
            return;
        }

        OpenQuestion = ctx.Runtime.NewDecisionId().Value;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            new DecisionId(OpenQuestion),
            ctx.Controller,
            DecisionKind.ChooseCard,
            Describe(),
            optionen,
            1,
            1,
            SacrificeEffect.KeyFor(ctx)));
    }

    /// <summary>
    /// The permanents this question may be answered with, in the order the player sees them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Public and separate from <see cref="Resolve"/> on purpose.</b> The list is the whole
    /// decision, and the bot takes <c>Options[0]</c> without looking at it. A policy that cannot
    /// see the list cannot be tested against it, and a rule that cannot be tested is a rule that
    /// gets asserted rather than checked. Both the test and a future scoring bot need this.
    /// </para>
    /// <para>
    /// <b>Order is the order the permanents entered the battlefield.</b> That is the order the
    /// engine keeps them in and the order the client already shows, so it is the one the player is
    /// looking at. It is also why the first option is the oldest permanent, which is the defect
    /// <c>ChoiceResolutionTests</c> records.
    /// </para>
    /// <para>
    /// <b>An empty list stays empty.</b> A filter that matches nothing is a refusal, and there is
    /// no fallback that widens it to "any permanent". That fallback is the one thing that must
    /// never be added: it turns "sacrifice a creature" into "sacrifice the first thing you see".
    /// </para>
    /// </remarks>
    public IReadOnlyList<DecisionOption> BuildOptions(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        var besitzer = CardName is not null ? FindNamed(ctx, CardName) : null;

        if (CardName is not null && besitzer is null)
            return Array.Empty<DecisionOption>();

        var feld = ctx.State.Zone(ZoneId.Battlefield);
        var optionen = new List<DecisionOption>();
        var quelle = ctx.Resolution?.Source ?? default;

        foreach (var id in feld.Order)
        {
            var instance = ctx.State.Cards.Get(id);
            if (instance.Controller != ctx.Controller || instance.Zone.Kind != ZoneKind.Battlefield)
                continue;

            // "another" heisst nicht sich selbst. Eine Karte, die "sacrifice another creature"
            // druckt, darf sich nicht selbst opfern - das ist der Unterschied zwischen zwei Worten
            // und der Grund, warum das hier ein Parameter ist und kein Detail.
            if (MustBeAnother && id == quelle)
                continue;

            // GetDefinition nimmt eine Instanz-ID, TryGetDefinition nur einen Definitions-Namen.
            // Das sind zwei Methoden mit aehnlichem Namen und verschiedenen Schluesseltypen, und
            // der Compiler sagt das lauter als man es liest.
            var definition = ctx.State.Cards.GetDefinition(id);

            if (TypeFilter is not null && (instance.IsFaceDown
                    ? !string.Equals(TypeFilter, MagicCardTypes.Creature, StringComparison.OrdinalIgnoreCase)
                    : !definition.HasType(TypeFilter)))
                continue;

            if (CardName is not null && besitzer is not null && id != besitzer)
                continue;

            optionen.Add(new DecisionOption(id.Value.ToString(), definition.Name, id));
        }

        return optionen;
    }

    /// <summary>Finds the controller's permanent with this printed name.</summary>
    private CardInstanceId? FindNamed(EffectContext ctx, string name)
    {
        foreach (var id in ctx.State
                     .Zone(ZoneId.Battlefield).Order)
        {
            var instance = ctx.State.Cards.Get(id);
            if (instance.Controller != ctx.Controller || instance.IsFaceDown)
                continue;
            if (string.Equals(
                    ctx.State.Cards.GetDefinition(id).Name,
                    name,
                    StringComparison.OrdinalIgnoreCase))
                return id;
        }

        return null;
    }

    /// <summary>Per-resolution key, so two sacrifices on one card are two questions.</summary>
    public static string KeyFor(EffectContext ctx) =>
        "sacrifice:" + ctx.Resolution.Id.Value;
}

public sealed class ExileEffect : EffectComponent
{
    public override string Id => "exile";

    public override string Describe() => "exile target";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
        {
            ctx.Log("Exile effect had no legal target.");
            return;
        }

        // Exile is shared in Magic; the engine indexes its public sub-piles by card owner.
        // A control change must not put the owner's card into the former controller's sub-pile.
        ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
        ctx.Log($"Exile {MagicCardNames.Name(ctx, target)}.");
        // "When ~ leaves the battlefield, return the exiled card ..." is linked to this exile (CR 607.2a).
        LinkedExile.Record(ctx, target.Id);
    }
}

/// <summary>Returns a target permanent to its owner's hand.</summary>
public sealed class ReturnToHandEffect : EffectComponent
{
    /// <summary>Whose hand the card arrives in, or null for the target's own controller.</summary>
    /// <remarks>
    /// "Return target card from your graveyard to your hand" names the chooser, not the card's owner:
    /// the card is in the chooser's graveyard, so the owner is the chooser, and a version that used
    /// the owner would be right only by accident. The distinction shows the moment a card's owner and
    /// its controller differ, which is exactly what an exchange and a control change do.
    /// </remarks>
    public bool ToController { get; init; }

    public override string Id => "returnToHand";

    public override string Describe() => ToController
        ? "return target card from your graveyard to your hand"
        : "return target to hand";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
        {
            ctx.Log("Bounce effect had no legal target.");
            return;
        }

        // Into the chooser's hand, and not into the card's owner's. Read through the registry rather
        // than a validity flag: a card that has left the game entirely is not "invalid" in the sense
        // the flag means, it is gone, and reading its zone would be reading a zone it is not in.
        var to = ToController ? ctx.Controller : target.Owner;

        ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Hand, to));
        ctx.Log($"Return {MagicCardNames.Name(ctx, target)} to {to}'s hand.");
    }
}

/// <summary>
/// Grants a keyword to every permanent its controller controls, until the end of the turn.
/// </summary>
/// <remarks>
/// "Permanents you control gain hexproof and indestructible until end of turn" is in 18 of the 82
/// real Commander decks. The duration is the whole sentence: a buff without an expiry is a
/// permanent rule change, and one with an expiry and nowhere to record it is a buff that never wears
/// off. Both are wrong in the direction a player notices immediately.
/// </remarks>
/// <summary>
/// Gives a keyword to every permanent the controller controls, for as long as the card is there.
/// </summary>
/// <remarks>
/// <para>
/// <b>"Creatures you control have flying" is not a sentence, it is a stat block.</b> The card prints
/// a heading, then a list of what every creature gets. There is no target, no duration and no verb
/// with an object - and there are 1630 catalogue cards in this form, more than any other single
/// construct left unread.
/// </para>
/// <para>
/// <b>No expiry, and that is the difference from the turn-bound grant.</b> This one lasts as long as
/// the granting card is on the battlefield, which is not a turn boundary. The engine models that as
/// <c>ExpiresOnTurn = null</c>, and the sweep keeps null entries; a number would have been a lie
/// and a large one would have been subtracted from somewhere eventually.
/// </para>
/// <para>
/// <b>New permanents are not covered.</b> CR 300.7: an effect that says "have" applies to
/// permanents the player controls when it resolves, not to ones that arrive later. "Equipped
/// creature" and "creatures you control get" (until end of turn) are different rules and read
/// differently; the "until end of turn" wording is what makes the second one apply to creatures cast
/// afterwards.
/// </para>
/// </remarks>
/// <param name="keywords">The keywords every controlled permanent receives.</param>
public sealed class GrantKeywordOnEnteredEffect : EffectComponent
{
    public GrantKeywordOnEnteredEffect(params string[] keywords)
    {
        if (keywords.Length == 0)
            throw new ArgumentException("A keyword grant needs at least one keyword.", nameof(keywords));

        Keywords = keywords;
    }

    /// <summary>The keywords granted.</summary>
    public IReadOnlyList<string> Keywords { get; }

    public override string Id => $"grant_static:{string.Join("+", Keywords)}";

    public override string Describe() =>
        $"creatures you control have {string.Join(" and ", Keywords)}";

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        var granted = 0;

        foreach (var permanent in ctx.State.Battlefields)
        {
            // "You control" ist der Kontrolleur, nicht der Besitzer: eine gestohlene Kreatur
            // behaelt ihr Keyword, solange der Dieb sie haelt, und verliert es mit ihrer Rueckkehr.
            if (permanent.Controller != ctx.Controller)
                continue;

            foreach (var keyword in Keywords)
            {
                if (LoseSourceKeywordEffect.ResolvedGrantAfterLoss(permanent, keyword))
                    continue;

                permanent.TurnBound.Add(
                    new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(keyword), keyword, null));
                granted++;
            }
        }

        ctx.Log(granted == 0
            ? $"{ctx.Controller} controls no permanents to grant anything to."
            : $"Granted {string.Join(", ", Keywords)} to {granted} permanent(s).");
    }
}

/// <summary>Which objects receive a resolved temporary grant; the ability validates targeting.</summary>
public enum KeywordGrantSubject
{
    ControlledPermanents,
    Target,
    ControlledCreatures = 2,
}

/// <summary>How long a resolved keyword grant lasts.</summary>
public enum KeywordGrantDuration
{
    UntilEndOfTurn,
    UntilControllerNextUpkeep,
}

public sealed class GrantKeywordUntilEndOfTurnEffect : EffectComponent
{
    public GrantKeywordUntilEndOfTurnEffect(params string[] keywords)
        : this(KeywordGrantSubject.ControlledPermanents, 0, keywords) { }

    public GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject subject, int targetSlot, params string[] keywords)
        : this(subject, targetSlot, KeywordGrantDuration.UntilEndOfTurn, keywords) { }

    public GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject subject, int targetSlot, KeywordGrantDuration duration, params string[] keywords)
    {
        if (!Enum.IsDefined(subject)) throw new ArgumentOutOfRangeException(nameof(subject));
        if (!Enum.IsDefined(duration)) throw new ArgumentOutOfRangeException(nameof(duration));
        if (targetSlot < 0) throw new ArgumentOutOfRangeException(nameof(targetSlot));
        if (keywords.Length == 0)
            throw new ArgumentException("A keyword grant needs at least one keyword.", nameof(keywords));

        Keywords = keywords;
        Subject = subject;
        TargetSlot = targetSlot;
        Duration = duration;
    }

    public IReadOnlyList<string> Keywords { get; }
    public KeywordGrantSubject Subject { get; }
    public int TargetSlot { get; }
    public KeywordGrantDuration Duration { get; }

    public override string Id => (Subject switch {
        KeywordGrantSubject.ControlledPermanents => $"grant_until_eot:{string.Join("+", Keywords)}",
        KeywordGrantSubject.ControlledCreatures => $"grant_controlled_creatures_until_eot:{string.Join("+", Keywords)}",
        _ => $"grant_target_until_eot:{TargetSlot}:{string.Join("+", Keywords)}",
    }) + (Duration == KeywordGrantDuration.UntilControllerNextUpkeep ? ":until-next-upkeep" : "");

    public override string Describe() =>
        $"{(Subject == KeywordGrantSubject.Target ? "target permanent gains" : Subject == KeywordGrantSubject.ControlledCreatures ? "your creatures gain" : "your permanents gain")} {string.Join(" and ", Keywords)} {(Duration == KeywordGrantDuration.UntilControllerNextUpkeep ? "until your next upkeep" : "until end of turn")}";

    public override void Resolve(EffectContext ctx)
    {
        // "Until end of turn" ends when THIS turn ends, and the number that says so is this turn's
        // own. The two kinds of turn-bound effect share one expiry convention and one comparison, so
        // they are worth writing next to each other:
        //
        //   until end of turn                 ExpiresOnTurn = TurnNumber
        //   until the controller's next upkeep  ExpiresOnTurn = (controller's next turn) - 1
        //
        // MagicRules.ExpireTurnBoundEffects runs at the end of the old turn, before the increment,
        // and keeps an effect while ExpiresOnTurn > TurnNumber. With this turn's own number the
        // keyword leaves here, as printed. The next-upkeep number is swept at the cleanup before
        // the controller's next turn begins, so the grant survives every intervening turn and
        // ends as that upkeep begins.
        var expiresOn = Duration == KeywordGrantDuration.UntilControllerNextUpkeep
            ? DelayedTurns.NextTurnNumberOf(ctx.State, ctx.Controller) - 1
            : ctx.State.TurnNumber;
        var granted = 0;

        foreach (var permanent in ctx.State.Battlefields)
        {
            // CR 611.2c: recipients are selected on resolution, not re-evaluated after control changes.
            if (Subject == KeywordGrantSubject.Target
                ? ctx.TargetOrNull(TargetSlot)?.Id != permanent.Id
                : permanent.Controller != ctx.Controller)
                continue;

            if (Subject == KeywordGrantSubject.ControlledCreatures
                && !MagicRules.HasCurrentType(ctx.State, permanent.Id, MagicCardTypes.Creature))
                continue;

            foreach (var keyword in Keywords)
                if (TryGrant(permanent, keyword, expiresOn)) granted++;
        }

        ctx.Log(granted == 0
            ? "No eligible permanent received a temporary keyword grant."
            : $"Granted {string.Join(" and ", Keywords)} {(Duration == KeywordGrantDuration.UntilControllerNextUpkeep ? "until your next upkeep" : "until end of turn")} to {granted} permanent(s).");
    }

    internal static bool TryGrant(CardInstance permanent, string keyword, int expiresOn)
    {
        var kind = KindFor(keyword);
        // Another grant may end independently. Only identical expiry entries after the last loss are redundant.
        if (permanent.TurnBound.Skip(LoseSourceKeywordEffect.LastLoss(permanent, keyword) + 1)
            .Any(effect => effect.Kind == kind && effect.Keyword == keyword && effect.ExpiresOnTurn == expiresOn))
            return false;
        permanent.TurnBound.Add(new TurnBoundEffect(kind, keyword, expiresOn));
        return true;
    }

    /// <summary>
    /// The kind string a granted keyword is filed under, shared by both grant effects.
    /// </summary>
    /// <remarks>
    /// One place, because the two grants must produce the same kind or a card would fly while it is
    /// granted until end of turn and stop flying the moment a static grant is added - and the
    /// cleanup sweep keys off this string, so a second spelling would leave entries behind that
    /// nothing ever removes.
    /// </remarks>
    internal static string KindFor(string keyword) => $"keyword:{keyword}";
}

/// <summary>"You gain hexproof until end of turn" (Dawn's Truce): a turn stamp on the controller's
/// record, read by the player-target legality checks in MagicRules. A past turn's stamp no longer
/// holds, like the ground-block restriction.</summary>
internal sealed class GainPlayerHexproofUntilEndOfTurnEffect : EffectComponent
{
    private const string TurnKey = "magic.player-hexproof-turn";
    public override string Id => "player-hexproof-until-eot";
    public override string Describe() => "you gain hexproof until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        var player = ctx.State.Player(ctx.Controller);
        var before = player.Resources[TurnKey];
        if (before == ctx.State.TurnNumber) return;
        player.Resources.Set(TurnKey, ctx.State.TurnNumber);
        ctx.Runtime.Emit(new ResourceChangedEvent(player.Id, TurnKey, before, ctx.State.TurnNumber));
        ctx.Log($"{ctx.Controller} gains hexproof until end of turn.");
    }

    internal static bool Holds(MatchState state, PlayerId player) =>
        state.TurnNumber > 0 && state.TryGetPlayer(player, out var record) && record.Resources[TurnKey] == state.TurnNumber;
}

/// <summary>
/// "Each land is a Forest in addition to its other land types" (CR 305.6/305.7, 611.3).
/// </summary>
/// <remarks>
/// This is a static additive subtype descriptor, not a replacement effect or a persistent stamp.
/// MagicRules derives it from current battlefield sources. Each gained basic subtype supplies
/// its own intrinsic tap-for-one mana ability while printed types and abilities remain intact.
/// </remarks>
public sealed class AddLandTypeEffect : EffectComponent
{
    public AddLandTypeEffect(MagicColors colour) => Colour = colour;

    /// <summary>The land type being added: Forest, Island, Swamp, Mountain or Plains.</summary>
    public MagicColors Colour { get; }

    public override string Id => $"land_type:{Colour.Letter()}";

    public override string Describe() => $"each land is a {Colour.Letter()} in addition to its other land types";

    // Static descriptors have no one-time mutation: MagicRules derives types and abilities
    // from extant sources (CR 611.3), including late entrants and overlapping sources.
    public override void Resolve(EffectContext ctx) =>
        ctx.Log("Land types are evaluated continuously from battlefield sources.");

    /// <summary>Legacy snapshot marker; current rules do not derive capabilities from it.</summary>
    public const string Kind = "land-type";
}

/// <summary>Untaps a target permanent.</summary>
/// <remarks>
/// "Untap target attacking creature" is half of Maze of Ith, in 24 of the 82 real Commander decks. A
/// card that untaps something and does not also do the other half is a card that works and is
/// misleading, so the untap is read as its own effect and the prevention beside it - both or neither.
/// </remarks>
public sealed class UntapTargetEffect : EffectComponent
{
    /// <param name="another">
    /// True for "untap another target", false for "untap target".
    /// </param>
    /// <remarks>
    /// <para>
    /// <b>"Another" is a word about a different object, and it is not decoration.</b> "Untap target
    /// creature" may name the creature the ability is on; "untap another target" may not, because
    /// "another" means something other than this ability - and the ability belongs to the card it
    /// was activated from. An engine that reads both as the same thing lets a card untap itself
    /// when the printed text forbids it, which is a card that breaks a bluff rather than one that
    /// misfires visibly.
    /// </para>
    /// <para>
    /// <b>The check lives in the effect and not in the target spec, and that is not a preference.</b>
    /// <c>ITargetSpec</c>'s predicate is <c>Func&lt;MatchState, CardInstanceId, bool&gt;</c>: it
    /// receives the board and a candidate, and not the ability that is asking. A filter there
    /// would need the core to carry an activation context into a signature that has no room for
    /// one, and that is a change to every target spec in the engine for one word. The effect has
    /// <c>ctx.Resolution.Source</c> - the same field DamageTargetEffect already reads - so the
    /// exclusion is asked where the answer is.
    /// </para>
    /// <para>
    /// The cost of that choice is that the illegal target is still offered and then declined, so
    /// the log says why rather than the legal-target list hiding it. That is the better failure:
    /// visible, and attached to the card that caused it.
    /// </para>
    /// </remarks>
    public UntapTargetEffect(bool another = false) => Another = another;

    /// <summary>Whether the printed sentence said "another".</summary>
    public bool Another { get; }

    public override string Id => Another ? "untap_another_target" : "untap_target";

    public override string Describe() => Another ? "untap another target" : "untap target";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);

        if (target is null)
        {
            ctx.Log("Untap: no legal target.");
            return;
        }

        if (Another && ctx.Resolution.Source.IsValid && target.Id == ctx.Resolution.Source)
        {
            ctx.Log(
                $"{MagicCardNames.Name(ctx, target)} untaps another permanent, not itself: "
                + "the printed text says another.");
            return;
        }

        // CR 300.4: a permanent that is already untapped does not get "untapped again" and no
        // reminder is written. Without that check a card that untaps would put a card-tapped reminder
        // on a creature that was never tapped, and the next player to read it would be confused.
        if (!target.IsTapped)
        {
            ctx.Log($"{MagicCardNames.Name(ctx, target)} was already untapped.");
            return;
        }

        ctx.Runtime.Untap(target.Id);
    }
}

/// <summary>
/// Prevents all damage to a target permanent until end of turn (CR 615).
/// </summary>
/// <remarks>
/// A number and a duration rather than a flag, because "prevent the next 3 damage that would be dealt
/// to you this turn" and "prevent all combat damage that would be dealt to any target this turn" are
/// both real sentences with different amounts and different lengths.
/// </remarks>
public sealed class PreventDamageUntilEndOfTurnEffect : EffectComponent
{
    public PreventDamageUntilEndOfTurnEffect(int amount = int.MaxValue) => Amount = amount;

    /// <summary>How much damage to prevent. <see cref="int.MaxValue"/> means "all of it".</summary>
    public int Amount { get; }

    public override string Id => $"prevent_damage:{Amount}";

    public override string Describe() => Amount == int.MaxValue
        ? "prevent all damage to target until end of turn"
        : $"prevent the next {Amount} damage to target until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is { } target)
        {
            GrantShield(ctx, target, Amount);
            return;
        }
        if (ctx.PlayerTargetOrNull(0) is { } player)
        {
            PreventNextDamageToYouEffect.GrantShield(ctx, player.Id, Amount);
            return;
        }
        ctx.Log("Prevent damage: no legal target.");
    }

    internal static void GrantShield(EffectContext context, CardInstance recipient, int amount)
    {
        // int.MaxValue is the existing all-damage shield sentinel. Overlapping shields must not wrap.
        recipient.PreventedDamage = (int)Math.Min(int.MaxValue, (long)recipient.PreventedDamage + amount);
        context.Log($"Damage to {MagicCardNames.Name(context, recipient)} is prevented until end of turn.");
    }
}

/// <summary>"Prevent the next N damage that would be dealt to you this turn." (Conservator):
/// a player shield consumed in MagicRules.ApplyPlayerDamage, keyed by turn so it ends with
/// the turn it was created on.</summary>
internal sealed class PreventNextDamageToYouEffect(int amount) : EffectComponent
{
    internal const string KeyPrefix = "magic.prevent-next:";

    internal static string Key(int turn) => FormattableString.Invariant($"{KeyPrefix}{turn}");

    public override string Id => $"magic:prevent-next-to-you:{amount}";
    public override string Describe() => $"prevent the next {amount} damage that would be dealt to you this turn";

    public override void Resolve(EffectContext context)
    {
        var recipient = context.PlayerTargetOrNull(0)?.Id ?? context.Controller;
        GrantShield(context, recipient, amount);
    }

    internal static void GrantShield(EffectContext context, PlayerId recipient, int amount)
    {
        var key = Key(context.State.TurnNumber);
        var player = context.State.Player(recipient);
        player.Resources.Set(key, Math.Min(int.MaxValue, player.Resources[key] + amount));
        context.Log(FormattableString.Invariant($"{recipient} prevents the next {amount} damage this turn."));
    }
}

/// <summary>An untargeted, all-damage shield on the original permanent that printed the effect.</summary>
internal sealed class PreventSourceDamageThisTurnEffect : EffectComponent
{
    public PreventSourceDamageThisTurnEffect(int amount = int.MaxValue) => Amount = amount;

    public int Amount { get; }

    public override string Id => Amount == int.MaxValue
        ? "magic:prevent-source-damage-this-turn" : $"magic:prevent-source-damage-this-turn:{Amount}";
    public override string Describe() => Amount == int.MaxValue
        ? "prevent all damage to this permanent until end of turn"
        : $"prevent the next {Amount} damage to this permanent until end of turn";

    public override void Resolve(EffectContext context)
    {
        // The bound trigger has already checked the source incarnation, not just its card ID.
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            PreventDamageUntilEndOfTurnEffect.GrantShield(context, source, Amount);
    }
}

/// <summary>"Prevent all combat damage that would be dealt to and dealt by ~ this turn." (Moonlight Geist).</summary>
internal sealed class PreventSourceCombatDamageToAndByEffect : EffectComponent
{
    public override string Id => "magic:prevent-source-combat-damage-to-and-by";
    public override string Describe() => "prevent all combat damage to and by this creature this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (!source.TurnBound.Any(effect => effect.Kind == PreventCombatDamageToAndByTargetEffect.Kind && effect.ExpiresOnTurn == context.State.TurnNumber))
            source.TurnBound.Add(new TurnBoundEffect(PreventCombatDamageToAndByTargetEffect.Kind, null, context.State.TurnNumber));
        context.Log("Combat damage to and by the creature is prevented this turn.");
    }
}

/// <summary>"Prevent all combat damage that would be dealt by target creature this turn." (Horn of Deafening).</summary>
internal sealed class PreventCombatDamageByTargetEffect : EffectComponent
{
    internal const string Kind = "magic:prevent-combat-damage-by";
    public override string Id => "prevent_combat_damage_by_target";
    public override string Describe() => "prevent all combat damage by target until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (!target.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == context.State.TurnNumber))
            target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
        context.Log("Combat damage by the chosen creature is prevented this turn.");
    }

    internal static bool Applies(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn is { } turn && turn >= state.TurnNumber);
}

/// <summary>
/// Shuffles a zone into its owner's library (CR 400.7), and gains life first.
/// </summary>
/// <remarks>
/// Elixir of Immortality is in 21 of the 82 real Commander decks and is two effects in one sentence:
/// gain 5 life, then shuffle yourself and your graveyard into your library. Reading only the first
/// gives an artifact that gains life and does nothing else, which is a card a player would not put
/// in a deck on purpose.
/// </remarks>
public sealed class GainLifeAndShuffleGraveyardEffect : EffectComponent
{
    public GainLifeAndShuffleGraveyardEffect(int amount = 5) => Amount = amount;

    public int Amount { get; }

    public override string Id => $"gain{Amount}_shuffle_graveyard";

    public override string Describe() =>
        $"gain {Amount} life and shuffle your graveyard into your library";

    public override void Resolve(EffectContext ctx)
    {
        ctx.Runtime.GainLife(ctx.Controller, Amount);
        ctx.Log($"{ctx.Controller} gains {Amount} life.");

        // The source card goes with the graveyard, not before it: it is on the battlefield being
        // activated, and "shuffle this card and your graveyard" means both end up in the library.
        var source = ctx.Resolution.Source;

        if (source.IsValid)
            ctx.Runtime.MoveCard(source, ZoneId.Of(ZoneKind.Graveyard, ctx.Controller));

        ctx.Runtime.ShuffleZoneInto(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller), ctx.Controller);
    }
}

/// <summary>
/// Makes its own spell cheaper: "This spell costs {1} less to cast for each creature on the
/// battlefield."
/// </summary>
/// <remarks>
/// This component preserves the imported static cost rule. MagicRules reads it when determining
/// the spell's total cost (CR 601.2f); resolution must not grant a player-wide reduction or recount
/// creatures to change a cost that has already been locked and paid.
/// </remarks>
public sealed class SelfCostReductionEffect : EffectComponent
{
    public SelfCostReductionEffect(int perCreature = 1) => PerCreature = perCreature;

    /// <summary>How much each creature on the battlefield is worth.</summary>
    public int PerCreature { get; }

    public override string Id => $"self_cost_reduction:{PerCreature}";

    public override string Describe() => $"this spell costs {{{PerCreature}}} less for each creature";

    public override void Resolve(EffectContext ctx)
    {
        // The shared imported ability list includes this static marker alongside resolving effects.
        ctx.Log("Self-cost reduction is a casting-cost rule, not a resolving effect.");
    }
}

/// <summary>
/// Deals the same damage to every creature on the battlefield (CR 608.8a), players included.
/// </summary>
/// <remarks>
/// <para>
/// "Deals 13 damage to each creature" is a card that names no target and affects every creature in
/// the game, which no existing effect can express: the damage effects here all read a target slot,
/// and a slot for "each creature" is not a thing a player chooses.
/// </para>
/// <para>
/// The amount is a fixed number rather than a dynamic value because the printed sentence carries
/// one. A card that deals damage equal to the number of creatures is a different sentence and is
/// refused rather than read with the wrong amount.
/// </para>
/// </remarks>
public sealed class DamageEachCreatureEffect : EffectComponent
{
    public DamageEachCreatureEffect(int amount) => Amount = amount;

    public int Amount { get; }

    public override string Id => $"damage_each_creature:{Amount}";

    public override string Describe() => $"{Amount} damage to each creature";

    public override void Resolve(EffectContext ctx)
    {
        // Snapshot first: dealing lethal damage destroys a creature, which takes it off the
        // battlefield. Iterating the live list would hit a collection-modification error, or skip a
        // creature depending on how the runtime does it.
        var creatures = ctx.State.Battlefields
            .Where(c => MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Creature))
            .Select(c => c.Id)
            .ToList();

        var affected = MagicRules.DealSourceDamageToPermanents(ctx.State, ctx.Runtime,
            ctx.Resolution.Source, creatures, Amount, "Blasphemous Act");
        if (affected > 0)
            ctx.Log($"{affected} creature(s) were dealt damage.");
    }
}

/// <summary>"~ deals N damage to each opponent" (Syr Konrad, the Grim): each opponent of the
/// controller takes N damage from the source.</summary>
public sealed class DamageEachOpponentEffect : EffectComponent
{
    public DamageEachOpponentEffect(int amount) => Amount = amount;

    public int Amount { get; }

    public override string Id => $"damage_each_opponent:{Amount}";

    public override string Describe() => $"{Amount} damage to each opponent";

    public override void Resolve(EffectContext ctx)
    {
        var opponents = ctx.State.OpponentsOf(ctx.Controller).Where(opponent => !opponent.HasLost).Select(opponent => opponent.Id).ToArray();
        foreach (var opponent in opponents)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, opponent, Amount));
        if (opponents.Length > 0)
            ctx.Log($"Each opponent is dealt {Amount} damage.");
    }
}

/// <summary>"~ deals X damage to each opponent, where X is the number of ..." (The Lord Master of Hell's Starfall):
/// the count is read from the source's controller when the ability resolves.</summary>
internal sealed class DamageEachOpponentForEachEffect(string counted, ForEachCount.Count count) : EffectComponent
{
    internal string Counted { get; } = counted;
    public override string Id => "damage-each-opponent-for-each:" + Counted;
    public override string Describe() => $"deal damage equal to the number of {Counted} to each opponent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
        var amount = count(context.State, source);
        if (amount <= 0) return;
        foreach (var opponent in context.State.OpponentsOf(context.Controller).Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, opponent, amount));
        context.Log(FormattableString.Invariant($"Each opponent is dealt {amount} damage."));
    }
}

/// <summary>"~ deals N damage to each player" (Rumbling Slum): each player takes N damage from the source.</summary>
public sealed class DamageEachPlayerEffect : EffectComponent
{
    public DamageEachPlayerEffect(int amount) => Amount = amount;

    public int Amount { get; }

    public override string Id => $"damage_each_player:{Amount}";

    public override string Describe() => $"{Amount} damage to each player";

    public override void Resolve(EffectContext ctx)
    {
        var players = ctx.State.Players.Where(p => !p.HasLost).Select(p => p.Id).ToArray();
        foreach (var player in players)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player, Amount));
        if (players.Length > 0)
            ctx.Log($"Each player is dealt {Amount} damage.");
    }
}

/// <summary>Destroy target land. If that land was nonbasic, untap this permanent (Helldozer).</summary>
internal sealed class DestroyTargetLandIfNonbasicUntapSourceEffect : EffectComponent
{
    public override string Id => "destroy-target-land-if-nonbasic-untap-source";
    public override string Describe() => "destroy target land; if nonbasic, untap this permanent";
    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var target = ctx.TargetOrNull(0);
        if (target is null) { ctx.Log("No legal land target."); return; }
        var wasNonbasic = MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Land)
            && !MagicRules.HasCurrentSupertype(ctx.State, target.Id, "Basic");
        ctx.Runtime.DestroyPermanent(target.Id, "destroyed");
        ctx.Log($"{MagicCardNames.Name(ctx, target)} is destroyed.");
        if (wasNonbasic && ctx.State.Cards.TryGet(ctx.Resolution.Source) is { IsTapped: true } self)
            ctx.Runtime.Untap(self.Id);
    }
}

/// <summary>Destroy target land. If that land was nonbasic, deals N damage to that land's controller (Molten Rain).</summary>
internal sealed class DestroyTargetLandIfNonbasicDamageControllerEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"destroy-target-land-if-nonbasic-damage-controller:{Amount}";
    public override string Describe() => $"destroy target land; if nonbasic, deal {Amount} damage to its controller";
    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        var target = ctx.TargetOrNull(0);
        if (target is null) { ctx.Log("No legal land target."); return; }
        var wasNonbasic = MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Land)
            && !MagicRules.HasCurrentSupertype(ctx.State, target.Id, "Basic");
        var controller = target.Controller;
        ctx.Runtime.DestroyPermanent(target.Id, "destroyed");
        ctx.Log($"{MagicCardNames.Name(ctx, target)} is destroyed.");
        if (wasNonbasic)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, controller, Amount));
    }
}

/// <summary>"Destroy enchanted permanent" (Quiet Disrepair): destroys the permanent this aura is attached to.</summary>
public sealed class DestroyEnchantedPermanentEffect : EffectComponent
{
    public override string Id => "destroy-enchanted-permanent";
    public override string Describe() => "destroy enchanted permanent";
    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } aura) return;
        if (aura.AttachedTo is not { } hostId) return;
        if (ctx.State.Cards.TryGet(hostId) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        ctx.Runtime.DestroyPermanent(hostId, "destroyed");
        ctx.Log("Enchanted permanent is destroyed.");
    }
}

/// <summary>"Each creature deals N damage to its controller" (Rakdos Charm): every creature on the
/// battlefield deals the damage to its own controller, the creature itself the source. Snapshot
/// first, since the damage can kill creatures mid-sweep.</summary>
public sealed class EachCreatureDamageToControllerEffect(int amount) : EffectComponent
{
    public override string Id => $"each_creature_damage_to_controller:{amount}";
    public override string Describe() => $"each creature deals {amount} damage to its controller";

    public override void Resolve(EffectContext ctx)
    {
        var creatures = ctx.State.Battlefields
            .Where(c => MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Creature))
            .Select(c => c.Id)
            .ToList();
        var affected = 0;
        foreach (var id in creatures)
        {
            var card = ctx.State.Cards.Get(id);
            if (ctx.Runtime.DealDamageToPlayer(new PlayerDamage(id, card.Controller, card.Controller, amount)) > 0)
                affected++;
        }
        if (affected > 0) ctx.Log($"{affected} creature(s) dealt damage to their controllers.");
    }
}

/// <summary>Changes life totals. Negative = lose life, positive = gain life.</summary>
/// <summary>
/// Damage to a player, which is not the same as that player losing life.
/// </summary>
/// <remarks>
/// <para>
/// <b>CR 510.1: "damage" and "lose life" are different words and this is the difference.</b> Losing
/// life is a cost and cannot be prevented; damage from a source is preventable, and a player who
/// shields against damage does not lose the life. Mana Crypt deals 3 damage to you and the shield
/// that stops it is why this is a separate effect rather than a negative ChangeLifeEffect - which
/// would have made 477 catalogue cards wrong in the direction that matters, because a card would
/// take life from a player the card could not touch.
/// </para>
/// <para>
/// <b>Prevention is the rules module's, not this one's.</b> This effect asks the runtime to deal
/// the damage and the rules module decides whether it lands, because that is where every other
/// source of prevention already lives and a second implementation would be a second answer.
/// </para>
/// </remarks>
/// <param name="amount">How much damage.</param>
/// <param name="who">
/// Who is damaged, as the card names them: null or "you" for the controller, "opponent" for each
/// opponent, "each opponent" when the card means all of them.
/// </param>
/// <summary>
/// CR 118: "You may do X. If you do, Y" - a choice between acting and not acting.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not a condition, and not an automatic.</b> "You may" does not describe the board; it gives the
/// player a decision, and CR 118.1 says a player who declines has answered - the answer is not to
/// do it. Reading "you may draw a card" as "draw a card" takes the decision away and hands the
/// player a card they declined, which is the opposite of what the word means.
/// </para>
/// <para>
/// <b>Declining is not a third mode.</b> It is the absence of an answer, and the effect that
/// follows the comma only happens if the first one happened - "If you do" is a condition on the
/// player's choice, not a third option. So the modes are the things that can be done, and no answer
/// means none of them.
/// </para>
/// <para>
/// <b>Why this is not ChooseOneEffect.</b> That asks "which of these", and a card that prints two
/// things usually has to do one or the other. This asks "do this or nothing", and the nothing is not
/// on the list - which is why a card with one mode and no question still has to respect a decline.
/// </para>
/// </remarks>
/// <param name="mayDo">What the player may do.</param>
/// <param name="ifDo">What follows when they did it, or null when the card prints no follow-up.</param>
/// <summary>
/// Discard: the player chooses a card from a zone and it goes to their graveyard.
/// </summary>
/// <remarks>
/// <para>
/// <b>The player chooses, and that is what makes it not a destroy.</b> CR 701.7a: "discard" means the
/// player moves the card themselves. An engine that picked the card for them would be asking the
/// player a question they did not get, and for a card in hand the difference is often the whole
/// game - the card they wanted to keep is the card an automatic discard would take.
/// </para>
/// <para>
/// <b>Hand and graveyard both, or the effect refuses.</b> Every card that prints "discard" prints it
/// about a hand - their own or "a player" - because that is where discard exists. A discard from
/// anywhere else is a different instruction with a different name, and reading it as this would move
/// a card to a graveyard that the card never asked for.
/// </para>
/// </remarks>
/// <param name="count">How many cards, or zero for "a card".</param>
/// <param name="whom">Whose hand: null for the controller, "opponent" for each, "a player" for any.</param>
public sealed class DiscardEffect : EffectComponent
{
    public DiscardEffect(int count = 1, string? whom = null)
    {
        Count = count;
        Whom = whom;
    }

    /// <summary>How many cards, or zero for "a card".</summary>
    public int Count { get; }

    /// <summary>Whose hand this is about.</summary>
    public string? Whom { get; }

    /// <summary>The question this opened, or zero when it asked nothing.</summary>
    public long OpenQuestion { get; private set; }

    public override string Id => $"discard:{Count}:{Whom ?? "self"}";

    public override string Describe()
    {
        var menge = Count == 1 ? "a card" : $"{Count} cards";

        return Whom switch
        {
            null => $"discard {menge}",
            "opponent" => $"target opponent discards {menge}",
            "a player" => $"a player discards {menge}",
            "target player" => $"target player discards {menge}",
            "stack controller" => $"its controller discards {menge}",
            DrawCardsEffect.EventPlayer => $"that player discards {menge}",
            _ => $"{Whom} discards {menge}",
        };
    }

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        var spieler = Whom switch
        {
            null => ctx.Controller,
            "target player" => ctx.PlayerTargetOrNull(0)?.Id ?? PlayerId.None,
            "stack controller" => ctx.StackTargetOrNull(0)?.Controller ?? PlayerId.None,
            DrawCardsEffect.EventPlayer => ctx.Resolution.EventController?.Player ?? PlayerId.None,
            DefendingPlayerEffect.Whom => DefendingPlayer.Of(ctx) ?? PlayerId.None,
            "opponent" when ctx.State.OpponentsOf(ctx.Controller).Count == 0 => PlayerId.None,
            "opponent" => ctx.State.OpponentsOf(ctx.Controller)[0].Id,
            "a player" => PlayerId.None,
            _ => PlayerId.None,
        };

        if (!spieler.IsValid)
        {
            ctx.Log($"'{Describe()}' names a player this effect cannot resolve.");
            return;
        }

        var hand = ZoneId.Of(ZoneKind.Hand, spieler);
        var optionen = new List<DecisionOption>();

        foreach (var karte in ctx.State.Cards.InZone(hand))
        {
            // "Kein Kartenname" waere eine Karte, die der Spieler nicht sehen kann, und er soll
            // wissen, was er abwerft. Also der Name aus der Definition, nicht "?".
            ctx.State.Cards.TryGetDefinition(karte.DefinitionId, out var definition);

            optionen.Add(new DecisionOption(
                karte.Id.Value.ToString(),
                definition?.Name ?? "?",
                karte.Id));
        }

        var hoechst = Math.Max(1, Math.Min(Count == 0 ? 1 : Count, optionen.Count));

        if (optionen.Count == 0)
        {
            ctx.Log($"{spieler} has no cards to discard.");
            return;
        }

        OpenQuestion = ctx.Runtime.NewDecisionId().Value;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            new DecisionId(OpenQuestion),
            spieler,
            DecisionKind.ChooseCard,
            Whom is "target player" or "stack controller" ? FormattableString.Invariant($"Discard exactly {hoechst} cards.") : Describe(),
            optionen,
            hoechst,
            hoechst,
            DiscardEffect.KeyFor(ctx))
        {
            MoveToZone = ZoneId.Of(ZoneKind.Graveyard, spieler),
        });
    }

    /// <summary>Per-resolution key, so two discards on one card are two questions.</summary>
    public static string KeyFor(EffectContext ctx) =>
        "discard:" + ctx.Resolution.Id.Value;
}

public sealed class MayEffect : EffectComponent
{
    public MayEffect(IEffect mayDo, IEffect? ifDo = null)
    {
        MayDo = mayDo;
        IfDo = ifDo;
    }

    /// <summary>What the player may do.</summary>
    public IEffect MayDo { get; }

    /// <summary>What happens when they did it, or null when the card prints no follow-up.</summary>
    public IEffect? IfDo { get; }

    /// <summary>The question this opened, or zero when it asked nothing.</summary>
    public long OpenQuestion { get; private set; }

    public override string Id => $"may:{MayDo.Id}";

    public override string Describe() => IfDo is null
        ? $"you may {MayDo.Describe()}"
        : $"you may {MayDo.Describe()}; if you do, {IfDo.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        OpenQuestion = ctx.Runtime.NewDecisionId().Value;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            new DecisionId(OpenQuestion),
            ctx.Controller,
            DecisionKind.ChooseOne,
            "Do you want to?",
            [
                new DecisionOption("yes", MayDo.Describe()),
                new DecisionOption("no", "Do nothing."),
            ],
            abilityId: MayEffect.KeyFor(ctx)));
    }

    /// <summary>
    /// Applies the player's answer: the thing they may do, then the follow-up if they said yes.
    /// </summary>
    /// <param name="ctx">The context the question was opened in.</param>
    /// <param name="saidJa">Whether the player chose to act.</param>
    public void Antworte(EffectContext ctx, bool saidJa)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!saidJa)
        {
            ctx.Log("Declined.");
            return;
        }

        EffectExecutor.Execute(MayDo, ctx);

        // "If you do" haengt an der Wahl, nicht an einem Ereignis - es ist genau dann wahr, wenn
        // der Spieler ja gesagt hat, und genau dann sonst nicht.
        if (IfDo is not null)
            EffectExecutor.Execute(IfDo, ctx);
    }

    /// <summary>Per-resolution key, so two "you may" on one card are two questions.</summary>
    public static string KeyFor(EffectContext ctx) =>
        "may:" + ctx.Resolution.Id.Value;
}

public sealed class DamagePlayerEffect : EffectComponent
{
    public DamagePlayerEffect(int amount, string? who = null)
    {
        Amount = amount;
        Who = who;
    }

    /// <summary>How much damage this deals.</summary>
    public int Amount { get; }

    /// <summary>Who it lands on, as the card names them.</summary>
    public string? Who { get; init; }

    public override string Id => $"playerDamage:{Amount}:{Who ?? "self"}";

    public override string Describe()
    {
        var menge = Amount;

        return Who switch
        {
            null or "you" => $"deal {menge} damage to you",
            "opponent" => $"deal {menge} damage to target opponent",
            "each opponent" => $"deal {menge} damage to each opponent",
            "each player" => $"deal {menge} damage to each player",
            _ => $"deal {menge} damage to {Who}",
        };
    }

    public override void Resolve(EffectContext ctx)
    {
        var menge = Amount;

        if (menge <= 0)
        {
            ctx.Log("Damage to a player was zero, so nothing was dealt.");
            return;
        }

        // Each player includes the controller and allies, but never a seat that has already left.
        if (Who is "each opponent" or "each player")
        {
            var recipients = Who == "each player"
                ? ctx.State.Players.Where(player => !player.HasLost).ToArray()
                : ctx.State.OpponentsOf(ctx.Controller);
            foreach (var recipient in recipients)
            {
                var dealt = ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, recipient.Id, menge));
                if (dealt > 0) ctx.Log($"Deal {dealt} damage to {recipient.Id}.");
            }

            return;
        }

        var ziel = Who switch
        {
            null or "you" => ctx.Controller,
            "opponent" when ctx.State.OpponentsOf(ctx.Controller).Count == 0 => PlayerId.None,
            "opponent" => ctx.State.OpponentsOf(ctx.Controller)[0].Id,

            // Eine Karte, die einen anderen Spieler nennt, den diese Engine nicht kennt: abweisen
            // statt raten. Ein Name, den es nicht gibt, waere eine Karte, die dem Falschen schadet.
            _ => throw new NotSupportedException(
                $"'{Describe()}' names '{Who}', which this engine cannot resolve to a player."),
        };

        if (!ziel.IsValid)
        {
            ctx.Log("Damage to a player found no one to deal it to.");
            return;
        }

        var landed = ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, ziel, menge));
        if (landed > 0) ctx.Log($"Deal {landed} damage to {ziel}.");
    }

}

public sealed class ChangeLifeEffect : EffectComponent
{
    public ChangeLifeEffect(int amount, string? who = null)
        : this(new StaticValue(amount), who)
    {
    }

    /// <summary>
    /// A life change whose size is only known at resolution: "life equal to its power", "life equal
    /// to the number of creatures you control".
    /// </summary>
    /// <param name="who">Whose life changes: null for the controller, "opponent" for an opponent.</param>
    public ChangeLifeEffect(IDynamicValue amount, string? who = null)
    {
        ArgumentNullException.ThrowIfNull(amount);

        Value = amount;
        Who = who;
    }

    /// <summary>How much, resolved when the effect resolves.</summary>
    public IDynamicValue Value { get; }

    /// <summary>The fixed amount, when the card printed one.</summary>
    public int Amount => Value is StaticValue fixedValue ? fixedValue.Value : 0;

    public string? Who { get; }

    public override string Id => $"life:{Value.Describe()}:{Who ?? "self"}";

    public override string Describe() => Value switch
    {
        StaticValue { Value: var v } when v < 0 => $"lose {-v} life",
        StaticValue { Value: var v } => $"gain {v} life",
        ScaledValue { Factor: -1 } negative => $"lose life equal to {negative.Base.Describe()}",

        // "gain its power life" reads as English; "gain 4 life" would have to be guessed from the
        // board, and a card reader showing a number it does not know would be a card reader lying.
        _ when Value.Describe().StartsWith("its ", StringComparison.Ordinal) => $"gain {Value.Describe()} life",
        _ => $"gain life equal to {Value.Describe()}",
    };

    public override void Resolve(EffectContext ctx)
    {
        var player = Who switch
        {
            "opponent" when ctx.State.Players.Count == 2 => ctx.State.OpponentOf(ctx.Controller).Id,
            "opponent" => throw new InvalidOperationException(
                $"'{Describe()}' targets an opponent, but a game with {ctx.State.Players.Count} players has more "
                + "than one. A card like this needs an explicit target in a free-for-all or a team game."),

            // "Its controller" is the controller of the thing the card acted on, not of the player who
            // cast it. Swords to Plowshares pays the owner of the exiled creature, and paying the
            // caster instead is a card that works and is wrong in the direction a player feels: they
            // exile their own blocker and get life for it.
            "target controller" when ctx.Resolution.Targets.Count > 0
                && ctx.State.Cards.TryGet(ctx.Resolution.Targets[0]) is { } acted
                => acted.Controller,
            "target controller" => throw new InvalidOperationException(
                $"'{Describe()}' pays the target's controller, but the ability resolved with no target."),

            _ => ctx.Controller,
        };

        // Resolved here rather than at import: the number is a fact about the board at the moment
        // the card resolves, not a fact about the text.
        var amount = Value.Amount(ctx.State, ctx.Resolution);

        if (amount >= 0)
            ctx.Runtime.GainLife(player, amount);
        else
            ctx.Runtime.LoseLife(player, -amount);

        ctx.Log(amount >= 0 ? $"{player} gains {amount} life." : $"{player} loses {-amount} life.");
    }
}

/// <summary>Taps a target permanent.</summary>
public sealed class TapTargetEffect : EffectComponent
{
    public override string Id => "tapTarget";

    public override string Describe() => "tap target";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
            return;
        ctx.Runtime.Tap(target.Id);
        ctx.Log($"Tap {MagicCardNames.Name(ctx, target)}.");
    }
}

/// <summary>Places counters on a target permanent.</summary>
/// <summary>
/// Counters the targeted spell or ability (CR 608.2b): the item leaves the stack and its effects
/// never happen.
/// </summary>
/// <remarks>
/// Targets a stack item rather than a card. The card a spell came from is in the graveyard by the
/// time a counter resolves, so a counter that worked on the card would be pointing at a zone the
/// target was not chosen from - and a counter that silently does nothing is worse than a counter
/// that is not implemented, because the player believes their Counterspell resolved.
/// </remarks>
public sealed class CounterTargetSpellEffect : EffectComponent
{
    private readonly bool _retireImmediately;
    private readonly bool _exileInstead;

    /// <summary>Stamped on the countered spell's card so the graveyard move at the next priority exiles it instead (Syncopate).</summary>
    internal const string ExileInsteadTag = "magic.countered-exile-instead";

    public CounterTargetSpellEffect(int slot = 0) : this(slot, retireImmediately: false) { }

    internal CounterTargetSpellEffect(int slot, bool retireImmediately, bool exileInstead = false)
        => (Slot, _retireImmediately, _exileInstead) = (slot, retireImmediately, exileInstead);

    /// <summary>Whether the countered card leaves the stack during this resolution (otherwise when a player next gets priority).</summary>
    internal bool RetiresImmediately => _retireImmediately;

    /// <summary>Whether a countered card is exiled instead of put into its owner's graveyard.</summary>
    internal bool ExileInstead => _exileInstead;

    /// <summary>
    /// Who the sentence names as the payer, read from the entry the counter is aimed at.
    /// </summary>
    /// <remarks>
    /// "its controller" is the controller of the countered spell, not the counter's caster: those are
    /// different players in almost every game, and asking the wrong one means a player is asked to
    /// pay for someone else's protection.
    /// </remarks>
    private static PlayerId EntryController(EffectContext ctx, StackEntry entry) => entry.Controller;

    /// <summary>Which target slot holds the stack item to counter.</summary>
    public int Slot { get; }

    /// <summary>
    /// "Counter target spell if its mana value is X.": any spell can be the target, and the condition is checked when this
    /// resolves (CR 608.2c); a target of another mana value stays on the stack.
    /// </summary>
    internal bool OnlyIfManaValueIsX { get; init; }

    public override string Id => _exileInstead ? "counter_target_spell_exile_instead"
        : _retireImmediately ? "counter_target_spell_and_retire"
        : OnlyIfManaValueIsX ? "counter_target_spell_if_mana_value_x" : "counter_target_spell";

    public override string Describe() => _exileInstead
        ? "counter target spell; exile it instead of putting it into its owner's graveyard"
        : "counter target spell";

    public override void Resolve(EffectContext ctx)
    {
        var entry = ctx.StackTargetOrNull(Slot);

        if (entry is null)
        {
            // The target has already left the stack. Say so in the log rather than passing over it:
            // a counter that resolved against nothing has to be visible, or a player cannot tell a
            // misread card from a rules situation.
            ctx.Log("Counter: the targeted spell or ability is no longer on the stack.");
            return;
        }
        if (OnlyIfManaValueIsX && !((XValue.TryRead(ctx.Resolution.ChosenModes, out var x) || XCostActivation.TryRead(ctx.Resolution.ChosenModes, out x))
                && MagicRules.StackSpellManaValue(ctx.State, entry) == x))
        {
            ctx.Log("Counter: the targeted spell's mana value is not X, so it is not countered.");
            return;
        }

        // Keine Zahlungspruefung hier. Sie stand hier zuerst, an der falschen Stelle: dieser Effekt
        // laeuft, nachdem der Stack-Eintrag gepoppt ist, also kann er die Frage stellen aber den
        // Eintrag nicht zuruecklegen. Ohne zurueckgelegten Eintrag loest sich der Blitz beim naechsten
        // Priority-Durchgang auf, waehrend die Frage offen ist - genau das war der Fehler, den der
        // Test gefunden hat.
        //
        // Jetzt laeuft die Bedingung im UnlessPaymentEffect, den der Interpreter um diesen Effekt
        // herumlegt. Eine Bedingung, eine Stelle, ein Zeitpunkt: CR 117.12 wird gefragt, wenn die
        // Karte sich loesen wuerde, und nicht in einem Effekt, der schon zu spaet ist.
        var countered = !SpellRestrictionRecipe.PreventsCounter(ctx.State, entry) && ctx.State.Counter(entry.Id);

        if (!countered)
        {
            ctx.Log($"Counter: '{entry.Description}' could not be countered.");
            return;
        }

        ctx.Log($"{ctx.Controller} counters '{entry.Description}'.");
        // Syncopate: the card is exiled rather than graveyarded when it leaves the stack.
        if (_exileInstead && entry.SourceCard.IsValid
            && ctx.State.Cards.TryGet(entry.SourceCard) is { } counteredCard)
            counteredCard.Tags.Add(ExileInsteadTag);
        if (_retireImmediately && ctx.State.RemoveFromStack(entry.Id))
        {
            // A following instruction can observe the spell's new zone before the next priority.
            MagicRules.MoveCounteredSpellCardToGraveyard(ctx.State, ctx.Runtime, entry);
            return;
        }

        // Beim einfachen Neutralisieren wandert die Karte erst in den Friedhof, wenn der naechste Spieler
        // Prioritaet bekommt - MagicRules.GivePriority macht das, weil CR 608.2b diesen Moment
        // nennt und nicht den Moment des Brechens.
        //
        // Beides an zwei Stellen zu haben war ein Fehler mit zwei Gesichtern: dieser Effekt
        // verschob die Karte sofort, und der Regel-Code verschob sie nochmal. Bei einer
        // Faehigkeit ohne Karte - einem gecounterten aktivierten Effekt - blieb der Stack-Eintrag
        // liegen, OHNE markiert zu sein, weil nur dieser Effekt das Flag ueberhaupt setzt und der
        // naechste Prioritaetswechsel danach nichts mehr vorfindet, was er wegnehmen kann.
    }
}

public sealed class AddCounterEffect : EffectComponent
{
    public AddCounterEffect(string counterType, int count = 1)
    {
        CounterType = counterType;
        Count = count;
    }

    public string CounterType { get; }

    public int Count { get; }

    public override string Id => $"counter:{CounterType}";

    public override string Describe() => $"put {Count} {CounterType} counter(s)";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null)
            return;

        for (var i = 0; i < Count; i++)
            ctx.Runtime.AddCounter(target.Id, CounterType, 1);

        ctx.Log($"Put {Count} {CounterType} counter(s) on {MagicCardNames.Name(ctx, target)}.");
    }
}

/// <summary>Stat changes with an explicit duration, including until-end-of-turn effects.</summary>
public sealed class ModifyStatsEffect : EffectComponent
{
    public ModifyStatsEffect(int power, int toughness, string durationText = "until it leaves the battlefield")
    {
        Power = power;
        Toughness = toughness;
        DurationText = durationText;
    }

    public int Power { get; }

    public int Toughness { get; }

    public string DurationText { get; }

    public override string Id => $"stats{Power:+#;-#}/{Toughness:+#;-#}";

    public override string Describe() => $"{Power:+#;-#;0}/{Toughness:+#;-#;0}";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is not null) ApplyTo(ctx, target);
    }

    internal void ApplyTo(EffectContext ctx, CardInstance target)
    {
        var source = ctx.Resolution.Source.IsValid ? ctx.Resolution.Source.ToString() : "effect";
        // The existing turn-boundary cleanup compares expiry against the ending turn number.
        var expiresOnTurn = string.Equals(DurationText, "until end of turn", StringComparison.OrdinalIgnoreCase)
            ? ctx.State.TurnNumber
            : string.Equals(DurationText, "until your next turn", StringComparison.OrdinalIgnoreCase)
                ? DelayedTurns.NextTurnNumberOf(ctx.State, ctx.Controller) - 1
                : int.MaxValue;
        if (Power != 0)
            ctx.Runtime.AddCounterModifier(target.Id, new StatModifier("power", Power, source, expiresOnTurn));
        if (Toughness != 0)
            ctx.Runtime.AddCounterModifier(target.Id, new StatModifier("toughness", Toughness, source, expiresOnTurn));

        ctx.Log($"{MagicCardNames.Name(ctx, target)} gets {Power:+#;-#;0}/{Toughness:+#;-#;0} {DurationText}.");
    }
}

/// <summary>Searches the library and moves the found cards to hand.</summary>
public sealed class SearchLibraryEffect : EffectComponent
{
    public SearchLibraryEffect(
        int count = 1,
        FetchDestination destination = FetchDestination.Battlefield,
        bool tapped = false,
        bool optional = false,
        IReadOnlyList<string>? acceptedTypes = null,
        IReadOnlyList<string>? acceptedNameSubstrings = null,
        IReadOnlyList<string>? acceptedColors = null,
        bool requireAllTypes = false)
    {
        RequireAllTypes = requireAllTypes;
        Count = Math.Max(1, count);
        Destination = destination;
        Tapped = tapped;
        Optional = optional;
        AcceptedTypes = acceptedTypes ?? Array.Empty<string>();
        AcceptedNameSubstrings = acceptedNameSubstrings ?? Array.Empty<string>();
        AcceptedColors = acceptedColors ?? Array.Empty<string>();
    }

    public int Count { get; }

    /// <summary>Where the fetched card ends up: onto the battlefield, or into the hand.</summary>
    public FetchDestination Destination { get; }

    /// <summary>Whether a fetched permanent enters tapped.</summary>
    public bool Tapped { get; }

    /// <summary>"You may search" - the player is allowed to find nothing.</summary>
    public bool Optional { get; }

    /// <summary>Card types the fetched card must have, e.g. only basic land cards.</summary>
    public IReadOnlyList<string> AcceptedTypes { get; }

    /// <summary>Whether the card needs every accepted type ("basic land" = Basic and Land) rather than any one of them.</summary>
    public bool RequireAllTypes { get; }

    /// <summary>Name fragments the fetched card must have, e.g. "Plains", "Island".</summary>
    public IReadOnlyList<string> AcceptedNameSubstrings { get; }

    /// <summary>Colours the fetched card must print, e.g. Farseek's four basics.</summary>
    public IReadOnlyList<string> AcceptedColors { get; }

    /// <summary>Transmute: only a card with exactly this mana value (CR 702.53a).</summary>
    public int? ManaValue { get; init; }

    public override string Id => $"search-library:{Count}:{Destination}" + (ManaValue is { } value ? $":mv{value}" : "");

    public override string Describe() =>
        $"search for {Count} ({Destination.ToString().ToLowerInvariant()})"
        + (Tapped ? ", tapped" : string.Empty);

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        var options = new List<DecisionOption>();

        foreach (var id in library.Order)
        {
            var def = ctx.State.Cards.GetDefinition(id);

            if (!Accepts(def))
                continue;

            // The option id is the card's own instance id, and the label is its name. Both are the
            // controller's own information: the request is built from the controller's library and
            // goes to the controller, so nothing here can leak to the opponent.
            options.Add(new DecisionOption(id.Value.ToString(), def.Name, id));
        }

        // Shuffled whether or not anything was found (CR 701.7b). A search that leaves the order
        // alone is a tell: the next search that succeeds knows where the first one looked.
        ctx.Runtime.Shuffle(library.Id);

        if (options.Count == 0)
        {
            ctx.Runtime.Emit(new LogLineEvent(ctx.Controller, "The search found nothing."));
            return;
        }

        var to = Destination == FetchDestination.Hand
            ? ZoneId.Of(ZoneKind.Hand, ctx.Controller)
            : ZoneId.Battlefield;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            ctx.Runtime.NewDecisionId(),
            ctx.Controller,
            DecisionKind.ChooseCard,
            $"Search your library for {(Count == 1 ? "a card" : $"{Count} cards")}.",
            options,
            Optional ? 0 : 1,
            Math.Min(Count, options.Count),
            SearchRequest.SearchKey(ctx.Resolution))
        {
            MoveToZone = to,
            // A fetched permanent that has to enter tapped is tapped on arrival, not asked about
            // afterwards: the zone change and the tap are one outcome.
            TapOnArrival = Tapped && Destination == FetchDestination.Battlefield,
        });
    }

    /// <summary>Whether a card the pool holds is one this search may take.</summary>
    public bool Accepts(CardDefinition def)
    {
        if (ManaValue is { } wanted && MagicPermanentManaValue.OfDefinition(def) != wanted)
            return false;

        if (AcceptedTypes.Count > 0
            && !(RequireAllTypes
                ? AcceptedTypes.All(t => def.Types.Contains(t, StringComparer.OrdinalIgnoreCase))
                : AcceptedTypes.Any(t => def.Types.Contains(t, StringComparer.OrdinalIgnoreCase))))
        {
            return false;
        }

        if (AcceptedNameSubstrings.Count > 0
            && !AcceptedNameSubstrings.Any(n => def.Name.Contains(n, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // Devoid (CR 202.2b / 702.2): the card has no color, so a filter that asks for one does not
        // find it - and neither does a filter that asks what it is NOT. The mana cost that put it on
        // the battlefield stops being a color the moment Devoid applies, which is why the check is
        // on the keyword and not on the cost.
        if (AcceptedColors.Count > 0
            && !def.HasKeyword(MagicKeywords.Devoid)
            && !AcceptedColors.Any(c => def.ManaColors.Any(s => s.Contains(c, StringComparison.OrdinalIgnoreCase))))
        {
            return false;
        }

        return true;
    }
}

/// <summary>Where a fetched card goes, and the "search for up to two" bookkeeping that goes with it.</summary>
public enum FetchDestination
{
    /// <summary>Onto the battlefield, tapped if the card says so.</summary>
    Battlefield = 0,

    /// <summary>Into the controller's hand.</summary>
    Hand = 1,

    /// <summary>
    /// Into the controller's library. "Put a card from your hand on the bottom of your library" is
    /// a real sentence in the catalogue, and it is not a fetch: a fetch draws, this files a card
    /// the player was counting on. Reading it as one shuffles in a card the player wanted to draw.
    /// </summary>
    Library = 2,
}

/// <summary>Creates tokens and puts them onto the battlefield.</summary>
// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5:
//   Mage/src/main/java/mage/abilities/effects/common/CreateTokenEffect.java
// The original takes a Token and a DynamicValue, plus tapped, attacking and counters. The amount is a
// DynamicValue for the same reason the damage amount is: "create a number of tokens equal to the
// number of Goblins you control" is one class, not a card per number.
public sealed class CreateTokenEffect : EffectComponent, IDeclaresCardDependency
{
    public CreateTokenEffect(
        string tokenDefinitionId,
        IDynamicValue amount,
        bool tapped = false,
        string? counterType = null,
        IDynamicValue? counterAmount = null,
        bool attacking = false)
    {
        TokenDefinitionId = tokenDefinitionId;
        Amount = amount;
        Tapped = tapped;
        CounterType = counterType;
        CounterAmount = counterAmount;
        Attacking = attacking;
    }

    public CreateTokenEffect(string tokenDefinitionId, int count = 1, bool tapped = false)
        : this(tokenDefinitionId, new StaticValue(count), tapped)
    {
    }

    /// <summary>Which token is created, by the id its definition is registered under.</summary>
    public string TokenDefinitionId { get; }

    /// <summary>
    /// The token definition this effect names, so a pre-match audit can refuse a generator whose
    /// token is not part of the admitted domain instead of finding out after the mana was paid.
    /// </summary>
    public IEnumerable<string> DefinitionIds
    {
        get { yield return TokenDefinitionId; }
    }

    /// <summary>How many, computed when the effect resolves.</summary>
    public IDynamicValue Amount { get; }

    /// <summary>
    /// Whether the tokens enter the battlefield tapped.
    /// </summary>
    /// <remarks>
    /// Not a detail: a token that enters untapped can attack the turn it is made, and one that enters
    /// tapped cannot. A card that says "create a tapped 2/2" and a card that says "create a 2/2" are
    /// different cards, and the difference decides a turn.
    /// </remarks>
    public bool Tapped { get; }

    /// <summary>Whether the tokens enter tapped and attacking (CR 508.4).</summary>
    public bool Attacking { get; }

    /// <summary>Counters put on every token created, e.g. "+1/+1 counter on each".</summary>
    public string? CounterType { get; }

    /// <summary>How many counters, when the card does not say one.</summary>
    public IDynamicValue? CounterAmount { get; }

    public override string Id => $"token:{TokenDefinitionId}" + (Attacking ? ":attacking" : "");

    public override string Describe() => $"create {Amount.Describe()} {TokenDefinitionId} token(s)";

    public override void Resolve(EffectContext ctx)
    {
        var count = Amount.Amount(ctx.State, ctx.Resolution);

        if (count <= 0)
        {
            ctx.Log("No tokens were created.");
            return;
        }

        // The ids of what was created, so a later effect can refer to exactly these tokens -
        // "exile those tokens" at the end of the turn. Kept for the same reason xmage keeps them:
        // a later trigger needs to name objects that do not exist yet. Token replacements
        // (Fisher's Talent: Fish becomes Shark becomes Octopus) apply before any are created.
        var createdId = TokenReplacement.For(ctx.State, TokenDefinitionId, ctx.Controller);
        for (var i = 0; i < count; i++)
        {
            var token = ctx.Runtime.CreateToken(createdId, ctx.Controller, ZoneId.Battlefield);

            if (Tapped)
                ctx.Runtime.Tap(token.Id);

            if (CounterType is not null)
            {
                var counters = CounterAmount?.Amount(ctx.State, ctx.Resolution) ?? 1;

                if (counters > 0)
                    ctx.Runtime.AddCounter(token.Id, CounterType, counters);
            }

            if (Attacking && ctx.State.PhaseContext is MagicCombatContext combat
                && combat.AttackingPlayer == ctx.Controller)
            {
                var candidates = EntryAttackChoice.Candidates(ctx.State, combat, ctx.Runtime);
                if (candidates.Count == 1)
                    MagicRules.PutOntoBattlefieldAttacking(ctx.State, token, candidates[0], ctx.Runtime);
                else if (candidates.Count > 1)
                    EntryAttackChoice.Mark(token, ctx.Resolution, candidates);
            }

            ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
        }
    }
}

/// <summary>Concedes the game for the ability's controller.</summary>
public sealed class LoseGameEffect : EffectComponent
{
    public LoseGameEffect(string reason = "lost the game")
    {
        Reason = reason;
    }

    public string Reason { get; }

    public override string Id => "loseGame";

    public override string Describe() => $"lose the game ({Reason})";

    public override void Resolve(EffectContext ctx)
    {
        if (MagicLossProtection.PreventsGameLoss(ctx.State, ctx.Controller))
        {
            ctx.Log($"{ctx.Controller} cannot lose ({Reason} prevented).");
            return;
        }
        ctx.Runtime.PlayerLost(ctx.Controller, Reason);
        ctx.Log($"{ctx.Controller} loses ({Reason}).");
    }
}

/// <summary>Applies an effect only if a condition holds; otherwise does nothing (modal cards).</summary>
public sealed class ConditionalEffect : EffectComponent
{
    public ConditionalEffect(ICondition condition, IEffect then, IEffect? otherwise = null)
    {
        Condition = condition;
        Then = then;
        Otherwise = otherwise;
    }

    public ICondition Condition { get; }

    public IEffect Then { get; }

    public IEffect? Otherwise { get; }

    public override string Id => $"if({Condition.Describe()})";

    public override string Describe() => $"if {Condition.Describe()}, {Then.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        if (Condition.IsMet(ctx))
            EffectExecutor.Execute(Then, ctx);
        else if (Otherwise is not null)
            EffectExecutor.Execute(Otherwise, ctx);
    }
}

/// <summary>
/// A coin flip, and what happens on each side of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>An effect, not a condition.</b> CR 701.6: a coin flip is an instruction to toss, and its result
/// is known the moment it is resolved. <see cref="ConditionalEffect"/> asks a question it can ask
/// again, and "did this card win the flip" is not a question about the board - it is a fact about
/// one past event that a second call would answer differently.
/// </para>
/// <para>
/// <b>One toss, never two.</b> The obvious shape - a condition that tosses, tested twice - tosses
/// once per test and gives a different answer each time, which is a card that works when you want
/// it to. This resolves the flip exactly once and then executes one branch of it.
/// </para>
/// <para>
/// <b>"You win the flip" means heads.</b> CR 707.10: a player wins a flip if the coin comes up heads.
/// That is a rule about the word "win", not about the coin, and it is the same in every game that
/// prints it - other games use their own words for the two sides and the same underlying
/// 50/50, which is why the toss lives in the core and the naming lives in each module.
/// </para>
/// </remarks>
/// <param name="Then">What happens when the flip is won.</param>
/// <param name="Otherwise">What happens when it is lost, for a card that prints both sides.</param>
public sealed class CoinFlipEffect : EffectComponent
{
    public CoinFlipEffect(IEffect? then, IEffect? otherwise = null)
    {
        Then = then;
        Otherwise = otherwise;
    }

    /// <summary>What happens when the flip is won, i.e. the coin comes up heads.</summary>
    public IEffect Then { get; }

    /// <summary>What happens when the flip is lost, or null for a card that prints only the win.</summary>
    public IEffect? Otherwise { get; }

    public override string Id => "flip";

    public override string Describe()
    {
        // Beide Seiten koennen null sein, und die haeufigste Karte druckt nur eine: "At the
        // beginning of your upkeep, flip a coin. If you lose the flip, Mana Crypt deals 3 damage to
        // you" sagt nichts darueber, was der Gewinn tut, weil er nichts tut. Ein erfundener
        // Gewinn-Ast waere eine Regel, die die Karte nicht druckt.
        if (Then is not null && Otherwise is not null)
            return $"flip a coin. if you win, {Then.Describe()}; if you lose, {Otherwise.Describe()}";

        if (Then is not null)
            return $"if you win the flip, {Then.Describe()}";

        if (Otherwise is not null)
            return $"if you lose the flip, {Otherwise.Describe()}";

        return "flip a coin";
    }

    public override void Resolve(EffectContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        // The log keeps the effect's words (they are part of the replay fingerprint); the coin every seat sees
        // names the card that flipped it.
        var gewonnen = new CoinTosser(ctx.Runtime) { Caption = FlippingCard(ctx) }
            .Toss(ctx.Controller, Describe())
            .Face == CoinFace.Heads;

        // Null ist hier eine Antwort und kein Fehler. EffectExecutor wirft bei null, weil ein
        // Effekt, der sich selbst nicht kennt, immer ein Fehler ist - eine Karte, die nur die
        // eine Seite druckt, kennt sich selbst, und die andere Seite ist einfach nicht da.
        var zweig = gewonnen ? Then : Otherwise;

        if (zweig is not null)
            EffectExecutor.Execute(zweig, ctx);
    }

    /// <summary>
    /// The name of the card whose ability flips, for the public coin (<see cref="RandomOutcomeView.Why"/>): known
    /// while the source is a face-up card; otherwise null and the coin shows the effect's own words, which the log
    /// already printed for every seat.
    /// </summary>
    private static string? FlippingCard(EffectContext ctx) =>
        ctx.State.Cards.TryGet(ctx.Resolution.Source) is { IsFaceDown: false } source
        && ctx.State.Cards.TryGetDefinition(source.DefinitionId, out var definition)
            ? definition.Name
            : null;
}

/// <summary>Groups several effects into one ability, applied in order.</summary>
public sealed class CompositeEffect : EffectComponent
{
    public CompositeEffect(params IEffect[] effects) => Effects = effects.ToArray();

    public IReadOnlyList<IEffect> Effects { get; }

    public override string Id => "composite";

    public override string Describe() => string.Join(", ", Effects.Select(e => e.Describe()));

    public override void Resolve(EffectContext ctx)
    {
        foreach (var e in Effects)
            EffectExecutor.Execute(e, ctx);
    }
}

/// <summary>Runs an effect, unwrapping composites so nesting works uniformly.</summary>
internal static class EffectExecutor
{
    public static void Execute(IEffect effect, EffectContext ctx)
    {
        // CR 802.2a: in an attack aimed at several players "defending player" is the one this ability's creature attacks.
        using var defending = DefendingPlayer.For(ctx.State, ctx.Resolution.Source, ctx.Resolution.EventController?.Object);
        switch (effect)
        {
            case EffectComponent component:
                component.Resolve(ctx);
                break;
            default:
                throw new NotSupportedException(
                    $"Effect {effect.GetType().Name} must derive from EffectComponent to be executed.");
        }
    }
}

/// <summary>Public effect-log name. Keep face-down field/stack identity private; departure
/// reveal semantics and other-zone permissions are handled separately.</summary>
internal static class MagicCardNames
{
    public static string Name(EffectContext ctx, CardInstance card) =>
        Name(ctx.State, card);

    internal static string Name(MatchState state, CardInstance card) =>
        card.IsFaceDown && card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack ? "a face-down card"
            : state.Cards.TryGetDefinition(card.DefinitionId, out var def) ? def.Name : card.DefinitionId;
}
