"""HTTPS integration checks for the revised specification, on a dedicated synthetic demo database."""
import argparse
import datetime as dt
import http.cookiejar
import json
import os
import ssl
import time
import urllib.error
import urllib.request
from html.parser import HTMLParser
from uuid import uuid4

class Tokens(HTMLParser):
    def __init__(self, source):
        super().__init__(); self.token = None; self.feed(source)
    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == 'input' and a.get('name') == '__RequestVerificationToken': self.token = a.get('value')

class Client:
    def __init__(self, origin, context):
        self.origin = origin; self.token = None; self.csrf = None
        self.cookies = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPSHandler(context=context), urllib.request.HTTPCookieProcessor(self.cookies))
    def request(self, method, path, body=None, status=200, key=None):
        headers = {}
        if self.token: headers['Authorization'] = 'Bearer ' + self.token
        if self.csrf: headers['X-CSRF-TOKEN'] = self.csrf
        if key: headers['Idempotency-Key'] = str(key)
        if body is not None: headers['Content-Type'] = 'application/json'
        data = None if body is None else json.dumps(body, ensure_ascii=False).encode()
        req = urllib.request.Request(self.origin + path, data=data, method=method, headers=headers)
        try: response = self.opener.open(req, timeout=20)
        except urllib.error.HTTPError as e: response = e
        with response:
            raw = response.read().decode(); actual = response.status
        assert actual == status, f'{method} {path}: HTTP {actual}, expected {status}: {raw[:400]}'
        return json.loads(raw) if raw else None
    def login(self, login, password, desktop=False):
        result = self.request('POST', '/api/v1/auth/login', {'login': login, 'password': password, 'client': 'DESKTOP' if desktop else 'WEB'})
        if desktop: self.token = result['desktopToken']
        else:
            with self.opener.open(self.origin + '/Password', timeout=10) as r: self.csrf = Tokens(r.read().decode()).token
            assert self.csrf, 'CSRF token missing'
        return result
    def mutate(self, method, path, body, status=200, key=None):
        return self.request(method, path, body, status, key or uuid4())


