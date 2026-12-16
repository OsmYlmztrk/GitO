from lab import *
import shutil
def git(*args,cwd=root,ok=(0,)):
    r=sp.run(['git',*args],cwd=cwd,capture_output=True,text=True)
    if r.returncode not in ok: raise RuntimeError((args,r.stderr,r.stdout))
    return r.stdout
def configure(cwd):
    for key,val in [('user.name','GitO Lab'),('user.email','lab@example.invalid'),('commit.gpgsign','false'),('rerere.enabled','false')]:
        git('config','--local',key,val,cwd=cwd)
    git('lfs','install','--local',cwd=cwd)
def commit(msg):
    git('add','--','Content','Config','.gitignore','.gitattributes',project.name)
    git('commit','-m',msg)
def apply(side):
    src=ev/(side.lower())
    for p in fix.glob('*_Base.uasset'):
        name=p.stem[:-5]
        path=fix/(name+'_'+side+'.uasset') if side in ('Base','Ours','Theirs') else ev/(name+'_'+side)/(name+'.uasset')
        shutil.copyfile(path,root/'Content/GBMFixtures'/ (name+'.uasset'))
if __name__=='__main__':
    assert not (root/'.git').exists()
    cfg=root/'Config/DefaultEngine.ini'
    cfg.write_text(cfg.read_text().replace('/Engine/Maps/Entry','/Game/Maps/MergeLab'))
    (root/'.gitignore').write_text('Binaries/\nDerivedDataCache/\nIntermediate/\nSaved/\nEvidence/\n.vs/\n*.sln\n')
    (root/'.gitattributes').write_text('*.uasset filter=lfs diff=lfs merge=lfs -text\n*.umap filter=lfs diff=lfs merge=lfs -text\n')
    git('init','-b','base')
    configure(root)
    commit('Base | MergeLab level and eight UE 5.8 assets')
    for side in ('Ours','Theirs'):
        git('switch','-c',side.lower(),'base')
        apply(side)
        commit(side+' | Independent changes across all eight assets')
    git('switch','-c','demo','ours')
    print(git('lfs','ls-files'))
    live=root.parent/'GitOLiveConflict'
    git('clone','--no-hardlinks',str(root),str(live))
    configure(live)
    git('merge','origin/theirs',cwd=live,ok=(1,))
    print(git('status','--short',cwd=live))
    print(git('ls-files','-u',cwd=live).count('\n'))
