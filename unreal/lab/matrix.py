from lab import *
def case(name,mode,plugin=local,extra=(),sides=('Base','Ours','Theirs')):
    tag=('bundle_' if plugin==bundle else '')+name+'_'+mode
    folder=ev/tag
    folder.mkdir(exist_ok=False)
    out=folder/(name+'.uasset')
    args=['-'+key+'='+str(fix/(name+'_'+side+'.uasset')) for key,side in zip(('Base','Ours','Theirs'),sides)]
    if mode in ('ours','theirs'): args+=['-Prefer='+mode]
    run(tag,*args,'-Output='+str(out),'-Report='+str(folder/'report.json'),'-PackageName=/Game/GBMFixtures/'+name,*extra,plugin=plugin,command='GitBlueprintMerge')
if __name__=='__main__':
    names=[p.stem[:-5] for p in sorted(fix.glob('*_Base.uasset'))]
    assert len(names)==8
    for mode in ('analysis','theirs','ours'):
        for name in names: case(name,mode)
    for name in names: case(name,'theirs',bundle)
    run('copy','-CopyCheck','-Ours='+str(fix/'BP_Fixture_Ours.uasset'),'-Theirs='+str(fix/'BP_Fixture_Theirs.uasset'))
    case('BP_Fixture','clean',sides=('Base','Base','Theirs'))
    for p in sorted(ev.glob('*_theirs/*.uasset')):
        if not p.parent.name.startswith('bundle'): run('dump_'+p.stem,'-Dump='+str(p))
