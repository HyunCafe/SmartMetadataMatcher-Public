#!/usr/bin/env python3
"""Verify that both batch entry points actually use the bounded replay readers."""
from pathlib import Path
ROOT=Path(__file__).resolve().parent.parent

def check(single,auto,batch):
    assert 'Journal=new EnrichmentJournal(dataPath,true);' in single
    assert 'Cache=new CatalogScanCache(dataPath,true);' in single
    assert 'String.Equals(persistence.DataPath,dataPath,StringComparison.Ordinal)' in single
    assert 'var journal = persistence == null ? new EnrichmentJournal(dataPath) : persistence.Journal;' in single
    assert 'var cache = persistence == null ? new CatalogScanCache(dataPath) : persistence.Cache;' in single
    assert single.index('cache.Load();') < single.index('review.EnsureSaved(cache,current);') < single.index('WorkspaceImportCoordinator.ApplyOne(')
    assert 'token,true,sharedClient,prepared,true,persistence);' in single
    assert 'token,false,sharedClient,prepared,true,persistence);' in single
    assert auto.count('new WorkspaceNativeSingleImport.BatchPersistence(path)')==1
    assert auto.index('new WorkspaceNativeSingleImport.BatchPersistence(path)') < auto.index('foreach (var id in page)')
    assert 'var journal=persistence.Journal;' in auto
    assert 'token,strict,client,exact,false,persistence);' in auto
    assert batch.count('new WorkspaceNativeSingleImport.BatchPersistence(dataPath)')==1
    assert batch.index('new WorkspaceNativeSingleImport.BatchPersistence(dataPath)') < batch.index('foreach (var entry in entries)')
    assert batch.count('clientId,clientSecret,cancellation,client,record,persistence)')==2, 'Both confirmed-batch routes must share persistence'

single,auto,batch=((ROOT/'Source'/name).read_text(encoding='utf-8-sig') for name in
    ('WorkspaceNativeSingleImport.cs','AutomaticScanOperation.cs','WorkspaceNativeConfirmedBatch.cs'))
check(single,auto,batch)
try:
    check(single,auto,batch.replace('client,record,persistence)','client,record)',1))
except AssertionError as error:
    assert str(error)=='Both confirmed-batch routes must share persistence',str(error)
else:
    raise AssertionError('Disconnected batch route passed')
print('PASS: production batch persistence wiring and negative disconnected-route probe; Playnite runtime unverified')
