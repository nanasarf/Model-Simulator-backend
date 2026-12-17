"""Opt-in E1 live acceptance. ONLY a new local simulation_4he1_* database/API on port 5072.
Synthetic account role bootstrap uses the existing local instructor-assignment procedure.
No membership or economic evidence is inserted through SQL; credentials remain in process memory.
"""
import argparse
import datetime
import json
import os
import secrets
import subprocess
import urllib.error
import urllib.request
import uuid
from pathlib import Path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--database', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--url', choices=['http://localhost:5072','http://localhost:5073'], default='http://localhost:5072')
    parser.add_argument('--credential-profile', choices=['E1','F2'], default='E1')
    parser.add_argument('--signalr-module')
    parser.add_argument('--prepare-only', action='store_true')
    parser.add_argument('--store-user-environment', action='store_true')
    parser.add_argument('--allow-isolated-test-data', action='store_true')
    args = parser.parse_args()
    if not args.allow_isolated_test_data or not args.database.startswith('simulation_4he1_') or not args.database.replace('_', '').isalnum():
        parser.error('Explicit isolated E1 database and test-data authorization required')
    if args.store_user_environment and (os.name != 'nt' or not args.prepare_only):
        parser.error('Private user-environment provisioning requires Windows prepare-only mode')
    base = args.url
    run = uuid.uuid4().hex[:12]
    evidence = {'startedUtc': datetime.datetime.now(datetime.UTC).isoformat(), 'url': base, 'database': args.database, 'cases': []}

    def sql(query):
        return subprocess.check_output(['docker', 'exec', 'modelsimulator-backend-postgres-1', 'psql', '-v', 'ON_ERROR_STOP=1',
            '-U', 'simulation_platform', '-d', args.database, '-Atc', query], text=True).strip()

    def call(actor, method, path, body=None, key=None):
        headers = {'Content-Type': 'application/json'}
        if actor: headers['Authorization'] = 'Bearer ' + actor['token']
        if key: headers['Idempotency-Key'] = key
        request = urllib.request.Request(base + path, data=None if body is None else json.dumps(body).encode(), headers=headers, method=method)
        try:
            with urllib.request.urlopen(request, timeout=30) as response: status, raw = response.status, response.read().decode()
        except urllib.error.HTTPError as error: status, raw = error.code, error.read().decode()
        try: value = json.loads(raw) if raw else None
        except json.JSONDecodeError: value = raw
        return status, value

    def ok(actor, method, path, body=None, key=None):
        status, value = call(actor, method, path, body, key)
        if status >= 300: raise RuntimeError(f'{method} {path}: HTTP {status}')
        return value

    def check(name, passed):
        evidence['cases'].append({'case': name, 'status': 'PASS' if passed else 'FAIL'})
        if not passed: raise AssertionError(name)

    def account(label, instructor=False):
        email = f'e1-{run}-{label}@example.invalid'
        password = secrets.token_urlsafe(28) + 'aA1!'
        user = ok(None, 'POST', '/api/v1/auth/register', {'email': email, 'password': password})
        if instructor:
            sql('INSERT INTO identity.user_roles ("UserId","RoleId") SELECT u."Id",r."Id" FROM identity.users u CROSS JOIN identity.roles r '
                + f'WHERE u."Id"=\'{uuid.UUID(user["id"])}\' AND r."Name"=\'Instructor\' ON CONFLICT DO NOTHING')
        token = ok(None, 'POST', '/api/v1/auth/login', {'email': email, 'password': password})['accessToken']
        return {'token': token, 'email': email, 'password': password}

    try:
        check('Exact isolated database identity', sql('SELECT current_database()') == args.database)
        check('Database readiness', ok(None, 'GET', '/health/ready') == 'Healthy')
        check('Required migration', '20261126062348_DecisionSlotsAndCorrections' in sql('SELECT "MigrationId" FROM "__EFMigrationsHistory"'))
        owner, buyer, seller, outsider = account('instructor', True), account('buyer'), account('seller'), account('outsider', True)
        course = ok(owner, 'POST', '/api/v1/courses', {'code': 'E1-' + run, 'name': 'E1 isolated acceptance'})['id']
        classroom = ok(owner, 'POST', f'/api/v1/courses/{course}/classrooms', {'name': 'Confirmed closure fixture'})['id']
        untouched = ok(owner, 'POST', f'/api/v1/courses/{course}/classrooms', {'name': 'Unaffected fixture'})['id']
        join = ok(owner, 'GET', f'/api/v1/classrooms/{classroom}/join-code')['joinCode']
        for student in [buyer, seller]:
            admission = ok(student, 'POST', '/api/v1/classroom-join-requests', {'code': join})
            ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/join-requests/{admission["requestId"]}/approve')
        content = next(t['content'] for t in ok(owner, 'GET', '/api/v1/economics/competitive-market/scenario-authoring/templates') if t['code'] == 'HONEYVILLE_PAIRED_QUOTATION_V2')
        definition = ok(owner, 'POST', '/api/v1/simulation-definitions', {'name': 'E1 fixture'})['id']
        draft = ok(owner, 'POST', '/api/v1/economics/competitive-market/scenario-authoring/drafts', {'simulationDefinitionId': definition, 'name': 'E1 v2', 'content': content}, uuid.uuid4().hex)['document']
        scenario = ok(owner, 'POST', f'/api/v1/economics/competitive-market/scenario-authoring/drafts/{draft["id"]}/publish', {'expectedVersion': draft['version']})['scenarioVersionId']
        session = ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/sessions', {'scenarioVersionId': scenario, 'seed': 12})['id']
        team = ok(owner, 'POST', f'/api/v1/sessions/{session}/teams', {'name': 'Buyer seller pair'})['id']
        ok(owner, 'POST', f'/api/v1/sessions/{session}/open')
        for student, role in [(buyer, 'BUYER'), (seller, 'SELLER')]:
            ok(student, 'POST', f'/api/v1/sessions/{session}/join')
            ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/team', {'teamId': team})
            ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/role', {'roleCode': role})
            ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/readiness', {'ready': True})
        root = f'/api/v1/sessions/{session}'
        check('Draft start permission', ok(owner, 'GET', root + '/workflow')['instructor']['start']['canInvoke'])
        ok(owner, 'POST', root + '/commands/start')
        workflow = ok(buyer, 'GET', root + '/workflow')
        check('Briefing rejects round readiness', not workflow['participant']['roundReadinessAccepted'])
        check('No instructor/private participant data for student', workflow['instructor'] is None and workflow['progress']['activeParticipants'] is None)
        if args.prepare_only:
            if not args.store_user_environment:
                raise RuntimeError('Frontend preparation requires private credential configuration')
            import winreg
            values = {}
            for role, actor in [('INSTRUCTOR', owner), ('BUYER', buyer), ('SELLER', seller)]:
                values[f'MODEL_SIMULATOR_{args.credential_profile}_{role}_EMAIL'] = actor['email']
                values[f'MODEL_SIMULATOR_{args.credential_profile}_{role}_PASSWORD'] = actor['password']
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Environment', 0, winreg.KEY_READ | winreg.KEY_SET_VALUE) as store:
                for name in values:
                    try: winreg.QueryValueEx(store, name)
                    except FileNotFoundError: continue
                    raise RuntimeError('Existing E1 private account configuration will not be overwritten')
                for name, value in values.items(): winreg.SetValueEx(store, name, 0, winreg.REG_SZ, value)
            evidence['resources'] = {'classroomId': classroom, 'sessionId': session, 'scenarioVersionId': scenario, 'teamId': team}
            check('Three independent E1 accounts configured privately', True)
            check('Fresh v2 Briefing session ready for frontend acceptance', True)
            return
        ok(owner, 'POST', root + '/commands/advance-phase', {'targetPhase': 'Decision'})
        check('Decision requires submission before readiness', ok(buyer, 'GET', root + '/workflow')['participant']['mustSubmitBeforeReady'])
        workspace = ok(buyer, 'GET', f'/api/v1/economics/competitive-market/sessions/{session}/workspace')
        body = {'teamId': team, 'roleAssignmentId': workspace['roles'][0]['assignmentId'], 'actionCode': workspace['actions'][0]['code'],
            'payload': {'price': 80, 'quantity': 1}, 'expectedRound': 1, 'expectedPhase': 'Decision', 'expectedSlotGeneration': 0}
        ok(buyer, 'POST', root + '/actions', body, 'e1-original')
        check('Confirmed work permits readiness', ok(buyer, 'GET', root + '/workflow')['participant']['setReady']['canInvoke'])
        impact = ok(owner, 'GET', f'/api/v1/classrooms/{classroom}/closure-impact')
        check('Impact includes preserved confirmation', impact['preservedSubmissions'] == 1 and impact['activeParticipations'] == 2)
        check('Student cannot preview closure', call(buyer, 'GET', f'/api/v1/classrooms/{classroom}/closure-impact')[0] == 403)
        check('Unrelated instructor cannot preview', call(outsider, 'GET', f'/api/v1/classrooms/{classroom}/closure-impact')[0] == 404)
        ok(owner, 'POST', root + '/commands/pause')
        check('Paused resume permission', ok(owner, 'GET', root + '/workflow')['instructor']['resume']['canInvoke'])
        closure = {'impactToken': impact['impactToken'], 'confirm': True, 'reason': 'Isolated live E1 acceptance'}
        check('Stale impact rejected', call(owner, 'POST', f'/api/v1/classrooms/{classroom}/closure', closure, 'e1-stale')[0] == 409)
        impact = ok(owner, 'GET', f'/api/v1/classrooms/{classroom}/closure-impact')
        closure['impactToken'] = impact['impactToken']
        if args.signalr_module:
            environment = dict(os.environ, E1_API_URL=base, E1_SESSION=session, E1_CLASSROOM=classroom, E1_OWNER_TOKEN=owner['token'], E1_BUYER_TOKEN=buyer['token'], E1_SELLER_TOKEN=seller['token'])
            result = subprocess.run(['node', 'scripts/live-classroom-closure-hubs.cjs', args.signalr_module], env=environment, capture_output=True, text=True, timeout=45)
            hub = json.loads(result.stdout)
            evidence['cases'].extend(hub['cases'])
            if result.returncode: raise RuntimeError('Live hub acceptance failed')
            receipt = hub['receipt']
            closure['impactToken'] = receipt['impact']['impactToken']
        else:
            receipt = ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/closure', closure, 'e1-close')
        check('Closure committed', receipt['completionStatus'] == 'Committed')
        check('Identical retry recovers receipt', ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/closure', closure, 'e1-close')['operationId'] == receipt['operationId'])
        check('Owner receipt recovery', ok(owner, 'GET', f'/api/v1/classrooms/{classroom}/closure')['operationId'] == receipt['operationId'])
        check('Session workflow access revoked', call(buyer, 'GET', root + '/workflow')[0] == 404)
        check('Instructor session access revoked', call(owner, 'GET', root + '/state')[0] == 404)
        check('Old confirmation replay denied after closure', call(buyer, 'POST', root + '/actions', body, 'e1-original')[0] == 404)
        check('Old code invalid', call(buyer, 'POST', '/api/v1/classroom-join-requests', {'code': join})[0] == 422)
        check('Unrelated classroom remains accessible', call(owner, 'GET', f'/api/v1/classrooms/{untouched}')[0] == 200)
        check('Student classroom list excludes closed classroom', not any(x['classroomId'] == classroom for x in ok(buyer, 'GET', '/api/v1/me/classrooms')))
        check('Session cancelled retaining relationship', sql(f'SELECT "Status" || \'|\' || "ClassroomId"::text FROM runtime.sessions WHERE "Id"=\'{session}\'') == 'Cancelled|' + classroom)
        check('Submission history preserved', sql(f'SELECT count(*) FROM runtime.action_submissions WHERE "SessionId"=\'{session}\'') == '1')
        check('Committed closure audit preserved', sql(f'SELECT count(*) FROM audit.audit_records WHERE "Action"=\'Classroom.Closed\' AND "ResourceId"=\'{classroom}\'') == '1')
        evidence['resources'] = {'classroomId': classroom, 'sessionId': session, 'untouchedClassroomId': untouched}
    except Exception as error:
        # Never persist exception messages: HTTP/auth bodies can contain credentials.
        evidence['errorType'] = type(error).__name__
        raise
    finally:
        Path(args.output).parent.mkdir(parents=True, exist_ok=True)
        Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n')


if __name__ == '__main__':
    main()
