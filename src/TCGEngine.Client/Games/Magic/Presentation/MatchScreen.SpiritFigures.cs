// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

// Magic's decorative creatures on disclosed battlefield cards; the hooks are declared in MatchScreen.CardFigures.cs.
public partial class MatchScreen
{
    private SpiritFigures3D? _spiritFigures;

    partial void CreateSpiritFigures()
    {
        _spiritFigures = new SpiritFigures3D { Name = "SpiritFigures", ProcessPriority = 30 };
        _world.AddChild(_spiritFigures);
    }

    partial void ClearSpiritFigures() => _spiritFigures?.Clear();

    partial void ReleaseSpiritFigures()
    {
        _spiritFigures?.Clear(); _spiritFigures = null;
    }

    partial void RefreshSpiritFigures() => _spiritFigures?.Apply(_view,
        _presentation == MatchPresentationProfile.Magic ? _artworkGameId : null,
        _spiritModelsEnabled, _world.Quality, _world.ReducedMotion, _cards);
}