def main():
    p = argparse.ArgumentParser(); p.add_argument('--url', default='https://localhost:57446'); p.add_argument('--ca-file', required=True); p.add_argument('--output'); args = p.parse_args()
    assert args.url.startswith(('https://localhost:', 'https://127.0.0.1:')), 'Dedicated local HTTPS host required'
    password = os.environ['JUSTICE_DEMO_PASSWORD']; ctx = ssl.create_default_context(cafile=args.ca_file)
    admin, manager, head, employee, foreign = [Client(args.url, ctx) for _ in range(5)]
    for client, login, desktop in [(admin,'admin1',False),(manager,'manager1',False),(head,'head1',False),(employee,'executor1',True),(foreign,'executor3',True)]: client.login(login,password,desktop)
    checks=[]
    def done(name): checks.append(name); print('OK', name, flush=True)
    users=admin.request('GET','/api/v1/users')['items']; assert sum(x['status']=='ACTIVE' and 'ADMIN' in x['roles'] for x in users)==1, 'Use a fresh synthetic demo database for this smoke run'; by_login={x['login']:x for x in users}; e=by_login['executor1']; m=by_login['manager1']; d=e['departmentId']; a=by_login['admin1']
    body={'title':'Specification '+uuid4().hex,'description':'Description','expectedResult':'Expected','employeeId':e['id'],'attributes':{'NOVELTY':'TYPICAL','QUALIFICATION':'HIGH'}}
    key=uuid4(); task=manager.mutate('POST','/api/v1/tasks',body,201,key); replay=manager.mutate('POST','/api/v1/tasks',body,201,key); assert task==replay
    manager.mutate('POST','/api/v1/tasks',{**body,'title':'Changed'},409,key); assert task['coefficient']=='1.5000' or float(task['coefficient'])==1.5
    done('T-03/T-12 assignment, attributes, original response and key conflict')
    tid=task['id']; employee.request('GET',f'/api/v1/tasks/{tid}'); foreign.request('GET',f'/api/v1/tasks/{tid}',status=404)
    admin.mutate('POST','/api/v1/tasks',body,403); manager.request('GET','/api/v1/tasks?pageSize=101',status=400)
    done('T-02 roles, foreign record and pagination validation')
    current=employee.mutate('POST',f'/api/v1/tasks/{tid}/start',{'version':task['version']}); opened=current['intervals'][0]; time.sleep(.05)
    stale_version=current['task']['version']; current=employee.mutate('POST',f'/api/v1/tasks/{tid}/stop',{'version':stale_version,'intervalId':opened['id'],'action':'FINISH'})
    current=employee.mutate('POST',f'/api/v1/tasks/{tid}/start',{'version':current['task']['version']}); time.sleep(.04)
    employee.mutate('POST',f'/api/v1/tasks/{tid}/stop',{'version':stale_version,'intervalId':opened['id'],'action':'FINISH'},409)
    running=current['intervals'][-1]; current=employee.mutate('POST',f'/api/v1/tasks/{tid}/stop',{'version':current['task']['version'],'intervalId':running['id'],'action':'FINISH'})
    done('T-04 restart after finish and stale timer command')
    employee.mutate('POST',f'/api/v1/tasks/{tid}/reports',{'version':current['task']['version'],'text':'   ','link':None},400)
    report=employee.mutate('POST',f'/api/v1/tasks/{tid}/reports',{'version':current['task']['version'],'text':'Result ready','link':'https://example.test/result'},201)
    assert len(report['intervalsSnapshot'])==2
    detail=manager.request('GET',f'/api/v1/tasks/{tid}'); interval=detail['intervals'][0]
    future=(dt.datetime.now(dt.timezone.utc)+dt.timedelta(days=1)).isoformat(timespec='milliseconds').replace('+00:00','Z')
    manager.mutate('PUT',f"/api/v1/intervals/{interval['id']}",{'version':interval['version'],'startUtc':interval['startUtc'],'endUtc':future,'reason':'Future'},400)
    end=dt.datetime.fromisoformat(interval['endUtc'].replace('Z','+00:00'))-dt.timedelta(milliseconds=1)
    fixed=manager.mutate('PUT',f"/api/v1/intervals/{interval['id']}",{'version':interval['version'],'startUtc':interval['startUtc'],'endUtc':end.isoformat(timespec='milliseconds').replace('+00:00','Z'),'reason':'Verified'})
    detail=manager.request('GET',f'/api/v1/tasks/{tid}'); assert detail['reports'][0]['intervalsSnapshot'][0]['endUtc']==interval['endUtc']
    manager.mutate('POST',f"/api/v1/reports/{report['id']}/review",{'taskVersion':detail['task']['version'],'decision':'RETURN','comment':''},400)
    detail=manager.mutate('POST',f"/api/v1/reports/{report['id']}/review",{'taskVersion':detail['task']['version'],'decision':'RETURN','comment':'Add detail'})
    report2=employee.mutate('POST',f'/api/v1/tasks/{tid}/reports',{'version':detail['task']['version'],'text':'Updated result','link':None},201)
    detail=manager.request('GET',f'/api/v1/tasks/{tid}'); accepted=manager.mutate('POST',f"/api/v1/reports/{report2['id']}/review",{'taskVersion':detail['task']['version'],'decision':'ACCEPT','comment':None})
    assert accepted['task']['status']=='ACCEPTED' and len(accepted['reviews'])==2
    manager.mutate('PUT',f"/api/v1/intervals/{interval['id']}",{'version':fixed['version'],'startUtc':fixed['startUtc'],'endUtc':fixed['endUtc'],'reason':'Locked'},409)
    done('T-06/T-07/T-08 report versions, immutable snapshots, review and accepted lock')
    now=dt.datetime.now(dt.timezone.utc)+dt.timedelta(hours=3); start=now.date().replace(day=1); end=(start.replace(day=28)+dt.timedelta(days=4)).replace(day=1)
    dates=f'startDate={start}&endDate={end}&employeeIds={e["id"]}'
    stats=manager.request('GET','/api/v1/statistics?'+dates); assert stats['taskCount']>=1 and stats['actualMilliseconds']>0
    pay={'employeeId':e['id'],'startDate':str(start),'endDate':str(end),'salary':'30000.00','bonus':'3000.00','reason':'Reviewed work','statisticsRevision':stats['revision']}
    # Repeated runs use a new employee for payment because one employee/period has exactly one decision.
    existing=manager.request('GET',f'/api/v1/payments?employeeId={e["id"]}&startDate={start}&endDate={end}')['items']
    if existing:
        current_pay=existing[0]; payment=manager.mutate('PUT',f"/api/v1/payments/{current_pay['id']}",{'version':current_pay['version'],'salary':'30000.00','bonus':'3000.00','reason':'New reviewed work','statisticsRevision':stats['revision']})
    else: payment=manager.mutate('POST','/api/v1/payments',pay,201)
    revision=payment['version']; changed=manager.mutate('PUT',f"/api/v1/payments/{payment['id']}",{'version':revision,'salary':'30000.00','bonus':'3500.00','reason':'Revised bonus','statisticsRevision':stats['revision']})
    assert float(changed['bonus'])==3500
    old=employee.request('GET',f"/api/v1/payments/{payment['id']}?revision={revision}"); assert float(old['bonus'])==3000
    overlap={**pay,'startDate':str(start+dt.timedelta(days=1)),'endDate':str(end+dt.timedelta(days=1))}; manager.mutate('POST','/api/v1/payments',overlap,409)
    manager.mutate('PUT',f"/api/v1/payments/{payment['id']}",{'version':changed['version'],'salary':'1.001','bonus':None,'reason':'Bad precision','statisticsRevision':stats['revision']},400)
    head.request('GET',f'/api/v1/statistics?startDate={start}&endDate={end}&departmentId={d}')
    head.request('GET',f'/api/v1/statistics?startDate={start}&endDate={end}&departmentId={by_login["executor3"]["departmentId"]}',status=403)
    done('T-09/T-10 statistics, revised bonus, historical snapshot, overlap and scopes')
    denied={'version':a['version'],'status':'BLOCKED','roles':['ADMIN'],'departmentId':None,'managerId':None,'allowedDepartmentIds':[],'reason':'Last admin test'};admin.mutate('PUT',f"/api/v1/users/{a['id']}/access",denied,409)
    name='new_'+uuid4().hex[:10]; pending=Client(args.url,ctx)
    user=pending.request('POST','/api/v1/auth/register',{'name':'New executor','login':name,'password':password,'passwordConfirmation':password},201)
    pending.request('POST','/api/v1/auth/login',{'login':name,'password':password,'client':'DESKTOP'},401)
    admin.mutate('PUT',f"/api/v1/users/{user['id']}/access",{'version':user['version'],'status':'REJECTED','roles':['EXECUTOR'],'departmentId':d,'managerId':m['id'],'allowedDepartmentIds':[],'reason':'Not verified'})
    pending.request('POST','/api/v1/auth/register',{'name':'Duplicate','login':name.upper(),'password':password,'passwordConfirmation':password},409)
    done('T-01/T-02 rejection, reserved login and last administrator')
    created=admin.mutate('POST','/api/v1/users',{'name':'Combined','login':'mgr_'+uuid4().hex[:10],'initialPassword':password,'roles':['MANAGER','ADMIN'],'departmentId':d,'managerId':None,'allowedDepartmentIds':[]},201)
    combined=Client(args.url,ctx); session=combined.login(created['login'],password); assert session['requirePasswordChange']
    combined.request('GET','/api/v1/users',status=403)
    new_password='ChangedJustice2026!'; combined.request('POST','/api/v1/auth/password',{'oldPassword':password,'newPassword':new_password,'passwordConfirmation':new_password})
    combined.login(created['login'],new_password);combined.request('GET','/api/v1/users');combined.request('GET','/api/v1/tasks')
    done('T-01/T-02 first password change and combined roles')
    for client in (admin,manager,head,employee,foreign,combined): client.request('POST','/api/v1/auth/logout',{})
    employee.request('GET','/api/v1/tasks',status=401);employee.request('POST','/api/v1/auth/logout',{})
    done('T-01 revoked session and safe repeated logout')
    report={'executedAt':dt.datetime.now(dt.timezone.utc).isoformat(),'checks':checks,'passed':len(checks),'tlsVerification':True,'note':'HTTPS smoke and regression checks; not the full T-01–T-15 acceptance protocol.'}
    if args.output:
        with open(args.output,'w') as f:json.dump(report,f,ensure_ascii=False,indent=2)
    print(json.dumps({'passed':len(checks),'tlsVerification':True}))
if __name__=='__main__': main()
