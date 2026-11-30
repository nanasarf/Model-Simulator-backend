"""Opt-in HTTP acceptance against a real API. Creates additive synthetic test data only.

Requires Python 3.12+, --allow-test-data and an existing instructor login in
MODEL_SIMULATOR_TEST_EMAIL / MODEL_SIMULATOR_TEST_PASSWORD. No credentials are logged.
Use --bootstrap-local-instructor ONLY with the repository's local Docker database.
"""
import argparse
import concurrent.futures
import datetime
import hashlib
import json
import os
from pathlib import Path
import secrets
import subprocess
import urllib.error
import urllib.parse
import urllib.request
import uuid


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--url', default='http://localhost:5070')
    parser.add_argument('--allow-test-data', action='store_true')
    parser.add_argument('--bootstrap-local-instructor', action='store_true')
    parser.add_argument('--prepare-only', action='store_true', help='Prepare one buyer/seller pair in a fresh v2 Briefing session')
    parser.add_argument('--store-user-environment', action='store_true', help='Windows local bootstrap only: store generated credentials privately in the current user environment')
    parser.add_argument('--signalr-module', help='Path to installed @microsoft/signalr package')
    parser.add_argument('--output', required=True, help='Sanitized JSON evidence path')
    args = parser.parse_args()
    if not args.allow_test_data:
        parser.error('Explicit --allow-test-data is required; this creates persistent synthetic records.')
    base = args.url.rstrip('/')
    if args.bootstrap_local_instructor and base != 'http://localhost:5070':
        parser.error('Local bootstrap is restricted to http://localhost:5070.')
    if args.store_user_environment and (os.name != 'nt' or not args.prepare_only or not args.bootstrap_local_instructor):
        parser.error('Private user-environment provisioning requires Windows local bootstrap with --prepare-only.')
    run = uuid.uuid4().hex[:12]
    evidence = {'run': run, 'startedUtc': datetime.datetime.now(datetime.UTC).isoformat(),
                'url': base, 'cases': [], 'resources': []}
    evidence['commit'] = subprocess.check_output(['git', 'rev-parse', 'HEAD'], text=True).strip()
    evidence['apiProgramSha256'] = hashlib.sha256(Path('src/SimulationPlatform.Api/Program.cs').read_bytes()).hexdigest()
    evidence['productionDiffSha256'] = hashlib.sha256(subprocess.check_output(['git', 'diff', '--', 'src'])).hexdigest()
    evidence['accounts'] = []

    def record(name, passed, detail):
        evidence['cases'].append({'case': name, 'status': 'PASS' if passed else 'FAIL', 'detail': detail})
        if not passed:
            raise AssertionError(name + ': ' + str(detail))

    def request(actor, method, path, body=None, key=None):
        headers = {'Content-Type': 'application/json'}
        if actor:
            headers['Authorization'] = 'Bearer ' + actor['token']
        if key:
            headers['Idempotency-Key'] = key
        data = None if body is None else json.dumps(body).encode()
        req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=30) as response:
                status, raw = response.status, response.read().decode()
        except urllib.error.HTTPError as error:
            status, raw = error.code, error.read().decode()
        try:
            value = json.loads(raw) if raw else None
        except json.JSONDecodeError:
            value = raw
        return status, value

    def ok(actor, method, path, body=None, key=None):
        status, value = request(actor, method, path, body, key)
        if status >= 300:
            # Only error code/trace ID, never echo private payloads, login bodies or tokens.
            code = value.get('title', 'http-error') if isinstance(value, dict) else 'http-error'
            raise RuntimeError(f'{method} {path}: HTTP {status} {code}')
        return value

    def expect(name, actor, method, path, body, status, code=None, key=None):
        actual, value = request(actor, method, path, body, key)
        record(name, actual == status and (code is None or value.get('title') == code),
               {'http': actual, 'code': value.get('title') if isinstance(value, dict) else None})
        return value

    def account(label):
        email = f'acceptance-{run}-{label}@example.invalid'
        password = os.environ.get('MODEL_SIMULATOR_TEST_NEW_ACCOUNT_PASSWORD') or secrets.token_urlsafe(28) + 'aA1!'
        user = ok(None, 'POST', '/api/v1/auth/register', {'email': email, 'password': password})
        evidence['accounts'].append({'label': label, 'userId': user['id']})
        return {'id': user['id'], 'email': email, 'password': password}

    def login(user):
        result = ok(None, 'POST', '/api/v1/auth/login', {'email': user['email'], 'password': user['password']})
        user['token'] = result['accessToken']
        return user

    try:
        record('API health', ok(None, 'GET', '/health') == 'Healthy', 'HTTP health endpoint')
        record('API database readiness', ok(None, 'GET', '/health/ready') == 'Healthy', 'API-scoped migration, table and Identity readiness')
        if args.bootstrap_local_instructor:
            owner = account('instructor')
            # Established scripts/assign-instructor-role.sql procedure; no membership is inserted.
            target = subprocess.check_output(['docker', 'exec', 'modelsimulator-backend-postgres-1',
                'psql', '-U', 'simulation_platform', '-d', 'simulation_platform', '-Atc',
                'SELECT current_database()'], text=True).strip()
            if target != 'simulation_platform':
                raise RuntimeError('Unexpected bootstrap database')
            sql = ('INSERT INTO identity.user_roles ("UserId", "RoleId") '
                   'SELECT u."Id", r."Id" FROM identity.users u CROSS JOIN identity.roles r '
                   f'WHERE u."Id" = \'{owner["id"]}\' AND r."Name" = \'Instructor\' ON CONFLICT DO NOTHING;')
            subprocess.run(['docker', 'exec', 'modelsimulator-backend-postgres-1', 'psql', '-v',
                'ON_ERROR_STOP=1', '-U', 'simulation_platform', '-d', 'simulation_platform', '-c', sql],
                check=True, capture_output=True)
        else:
            owner = {'email': os.environ['MODEL_SIMULATOR_TEST_EMAIL'],
                     'password': os.environ['MODEL_SIMULATOR_TEST_PASSWORD']}
        login(owner)
        identity = ok(owner, 'GET', '/api/v1/auth/me')
        record('Instructor Identity authorization', 'Instructor' in identity['platformRoles'], 'Real login and Identity role')
        students = [login(account('student' + str(i))) for i in range(2 if args.prepare_only else 4)]
        course = ok(owner, 'POST', '/api/v1/courses', {'code': '4E-' + run, 'name': 'Synthetic acceptance ' + run})['id']
        classroom = ok(owner, 'POST', f'/api/v1/courses/{course}/classrooms', {'name': '4E ' + run})['id']
        join = ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/join-code/rotate')['joinCode']
        for student in students:
            admission = ok(student, 'POST', '/api/v1/classroom-join-requests', {'code': join})
            ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/join-requests/{admission["requestId"]}/approve')
        record('Classroom admission', True, 'Four separate student accounts requested admission; instructor approved through API')
        templates = ok(owner, 'GET', '/api/v1/economics/competitive-market/scenario-authoring/templates')
        definition = ok(owner, 'POST', '/api/v1/simulation-definitions', {'name': '4E ' + run})['id']

        def setup(version):
            code = 'HONEYVILLE_PAIRED_QUOTATION' + ('_V2' if version == 2 else '')
            content = json.loads(json.dumps(next(t['content'] for t in templates if t['code'] == code)))
            if version == 2:
                next(r for r in content['roles'] if r['code'] == 'BUYER')['seePrivateInformation'] = False
            draft = ok(owner, 'POST', '/api/v1/economics/competitive-market/scenario-authoring/drafts',
                {'simulationDefinitionId': definition, 'name': f'4E policy {version} {run}', 'content': content}, uuid.uuid4().hex)
            doc = draft['document']
            scenario = ok(owner, 'POST', f'/api/v1/economics/competitive-market/scenario-authoring/drafts/{doc["id"]}/publish',
                          {'expectedVersion': doc['version']})['scenarioVersionId']
            session = ok(owner, 'POST', f'/api/v1/classrooms/{classroom}/sessions', {'scenarioVersionId': scenario, 'seed': 12})['id']
            teams = [ok(owner, 'POST', f'/api/v1/sessions/{session}/teams', {'name': 'Pair ' + str(i)})['id'] for i in range(len(students) // 2)]
            ok(owner, 'POST', f'/api/v1/sessions/{session}/open')
            assignments = []
            for i, student in enumerate(students):
                ok(student, 'POST', f'/api/v1/sessions/{session}/join')
                ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/team', {'teamId': teams[i // 2]})
                lobby = ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/role', {'roleCode': 'BUYER' if i % 2 == 0 else 'SELLER'})
                assignments.append(lobby)
                ok(student, 'PUT', f'/api/v1/sessions/{session}/participants/me/readiness', {'ready': True})
            ok(owner, 'POST', f'/api/v1/sessions/{session}/commands/start')
            evidence['resources'].append({'classroomId': classroom, 'sessionId': session,
                'scenarioVersionId': scenario, 'policyVersion': version, 'teamIds': teams})
            return session, teams

        session, teams = setup(2)
        if args.prepare_only:
            if args.store_user_environment:
                # User-scoped environment is a local configuration store, never source control.
                # Refuse overwriting another handoff's credentials. Values are never printed.
                import winreg
                with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Environment', 0, winreg.KEY_READ | winreg.KEY_SET_VALUE) as store:
                    values = {}
                    for role, actor in [('INSTRUCTOR', owner), ('BUYER', students[0]), ('SELLER', students[1])]:
                        values[f'MODEL_SIMULATOR_4E_{role}_EMAIL'] = actor['email']
                        values[f'MODEL_SIMULATOR_4E_{role}_PASSWORD'] = actor['password']
                    for name in values:
                        try:
                            winreg.QueryValueEx(store, name)
                        except FileNotFoundError:
                            continue
                        raise RuntimeError('Existing private handoff variables found; do not overwrite without operator review.')
                    for name, value in values.items():
                        winreg.SetValueEx(store, name, 0, winreg.REG_SZ, value)
                record('Private local credentials configured', True, 'Six MODEL_SIMULATOR_4E_* variables stored for current Windows user; no credentials in evidence')
            record('Three-account v2 handoff prepared', True, {'sessionId': session, 'teamId': teams[0], 'phase': 'Briefing'})
            return 0
        root = f'/api/v1/sessions/{session}'
        market = f'/api/v1/economics/competitive-market/sessions/{session}'
        def workspace(i=0):
            return ok(students[i], 'GET', market + '/workspace')
        def phase(value):
            return ok(owner, 'POST', root + '/commands/advance-phase', {'targetPhase': value})
        def quote(i, price, generation=0, quantity=1):
            w = workspace(i)
            return {'teamId': teams[i // 2], 'roleAssignmentId': w['roles'][0]['assignmentId'],
                    'actionCode': w['actions'][0]['code'], 'payload': {'price': price, 'quantity': quantity},
                    'expectedRound': 1, 'expectedPhase': 'Decision', 'expectedSlotGeneration': generation}
        initial = workspace()
        record('Frozen policy and world binding', initial['protocolVersion'] == 2 and initial['gameplay']['version'] == 2,
               {'sessionId': session, 'world': initial['world']})
        record('Briefing has no released results', initial['releasedResult'] is None, 'No initialization result represented as outcome')
        record('Frozen private-information toggle enforced', initial['buyerInformation'] is None and workspace(1)['sellerInformation'] is not None,
               'Buyer toggle disabled; seller own-side capability retained')
        phase('Decision')
        body = quote(0, 100)
        expect('Anonymous submission denied', None, 'POST', root + '/actions', body, 401, key='anonymous')
        expect('Fixed quantity', students[0], 'POST', root + '/actions', quote(0, 100, quantity=2), 422, 'market.quantity_fixed', 'quantity')
        wrong = dict(body, actionCode=workspace(1)['actions'][0]['code'])
        expect('Wrong-side submission denied', students[0], 'POST', root + '/actions', wrong, 422, 'capability.denied', 'wrong-side')
        expect('Missing confirmations block close', owner, 'POST', root + '/commands/advance-phase', {'targetPhase': 'Locked'}, 422)
        receipt = expect('Buyer confirmation without presence', students[0], 'POST', root + '/actions', body, 202, key='buyer-initial')
        retry = expect('Identical retry', students[0], 'POST', root + '/actions', body, 202, key='buyer-initial')
        record('Retry receipt identity', receipt['id'] == retry['id'], 'Same durable acknowledgment')
        with concurrent.futures.ThreadPoolExecutor(2) as pool:
            tasks = [pool.submit(request, students[0], 'POST', root + '/actions', body, 'buyer-initial') for _ in range(2)]
            retries = [task.result() for task in tasks]
        record('Concurrent identical retries', all(s == 202 and v['id'] == receipt['id'] for s, v in retries), 'No second quotation opportunity')
        expect('Distinct confirmation conflicts', students[0], 'POST', root + '/actions', quote(0, 110), 409, 'market.quotation_already_confirmed', 'distinct')
        readiness = ok(owner, 'GET', market + '/decision-readiness')
        record('Missing seller blocks readiness', not readiness['teams'][0]['canExecute'], 'Required seller absent')
        correction = {'teamId': teams[0], 'period': 1, 'actionCode': body['actionCode'], 'expectedGeneration': 0, 'reason': 'Synthetic mistaken quotation correction'}
        expect('Student cannot reopen', students[0], 'POST', market + '/quotation-slots/reopen', correction, 403, key='student-correction')
        expect('Correction requires reason', owner, 'POST', market + '/quotation-slots/reopen', dict(correction, reason=''), 422, key='empty-reason')
        audit = expect('Instructor reopens', owner, 'POST', market + '/quotation-slots/reopen', correction, 200, key='correction')
        w = workspace()
        slot = w['decisionSlots'][0]
        record('Reopened generation and audit', slot['generation'] == 1 and slot['correctionPending'] and
               slot['corrections'][0]['voidedSubmissionId'] == receipt['id'], {'generation': slot['generation'], 'correctionId': audit['id']})
        expect('Superseded retry rejected', students[0], 'POST', root + '/actions', body, 409, 'decision.confirmation_superseded', 'buyer-initial')
        expect('Stale generation rejected', students[0], 'POST', root + '/actions', quote(0, 80), 409, 'decision.slot_stale', 'stale')
        expect('Unresolved correction blocks execution', owner, 'POST', root + '/commands/advance-phase', {'targetPhase': 'Locked'}, 422)
        expect('Student deliberately reconfirms', students[0], 'POST', root + '/actions', quote(0, 80, 1), 202, key='buyer-corrected')
        expect('Missing seller still blocks close', owner, 'POST', root + '/commands/advance-phase', {'targetPhase': 'Locked'}, 422)
        expect('Seller confirms', students[1], 'POST', root + '/actions', quote(1, 20), 202, key='seller')
        # Race competing confirmations for the OTHER buyer. No arbitrary winner expectation.
        with concurrent.futures.ThreadPoolExecutor(2) as pool:
            tasks = [pool.submit(request, students[2], 'POST', root + '/actions', quote(2, price), 'race-' + str(price)) for price in (50, 55)]
            responses = [task.result() for task in tasks]
        record('Concurrent distinct confirmations', sorted(r[0] for r in responses) == [202, 409],
               {'statuses': [r[0] for r in responses], 'selection': 'first successfully committed'})
        expect('Second market seller', students[3], 'POST', root + '/actions', quote(3, 80), 202, key='seller-two')
        record('Private opposing quotation absent', all(s['actionCode'] == workspace(1)['actions'][0]['code'] for s in workspace(1)['submissions']), 'Only own submitting-account receipts exposed')
        foreign = dict(quote(0, 80, 1), teamId=teams[1])
        expect('Cross-team submission denied', students[0], 'POST', root + '/actions', foreign, 404, key='cross-team')
        expect('Cross-team bootstrap denied', students[0], 'GET', root + '/world/bootstrap?teamId=' + teams[1], None, 404)
        for student in students:
            ok(student, 'PUT', root + '/rounds/current/readiness', {'ready': True})
        ready = ok(owner, 'GET', market + '/decision-readiness')
        record('Decision requirements complete', all(not t['blockers'] and not t['canExecute'] for t in ready['teams']), 'Complete requirements; execution still disabled until Locked')
        phase('Locked')
        ready = ok(owner, 'GET', market + '/decision-readiness')
        record('Authoritative execution readiness', all(t['canExecute'] for t in ready['teams']), 'Both independent markets executable in Locked')
        ok(owner, 'POST', root + '/rounds/current/execute', {'teamId': teams[0], 'executionId': str(uuid.uuid4())})
        expect('Double execution rejected', owner, 'POST', root + '/rounds/current/execute',
               {'teamId': teams[0], 'executionId': str(uuid.uuid4())}, 409, 'round.already_executed')
        record('Unreleased results protected', workspace()['releasedResult'] is None, 'Executed but awaiting instructor release')
        hidden = ok(students[0], 'GET', root + '/world/bootstrap')
        record('Unreleased projection protected', 'quantityExchanged' not in json.dumps(hidden), 'No economic result before release')
        expect('Reopening after execution rejected', owner, 'POST', market + '/quotation-slots/reopen', dict(correction, expectedGeneration=1), 409, 'decision.correction_closed', 'too-late')
        expect('Release blocked until all teams execute', owner, 'POST', root + '/commands/advance-phase', {'targetPhase': 'Results'}, 422, 'round.not_executed')
        ok(owner, 'POST', root + '/rounds/current/execute', {'teamId': teams[1], 'executionId': str(uuid.uuid4())})
        record('Final instructor execution releases Results', workspace()['phase'] == 'Results', 'Existing handler automatically transitions after all teams complete')
        released = workspace()['releasedResult']
        record('Corrected quotation sets midpoint', released['period'] == 1 and float(released['price']) == 50 and released['quantityExchanged'] == 1,
               {'period': released['period'], 'price': released['price'], 'quantity': released['quantityExchanged'], 'expected': '(80 + 20) / 2 = 50; superseded bid 100 excluded'})
        other = workspace(2)['releasedResult']
        record('Non-crossing quotations do not trade', other['quantityExchanged'] == 0, 'Bid 50 or 55 is below ask 80')
        for stage in ('Reflection', 'Completed'):
            phase(stage)
            result = workspace()['releasedResult']
            record(stage + ' result period', result['period'] == 1 and float(result['price']) == 50, 'Origin period retained')
        # Earlier policy remains independently publishable and starts without slots.
        old_session, _ = setup(1)
        old_market = f'/api/v1/economics/competitive-market/sessions/{old_session}'
        old = ok(students[0], 'GET', old_market + '/workspace')
        record('Earlier policy compatibility', old['protocolVersion'] == 1 and old['gameplay']['version'] == 1 and 'decisionSlots' not in old,
               {'sessionId': old_session})
        for i, student in enumerate(students):
            old_workspace = ok(student, 'GET', old_market + '/workspace')
            record('Policy v1 unchanged quantity limit ' + str(i), old_workspace['actions'][0]['inputs'][1]['maximum'] == 1000,
                   'Native quantity limit retained; no slot generation required')
        expect('Existing cross-session target rejected', students[0], 'POST', f'/api/v1/sessions/{old_session}/actions', body,
               404, key='cross-session')
        expect('Unknown-session privacy', students[0], 'GET', f'/api/v1/economics/competitive-market/sessions/{uuid.uuid4()}/workspace', None, 404)
        if args.signalr_module:
            # The v1 session shares the exact Honeyville world binding; hub admission is policy-independent.
            env = dict(os.environ, ACCEPTANCE_URL=base, ACCEPTANCE_TOKEN=students[0]['token'],
                       ACCEPTANCE_PEER_TOKEN=students[1]['token'], ACCEPTANCE_OWNER_TOKEN=owner['token'], ACCEPTANCE_SESSION=old_session)
            result = subprocess.run(['node', str(Path(__file__).with_name('live-honeyville-hubs.cjs')), args.signalr_module],
                                    env=env, text=True, capture_output=True, timeout=60)
            record('Live SignalR transports and recovery', result.returncode == 0, result.stdout.strip() or 'See sanitized hub failure')
        else:
            evidence['cases'].append({'case': 'Live SignalR transports', 'status': 'NOT RUN', 'detail': '--signalr-module not supplied'})
        old_root = f'/api/v1/sessions/{old_session}'
        ok(owner, 'POST', old_root + '/commands/advance-phase', {'targetPhase': 'Decision'})
        for i, student in enumerate(students):
            old_workspace = ok(student, 'GET', old_market + '/workspace')
            legacy = {'teamId': old_workspace['teamId'], 'roleAssignmentId': old_workspace['roles'][0]['assignmentId'],
                      'actionCode': old_workspace['actions'][0]['code'], 'payload': {'price': 100 if i % 2 == 0 else 20, 'quantity': 2},
                      'expectedRound': 1, 'expectedPhase': 'Decision'}
            expect('Policy v1 native two-unit submission ' + str(i), student, 'POST', old_root + '/actions', legacy, 202, key='legacy-' + str(i))
            ok(student, 'PUT', old_root + '/rounds/current/readiness', {'ready': True})
        ok(owner, 'POST', old_root + '/commands/advance-phase', {'targetPhase': 'Locked'})
        for team in evidence['resources'][-1]['teamIds']:
            ok(owner, 'POST', old_root + '/rounds/current/execute', {'teamId': team, 'executionId': str(uuid.uuid4())})
        legacy_result = ok(students[0], 'GET', old_market + '/workspace')['releasedResult']
        record('Policy v1 native execution unchanged', legacy_result['quantityExchanged'] == 2 and float(legacy_result['price']) == 60,
               'Two-unit quote remains two units at midpoint 60; no v2 restriction leaked')
        for stage in ('Reflection', 'Completed'):
            ok(owner, 'POST', old_root + '/commands/advance-phase', {'targetPhase': stage})
        prepared_session, _ = setup(2)
        record('Fresh v2 browser test session prepared', True, {'sessionId': prepared_session, 'phase': 'Briefing', 'confirmations': 0})
    except Exception as error:
        evidence['blocker'] = str(error)
        evidence['cases'].append({'case': 'Remaining sequence', 'status': 'BLOCKED', 'detail': str(error)})
    finally:
        evidence['finishedUtc'] = datetime.datetime.now(datetime.UTC).isoformat()
        Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
        print(json.dumps({'run': run, 'cases': len(evidence['cases']), 'blocker': evidence.get('blocker'), 'evidence': args.output}))
    return 1 if evidence.get('blocker') or any(c['status'] == 'FAIL' for c in evidence['cases']) else 0


if __name__ == '__main__':
    raise SystemExit(main())
