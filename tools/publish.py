"""Build the portable server and Windows x64 installer bundle from the current source."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import zipfile

def main():
    p=argparse.ArgumentParser();p.add_argument('--dotnet',default='dotnet');p.add_argument('--output');args=p.parse_args();root=Path(__file__).resolve().parents[1]
    commit=subprocess.check_output(['git','rev-parse','HEAD'],cwd=root,text=True).strip();out=Path(args.output).resolve() if args.output else root/'artifacts'/'release'/commit[:12]
    if out.exists() and any(out.iterdir()):raise SystemExit('Use an empty release directory')
    out.mkdir(parents=True,exist_ok=True)
    for project,target,extra in [('Justice.Web','server',[]),('Justice.Desktop','windows',['-r','win-x64'])]:
        subprocess.run([args.dotnet,'publish',str(root/'src'/project),'-c','Release','--self-contained','false','-o',str(out/target),*extra],check=True,cwd=root)
    for path in (root/'tools'/'windows').glob('*.ps1'):shutil.copy2(path,out/'windows'/path.name)
    server_tools=out/'server'/'tools';server_tools.mkdir()
    for name in ('operations.py','restore-check.py','spec-smoke.py'):shutil.copy2(root/'tools'/name,server_tools/name)
    for target in ('server','windows'):shutil.copy2(root/'README.md',out/target/'README.md')
    for target in ('server','windows'):
        docs=out/target/'docs';shutil.copytree(root/'docs',docs,ignore=shutil.ignore_patterns('t13-results.json'))
        manifest={'commit':commit,'component':target,'requiredRuntime':'.NET 10' if target=='server' else '.NET Desktop Runtime 10 x64','migrations':[p.stem for p in sorted((root/'src'/'Justice.Web'/'Data'/'Migrations').glob('*_*.cs')) if not p.name.endswith('.Designer.cs')],'files':{str(p.relative_to(out/target)):hashlib.sha256(p.read_bytes()).hexdigest() for p in (out/target).rglob('*') if p.is_file()}}
        (out/target/'release-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2))
        with zipfile.ZipFile(out/('Justice.Server.zip' if target=='server' else 'Justice.Windows-x64.zip'),'w',zipfile.ZIP_DEFLATED) as z:
            for file in (out/target).rglob('*'):
                if file.is_file():z.write(file,file.relative_to(out/target))
    subprocess.run(['git','archive','--format=zip','--output='+str(out/'Justice.Source.zip'),'HEAD'],cwd=root,check=True)
    print(out)
if __name__=='__main__':main()
