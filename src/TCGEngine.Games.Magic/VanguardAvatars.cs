// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The card definitions of the implemented vanguard cards, as the match's card registry holds them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not deck cards.</b> A vanguard card is a nontraditional card that starts the game in the command zone
/// and never leaves it (CR 313.2, 408.3, 902.3). Its definition is therefore registered the way the token
/// definitions are (<see cref="MagicCardPool.RegisterRuntimeToken"/>): loaded into each match's registry and
/// certified with the match's domain, but never offered by a deck lookup, a catalogue search or the deck
/// workshop, so no deck can name one. The definition is not a token: the card in the command zone is a
/// normal card instance (<see cref="CardInstance.IsToken"/> false), owned and controlled by its player
/// (CR 902.6).
/// </para>
/// <para>
/// <b>Registered at admission</b> (<see cref="ClosedDomainAdmission.Certify"/>), so every admitted match -
/// a room, a direct engine, a replay, a rollback's rebuilt rules - holds the same definitions, and a
/// snapshot that carries an avatar restores against a domain that certified it. The tokens the avatars'
/// abilities create are registered with them.
/// </para>
/// <para>
/// <b>Abilities.</b> Momir Vig's ability is written for it (<see cref="MomirVigAbility"/>). Every other avatar's
/// triggered and activated abilities are read from its Oracle text by the module's own card reader
/// (<see cref="OracleInterpreter.Read"/>), the reader every catalogue card goes through, and its static sentences are
/// <see cref="VanguardStatics"/>. Construction refuses an avatar unless every printed sentence is one of those and
/// every triggered ability is one the module certifies for automatic placement
/// (<see cref="MagicRules.SupportsAutomaticTrigger"/>) - so an avatar on the list runs the program a permanent
/// printing the same sentence runs, from the command zone (CR 902.7).
/// </para>
/// </remarks>
internal static class VanguardAvatars
{
    /// <summary>The definition id prefix; the rest is the card name in lower case with dashes.</summary>
    internal const string IdPrefix = "vanguard/";

    private static readonly Lazy<IReadOnlyList<CardDefinition>> Built = new(() =>
        VanguardImplementation.Names.Select(Build).ToArray());

    private static readonly Lazy<IReadOnlyList<CardDefinition>> TokenDefinitions = new(() =>
        Definitions.SelectMany(TokensOf).GroupBy(token => token.Id, StringComparer.Ordinal).Select(group => group.First()).ToArray());

    /// <summary>The definitions of the implemented avatars, in catalogue order.</summary>
    internal static IReadOnlyList<CardDefinition> Definitions => Built.Value;

    /// <summary>Puts every implemented avatar, and every token its abilities create, into a match's domain (see the class remarks).</summary>
    internal static void Register(MagicCardPool domain)
    {
        ArgumentNullException.ThrowIfNull(domain);
        foreach (var definition in Definitions)
            domain.RegisterRuntimeToken(definition);
        foreach (var token in TokenDefinitions.Value)
            domain.RegisterRuntimeToken(token);
    }

    /// <summary>The definition id of a vanguard card name: <c>vanguard/momir-vig-simic-visionary-avatar</c>.</summary>
    internal static string DefinitionIdOf(string name)
    {
        var slug = new System.Text.StringBuilder(name.Length);
        foreach (var character in name.ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(character))
                slug.Append(character);
            else if (slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }
        return IdPrefix + slug.ToString().TrimEnd('-');
    }

    /// <summary>The implemented avatar definition for this name.</summary>
    internal static CardDefinition DefinitionOf(string name) =>
        Definitions.FirstOrDefault(definition => definition.Name == name)
        ?? throw new InvalidOperationException($"The vanguard card '{name}' is not implemented.");

    /// <summary>Whether a definition is a vanguard card (CR 313.1).</summary>
    internal static bool IsVanguard(CardDefinition definition) =>
        definition.Id.StartsWith(IdPrefix, StringComparison.Ordinal) && definition.HasType(MagicVanguard.VanguardType);

    /// <summary>
    /// Whether this card is a vanguard card in a command zone, whose abilities function there (CR 902.7, 113.6p). A
    /// cheap test by definition id, for the hot paths that walk the cards (triggers, statics).
    /// </summary>
    internal static bool FunctionsFromCommandZone(CardInstance card) =>
        card.Zone.Kind == ZoneKind.CommandZone && card.DefinitionId.StartsWith(IdPrefix, StringComparison.Ordinal);

    /// <summary>Every vanguard card in a command zone, in seat order - none in a game without Vanguard.</summary>
    internal static IEnumerable<CardInstance> InCommandZones(MatchState state)
    {
        foreach (var player in state.Players)
        {
            if (!state.TryGetZone(ZoneId.Of(ZoneKind.CommandZone, player.Id), out var zone) || zone.Order.Count == 0) continue;
            foreach (var id in zone.Order)
                if (state.Cards.TryGet(id) is { } card && FunctionsFromCommandZone(card))
                    yield return card;
        }
    }

    /// <summary>The printed card behind a vanguard definition, from the catalogue.</summary>
    internal static VanguardCard PrintedOf(CardDefinition definition) =>
        VanguardCatalogue.Find(definition.Name)
        ?? throw new InvalidOperationException($"Vanguard card {definition.Name} is not in the Vanguard catalogue.");

    /// <summary>The Oracle text as the module's readers expect it: one ability per <c>$</c>-separated field.</summary>
    internal static string PackedText(VanguardCard printed) => printed.OracleText.Replace("\n", XmageCardText.AbilitySeparator);

