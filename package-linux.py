from pathlib import Path
import hashlib, json, subprocess, tarfile, tempfile

root = Path(__file__).resolve().parent
out = root / 'artifacts'
out.mkdir(exist_ok=True)
version = (root / 'VERSION').read_text().strip()
archive = out / f'GitO-{version}-linux-x64.tar.gz'
with tempfile.TemporaryDirectory() as tmp:
    files = {}
    for project, folder in [('src/SourceGit.csproj','gui'), ('cli/GitO.Cli.csproj','cli')]:
        stage = Path(tmp) / folder
        subprocess.run(['dotnet','publish',project,'-c','Release','-r','linux-x64',
                        '--self-contained','true','-p:DisableAOT=true','-p:GitORelease=true',
                        '-p:DisableUpdateDetection=true','-p:DebugType=None','-o',stage],cwd=root,check=True)
        for p in stage.rglob('*'):
            name = p.relative_to(stage).as_posix()
            if not p.is_file() or name.startswith('UnrealPlugins/'):
                continue
            if name in files and p.read_bytes()!=files[name].read_bytes():
                raise ValueError(name)
            files[name] = p
    runtime = json.loads(files['SourceGit.runtimeconfig.json'].read_text())['runtimeOptions']['includedFrameworks'][0]['version']
    packages = json.loads((root/'src/obj/project.assets.json').read_text())['packageFolders']
    pack = next(p for base in packages if (p:=Path(base)/'microsoft.netcore.app.runtime.linux-x64'/runtime).is_dir())
    for name in ['LICENSE.TXT','THIRD-PARTY-NOTICES.TXT']:
        files['DOTNET-'+name] = pack/name
    files['GitO'] = files.pop('SourceGit')
    files['README-TR.md'] = root/'LINUX.md'
    with tarfile.open(archive,'w:gz',compresslevel=5) as tar:
        for name,p in sorted(files.items()):
            info = tar.gettarinfo(str(p),'GitO/'+name)
            info.mode = 0o755 if name in ('GitO','gito-cli','createdump') else 0o644
            with p.open('rb') as f:
                tar.addfile(info,f)
    with tarfile.open(archive) as tar:
        for name in ['GitO','gito-cli','libSkiaSharp.so','libHarfBuzzSharp.so','libonigwrap.so','libcoreclr.so']:
            info = tar.getmember('GitO/'+name)
            header = tar.extractfile(info).read(20)
            assert header[:5]==b'\x7fELF\x02' and header[18:]==b'\x3e\x00', name
            assert name.endswith('.so') or info.mode==0o755
        for info in tar:
            assert tar.extractfile(info).read()==files[info.name[5:]].read_bytes()
archive.with_suffix('.gz.sha256').write_text(hashlib.sha256(archive.read_bytes()).hexdigest()+'  '+archive.name+'\n',encoding='ascii')
print(archive, len(files))
