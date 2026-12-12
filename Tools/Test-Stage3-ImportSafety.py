#!/usr/bin/env python3
"""Focused wiring checks, including a failing Prepare-order probe in a disposable copy."""
from pathlib import Path
import tempfile

ROOT = Path(__file__).resolve().parent.parent


def check_writer(writer):
    assert writer.index('prepareAttempted=true;') < writer.index('journal.Prepare(e);'), 'Prepare attempt must be recorded before durable append'
    assert 'ImportFailurePolicy.MayCleanStage(prepareAttempted,noChangeAbandonAttempted,' in writer, 'Cleanup must require a known pre-prepare stage'
    # AddFile and shared metadata additions can synchronously trigger other extensions.
    staging = writer.index('var beforeStaging=WorkspaceNativeApprovedSnapshot.Capture(game);')
    last_add = max(writer.rindex('SaveImage(api,'), writer.rindex('.Add(v).Id'))
    assert staging < writer.index('journal.MediaStaging.Begin(') < last_add
    assert last_add < writer.index('game=api.Database.Games[gameId];',last_add) < writer.index('if (!beforeStaging.Matches(game))') < writer.index('prepareAttempted=true;')
    assert 'journal.MediaStaging.HandOff(e.OperationId);' in writer
    assert writer.index('journal.Prepare(e);') < writer.index('api.Database.Games.Update(game);') < writer.index('journal.Commit(e.OperationId);')
    assert '"Artwork not downloaded: "+omittedArtwork' in writer, 'Committed omissions must survive in History'


def main():
    def read(name):
        return (ROOT/'Source'/name).read_text(encoding='utf-8-sig')
    writer = read('CatalogEnrichmentWriter.cs')
    check_writer(writer)
    auto = read('AutomaticScanOperation.cs')
    batch = read('WorkspaceNativeConfirmedBatch.cs')
    single = read('WorkspaceNativeSingleImport.cs')
    policy = read('ImportFailurePolicy.cs')
    assert 'if (!ImportFailurePolicy.CanContinue(path,ex))' in auto
    assert 'if (ImportFailurePolicy.CanContinue(dataPath,ex))' in batch
    assert 'if (!(error is ImportItemUnavailableException)) return false;' in policy
    assert 'journal.AllEntries()).AllowsWrites;' in policy
    assert 'deadline.CancelAfter(TimeSpan.FromSeconds(25));' in policy
    for slot, method in [('cover','Cover'),('icon','Icon'),('background','Background')]:
        assert 'OptionalArtwork("'+slot+'",ct=>client.Download'+method in single
    assert 'outcome.NoChanges && outcome.HasOmissions' in auto and 'outcome.NoChanges && outcome.HasOmissions' in batch
    assert 'Writer interrupted; inspect recovery' in single
    # The same check must reject the old unsafe order, not just compile the positive case.
    with tempfile.TemporaryDirectory(prefix='smm-stage3-probe-') as tmp:
        path = Path(tmp)/'writer.cs'
        path.write_text(writer.replace('prepareAttempted=true;\n                journal.Prepare(e);',
                                      'journal.Prepare(e);\n                prepareAttempted=true;'),encoding='utf-8')
        try:
            check_writer(path.read_text(encoding='utf-8'))
        except AssertionError as ex:
            assert str(ex)=='Prepare attempt must be recorded before durable append', str(ex)
        else:
            raise AssertionError('Unsafe Prepare ordering unexpectedly passed')
    check_writer(writer)
    print('PASS: Stage 3 import failure wiring and negative Prepare-order probe; runtime unverified')


if __name__ == '__main__':
    main()
