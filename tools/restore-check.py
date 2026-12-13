"""Complete the restored database check with real HTTPS and four roles."""
import argparse
import datetime as dt
import importlib.util
import json
import os
from pathlib import Path
import ssl
import time
from uuid import uuid4
spec=importlib.util.spec_from_file_location('spec_smoke',Path(__file__).with_name('spec-smoke.py'));m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
def main():
    p=argparse.ArgumentParser();p.add_argument('--url',required=True);p.add_argument('--ca-file',required=True);p.add_argument('--restore-result',required=True);args=p.parse_args()
    ctx=ssl.create_default_context(cafile=args.ca_file);password=os.environ['JUSTICE_DEMO_PASSWORD'];clients=[m.Client(args.url,ctx) for _ in range(4)]
    admin,manager,head,employee=clients
    for c,login,desktop in [(admin,'admin1',False),(manager,'manager1',False),(head,'head1',False),(employee,'executor1',True)]:c.login(login,password,desktop)
    users=admin.request('GET','/api/v1/users')['items'];e=next(x for x in users if x['login']=='executor1')
    t=manager.mutate('POST','/api/v1/tasks',{'employeeId':e['id'],'title':'Restore control '+uuid4().hex,'description':'Restore control','expectedResult':'Accepted result','attributes':{'NOVELTY':'TYPICAL','QUALIFICATION':'HIGH'}},201)
    d=employee.mutate('POST',f"/api/v1/tasks/{t['id']}/start",{'version':t['version']});time.sleep(.03)
    d=employee.mutate('POST',f"/api/v1/tasks/{t['id']}/stop",{'version':d['task']['version'],'intervalId':d['task']['activeIntervalId'],'action':'FINISH'})
    r=employee.mutate('POST',f"/api/v1/tasks/{t['id']}/reports",{'version':d['task']['version'],'text':'Restored workflow works','link':None},201)
    d=manager.request('GET',f"/api/v1/tasks/{t['id']}");accepted=manager.mutate('POST',f"/api/v1/reports/{r['id']}/review",{'taskVersion':d['task']['version'],'decision':'ACCEPT','comment':None});assert accepted['task']['status']=='ACCEPTED'
    now=dt.datetime.now(dt.timezone.utc)+dt.timedelta(hours=3);start=now.date().replace(day=1);end=(start.replace(day=28)+dt.timedelta(days=4)).replace(day=1)
    manager.request('GET',f'/api/v1/statistics?startDate={start}&endDate={end}&employeeIds={e["id"]}');head.request('GET',f'/api/v1/statistics?startDate={start}&endDate={end}&departmentId={e["departmentId"]}');employee.request('GET',f'/api/v1/payments?startDate={start}&endDate={end}')
    result_path=Path(args.restore_result);data=json.loads(result_path.read_text());incident=dt.datetime.fromisoformat(data['incidentAt']);consistent=dt.datetime.fromisoformat(data['consistentAt']);started=dt.datetime.fromisoformat(data['startedAt'])
    rto=time.perf_counter()-data['startedMonotonic']+max(0,(started-incident).total_seconds());rpo=(incident-consistent).total_seconds()
    data.update({'controlScenarioCompletedAt':dt.datetime.now(dt.timezone.utc).isoformat(),'fourRolesVerified':True,'taskCycleVerified':True,'rtoSeconds':rto,'rpoSeconds':rpo,'rtoWithin4Hours':rto<=4*3600,'rpoWithin24Hours':0<=rpo<=24*3600,'status':'restore_and_control_passed' if rto<=4*3600 and 0<=rpo<=24*3600 else 'restore_limits_failed'})
    result_path.write_text(json.dumps(data,ensure_ascii=False,indent=2));print(json.dumps(data,ensure_ascii=False))
if __name__=='__main__':main()
