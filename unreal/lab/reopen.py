from lab import *
for pattern,prefix in [('bundle_*_theirs/*.uasset','pack_'),('*_ours/*.uasset','ours_')]:
    for p in sorted(ev.glob(pattern)):
        run(prefix+p.stem,'-Dump='+str(p))
