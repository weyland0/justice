"""T-13 revised profile: 40 executors, 5 managers, 5 heads, 10000 tasks."""
import argparse
import http.client
from urllib.parse import urlsplit
import urllib.request
import concurrent.futures
import datetime
import importlib.util
import json
import math
import os
from pathlib import Path
import ssl
import statistics
import threading
import time
from uuid import UUID, uuid4

spec=importlib.util.spec_from_file_location('spec_smoke',Path(__file__).resolve().parents[1]/'spec-smoke.py'); module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
class LoadUser(module.Client):
    def __init__(self,n,origin,context,password):
        super().__init__(origin,context); endpoint=urlsplit(origin);self.connection=http.client.HTTPSConnection(endpoint.hostname,endpoint.port,context=context,timeout=20); self.number=n;self.current=None;self.pool=[];self.phase=0;self.read_index=0;self.receipts=[]
        self.login(f'load-{n:02}',password,n<=40)
        if n<=40:
            for page in (1,2,3):self.pool.extend(self.request('GET',f'/api/v1/tasks?page={page}&pageSize=100')['items'])
            self.pool=[t for t in self.pool if t['status']=='ASSIGNED']
        self.department=f'10000000-0000-0000-0000-{n-45:012}' if n>45 else None
    def request(self,method,path,body=None,status=200,key=None):
        headers={}
        if self.token:headers['Authorization']='Bearer '+self.token
        if self.csrf:headers['X-CSRF-TOKEN']=self.csrf
        if key:headers['Idempotency-Key']=str(key)
        if body is not None:headers['Content-Type']='application/json'
        request=urllib.request.Request(self.origin+path,headers=headers,method=method)
        self.cookies.add_cookie_header(request)
        payload=None if body is None else json.dumps(body,ensure_ascii=False).encode()
        self.connection.request(method,path,payload,dict(request.header_items()))
        response=self.connection.getresponse();self.cookies.extract_cookies(response,request)
        raw=response.read().decode()
        if response.status!=status:raise RuntimeError(f'{method} {path}: HTTP {response.status}, expected {status}: {raw[:300]}')
        return json.loads(raw) if raw else None
    def one(self,kind,method,path,body=None,key=None):
        start=time.perf_counter();result=self.request(method,path,body,201 if path.endswith('/reports') else 200,key);elapsed=(time.perf_counter()-start)*1000
        if key:self.receipts.append({'key':str(key),'method':method,'path':path})
        return kind,elapsed,result
    def round(self,pause):
        results=[]
        if self.number<=40:
            for i in range(7):
                if i==0:args=('ordinary','GET','/api/v1/tasks?page=1&pageSize=50')
                else:
                    tid=self.pool[self.read_index%len(self.pool)]['id'];self.read_index+=1;args=('ordinary','GET',f'/api/v1/tasks/{tid}')
                results.append(self.one(*args));time.sleep(pause)
            for _ in range(2):
                if self.current is None:
                    if not self.pool:raise RuntimeError('Assigned task pool exhausted')
                    task=self.pool.pop(0);_,elapsed,result=self.one('ordinary','POST',f"/api/v1/tasks/{task['id']}/start",{'version':task['version']},uuid4());self.current=result
                elif self.current['task']['activeIntervalId']:
                    task=self.current['task'];_,elapsed,result=self.one('ordinary','POST',f"/api/v1/tasks/{task['id']}/stop",{'version':task['version'],'intervalId':task['activeIntervalId'],'action':'FINISH'},uuid4());self.current=result
                else:
                    task=self.current['task'];_,elapsed,result=self.one('ordinary','POST',f"/api/v1/tasks/{task['id']}/reports",{'version':task['version'],'text':'Синтетический результат Т-13','link':None},uuid4());self.current=None
                results.append(('ordinary',elapsed,result));time.sleep(pause)
        else:
            path='/api/v1/statistics?startDate=2026-11-01&endDate=2026-12-01'+(f'&departmentId={self.department}' if self.department else '')
            for _ in range(4):results.append(self.one('statistics','GET',path));time.sleep(pause)
        return results

def percentile(rows,p):return sorted(rows)[max(0,math.ceil(len(rows)*p)-1)] if rows else None

def main():
    p=argparse.ArgumentParser();p.add_argument('--url',default='https://localhost:57447');p.add_argument('--ca-file',required=True);p.add_argument('--warmup-seconds',type=float,default=300);p.add_argument('--measure-seconds',type=float,default=900);p.add_argument('--think-ms',type=float,default=1000);p.add_argument('--output',required=True);args=p.parse_args()
    if not args.url.startswith(('https://localhost:','https://127.0.0.1:')) or args.think_ms<=0:p.error('Dedicated local HTTPS host and positive think time required')
    password=os.environ['JUSTICE_LOAD_PASSWORD'];ctx=ssl.create_default_context(cafile=args.ca_file)
    with concurrent.futures.ThreadPoolExecutor(max_workers=50) as executor:
        users=list(executor.map(lambda n:LoadUser(n,args.url,ssl.create_default_context(cafile=args.ca_file),password),range(1,51)))
        def phase(seconds):
            start=time.perf_counter();rounds=0;ordinary=[];stats=[];errors=[]
            while time.perf_counter()-start<seconds:
                jobs=[executor.submit(u.round,args.think_ms/1000) for u in users]
                for f in jobs:
                    try:
                        for kind,elapsed,_ in f.result():(stats if kind=='statistics' else ordinary).append(elapsed)
                    except Exception as e:errors.append(type(e).__name__+': '+str(e))
                rounds+=1
                if errors:break
            return {'durationSeconds':time.perf_counter()-start,'rounds':rounds,'ordinaryCount':len(ordinary),'statisticsCount':len(stats),'ordinaryP95Ms':percentile(ordinary,.95),'statisticsP95Ms':percentile(stats,.95),'errors':errors}
        warmup=phase(args.warmup_seconds);measured=phase(args.measure_seconds) if not warmup['errors'] else {'errors':['Warmup failed']}
        checks={'ordinary_p95':measured.get('ordinaryP95Ms') is not None and measured['ordinaryP95Ms']<=2000,'statistics_p95':measured.get('statisticsP95Ms') is not None and measured['statisticsP95Ms']<=5000,'no_errors':not measured['errors'],'full_duration':args.warmup_seconds>=300 and args.measure_seconds>=900,'required_think_time':args.think_ms==1000}
        for u in users:
            try:u.request('POST','/api/v1/auth/logout',{})
            except Exception:pass
            u.connection.close()
    result={'executedAt':datetime.datetime.now(datetime.timezone.utc).isoformat(),'users':{'executors':40,'managers':5,'heads':5},'tasks':10000,'warmup':warmup,'measurement':measured,'checks':checks,'receipts':[r for u in users for r in u.receipts],'status':'passed' if all(checks.values()) else 'preliminary_or_failed'}
    Path(args.output).write_text(json.dumps(result,ensure_ascii=False,indent=2));print(json.dumps({k:v for k,v in result.items() if k!='receipts'},ensure_ascii=False));return 0 if all(checks.values()) else 1
if __name__=='__main__':raise SystemExit(main())
