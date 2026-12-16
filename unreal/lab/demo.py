from branches import *
assert git('branch','--show-current').strip()=='demo' and not git('status','--porcelain')
git('merge','theirs',ok=(1,))
assert git('ls-files','-u').count('\n')==24
apply('theirs')
shutil.copyfile(ev/'LiveResult.uasset',root/'Content/GBMFixtures/BP_Fixture.uasset')
commit('Demo | Mixed interactive BP choices and seven commandlet results')
print(git('lfs','fsck'))
print(git('status','--short'))
cmd=[engine/'UnrealEditor-Cmd.exe',project,'/Game/Maps/MergeLab','-game','-nullrhi','-nosound','-unattended','-nopause','-nosplash','-ExecCmds=quit','-abslog='+str(ev/'game.log')]
print('game',sp.run(cmd,timeout=90,creationflags=sp.CREATE_NO_WINDOW).returncode)
