"""Build both Windows downloads from the repository. Run with --help for options."""
import argparse
from hashlib import sha256
import os
from pathlib import Path
from subprocess import run
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZIP_DEFLATED
import re
import shutil

ROOT = Path(__file__).resolve().parent.parent
CSC = Path(os.environ['WINDIR']) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
VPLUG = ('MadMultiEdit', 'QuickReplace', 'QuickNest', 'BezierMotionPath',
         'QuickRotoCommand', 'OtmHelperTimeline')
AUDIO = {'reaper_madfades': 'reaper_madfades.c', 'reaper_msstclock': 'msstclock.c'}
START = 'REAPER/Scripts/MAD/MSST_Local/MSST-Start.exe'
BINS = [START, 'VEGAS/VP22/check.txt']
BINS += ['REAPER/UserPlugins/'+k+'.dll' for k in AUDIO]
BINS += ['VEGAS/VP22/'+k+'.dll' for k in VPLUG]


def build(d, args):
    for k in BINS:
        (d/k).parent.mkdir(parents=True, exist_ok=True)
    for label, source in AUDIO.items():
        run([args.zig,'cc','-target','x86_64-windows-gnu','-O2','-shared','-s',
             ROOT/'REAPER/Source'/source,'-luser32','-lgdi32','-o',
             d/'REAPER/UserPlugins'/(label+'.dll')], check=True, cwd=d)
    run([CSC,'/nologo','/target:winexe','/codepage:65001','/optimize+',
         '/out:'+str(d/START),ROOT/'REAPER/Source/MSST-Start.cs'],check=True)
    vp = d/'VEGAS'
    shutil.copytree(ROOT/'VEGAS/NAudio',vp/'NAudio')
    shutil.copytree(ROOT/'VEGAS/Source',vp/'Source')
    shutil.copyfile(ROOT/'VEGAS/Build.ps1',vp/'Build.ps1')
    run([shutil.which('pwsh') or 'powershell.exe','-NoProfile','-File',vp/'Build.ps1','-VegasDir',args.vegas],check=True)
    folder, = vp.glob('Build-*')
    for name in BINS:
        if name.startswith('VEGAS/'):
            shutil.copyfile(folder/Path(name).name,d/name)
    return d


def main():
    p=argparse.ArgumentParser()
    p.add_argument('--built',type=Path,help='Reuse compiled files from a matching extracted MAD-Release directory')
    p.add_argument('--zig',default='zig')
    p.add_argument('--vegas',default=r'C:\Program Files\VEGAS\VEGAS Pro 22.0')
    p.add_argument('--out',type=Path,default=ROOT.parent/'GitHub-Release')
    args=p.parse_args()
    version=(ROOT/'VERSION').read_text('utf-8-sig').strip()
    if not re.fullmatch(r'v\d+\.\d+\.\d+(?:-[a-z0-9.]+)?',version):
        raise ValueError('Invalid release version in VERSION')
    if version not in (ROOT/'README.md').read_text('utf-8'):
        raise ValueError('The download section in README.md must include the release version')
    extra=[ROOT/'Installer/Resources.cs',ROOT/'Installer/Download.cs',ROOT/'Installer/MediaTools.cs',ROOT/'VEGAS/Source/OtmHelperTimeline/DeskArchive.cs']
    with TemporaryDirectory(prefix='MAD-build-') as temp:
        tmp=Path(temp)
        built=args.built or build(tmp,args)
        if 'Target API 22.0.0.250' not in (built/'VEGAS/VP22/check.txt').read_text('utf-8-sig'):
            raise ValueError('Release requires VEGAS 22 Build 250 binaries')
        paths=(ROOT/'Installer/files.txt').read_text('utf-8-sig').splitlines()
        files={name:(ROOT/name).read_bytes() for name in paths if name}
        files.update({name:(built/name).read_bytes() for name in BINS})
        media=tmp/'MAD-Media.exe'
        run([CSC,'/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',
             '/r:System.IO.Compression.dll','/out:'+str(media),ROOT/'Installer/MediaTools.cs'],check=True)
        for path in ('VEGAS/Tools/','REAPER/Scripts/MAD/MSST_Local/'):
            files[path+media.name]=media.read_bytes()
        actions=(ROOT/'Installer/actions.txt').read_bytes()
        for line in actions.decode('utf-8-sig').splitlines():
            if 'REAPER/Scripts/'+line[line.index('MAD/'):].rstrip('"') not in files:
                raise ValueError(line)
        payload=tmp/'payload.zip'
        with ZipFile(payload,'w',ZIP_DEFLATED,compresslevel=9) as z:
            for name,data in files.items():
                z.writestr(name,data)
            z.writestr('actions.txt',actions)
        exe=tmp/('MAD-Tools-Setup-'+version+'.exe')
        run([CSC,'/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',
             '/r:System.IO.Compression.dll','/resource:'+str(payload)+',payload.zip',
             '/main:MadSetup.Window','/out:'+str(exe),ROOT/'Installer/Setup.cs',*extra],check=True)
        bundle=tmp/('MAD-Tools-'+version+'-win-x64.zip')
        with ZipFile(bundle,'w',ZIP_DEFLATED,compresslevel=9) as z:
            for name,data in files.items():
                z.writestr('MAD-Release/'+name,data)
            z.write(exe,'MAD-Release/'+exe.name)
        with ZipFile(bundle) as z:
            if z.testzip() or z.read('MAD-Release/'+exe.name)!=exe.read_bytes():
                raise ValueError('Archive validation failed')
        args.out.mkdir(exist_ok=True,parents=True)
        # A small, independently installable build for testing older VEGAS hosts.
        motion=tmp/('MotionPath-Setup-'+version+'.exe')
        track=tmp/'motion.zip'
        with ZipFile(track,'w',ZIP_DEFLATED,compresslevel=9) as z:
            for name,data in files.items():
                if name.startswith('VEGAS/Source/MotionPath/') or name=='VEGAS/Tools/MAD-Media.exe':
                    z.writestr(name,data)
        run([CSC,'/nologo','/target:winexe','/platform:x64','/codepage:65001','/optimize+',
             '/r:System.IO.Compression.dll','/resource:'+str(track)+',payload.zip',
             '/main:MadSetup.MotionWindow','/out:'+str(motion),ROOT/'Installer/Setup.cs',
             ROOT/'Installer/MotionSetup.cs',*extra],check=True)
        checks=[]
        for f in (bundle,exe,motion):
            shutil.copyfile(f,args.out/f.name)
            checks.append(sha256(f.read_bytes()).hexdigest()+'  '+f.name+'\n')
        (args.out/'SHA256SUMS.txt').write_text(''.join(checks),encoding='ascii')
        print(''.join(checks))

if __name__=='__main__':
    main()
