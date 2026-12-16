from pathlib import Path
import subprocess as sp,os,time,json,sys
root=Path('C:/UnrealTest/GitOMergeLab')
project=root/'GitOMergeLab.uproject'
ev=root/'Evidence'
fix=ev/'fixtures'
engine=Path('C:/Program Files/Epic Games/UE_5.8/Engine/Binaries/Win64')
local=Path(os.environ['APPDATA'])/'MyGitGUI/UnrealPlugins/5.8/GitBlueprintMerge/GitBlueprintMerge.uplugin'
bundle=Path('C:/gito-aot/unreal/prebuilt/5.8/GitBlueprintMerge/GitBlueprintMerge.uplugin')
def run(label,*args,plugin=local,command='GitBlueprintMergeTestCase'):
    start=time.monotonic()
    cmd=[engine/'UnrealEditor-Cmd.exe',project,'-run='+command,'-PLUGIN='+str(plugin),'-EnablePlugins=GitBlueprintMerge',*args,'-unattended','-nullrhi','-nosplash','-nopause','-NoSound','-NoP4','-NoCrashDialog','-abslog='+str(ev/(label+'.log'))]
    try: code=sp.run(cmd,timeout=180,creationflags=sp.CREATE_NO_WINDOW).returncode
    except sp.TimeoutExpired: code='timeout'
    row=[label,code,round(time.monotonic()-start,2)]
    print(*row,flush=True)
    with (ev/'runs.jsonl').open('a') as f: print(json.dumps(row),file=f)
    return code
if __name__=='__main__':
    for kind in ('DataFixtures','BlueprintFixture','WidgetFixture','AnimFixture'):
        run(kind,'-'+kind,'-OutDir='+str(fix))
