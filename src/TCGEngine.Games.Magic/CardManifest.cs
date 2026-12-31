// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The card logic of one identity, as data.
/// </summary>
/// <remarks>
/// <para>
/// This is the canonical artifact of card logic (architecture plan §1.2): a card is a manifest, not
/// a class. The manifest names executors and composes filters from the engine's predicate library;
/// it never carries code, because per-card code cannot be counted, cannot be deduplicated, and
/// cannot be certified - and because two printings of the same card must be one artifact.
/// </para>
/// <para>
/// A manifest is applied only when it is FULLY supported: a leaf or effect name the engine does not
/// have makes the whole manifest a telemetry gap that leaves the interpreter's reading in place.
/// Partial application is how a card ends up doing half its printed sentence while looking
/// implemented, which is the failure this repository has made a discipline out of refusing.
/// </para>
/// </remarks>
public sealed record CardManifest
{
    /// <summary>The oracle name; also the identity the manifest is keyed by.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    /// <summary>
    /// Which printings this manifest was certified against. Empty means "the card logic only exists
    /// on printings nobody has read", which is a certification claim, not a formatting field.
    /// </summary>
    [JsonPropertyName("forPrintings")]
    public IReadOnlyList<string>? ForPrintings { get; init; }

    [JsonPropertyName("source")]
    public ManifestSource? Source { get; init; }

    [JsonPropertyName("abilities")]
    public IReadOnlyList<ManifestAbility> Abilities { get; init; } = [];

    /// <summary>
    /// Printed sentences this manifest deliberately does not model, each naming the sentence and a
    /// reason. R-6 of the architecture: the validator accepts a line as covered only when an ability
    /// carries it or an annotation names it - silence about a line is a half-read ability wearing a
    /// full manifest.
    /// </summary>
    [JsonPropertyName("unmodelled")]
    public IReadOnlyList<string>? Unmodelled { get; init; }

    /// <summary>
    /// Printed keyword blocks this identity needs nothing for, because the card DEFINITION already
    /// carries them: the catalogue loader reads the interpreter's honoured keywords onto the
    /// definition before any manifest is consulted, so "Flying" on a manifested card is real the
    /// same way it is on an interpreted card. An entry is only lawful if the keyword survives that
    /// honouring on every serving printing - the producer verifies it by running the interpreter,
    /// not by trusting a list that could drift from it. A keyword the engine does not honour must
    /// go to <see cref="Unmodelled"/> instead, where its absence is visible.
    /// </summary>
    [JsonPropertyName("definitionKeywords")]
    public IReadOnlyList<string>? DefinitionKeywords { get; init; }

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

/// <summary>Where a manifest came from and how far it was checked. Telemetry, not trivia.</summary>
public sealed record ManifestSource
{
    /// <summary>manual | interpreter | xmage - the producer, per the certification ladder.</summary>
    [JsonPropertyName("producer")]
    public string Producer { get; init; } = "manual";

    [JsonPropertyName("xmageCard")]
    public string? XmageCard { get; init; }

    /// <summary>telemetry | golden | match - how the manifest was certified.</summary>
    [JsonPropertyName("certified")]
    public string? Certified { get; init; }
}

/// <summary>One of a card's activated/spell/triggered abilities.</summary>
public sealed record ManifestAbility
{
    /// <summary>spell | activated | triggered (static/mana/loyalty land in later milestones).</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";

    [JsonPropertyName("costs")]
    public IReadOnlyList<ManifestCost> Costs { get; init; } = [];

    [JsonPropertyName("targets")]
    public IReadOnlyList<ManifestTarget> Targets { get; init; } = [];

    [JsonPropertyName("effects")]
    public IReadOnlyList<ManifestEffect> Effects { get; init; } = [];

    [JsonPropertyName("trigger")]
    public ManifestTrigger? Trigger { get; init; }

    /// <summary>
    /// The exact printed block this ability was read from. Emitted by the producer, required of
    /// machine-made manifests by the validator: coverage of a card's text must be checkable per
    /// ability, because "the manifest registered something" says nothing about whether it
    /// registered everything the card prints. An ability whose covers text is not a block of the
    /// card is an invented ability - the other half of the half-read failure class.
    /// </summary>
    [JsonPropertyName("covers")]
    public string? Covers { get; init; }
}

/// <summary>
/// An activation cost. The printed mana of a spell is NOT restated here: the catalogue row owns the
/// printed cost, and a manifest that re-typed it is a second copy that can disagree with the first.
/// </summary>
public sealed record ManifestCost
{
    /// <summary>mana | tap | sac-self | life.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";

    /// <summary>The printed mana of an activation ("{2}{W}"), flattened as the cost block prints
    /// it: generic pips in <see cref="Amount"/> and colour pips here. A spell's printed cost stays
    /// the catalogue row's fact, never a manifest's.</summary>
    [JsonPropertyName("colors")]
    public IReadOnlyList<string>? Colors { get; init; }

