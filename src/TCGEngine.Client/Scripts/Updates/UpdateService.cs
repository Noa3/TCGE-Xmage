// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Updates;

/// <summary>How a new version gets onto this device.</summary>
public enum UpdateWay
{
    /// <summary>The game replaces its own folder.</summary>
    Replace,
    /// <summary>The system's installer takes the file and asks the player.</summary>
    Installer,
    /// <summary>The player downloads it from the page: this system or this folder does not let the game do it.</summary>
    Page,
}

public enum UpdatePhase { Unknown, Asking, Newest, Offered, Loading, Preparing, Ready, Failed }

public sealed record UpdateStatus(UpdatePhase Phase, UpdateManifest? Offer = null, long Done = 0, long Total = 0, UpdateProblem Problem = UpdateProblem.None)
{
    /// <summary>Whether something newer than this game is known, whatever happens to it at the moment.</summary>
    public bool HasOffer => Offer is not null;
}

/// <summary>Looks for a newer version, fetches it and makes it ready. It never starts anything by itself. Godot-free.</summary>
public sealed class UpdateService(UpdateSource source, Version own, string platform, UpdateWay way, string downloads, UpdateFolder? folder, UpdateDownload? web = null) : IDisposable
{
    private readonly (UpdateDownload Line, bool Mine) _web = web is null ? (new UpdateDownload(), true) : (web, false);
    private readonly object _gate = new();
    private CancellationTokenSource? _work;
    private volatile UpdateStatus _status = new(UpdatePhase.Unknown);

    public UpdateStatus Status => _status;
    public Version Own { get; } = own;
    public UpdateWay Way { get; } = way;
    public UpdateFolder? Folder { get; } = folder;
    public Uri Page { get; } = source.Page;
    /// <summary>The fetched package, once the phase is <see cref="UpdatePhase.Ready"/>.</summary>
    public string? File { get; private set; }

    /// <summary>What this device would fetch.</summary>
    public UpdatePackage? Package => _status.Offer?.For(platform);

    /// <summary>Asks for the newest version unless something is under way already.</summary>
    public Task CheckAsync()
    {
        CancellationToken cancel;
        lock (_gate)
        {
            if (_work is not null || _status.Phase == UpdatePhase.Ready) return Task.CompletedTask;
            cancel = (_work = new CancellationTokenSource()).Token; _status = _status with { Phase = UpdatePhase.Asking, Problem = UpdateProblem.None };
        }
        return Task.Run(async () =>
        {
            var known = _status.Offer; UpdateStatus next;
            try
            {
                var latest = await _web.Line.LatestAsync(source, cancel).ConfigureAwait(false);
                // Only ever forward: an older signed list, played back by somebody, offers nothing.
                next = latest is not null && latest.Version > Own && latest.For(platform) is not null ? new UpdateStatus(UpdatePhase.Offered, latest) : new UpdateStatus(UpdatePhase.Newest);
            }
            catch (UpdateException ex) { next = new UpdateStatus(UpdatePhase.Failed, known, Problem: ex.Problem); }
            catch (OperationCanceledException) { next = new UpdateStatus(known is null ? UpdatePhase.Unknown : UpdatePhase.Offered, known); }
            Done(next);
        });
    }

    /// <summary>Fetches the offered version and makes it ready.</summary>
    public Task LoadAsync()
    {
        CancellationToken cancel; UpdateManifest offer; UpdatePackage package;
        lock (_gate)
        {
            if (_work is not null || Way == UpdateWay.Page || _status.Offer is not { } known || known.For(platform) is not { } wanted) return Task.CompletedTask;
            (offer, package) = (known, wanted); cancel = (_work = new CancellationTokenSource()).Token;
            _status = new UpdateStatus(UpdatePhase.Loading, offer, 0, package.Bytes);
        }
        return Task.Run(async () =>
        {
            UpdateStatus next;
            try
            {
                var file = await _web.Line.FetchAsync(source.FileOf(offer.Version, package.Name), package, downloads,
                    done => _status = new UpdateStatus(UpdatePhase.Loading, offer, done, package.Bytes), cancel).ConfigureAwait(false);
                if (Way == UpdateWay.Replace)
                {
                    var total = package.Unpacked * 2; _status = new UpdateStatus(UpdatePhase.Preparing, offer, 0, total);
                    Folder!.Prepare(file, package.Unpacked, done => _status = new UpdateStatus(UpdatePhase.Preparing, offer, done, total), cancel);
                }
                File = file; next = new UpdateStatus(UpdatePhase.Ready, offer);
            }
            catch (UpdateException ex) { next = new UpdateStatus(UpdatePhase.Failed, offer, Problem: ex.Problem); }
            catch (OperationCanceledException) { next = new UpdateStatus(UpdatePhase.Offered, offer); }
            Done(next);
        });
    }

    private void Done(UpdateStatus next)
    {
        lock (_gate) { _work?.Dispose(); _work = null; _status = next; }
    }

    /// <summary>What the last step (starting the new version, the system's installer) reported.</summary>
    public void Failed(UpdateProblem problem) => _status = new UpdateStatus(UpdatePhase.Failed, _status.Offer, Problem: problem);

    /// <summary>Stops a download. What has arrived stays and is continued the next time.</summary>
    public void Cancel() { lock (_gate) _work?.Cancel(); }

    public void Dispose() { Cancel(); if (_web.Mine) _web.Line.Dispose(); }
}