    private static CardDefinition Build(string name)
    {
        var printed = VanguardCatalogue.Find(name)
            ?? throw new InvalidOperationException($"Implemented vanguard {name} is not in the Vanguard catalogue.");
        var id = DefinitionIdOf(name);
        // The program per card, next to the list that says the card is implemented. A new avatar is an entry in
        // VanguardImplementation (and its static sentences in VanguardStatics), never a data field.
        IReadOnlyList<ICardAbility> abilities = name == VanguardImplementation.MomirVig
            ? [MomirVigAbility.Create(id, printed.OracleText)]
            : ReadAbilities(printed, id);
        var text = name == VanguardImplementation.MomirVig ? printed.OracleText : PackedText(printed);
        var definition = new CardDefinition
        {
            Id = id,
            Name = printed.Name,
            OracleText = text,
            RulesText = text,
            Types = [MagicVanguard.VanguardType],
            Tags = ["vanguard"],
            Abilities = abilities,
            ManaValue = 0,
            PrintedManaCost = string.Empty,
            SetCode = printed.Set,
            CollectorNumber = printed.CollectorNumber,
            RulesVersion = VanguardCatalogue.DataVersion,
            Extra = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["vanguard"] = JsonSerializer.SerializeToElement("true"),
                ["handModifier"] = JsonSerializer.SerializeToElement(printed.HandModifier),
                ["lifeModifier"] = JsonSerializer.SerializeToElement(printed.LifeModifier),
            },
        };
        // The triggered abilities run through the module's automatic trigger placement; one it does not certify would wait
        // and never be put on the stack, so it is refused here rather than shipped.
        foreach (var triggered in abilities.OfType<TriggeredAbility>())
            if (!MagicRules.SupportsAutomaticTrigger(definition, triggered))
                throw new InvalidOperationException($"The vanguard card '{name}' has a triggered ability the rules do not certify: {triggered.Text}");
        return definition;
    }

    /// <summary>
    /// The triggered and activated abilities of an avatar, read by the module's card reader from its Oracle text, with
    /// ids under the avatar's definition id. Refuses an avatar with a printed sentence that is neither read here nor a
    /// static sentence of <see cref="VanguardStatics"/>.
    /// </summary>
    private static IReadOnlyList<ICardAbility> ReadAbilities(VanguardCard printed, string definitionId)
    {
        var reader = new XmageCard { Name = printed.Name, Types = [MagicVanguard.VanguardType], OracleText = PackedText(printed) };
        var read = OracleInterpreter.Read(reader);
        var abilities = new List<ICardAbility>();
        foreach (var ability in read.Abilities)
        {
            switch (ability)
            {
                case TriggeredAbility triggered:
                    abilities.Add(new TriggeredAbility(Rebind(triggered.Id, reader.Id, definitionId), triggered.Name, triggered.Trigger,
                        triggered.Costs, triggered.Targets, triggered.Effects, triggered.Text, triggered.Conditions,
                        triggered.NeedsOnBattlefield, triggered.Step));
                    break;
                case ActivatedAbility activated:
                    abilities.Add(new ActivatedAbility(Rebind(activated.Id, reader.Id, definitionId), activated.Name, activated.Costs,
                        activated.Targets, activated.Effects, activated.Text, activated.CanActivateOnSelf, activated.Activation,
                        activated.IsManaAbility));
                    break;
                // The reader's keyword-static marker: the static itself is a VanguardStatics program.
            }
        }

        var statics = VanguardStatics.LinesOf(printed.Name).Select(line => line.Text).ToHashSet(StringComparer.Ordinal);
        foreach (var line in printed.OracleText.Split('\n'))
        {
            var covered = statics.Contains(line) ? 1 : 0;
            covered += abilities.Count(ability => ability.Text == line);
            if (covered != 1)
                throw new InvalidOperationException(
                    $"The vanguard card '{printed.Name}' prints a sentence the rules do not run exactly once: {line}");
        }
        if (abilities.Count + statics.Count != printed.OracleText.Split('\n').Length)
            throw new InvalidOperationException($"The vanguard card '{printed.Name}' reads to more abilities than it prints.");
        return abilities;
    }

    private static string Rebind(string id, string readerId, string definitionId) =>
        id.StartsWith(readerId + ":", StringComparison.Ordinal)
            ? definitionId + id[readerId.Length..]
            : throw new InvalidOperationException($"The reader named an ability '{id}' outside its card '{readerId}'.");

    /// <summary>The tokens an avatar's abilities create (CR 111.2), as the reader named them while reading its text.</summary>
    private static IEnumerable<CardDefinition> TokensOf(CardDefinition avatar)
    {
        foreach (var ability in avatar.Abilities)
        {
            var effects = ability switch
            {
                TriggeredAbility triggered => triggered.Effects,
                ActivatedAbility activated => activated.Effects,
                _ => [],
            };
            foreach (var effect in effects.SelectMany(effect => NestedEffects.Deep(effect)))
            {
                if (effect is not CreateTokenEffect create) continue;
                yield return TokenDefinitionReader.Seen.TryGetValue(create.TokenDefinitionId, out var spec)
                    ? TokenRegistry.DefinitionOf(spec)
                    : throw new InvalidOperationException($"The vanguard card '{avatar.Name}' creates the unknown token '{create.TokenDefinitionId}'.");
            }
        }
    }
}
