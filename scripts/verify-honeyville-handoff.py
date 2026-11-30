"""Read-only local handoff verification. Credentials stay in environment/HKCU; output is sanitized."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import urllib.request
import uuid


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--url', default='http://localhost:5070')
    parser.add_argument('--session', required=True, type=uuid.UUID)
    parser.add_argument('--local-database', action='store_true')
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    base = args.url.rstrip('/')
    if args.local_database and base != 'http://localhost:5070':
        parser.error('Local database correlation requires the local test API URL.')
    evidence = {'url': base, 'sessionId': str(args.session), 'cases': [], 'accounts': []}

    def variable(name):
        if os.environ.get(name):
            return os.environ[name]
        if os.name == 'nt':
            import winreg
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Environment') as store:
                return winreg.QueryValueEx(store, name)[0]
        raise RuntimeError('Required private environment variable is not configured: ' + name)

    def call(path, token=None, body=None):
        headers = {'Content-Type': 'application/json'}
        if token:
            headers['Authorization'] = 'Bearer ' + token
        request = urllib.request.Request(base + path, headers=headers,
            data=json.dumps(body).encode() if body is not None else None)
        with urllib.request.urlopen(request, timeout=15) as response:
            raw = response.read().decode()
            return json.loads(raw) if raw.startswith(('{', '[')) else raw

    try:
        assert call('/health/ready') == 'Healthy'
        evidence['cases'].append({'case': 'API database readiness', 'status': 'PASS'})
        workspaces = []
        for role in ('INSTRUCTOR', 'BUYER', 'SELLER'):
            credentials = {key: variable(f'MODEL_SIMULATOR_4E_{role}_{key.upper()}') for key in ('email', 'password')}
            token = call('/api/v1/auth/login', body=credentials)['accessToken']
            identity = call('/api/v1/auth/me', token)
            assert ('Instructor' if role == 'INSTRUCTOR' else 'Student') in identity['platformRoles']
            evidence['accounts'].append({'role': role, 'userId': identity['id']})
            root = f'/api/v1/economics/competitive-market/sessions/{args.session}'
            if role == 'INSTRUCTOR':
                readiness = call(root + '/decision-readiness', token)
                assert len(readiness['teams']) == 1
            else:
                workspace = call(root + '/workspace', token)
                assert workspace['gameplay']['version'] == 2 and workspace['roles'][0]['code'] == role
                assert workspace['participantUserId'] == identity['id']
                assert workspace['decisionSlots'][0]['state'] == 'open'
                assert call(f'/api/v1/sessions/{args.session}/world/bootstrap', token)['status'] == 'ready'
                workspaces.append(workspace)
            evidence['cases'].append({'case': role + ' authenticated session access', 'status': 'PASS'})
        assert len({a['userId'] for a in evidence['accounts']}) == 3
        assert workspaces[0]['teamId'] == workspaces[1]['teamId'] == readiness['teams'][0]['teamId']
        evidence['teamId'] = workspaces[0]['teamId']
        evidence['phase'] = workspaces[0]['phase']
        evidence['cases'].append({'case': 'Separate buyer/seller accounts in same market', 'status': 'PASS'})
        if args.local_database:
            # All identifiers come from authenticated /me and are validated GUIDs before interpolation.
            ids = ','.join("'" + str(uuid.UUID(a['userId'])) + "'" for a in evidence['accounts'])
            sql = ('SELECT json_build_object(\'database\', current_database(), \'migration\', '
                   '(SELECT "MigrationId" FROM "__EFMigrationsHistory" WHERE "MigrationId" = '
                   "'20261126062348_DecisionSlotsAndCorrections'), 'accountIds', "
                   f'(SELECT json_agg("Id" ORDER BY "Id") FROM identity.users WHERE "Id" IN ({ids})))::text;')
            value = subprocess.check_output(['docker', 'exec', 'modelsimulator-backend-postgres-1',
                'psql', '-v', 'ON_ERROR_STOP=1', '-U', 'simulation_platform', '-d', 'simulation_platform', '-Atc', sql], text=True)
            database = json.loads(value)
            assert database['migration'] == '20261126062348_DecisionSlotsAndCorrections'
            assert sorted(database['accountIds']) == sorted(a['userId'] for a in evidence['accounts'])
            evidence['database'] = database
            evidence['cases'].append({'case': 'API identities correlated with migrated local target database', 'status': 'PASS'})
    except Exception as error:
        # Provider response bodies and authentication inputs are never emitted.
        evidence['cases'].append({'case': 'Handoff verification', 'status': 'BLOCKED', 'detail': type(error).__name__})
    Path(args.output).write_text(json.dumps(evidence, indent=2) + '\n', encoding='utf-8')
    passed = all(c['status'] == 'PASS' for c in evidence['cases'])
    print(json.dumps({'status': 'PASS' if passed else 'BLOCKED', 'cases': len(evidence['cases']), 'evidence': args.output}))
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