    /// <summary>For "life"; ignored for the kinds that have no number.</summary>
    [JsonPropertyName("amount")]
    public int Amount { get; init; }
}

/// <summary>One target of an ability.</summary>
public sealed record ManifestTarget
{
    /// <summary>
    /// What the arrow points at: a permanent (default) or a player. A player target carries no
    /// zone and no filter - "target opponent" is a person, not a card in a zone.
    /// </summary>
    [JsonPropertyName("object")]
    public string Object { get; init; } = "permanent";

    /// <summary>battlefield | hand | stack | graveyard | library (others are gaps for now).</summary>
    [JsonPropertyName("zone")]
    public string Zone { get; init; } = "battlefield";

    /// <summary>any | self | opponent | teammatemay | controlled-by filters - "any" is the default.</summary>
    [JsonPropertyName("controller")]
    public string Controller { get; init; } = "any";

    [JsonPropertyName("count")]
    public int Count { get; init; } = 1;

    /// <summary>True for "up to N" (CR 118.4: choosing zero targets is legal).</summary>
    [JsonPropertyName("upTo")]
    public bool UpTo { get; init; }

    /// <summary>True for "may" choices ("draw two, then discard a card - may" forms).</summary>
    [JsonPropertyName("may")]
    public bool May { get; init; }

    /// <summary>The printed restriction, as composed predicates. Null is "the zone noun only".</summary>
    [JsonPropertyName("filter")]
    public ManifestPredicate? Filter { get; init; }
}

/// <summary>
/// A filter node. Combinators and leaves never carry code (architecture plan §1.2).
/// </summary>
/// <remarks>
/// A leaf name the engine does not have makes the manifest a telemetry gap rather than a predicate
/// that quietly passes everything - a filter that fails open is a card that targets things its own
/// text forbids, which is the worst direction for an error.
/// </remarks>
public sealed record ManifestPredicate
{
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? UnknownLeaves { get; init; }

    [JsonPropertyName("all")]
    public IReadOnlyList<ManifestPredicate>? All { get; init; }

    [JsonPropertyName("any")]
    public IReadOnlyList<ManifestPredicate>? Any { get; init; }

    [JsonPropertyName("not")]
    public ManifestPredicate? Not { get; init; }

    /// <summary>Card types and subtypes; "creature" is the noun, "human" the subtype.</summary>
    [JsonPropertyName("is-a")]
    public IReadOnlyList<string>? IsA { get; init; }

    [JsonPropertyName("is-color")]
    public IReadOnlyList<string>? IsColor { get; init; }

    [JsonPropertyName("supertype-is")]
    public IReadOnlyList<string>? SupertypeIs { get; init; }

    [JsonPropertyName("is-face-down")]
    public bool? IsFaceDown { get; init; }

    /// <summary>
    /// A creature subtype ("Elf", "Human"). Creature subtypes only until a non-creature subtype
    /// leaf exists (t_c5edaaeb's lane); the registry refuses anything else rather than answering
    /// an "Equipment" test through the creature word list.
    /// </summary>
    [JsonPropertyName("is-subtype")]
    public IReadOnlyList<string>? IsSubtype { get; init; }

    /// <summary>self | others | opponent | teammate.</summary>
    [JsonPropertyName("controlled-by")]
    public string? ControlledBy { get; init; }

    /// <summary>A counter test; the type defaults to a +1/+1 counter.</summary>
    [JsonPropertyName("has-counter")]
    public ManifestCounterTest? HasCounter { get; init; }

    [JsonPropertyName("is-blocked")]
    public bool? IsBlocked { get; init; }

    [JsonPropertyName("is-blocking")]
    public bool? IsBlocking { get; init; }
}

/// <summary>A counter predicate: a type (default +1/+1) and a count test.</summary>
public sealed record ManifestCounterTest
{
    [JsonPropertyName("type")]
    public string Type { get; init; } = "+1/+1";

    [JsonPropertyName("op")]
    public string Op { get; init; } = ">=";

    [JsonPropertyName("value")]
    public int Value { get; init; } = 1;
}

/// <summary>The trigger moment of a triggered ability, as data.</summary>
public sealed record ManifestTrigger
{
    /// <summary>A TriggerType member name - e.g. "OnAttacks", "OnChapter".</summary>
    [JsonPropertyName("event")]
    public string Event { get; init; } = "";

    [JsonPropertyName("condition")]
    public ManifestPredicate? Condition { get; init; }

    [JsonPropertyName("interveningIf")]
    public ManifestPredicate? InterveningIf { get; init; }

    /// <summary>A current battlefield permanent controlled by the captured trigger controller must match.</summary>
    [JsonPropertyName("interveningIfControllerControlsPermanent")]
    public ManifestPredicate? InterveningIfControllerControlsPermanent { get; init; }
}

/// <summary>An effect: a library executor name and its arguments.</summary>
public sealed record ManifestEffect
{
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "";

    /// <summary>Executor arguments (amount, counter, zone, ...). Shape is per-kind.</summary>
    [JsonPropertyName("args")]
    public IReadOnlyDictionary<string, JsonElement>? Args { get; init; }
}
