"""PostgreSQL backup, isolated restore and observable daily-copy verification.
Connection comes from PostgreSQL's PG* environment or pgpass, never a logged password.
"""
import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time

TABLES=['Accounts','Departments','DirectorDepartments','WorkTasks','WorkIntervals','WorkReports','ScaleVersions','ScaleOptions','Payments','PaymentRevisions','Audit']
def utc():return dt.datetime.now(dt.timezone.utc)
def run(args,**kw):return subprocess.run(args,check=True,text=True,capture_output=True,**kw).stdout.strip()
def query(sql,db=None):return run(['psql','-X','-qAt','-v','ON_ERROR_STOP=1']+(['-d',db] if db else [])+['-c',sql])
def digest_sql(table):return f"""SELECT json_build_object('table','{table}','count',count(*),'digest',md5(coalesce(string_agg(to_jsonb(t)::text,E'\\n' ORDER BY to_jsonb(t)::text),''))) FROM "{table}" t;"""
def log(directory,event):
    with (directory/'backup-journal.jsonl').open('a') as f:f.write(json.dumps(event,ensure_ascii=False)+'\n')
def backup(args):
    directory=Path(args.directory).resolve();directory.mkdir(parents=True,exist_ok=True)
    stamp=utc().strftime('%Y%m%dT%H%M%S%fZ');dump=directory/f'justice-{stamp}.dump';manifest=dump.with_suffix('.json')
    session=subprocess.Popen(['psql','-X','-qAt','-v','ON_ERROR_STOP=1'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,bufsize=1)
    start=utc().isoformat();session.stdin.write('BEGIN ISOLATION LEVEL REPEATABLE READ;\nSELECT pg_export_snapshot(),clock_timestamp();\n');session.stdin.flush()
    try:
        line=session.stdout.readline().strip();snapshot,consistent=line.split('|',1)
        run(['pg_dump','--format=custom','--snapshot='+snapshot,'--file='+str(dump)])
        session.stdin.write('SELECT row_to_json(x) FROM (SELECT current_database() AS database,version() AS postgres) x;\n');session.stdin.flush();environment=json.loads(session.stdout.readline())
        session.stdin.write('SELECT coalesce(json_agg("MigrationId" ORDER BY "MigrationId"),\'[]\'::json) FROM "__EFMigrationsHistory";\n');session.stdin.flush();migrations=json.loads(session.stdout.readline())
        checks=[]
        for table in TABLES:session.stdin.write(digest_sql(table)+'\n');session.stdin.flush();checks.append(json.loads(session.stdout.readline()))
        session.stdin.write('COMMIT;\n\\q\n');session.stdin.flush();session.communicate(timeout=10)
        result={'startedAt':start,'consistentAt':consistent,'completedAt':utc().isoformat(),'dump':dump.name,'sha256':hashlib.sha256(dump.read_bytes()).hexdigest(),'applicationVersion':args.application_version,'migrations':migrations,'environment':environment,'tables':checks}
        manifest.write_text(json.dumps(result,ensure_ascii=False,indent=2));log(directory,{'event':'backup_success','at':result['completedAt'],'consistentAt':consistent,'manifest':manifest.name,'sha256':result['sha256']});print(str(manifest))
    except Exception:
        session.kill();session.communicate();log(directory,{'event':'backup_failed','at':utc().isoformat()});raise

def restore(args):
    incident=dt.datetime.fromisoformat(args.incident_at);
    if incident.tzinfo is None or incident>utc():raise RuntimeError('Incident must be a real UTC/offset timestamp at or before now')
    started=time.perf_counter();started_at=utc().isoformat();manifest=Path(args.manifest).resolve();data=json.loads(manifest.read_text());dump=manifest.parent/data['dump']
    if hashlib.sha256(dump.read_bytes()).hexdigest()!=data['sha256']:raise RuntimeError('Backup SHA256 mismatch')
    if not args.target.startswith('justice_restore_') or not all(c.isalnum() or c=='_' for c in args.target):raise RuntimeError('Use a new isolated justice_restore_* database')
    run(['createdb',args.target]);run(['pg_restore','--exit-on-error','--no-owner','-d',args.target,str(dump)])
    actual=[json.loads(query(digest_sql(t),args.target)) for t in TABLES]
    if actual!=data['tables']:raise RuntimeError('Restored business rows differ from the exported snapshot')
    # Restoring a backup must not resurrect old revoked sessions.
    query('UPDATE "ApiSessions" SET "RevokedAt"=CURRENT_TIMESTAMP; UPDATE "Accounts" SET "SessionVersion"="SessionVersion"+1;',args.target)
    result={'database':args.target,'startedAt':started_at,'startedMonotonic':started,'restoredAt':utc().isoformat(),'databaseRestoreSeconds':time.perf_counter()-started,'businessDataMatched':True,'manifest':str(manifest),'status':'database_restored_control_scenario_pending','incidentAt':args.incident_at,'consistentAt':data['consistentAt']}
    Path(args.output).write_text(json.dumps(result,ensure_ascii=False,indent=2));print(json.dumps(result,ensure_ascii=False))

def schedule(args):
    directory=Path(args.directory).resolve();entries=[json.loads(x) for x in (directory/'backup-journal.jsonl').read_text().splitlines() if x]
    successes=[x for x in entries if x['event']=='backup_success'];now=utc()
    if len(successes)<2:raise RuntimeError('Not verified: at least two actual scheduled successful copies are required')
    dates=[dt.datetime.fromisoformat(x['at']) for x in successes];span=(now-dates[0]).total_seconds()
    if span<26*3600:raise RuntimeError('Not verified: observation has not reached 26 hours')
    if any((b-a).total_seconds()>24*3600 for a,b in zip(dates,dates[1:])) or (now-dates[-1]).total_seconds()>24*3600:raise RuntimeError('Daily copy interval exceeded 24 hours')
    for x in successes:
        m=json.loads((directory/x['manifest']).read_text());p=directory/m['dump']
        if not p.exists() or hashlib.sha256(p.read_bytes()).hexdigest()!=m['sha256']:raise RuntimeError('Copy missing or checksum mismatch')
    print(json.dumps({'dailyCopiesVerified':True,'observationHours':span/3600,'successfulCopies':len(successes)}))

def main():
    p=argparse.ArgumentParser();sub=p.add_subparsers(dest='command',required=True)
    b=sub.add_parser('backup');b.add_argument('--directory',required=True);b.add_argument('--application-version',required=True);b.set_defaults(action=backup)
    r=sub.add_parser('restore');r.add_argument('--manifest',required=True);r.add_argument('--target',required=True);r.add_argument('--incident-at',required=True);r.add_argument('--output',required=True);r.set_defaults(action=restore)
    s=sub.add_parser('verify-schedule');s.add_argument('--directory',required=True);s.set_defaults(action=schedule)
    args=p.parse_args();args.action(args)
if __name__=='__main__':main()
