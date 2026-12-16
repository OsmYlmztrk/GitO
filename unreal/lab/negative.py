from matrix import *
case('BP_Fixture','partial',extra=['-Choices='+str(ev/'one.json')]) if (ev/'one.json').exists() else None
for label,bad in [('level',root/'Content/Maps/MergeLab.umap'),('pointer',next((ev/'Client/data/UnrealBackups').glob('*/BP_Fixture.uasset')))]:
    out=ev/(label+'.uasset')
    run('negative_'+label,'-Base='+str(bad),'-Ours='+str(bad),'-Theirs='+str(bad),'-Report='+str(ev/(label+'.json')),'-Output='+str(out),command='GitBlueprintMerge')
    print(label,'output',out.exists())
