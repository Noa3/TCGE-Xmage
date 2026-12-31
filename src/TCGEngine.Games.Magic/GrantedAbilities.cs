// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Granted mana abilities (CR 613.1f): "Enchanted land has \"{T}: Add one mana of any color.\"" on an Aura and "Lands you
/// control have \"{T}: Add one mana of any color.\"" on a permanent. The quoted ability is read by the ordinary reader as if it
/// were printed on the receiving permanent; MagicRules.GetCurrentActivatedAbilities offers it while the grant applies. Mana
/// abilities never use the stack, so nothing about a granted ability has to survive a restore.
/// </summary>
internal static partial class GrantedAbilities
{
    [GeneratedRegex(@"\AEnchanted (?<what>creature|land|artifact|permanent) has ""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AuraGrant();

    [GeneratedRegex(@"\A(?<what>Lands|Creatures|Artifacts|Forests|Islands|Swamps|Mountains|Plains) you control have ""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LordGrant();

    // "Equipped creature has "{T}: ..."" / "Enchanted creature gets +1/+1 and has "{2}: ..."": an activated ability of the creature
    // the source is attached to (the stat part is the attachment's own static program).
    // Also with keywords before the quoted ability: "gets +2/+2 and has trample and "..."", "has first strike, haste, and "..."".
    [GeneratedRegex(@"\A(?<kind>Equipped|Enchanted) creature (?:(?<stats>gets [+-]\d{1,2}/[+-]\d{1,2})(?:,? and |, ))?has (?:(?<kw>[a-z][a-z ,]*?),? and )?""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachedGrant();

    // "Slivers you control have "...""/"All Slivers have "...""/"Other Zombies have "...""/"Creatures you control have "..."": every
    // permanent matching the plural subject (any controller unless "you control"; "Other": not the source).
    // With keywords before the quoted ability: "Other legendary creatures you control have vigilance and "{T}: Add one mana of
    // any color."" (Esika); the keyword half is StaticCreatureGrants' (GroupGrantKeywordHalf), the quoted half is granted here.
    [GeneratedRegex(@"\A(?<scope>All |Other )?(?<plural>(?:(?:[A-Z][a-z]+|legendary|nontoken) )?(?:[A-Z][a-z]+|creatures|artifacts|lands|permanents|enchantments))(?<you> you control| you own)? (?<verb>have|has) (?:(?<kw>[a-z][a-z ,]*?),? and )?""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GroupGrant();

    /// <summary>
    /// The keyword half of a group grant that grants keywords and a quoted ability in one sentence, as its own sentence
    /// ("Other legendary creatures you control have vigilance."), or null. Both halves apply to the same recipients (CR 613.1f).
    /// </summary>
    internal static string? GroupGrantKeywordHalf(string line) =>
        GroupGrant().Match(line.Trim()) is { Success: true } match && match.Groups["kw"].Success
            ? $"{match.Groups["scope"].Value}{match.Groups["plural"].Value}{match.Groups["you"].Value} {match.Groups["verb"].Value} {match.Groups["kw"].Value}."
            : null;

    // Rishkar's grant: "Each creature you control with a counter on it has "{T}: Add {G}.""
    // (the catalogue abbreviates the quoted ability to "T: Add G.").
    [GeneratedRegex(@"\AEach creature you control with a counter on it has ""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterCreatureGrant();

    // Lieutenant: "As long as you control your commander, ~ gets +2/+2 and has "<trigger>""
    // (Stormsurge Kraken, Demon of Wailing Agonies, Tyrant's Familiar): the quoted trigger is
    // granted to the permanent itself while the condition holds; the stat half is the
    // permanent's own conditional static (StaticCreatureGrants).
    [GeneratedRegex(@"\AAs long as you control your commander, (?<who>.+?) gets (?<p>[+-]?\d+)/(?<t>[+-]?\d+) and has ""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LieutenantGrant();

    /// <summary>Whether this field is a Lieutenant self-grant ("... and has "<trigger>"") for the named card.</summary>
    internal static bool IsSelfGrant(string line, string name) =>
        LieutenantGrant().Match(AbilityWords.Strip(line.Trim())) is { Success: true } match
        && match.Groups["who"].Value == name;

    /// <summary>The stat half of a Lieutenant self-grant ("+2/+2"), or null.</summary>
    internal static string? LieutenantSelfStats(string line, string name) =>
        LieutenantGrant().Match(AbilityWords.Strip(line.Trim())) is { Success: true } match
        && match.Groups["who"].Value == name
            ? $"{match.Groups["p"].Value}/{match.Groups["t"].Value}" : null;

    private static readonly ConcurrentDictionary<string, GrantedTrigger?> SelfTriggerCache = new(StringComparer.Ordinal);

    /// <summary>
    /// A trigger granted to the permanent itself by its own Lieutenant line, read on a probe
    /// carrying the card's real name (the quoted text names the card as its subject) and
    /// judged against the quoted text as its own definition, like <see cref="AnyTriggered"/>.
    /// </summary>
    internal static GrantedTrigger? AnySelfTriggered(string text, CardDefinition definition) =>
        SelfTriggerCache.GetOrAdd(definition.Name + "|" + text, _ =>
        {
            var probe = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = text };
            var read = OracleInterpreter.Read(probe);
            if (read.Unreadable.Count != 0 || read.Abilities is not [TriggeredAbility ability]
                || ability.Trigger is TriggerType.OnDestroyed or TriggerType.OnEnterBattlefield or TriggerType.OnLeavesBattlefield
                    or TriggerType.OnSpellCast or TriggerType.OnDiscard or TriggerType.OnPutIntoGraveyardFromBattlefield) return null;
            var grantedDefinition = new CardDefinition
            {
                Id = "granted-permanent", Name = definition.Name, Types = definition.Types, OracleText = text,
            };
            return !GraveyardSelfReturn.FunctionsInGraveyard(grantedDefinition, ability) && MagicRules.SupportsAutomaticTrigger(grantedDefinition, ability)
                ? new GrantedTrigger(grantedDefinition, ability) : null;
        });

    /// <summary>Whether this ability is the quoted trigger of this definition's own Lieutenant self-grant.</summary>
    internal static bool IsSelfGrantTrigger(CardDefinition definition, TriggeredAbility ability) =>
        definition.OracleText.Split('$').Any(field => LieutenantGrant().Match(AbilityWords.Strip(field.Trim())) is { Success: true } match
            && match.Groups["who"].Value == definition.Name && match.Groups["ability"].Value == ability.Text);

    // Gourmand's Talent level 1: "During your turn, artifacts you control are Foods in addition to
    // their other types and have "{2}, {T}, Sacrifice this artifact: You gain 3 life.""
    [GeneratedRegex(@"\ADuring your turn, artifacts you control are Foods in addition to their other types and have ""(?<ability>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GourmandGrant();

    internal sealed record Group(PermanentSubject.Test Test, bool Other, string Type);

    private static readonly ConcurrentDictionary<string, Group?> GroupCache = new(StringComparer.Ordinal);

    private static Group? GroupOf(Match match) => GroupCache.GetOrAdd(match.Groups["scope"].Value + "|" + match.Groups["plural"].Value + "|" + match.Groups["you"].Value, _ =>
    {
        var plural = match.Groups["plural"].Value;
        // "Commander creatures you own have ..." (the Backgrounds): every creature that is one of its owner's commanders (CR 903.3,
        // the designation survives zone changes) and that the grant's controller owns, whoever controls it now (CR 108.3).
        if (match.Groups["you"].Value == " you own")
            return match.Groups["scope"].Success || plural != "Commander creatures" ? null
                : new Group((state, card, chooser) => card.Owner == chooser && card.Tags.Contains(CommanderRules.CommanderTag)
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature), false, MagicCardTypes.Creature);
        var words = plural.Split(' ');
        var last = words[^1];
        string[] singulars = last switch
        {
            "creatures" or "artifacts" or "lands" or "permanents" or "enchantments" => [last[..^1]],
            _ => [last[..^1], last.EndsWith("ves", StringComparison.Ordinal) ? last[..^3] + "f" : last, last.EndsWith("es", StringComparison.Ordinal) ? last[..^2] : last],
        };
        foreach (var singular in singulars.Distinct())
        {
            var subject = string.Join(' ', words[..^1].Append(singular)).Trim();
            if (subject.Length == 0 || subject == plural) continue;
            if (PermanentSubject.Read(subject + (match.Groups["you"].Success ? " you control" : "")) is { } test)
                return new Group(test, match.Groups["scope"].Value == "Other ", subject switch
                {
                    "artifact" => MagicCardTypes.Artifact, "land" => MagicCardTypes.Land, "enchantment" => MagicCardTypes.Enchantment,
                    "permanent" => MagicCardTypes.Artifact,
                    // Noncreature subtype subjects ("Treasures you control have ...", Alchemist's Talent):
                    // the granted ability is read on a permanent of the subtype's own card-type family.
                    "Treasure" or "Clue" or "Food" or "Vehicle" or "Equipment" or "Blood" or "Powerstone" or "Map"
                        => MagicCardTypes.Artifact,
                    "Aura" or "Saga" or "Shrine" or "Class" or "Room" or "Case" => MagicCardTypes.Enchantment,
                    _ => MagicCardTypes.Creature,
                });
        }
        return null;
    });

    /// <summary>A group grant line ("Slivers you control have "..."") this module performs.</summary>
    internal static bool IsGroupGrant(string line) =>
        GroupGrant().Match(line.Trim()) is { Success: true } match && GroupOf(match) is { } group
        && (!match.Groups["kw"].Success || StaticCreatureGrants.Read(GroupGrantKeywordHalf(line)!) is { Keywords.Count: > 0, Power: 0, Toughness: 0 })
        && (AnyActivated(match.Groups["ability"].Value, group.Type) is { } activated
                // A commander grant's activation with more than one instruction (Clan Crafter) is not offered on the commander
                // (CommanderCreatureGrantTests): refused until it is.
                && (match.Groups["you"].Value != " you own" || activated.Effects.Count == 1)
            || AnyTriggered(match.Groups["ability"].Value, group.Type) is not null)
        || GourmandGrant().Match(line.Trim()) is { Success: true } food
        && AnyActivated(food.Groups["ability"].Value, MagicCardTypes.Artifact) is not null;

    /// <summary>The stat sentence of an attached grant ("Equipped creature gets +1/+1."), or null when it grants no stats.</summary>
    internal static string? AttachedGrantStats(string line)
    {
        if (AttachedGrant().Match(line.Trim()) is not { Success: true } match) return null;
        var head = match.Groups["kind"].Value + " creature ";
        if (!match.Groups["kw"].Success)
            return match.Groups["stats"].Success ? $"{head}{match.Groups["stats"].Value}." : null;
        var keywords = match.Groups["kw"].Value.Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = keywords.Length switch
        {
            1 => keywords[0],
            2 => $"{keywords[0]} and {keywords[1]}",
            _ => string.Join(", ", keywords[..^1]) + ", and " + keywords[^1],
        };
        return match.Groups["stats"].Success ? $"{head}{match.Groups["stats"].Value} and has {list}." : $"{head}has {list}.";
    }

    /// <summary>The quoted-ability part of an attached grant as its own line ("Enchanted creature has "..."."), or null.</summary>
    internal static string? AttachedGrantAbilityLine(string line) =>
        AttachedGrant().Match(line.Trim()) is { Success: true } match
            ? $"{match.Groups["kind"].Value} creature has \"{match.Groups["ability"].Value}\"." : null;

    /// <summary>An attached grant line whose quoted ability reads as a creature's activated ability.</summary>
    internal static bool IsAttachedGrant(string line, string kind) =>
        AttachedGrant().Match(line.Trim()) is { Success: true } match && match.Groups["kind"].Value == kind
        && (AnyActivated(match.Groups["ability"].Value) is not null || AnyTriggered(match.Groups["ability"].Value) is not null);

    private static readonly ConcurrentDictionary<string, ActivatedAbility?> AnyCache = new(StringComparer.Ordinal);

    [GeneratedRegex(@"\AT: Add (?<c>[WUBRGC])\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AbbreviatedTapMana();

    // The probe texts the ordinary reader understands: "{tap}" for "{T}", and the catalogue's
    // abbreviated "T: Add G." quoted form (Rishkar) back to "{T}: Add {G}.".
    private static string ProbeText(string text) =>
        AbbreviatedTapMana().Replace(text.Replace("{tap}", "{T}", StringComparison.Ordinal), "{T}: Add {${c}}.");

    /// <summary>A granted activated ability (mana or not), read on a permanent of the given type (a creature by default), or null.</summary>
    internal static ActivatedAbility? AnyActivated(string text, string type = MagicCardTypes.Creature) => AnyCache.GetOrAdd(type + "|" + text, _ =>
    {
        var probe = new XmageCard { Name = "Granted permanent", Types = [type], OracleText = ProbeText(text) };
        var read = OracleInterpreter.Read(probe);
        return read.Unreadable.Count == 0 && read.Abilities is [ActivatedAbility ability] && !GraveyardActivations.IsGraveyardAbility(ability)
            && !GraveyardActivations.IsHandAbility(ability) ? ability : null;
    });

    /// <summary>A granted ability on the stack, rebuilt from its id and text for a snapshot restore.</summary>
    internal static ICardAbility? Rebuild(string id, string text) =>
        !id.Contains(":granted:", StringComparison.Ordinal) ? null
        : id.EndsWith(TriggerSuffix, StringComparison.Ordinal) ? RebuildTrigger(id, text)
        : GrantTypes.Select(type => AnyActivated(text, type)).FirstOrDefault(granted => granted?.Text == text) is { } activated
            ? WithId(activated, id) : null;

    private static readonly string[] GrantTypes =
        [MagicCardTypes.Creature, MagicCardTypes.Artifact, MagicCardTypes.Land, MagicCardTypes.Enchantment];

    private const string TriggerSuffix = ":event";

    /// <summary>A granted triggered ability (waiting or on the stack), rebuilt from its id and text for a snapshot restore.</summary>
    internal static TriggeredAbility? RebuildTrigger(string id, string text) =>
        id.Contains(":granted:", StringComparison.Ordinal) && id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && GrantTypes.Select(type => AnyTriggered(text, type)).FirstOrDefault(granted => granted?.Ability.Text == text) is { } trigger
            ? WithId(trigger.Ability, id) : null;

    internal sealed record GrantedTrigger(CardDefinition Definition, TriggeredAbility Ability);

    private static readonly ConcurrentDictionary<string, GrantedTrigger?> TriggerCache = new(StringComparer.Ordinal);

    /// <summary>
    /// A granted triggered ability, read on a creature and judged with the granted text as its own definition: only a trigger
    /// collected while its source is on the battlefield through the shared collection (TriggerEngine.Collect) is granted -
    /// never one of its own entering, dying, leaving or casting.
    /// </summary>
    internal static GrantedTrigger? AnyTriggered(string text, string type = MagicCardTypes.Creature) => TriggerCache.GetOrAdd(type + "|" + text, _ =>
    {
        var oracle = text.Replace("{tap}", "{T}", StringComparison.Ordinal);
        var probe = new XmageCard { Name = "Granted permanent", Types = [type], OracleText = oracle };
        var read = OracleInterpreter.Read(probe);
        if (read.Unreadable.Count != 0 || read.Abilities is not [TriggeredAbility ability]
            || ability.Trigger is TriggerType.OnDestroyed or TriggerType.OnEnterBattlefield or TriggerType.OnLeavesBattlefield
                or TriggerType.OnSpellCast or TriggerType.OnDiscard or TriggerType.OnPutIntoGraveyardFromBattlefield) return null;
        var definition = new CardDefinition
        {
            Id = "granted-permanent", Name = "Granted permanent", Types = [type], OracleText = oracle,
        };
        return !GraveyardSelfReturn.FunctionsInGraveyard(definition, ability) && MagicRules.SupportsAutomaticTrigger(definition, ability)
            ? new GrantedTrigger(definition, ability) : null;
    });

    private static TriggeredAbility WithId(TriggeredAbility granted, string id) =>
        new(id, granted.Name, granted.Trigger, granted.Costs, granted.Targets, granted.Effects, granted.Text, granted.Conditions,
            needsOnBattlefield: granted.NeedsOnBattlefield, step: granted.Step);

    /// <summary>Tag prefix for a triggered ability granted to one permanent until end of turn (Stir the Pride, Trash the Town).</summary>
    internal const string TurnGrantPrefix = "magic.granted-trigger-turn:";

    internal static void GrantTurnTrigger(CardInstance card, string text, int expiresOnTurn) =>
        card.TurnBound.Add(new TurnBoundEffect(TurnGrantPrefix + text, text, expiresOnTurn));

    /// <summary>The triggered abilities the face-up Auras and Equipment attached to this creature grant it right now.</summary>
    internal static IEnumerable<(CardDefinition, TriggeredAbility)> TriggersFor(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown || SelfAnimation.HasNoAbilities(card)) yield break;
        var creature = MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature);
        var turnGrantIndex = 0;
        foreach (var effect in card.TurnBound)
        {
            if (!effect.Kind.StartsWith(TurnGrantPrefix, StringComparison.Ordinal)
                || effect.Keyword is not { Length: > 0 } triggerText) continue;
            if (effect.ExpiresOnTurn is { } expiry && expiry < state.TurnNumber) continue;
            if (AnyTriggered(triggerText, MagicCardTypes.Creature) is { } turnGranted)
                yield return (turnGranted.Definition, WithId(turnGranted.Ability,
                    string.Create(CultureInfo.InvariantCulture, $"{card.Id.Value}:granted:turn{turnGrantIndex++}{TriggerSuffix}")));
        }
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown || !MagicRules.HasPrintedAbilities(source)) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (!definition.OracleText.Contains('"')) continue;
            var fields = definition.OracleText.Split('$');
            for (var index = 0; index < fields.Length; index++)
            {
                if (!HoldsBand(source, definition, fields[index].Trim())) continue;
                // "Sliver creatures you control have "Whenever this creature attacks, ..."": every matching permanent.
                if (GroupGrant().Match(fields[index].Trim()) is { Success: true } groupMatch && GroupOf(groupMatch) is { } group)
                {
                    if (AnyTriggered(groupMatch.Groups["ability"].Value, group.Type) is { } groupTrigger
                        && !(group.Other && source.Id == card.Id) && group.Test(state, card, source.Controller))
                        yield return (groupTrigger.Definition, WithId(groupTrigger.Ability,
                            string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}{TriggerSuffix}")));
                    continue;
                }
                // Lieutenant self-grant: the permanent grants the quoted trigger to itself while
                // its controller controls their commander.
                if (source.Id == card.Id
                    && LieutenantGrant().Match(AbilityWords.Strip(fields[index].Trim())) is { Success: true } selfGrant
                    && selfGrant.Groups["who"].Value == definition.Name
                    && InterveningIfGate.ControlsCommander(state, source.Controller)
                    && AnySelfTriggered(selfGrant.Groups["ability"].Value, definition) is { } selfGranted)
                    yield return (selfGranted.Definition, WithId(selfGranted.Ability,
                        string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:lieutenant{index}{TriggerSuffix}")));
                if (!creature || source.AttachedTo != card.Id || source.Id == card.Id) continue;
                if (AttachedGrant().Match(fields[index].Trim()) is not { Success: true } match
                    || AnyTriggered(match.Groups["ability"].Value) is not { } granted
                    || match.Groups["kind"].Value == "Enchanted" && !AuraAttachment.HasLegalHost(state, source)
                    || match.Groups["kind"].Value == "Equipped" && !EquipmentAttachment.IsEquipment(definition)) continue;
                yield return (granted.Definition, WithId(granted.Ability,
                    string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}{TriggerSuffix}")));
            }
        }
        // Animated grants (CR 613.1f): the ward and the quoted trigger the animation carries
        // (Hall of Storm Giants, Den of the Bugbear, Hive of the Eye Tyrant) while it lasts.
        if (creature && SelfAnimation.Of(state, card) is { } animation)
        {
            var definition = state.Cards.GetDefinition(card.Id);
            if (animation.WardCost is { } wardCost
                && Ward.Read(new XmageCard { Name = definition.Name, Types = definition.Types },
                    $"Ward {wardCost}", 0) is { } wardTrigger)
                yield return (definition, WithId(wardTrigger,
                    string.Create(CultureInfo.InvariantCulture, $"{card.Id.Value}:granted:animated-ward{TriggerSuffix}")));
            if (animation.TriggerText is { } triggerText
                && AnyTriggered(triggerText, MagicCardTypes.Creature) is { } granted)
                yield return (granted.Definition, WithId(granted.Ability,
                    string.Create(CultureInfo.InvariantCulture, $"{card.Id.Value}:granted:animated{TriggerSuffix}")));
        }
        // Innkeeper's Talent: ward {1} on permanents you control with counters on them, while the
        // counters (and the grant's Class band) hold. Collected by the ward check like Hall's ward.
        // The generic static group reader reads the same sentence (with the Class band) since the shared readers took it; the
        // granted ward is then one trigger from that reader, not two (a second ward would charge {1} twice).
        if (WardGrant.ActiveCost(state, card) is { } grantedWardCost
            && !StaticCreatureGrants.WardGrantsFor(state, card.Id).Any(grant => grant.Cost == grantedWardCost
                && state.Cards.GetDefinition(grant.Source).OracleText.Split('$').Any(line => WardGrant.IsLine(line)))
            && Ward.Read(new XmageCard { Name = state.Cards.GetDefinition(card.Id).Name, Types = state.Cards.GetDefinition(card.Id).Types },
                $"Ward {grantedWardCost}", 0) is { } countersWard)
            yield return (state.Cards.GetDefinition(card.Id), WithId(countersWard,
                string.Create(CultureInfo.InvariantCulture, $"{card.Id.Value}:granted:ward-counters{TriggerSuffix}")));
        var hostDefinition = state.Cards.GetDefinition(card.Id);
        var wardIndex = 0;
        foreach (var (wardCost, wardSource) in WardGranted.Costs(state, card))
            if (Ward.Read(new XmageCard { Name = hostDefinition.Name, Types = hostDefinition.Types }, $"Ward {wardCost}", 0) is { } grantedWard)
                yield return (hostDefinition, WithId(grantedWard,
                    string.Create(CultureInfo.InvariantCulture, $"{wardSource.Value}:granted:ward-{wardCost}-{wardIndex++}{TriggerSuffix}")));
    }

    private static ActivatedAbility WithId(ActivatedAbility granted, string id) =>
        new(id, granted.Name, granted.Costs, granted.Targets, granted.Effects, granted.Text, granted.CanActivateOnSelf, granted.Activation,
            isManaAbility: granted.IsManaAbility);

    private static readonly ConcurrentDictionary<string, ActivatedAbility?> Cache = new(StringComparer.Ordinal);

    /// <summary>The granted mana ability for a quoted text, read on a permanent of the given type, or null.</summary>
    internal static ActivatedAbility? Ability(string type, string text) => Cache.GetOrAdd(type + "|" + text, _ =>
    {
        var probe = new XmageCard { Name = "Granted permanent", Types = [type], OracleText = ProbeText(text) };
        var read = OracleInterpreter.Read(probe);
        return read.Unreadable.Count == 0 && read.Abilities is [ActivatedAbility { IsManaAbility: true, Activation.Count: 0 } ability] ? ability : null;
    });

    private static string TypeOf(string what) => what switch
    {
        "land" or "Lands" or "Forests" or "Islands" or "Swamps" or "Mountains" or "Plains" => MagicCardTypes.Land,
        "artifact" or "Artifacts" => MagicCardTypes.Artifact,
        "permanent" => MagicCardTypes.Artifact,
        _ => MagicCardTypes.Creature,
    };

    /// <summary>A grant line this module performs (its quoted ability reads as a mana ability).</summary>
    internal static bool IsLine(string line)
    {
        var text = line.Trim();
        // A pure attached grant of a creature's activated ability ("Equipped creature has "{T}: ...""); with a stat part the line is
        // the Aura's or Equipment's own program (GenericAura, EquipmentAttachment).
        if (AttachedGrant().Match(text) is { Success: true } attached && !attached.Groups["stats"].Success && !attached.Groups["kw"].Success
            && (AnyActivated(attached.Groups["ability"].Value) is not null || AnyTriggered(attached.Groups["ability"].Value) is not null)) return true;
        if (IsGroupGrant(text)) return true;
        if (CounterCreatureGrant().Match(text) is { Success: true } counterGrant
            && AnyActivated(counterGrant.Groups["ability"].Value) is not null) return true;
        return AuraGrant().Match(text) is { Success: true } aura
            ? Ability(TypeOf(aura.Groups["what"].Value), aura.Groups["ability"].Value) is not null
                // A non-mana ability granted to a noncreature host (Underworld Connections' land draws a card).
                || AnyActivated(aura.Groups["ability"].Value, TypeOf(aura.Groups["what"].Value)) is not null
            : LordGrant().Match(text) is { Success: true } lord && Ability(TypeOf(lord.Groups["what"].Value), lord.Groups["ability"].Value) is not null;
    }

    internal static bool IsAuraLine(string line) => AuraGrant().IsMatch(line.Trim()) && IsLine(line);

    private static bool Receives(MatchState state, CardInstance card, string what) => what switch
    {
        "land" or "Lands" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
        "artifact" or "Artifacts" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
        "creature" or "Creatures" => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        "permanent" => true,
        "Forests" => MagicRules.HasCurrentSubtype(state, card.Id, "Forest"),
        "Islands" => MagicRules.HasCurrentSubtype(state, card.Id, "Island"),
        "Swamps" => MagicRules.HasCurrentSubtype(state, card.Id, "Swamp"),
        "Mountains" => MagicRules.HasCurrentSubtype(state, card.Id, "Mountain"),
        "Plains" => MagicRules.HasCurrentSubtype(state, card.Id, "Plains"),
        _ => false,
    };

    // A grant printed in a Class band holds only while the Class source is at that band's level (CR 716.2).
    private static bool HoldsBand(CardInstance source, CardDefinition definition, string text) =>
        ClassEnchantment.Of(definition.OracleText) is null
        || source.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, text);

    /// <summary>Every mana ability granted to this permanent right now.</summary>
    internal static IEnumerable<ActivatedAbility> For(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || SelfAnimation.HasNoAbilities(card)) yield break;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown || !MagicRules.HasPrintedAbilities(source)) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (!definition.OracleText.Contains(" ha", StringComparison.Ordinal) || !definition.OracleText.Contains('"')) continue;
            var fields = definition.OracleText.Split('$');
            for (var index = 0; index < fields.Length; index++)
            {
                var text = fields[index].Trim();
                if (!HoldsBand(source, definition, text)) continue;
                Match match;
                // A non-mana ability granted by an Aura or Equipment (and any ability with a stat part): the attached creature's.
                if ((match = AttachedGrant().Match(text)).Success && AnyActivated(match.Groups["ability"].Value) is { } attachedGranted
                    && (!attachedGranted.IsManaAbility || match.Groups["stats"].Success || match.Groups["kw"].Success || match.Groups["kind"].Value == "Equipped"))
                {
                    // CR 301.5c / 303.4: only while attached to this creature (an Equipment on a noncreature grants nothing).
                    if (source.AttachedTo != card.Id || !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                        || match.Groups["kind"].Value == "Enchanted" && !AuraAttachment.HasLegalHost(state, source)
                        || match.Groups["kind"].Value == "Equipped" && !EquipmentAttachment.IsEquipment(definition)) continue;
                    yield return WithId(attachedGranted, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                    continue;
                }
                // Soulbond (CR 702.95): "each of those creatures has \"...\"" while the source is paired: the source and its partner.
                if (Soulbond.QuotedGrantOfField(definition.Name, text) is { } pairedText && AnyActivated(pairedText) is { IsManaAbility: false } pairedGranted
                    && (card.Id == source.Id ? Soulbond.IsPaired(state, source) : Soulbond.PartnerOf(state, source) == card.Id))
                {
                    yield return WithId(pairedGranted, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                    continue;
                }
                // Gourmand's Talent: on its controller's turn every artifact they control has the Food ability.
                if ((match = GourmandGrant().Match(text)).Success
                    && AnyActivated(match.Groups["ability"].Value, MagicCardTypes.Artifact) is { } foodGranted
                    && source.Controller == card.Controller && state.IsActivePlayer(card.Controller)
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact))
                {
                    yield return WithId(foodGranted, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                    continue;
                }
                // Rishkar: "Each creature you control with a counter on it has "{T}: Add {G}.""
                if ((match = CounterCreatureGrant().Match(text)).Success
                    && source.Controller == card.Controller
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                    && card.Counters.Any(counter => counter.Amount > 0)
                    && AnyActivated(match.Groups["ability"].Value) is { } counterGranted)
                {
                    yield return WithId(counterGranted, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                    continue;
                }
                // "Slivers you control have "{2}: ..."": every matching permanent (GroupGrant); mana grants the older lord shape reads stay there.
                if ((match = GroupGrant().Match(text)).Success && GroupOf(match) is { } group
                    && !(LordGrant().Match(text) is { Success: true } lord && Ability(TypeOf(lord.Groups["what"].Value), lord.Groups["ability"].Value) is not null))
                {
                    if (AnyActivated(match.Groups["ability"].Value, group.Type) is not { } groupGranted
                        || group.Other && source.Id == card.Id || !group.Test(state, card, source.Controller)) continue;
                    yield return WithId(groupGranted, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                    continue;
                }
                if ((match = AuraGrant().Match(text)).Success)
                {
                    if (source.AttachedTo != card.Id || !AuraAttachment.HasLegalHost(state, source)) continue;
                    // A non-mana ability granted to a noncreature host (Underworld Connections on a land):
                    // the AttachedGrant branch above is creature-only, so yield it here with its own timing.
                    if (!Receives(state, card, match.Groups["what"].Value)) continue;
                    if (AnyActivated(match.Groups["ability"].Value, TypeOf(match.Groups["what"].Value)) is { IsManaAbility: false } grantedAny)
                    {
                        yield return WithId(grantedAny, string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"));
                        continue;
                    }
                }
                else if ((match = LordGrant().Match(text)).Success)
                {
                    if (source.Controller != card.Controller) continue;
                }
                else continue;
                if (!Receives(state, card, match.Groups["what"].Value)
                    || Ability(TypeOf(match.Groups["what"].Value), match.Groups["ability"].Value) is not { } granted) continue;
                yield return new ActivatedAbility(
                    string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:granted:{index}"), granted.Name, granted.Costs, granted.Targets,
                    granted.Effects, granted.Text, granted.CanActivateOnSelf, granted.Activation, isManaAbility: true);
            }
        }
    }
}
