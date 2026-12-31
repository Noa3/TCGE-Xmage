// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The verdicts of a match's own domain: which definitions it admits, each judged when the match first asks.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not all of them before the first card.</b> The catalogue holds 65,000 printings, two decks name about forty of
/// them, and judging and copying the rest was most of the time a match took to start. What the decks hold and can bring in
/// is judged before the match exists, as ever; a printing neither deck can reach is judged if a snapshot or an effect
/// names it.
/// </para>
/// <para>
/// <b>Why the moment does not matter.</b> The audit reads the tables this domain copied when it was taken and nothing
/// behind them (<see cref="WithoutSharedPool"/>), so a later registration on the shared pool does not reach it and the
/// verdict is the one the match would have been given at its start. The definitions themselves are the exception, because
/// until <see cref="Certify"/> copies one it still holds the lists it was registered with. The importer made an imported
/// definition's lists; one a caller registered is therefore judged and copied at admission
/// (<see cref="ClosedDomainAdmission"/>).
/// </para>
/// </remarks>
public sealed partial class MagicCardPool
{
    /// <summary>Why this domain refuses a definition, or null when it admits it. Without one only explicit entries count.</summary>
    private Func<CardDefinition, string?>? _audit;

    /// <summary>Set when the match exists: from then on a verdict adds an entry and replaces no definition.</summary>
    private bool _started;

    private readonly object _verdicts = new();

    /// <summary>Whether this is the definition the catalogue import built, and not one a caller registered over it.</summary>
    internal bool IsAsImported(CardDefinition definition) =>
        _semantics.TryGetValue(definition.Id, out var record) && ReferenceEquals(record.Definition, definition);

    /// <summary>Names the audit this domain judges its definitions with. It must not ask for a verdict itself.</summary>
    internal void JudgeWith(Func<MagicCardPool, CardDefinition, string?> audit)
    {
        var own = WithoutSharedPool();
        _audit = definition => audit(own, definition);
    }

    /// <summary>Closes the admission. A verdict given later leaves the definitions the match was started with in place.</summary>
    internal void StartMatch() => _started = true;

    /// <summary>Judges a definition anew, whatever was entered for it before.</summary>
    internal void JudgeAnew(string definitionId)
    {
        lock (_verdicts)
        {
            _certified.Remove(definitionId);
            _refusals.Remove(definitionId);
            Judge(definitionId);
        }
    }

    /// <summary>Judges many definitions at once, on several threads when they are many.</summary>
    internal void JudgeAll(IEnumerable<string> definitionIds)
    {
        if (_audit is not { } audit)
            return;

        lock (_verdicts)
        {
            var open = definitionIds.Distinct(StringComparer.Ordinal).Where(id => !IsJudged(id) && _definitions.ContainsKey(id))
                .Select(id => _definitions[id]).ToArray();
            // Every audit is done before the first verdict is entered, because entering one replaces a definition the others read.
            var reasons = OrderedWork.Run(open.Length, index => audit(open[index])).ToArray();
            for (var index = 0; index < open.Length; index++)
                Enter(open[index], reasons[index]);
        }
    }

    /// <summary>This domain's own tables, shared with it, and no shared pool behind them to answer for what they lack.</summary>
    private MagicCardPool WithoutSharedPool()
    {
        var own = (MagicCardPool)MemberwiseClone();
        own._inherited = null;
        return own;
    }

    /// <summary>Hook of <see cref="CreateOwnedDomain"/>: what the import could not offer of a card, which the audit asks for.</summary>
    private void CopyImportGapsTo(MagicCardPool domain)
    {
        domain._importedTriggeredCards.UnionWith(_importedTriggeredCards);
        domain._incompleteImportedTriggerText.UnionWith(_incompleteImportedTriggerText);
        domain._incompleteImportedFearText.UnionWith(_incompleteImportedFearText);
        domain._incompleteImportedIntimidateText.UnionWith(_incompleteImportedIntimidateText);
        domain._incompleteImportedEvasionText.UnionWith(_incompleteImportedEvasionText);
        foreach (var pair in _prepareSpells)
            domain._prepareSpells[pair.Key] = pair.Value;
    }

    private bool IsJudged(string definitionId) => _certified.Contains(definitionId) || _refusals.ContainsKey(definitionId);

    private void Judge(string definitionId)
    {
        if (_audit is { } audit && !IsJudged(definitionId) && _definitions.TryGetValue(definitionId, out var definition))
            Enter(definition, audit(definition));
    }

    private void Enter(CardDefinition definition, string? reason)
    {
        if (reason is null)
        {
            Admit(definition);
            return;
        }

        // The other face of an admitted double-faced card is part of the same physical card (CR 712), although that face
        // alone is refused. Certifying the front certifies it.
        if (FrontFaceOf(definition) is { } front && front.Id != definition.Id)
            Judge(front.Id);
        if (!_certified.Contains(definition.Id))
            _refusals[definition.Id] = reason;
    }

    private void Admit(CardDefinition definition)
    {
        if (!_started)
        {
            Certify(definition.Id);
            return;
        }

        foreach (var id in new[] { definition.Id, (PlayableLandBackOf(definition) ?? PlayableTransformBackOf(definition))?.Id })
        {
            if (id is null)
                continue;
            _certified.Add(id);
            _refusals.Remove(id);
        }
    }
}
