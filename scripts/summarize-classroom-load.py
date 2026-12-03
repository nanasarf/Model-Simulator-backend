"""Summarize sanitized harness results, process samples and opt-in EF command diagnostics."""
import argparse
from collections import defaultdict
from datetime import datetime
import json
from pathlib import Path
import re


def percentile(values, p):
    if not values:
        return None
    return sorted(values)[max(0, min(len(values)-1, __import__('math').ceil(len(values)*p)-1))]


def read_lines(path):
    for line in path.open(encoding='utf-8-sig'):
        try:
            yield json.loads(line)
        except json.JSONDecodeError:
            continue


def when(value):
    return datetime.fromisoformat(value.replace('Z', '+00:00'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('directory', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    summary = {'runs': [], 'sqlDiagnostics': [], 'incompleteArtifacts': []}
    metadata_path=args.directory/'environment.json'
    metadata=json.loads(metadata_path.read_text(encoding='utf-8-sig')) if metadata_path.exists() else {}
    processors=metadata.get('cpu', [])
    if isinstance(processors,dict):
        processors=[processors]
    logical=sum(p.get('NumberOfLogicalProcessors',0) for p in processors)
    if not logical:
        raise SystemExit('Environment metadata with logical processor count is required for CPU normalization')
    summary['logicalProcessors']=logical
    all_samples = []
    for file in args.directory.glob('*resources.jsonl'):
        all_samples.extend(read_lines(file))
    all_samples.sort(key=lambda s: s['utc'])
    for file in sorted(args.directory.glob('*.json')):
        document = json.loads(file.read_text(encoding='utf-8-sig'))
        if not isinstance(document, dict) or 'profiles' not in document:
            continue
        for profile in document['profiles']:
            if 'finishedUtc' not in profile:
                summary['incompleteArtifacts'].append({'file':file.name,'reason':'Harness did not finish postprocessing; not a completed invocation'})
                continue
            window = [s for s in all_samples if when(profile.get('startedUtc', document['startedUtc'])) <= when(s['utc']) <= when(profile['finishedUtc'])]
            cpu = []
            for before, after in zip(window, window[1:]):
                elapsed = (when(after['utc'])-when(before['utc'])).total_seconds()
                if elapsed > 0 and before.get('apiPid') == after.get('apiPid') and after['cpuMs'] >= before['cpuMs']:
                    cpu.append((after['cpuMs']-before['cpuMs'])/1000/elapsed*100/logical)
            resource = {'samples':len(window), 'logicalProcessors':logical, 'cpuPercentOfMachineP95':percentile(cpu,.95),
                        'cpuPercentOfMachineMax':max(cpu,default=None),
                        'peakPrivateMiB':max((s['privateBytes']/2**20 for s in window),default=None),
                        'peakWorkingSetMiB':max((s['workingSet']/2**20 for s in window),default=None),
                        'peakDbConnectionsIncludingProbe':max((s['database']['connections'] for s in window if s.get('database')),default=None),
                        'peakObservedLockWaiters':max((s['database']['lockWaiters'] for s in window if s.get('database')),default=None),
                        'peakObservedAdvisoryWaiters':max((s['database'].get('advisoryWaiters',0) for s in window if s.get('database')),default=None),
                        'privateMiBFirst':window[0]['privateBytes']/2**20 if window else None,
                        'privateMiBLast':window[-1]['privateBytes']/2**20 if window else None}
            delta = {k:v-profile['dbBefore'][k] for k,v in profile.get('dbAfter',{}).items() if isinstance(v,(float,int))}
            latencies = {k:v for k,v in profile.get('latencyMs',{}).items() if not k.endswith('.attempt')}
            summary['runs'].append({'file':file.name,'run':profile['run'],'students':profile['students'],'status':profile['status'],
                'kind':'existing-consumer-presence-only' if 'frontendPresenceSourceSha256' in profile else 'classroom-lifecycle',
                'blocker':profile.get('blocker'),'seconds':document['seconds'],
                'admissionConcurrency':document.get('admissionConcurrency',10),'confirmationConcurrency':document.get('confirmationConcurrency',30),
                'readinessConcurrency':document.get('readinessConcurrency',30),'retries':profile['retries'],
                'moveAttempts':profile['moveAttempts'],'movesAccepted':profile['movesAccepted'], 'movementRejections':profile['moveRejections'],
                'acceptedMovesPerSecond':profile['movesAccepted']/document['seconds'],
                'observedMovedDeliveries':profile['movedDeliveries'],'wsPayloadSentBytes':profile['wsSentBytes'],
                'wsPayloadReceivedBytes':profile['wsReceivedBytes'],'revisionRegressions':profile['revisionRegressions'],
                'reconnectMs':profile.get('reconnectMs'),'classroomReconnectMs':profile.get('classroomReconnectMs'),
                'apiRestartRecoveryMs':profile.get('apiRestartRecoveryMs'),'revisionGaps':profile.get('revisionGaps'),
                'frontendConnectedDutyFraction':profile.get('frontendConnectedDutyFraction'),
                'frontendRecoveryCalls':profile.get('frontendRecoveryCalls'),
                'resources':resource,'databaseCounterDelta':delta,'latencyMs':latencies,
                'httpRequests':profile['httpRequests'],'httpStatuses':profile['statuses'],'clientPeakRss':profile.get('clientPeakRss'),
                'checksPassed':sum(x['status']=='PASS' for x in profile['checks'])})
    for log in args.directory.glob('api*.jsonl'):
        routes = defaultdict(lambda: defaultdict(list))
        command_ms=[]
        for entry in read_lines(log):
            if entry.get('EventId') != 20101:
                continue
            match=re.search(r'\(([\d,.]+)ms\)',entry.get('Message',''))
            elapsed=float(match.group(1).replace(',','')) if match else 0
            command_ms.append(elapsed)
            request=next((s for s in entry.get('Scopes',[]) if isinstance(s,dict) and 'RequestPath' in s),None)
            if request:
                route=re.sub(r'[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}','{id}',request['RequestPath'])
                routes[route][request['RequestId']].append(elapsed)
        summary['sqlDiagnostics'].append({'file':log.name,'commandCount':len(command_ms),'sqlCommandLatencyMs':{
            'p50':percentile(command_ms,.5),'p95':percentile(command_ms,.95),'p99':percentile(command_ms,.99),'total':sum(command_ms)},
            'routes':{route:{'requests':len(requests),'commandCount':sum(map(len,requests.values())),
                'commandsPerRequestP50':percentile([len(x) for x in requests.values()],.5),
                'commandsPerRequestP95':percentile([len(x) for x in requests.values()],.95)} for route,requests in routes.items()}})
    args.output.write_text(json.dumps(summary,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({'runs':len(summary['runs']),'evidence':str(args.output)}))


if __name__ == '__main__':
    main()
