# Classroom → Session → Team → Role → Ready workflow

The classroom is the only membership/security boundary. Students never use a session code.
This supersedes the session-code and session-join-request sections of
`classroom-session-admission-verification.md` and `frontend-integration-handoff.md`.

## Flow
1. Instructor creates a classroom and shares its classroom code.
2. Student `POST /api/v1/classroom-join-requests {code}`; instructor approves → classroom member.
3. Instructor creates a session, picks a scenario, creates teams (role template derives from the scenario), then `POST /sessions/{id}/open`.
4. Student `GET /classrooms/{id}/sessions`, then `POST /sessions/{id}/join` (no body).
5. Student `PUT /sessions/{id}/participants/me/team {teamId}` and `PUT /sessions/{id}/participants/me/role {roleCode}`, then marks ready.
6. `GET /sessions/{id}/lobby` returns teams, capacity, role distribution and the caller's selection.
7. Instructor monitors setup (blockers `session.team.empty`, `session.team.role_minimum_not_met`), may move/reassign, then starts.

## Rules
- New sessions start closed (`isOpen=false`); opening requires at least one team. `POST /sessions/{id}/close` stops new joins.
- Errors: `team.full`, `role.capacity_reached` (409), `session.admission_closed` (409), `session.participation_removed` (422, removed students cannot self-rejoin).
- Completed sessions are read-only (`isReadOnly=true`); released results stay viewable.
- Retired: session join-code, session join-request and eligible-member endpoints. `POST /session-join-requests` and `/session-joins` return 422 `session.join_code_retired`.
- `DELETE /classrooms/{id}` soft-deletes (`DeletedAt/DeletedBy`): the classroom disappears from all lists, its code is invalid, its sessions return 404 through the API/hub, and all rows are preserved. No purge exists yet.
- Lobby logic takes an opaque member id, so guest/temporary identities can be added later. Simulation role is never a platform role.
