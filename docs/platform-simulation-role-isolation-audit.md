# Platform and simulation role isolation audit

Date: 2026-10-10

## Finding and root cause

The committed `Shell.workspaceForPath` selected Student only for `/student/**` and selected Instructor for every other route. `/simulation/{id}` was a shared route, so opening a simulation reset the shell to Instructor Workspace. `SimulationWorkspace` also showed instructor controls based on the account's platform role, while the runtime's simulation `roleCode` was a separate value. The route itself did not cause backend elevation; the platform shell selection was incorrect.

Classification: **DATA EXPOSURE, with no tested privilege escalation.** The Student recovery implementation returned every participant's user ID, team and readiness state. Student history included any event lacking a team ID, including unscoped instructor events. The realtime publisher sent full event payloads to the shared session group. The simulation action endpoint also needed an explicit participant/team check and a Running lifecycle check at its API boundary. The audit added regression coverage for these boundaries. No Instructor operation succeeded with a Student-only identity.

## Changes

- Added authenticated `GET /api/v1/auth/me`. It derives identity from the authenticated subject and returns `id`, `email`, and `platformRoles` from ASP.NET Identity. JWT role claims are refreshed against Identity at token validation, so stale or forged role claims do not grant platform access.
- The browser now resolves platform identity from `/auth/me` after login and refresh. Account transitions clear old credentials and the query cache.
- Added an explicit platform-workspace context. A Student-only account stays in Student Workspace on shared runtime routes. Dual-role accounts keep the selected workspace on shared routes; the conservative initial workspace is Student. Student links use `/student/sessions/{id}` and Instructor links use `/instructor/sessions/{id}/runtime`, both guarded by their platform role.
- Runtime requests state/history with an explicit `view=student` or `view=instructor`. Instructor views still require ownership; wrong-owner resources remain masked as 404.
- Student recovery returns only the current participant, that participant's current-team role assignments/actions/submissions, and a snapshot for the current team. It withholds the current-round snapshot until Results/Discussion. Instructor-only macro view/shock capabilities are stripped from Student projections, and the API rejects the instructor shock action.
- Student history allows only safe lifecycle events and explicitly team-scoped completed execution events, with event data reduced to the round number. Unknown/private event types fail closed.
- SignalR session joins require either participation or ownership. Students join only the session group. The event publisher sends a generic `SessionStateChanged` invalidation with the session ID, never the original event name or payload; clients retrieve data through authorized HTTP recovery.
- Student action submissions must match their current participant team, be submitted while the session is Running, use their active assignment/capability, and satisfy the model phase/rule validation.
- Nullable setup/recovery collections and nested team/role collections normalize to empty lists. Waiting-room text identifies missing team or role without displaying raw IDs.

## Authorization evidence

- Student `/api/v1/auth/me`: 200 with only the Student platform role for the Student test account.
- Integration tests issue signed JWTs and mutate a Student token to contain a stale Instructor claim. API token validation replaces role claims from Identity. Every discovered Instructor-policy endpoint (over 30 routes; 34 endpoints exercised live) returns 403.
- Nine direct Instructor URLs render the existing Access Restricted page for a Student.
- Student Instructor runtime view is 403. Instructor A can access their session; Instructor B receives 404 for state, setup, and lifecycle actions.
- A Student simulation role of `GOVERNMENT` does not grant platform permissions. Attempts to submit another participant's assignment, submit during the wrong phase, or invoke an Instructor action fail.
- Two-team tests assert Student A's recovery does not contain Student B's participant identity, private action payload, team ID, or unreleased event data. CompetitiveMarket tests assert team B's buyer valuation and the current unreleased snapshot do not appear in team A's recovery; the team A value appears only after Results.
- SignalR tests and live checks verify own participant join works; nonmember, other-session, arbitrary-team, and Instructor-only group joins fail. Broadcast content excludes private decision, shock, seed, team, and user data.
- Live same-tab transition Instructor → logout → Student → open runtime remained in Student Workspace and returned only that Student's participant projection. Student → logout → Instructor returned to Instructor Workspace.

## Runtime gaps for the next milestone

- CompetitiveMarket page is a placeholder. It receives a safe projection but does not provide a model-specific market workflow (orders, predictions, clearing results and round interaction).
- ShortRunMacro displays role-authorized macro indicators and explanations but lacks its model-specific policy decision interface and round workflow.
- Unknown model/version pairs show an unavailable-adapter message; they have no registered client UI.
- A generic capability-filtered action panel exists, but it does not replace the model-specific gameplay and learning flows above.

This security change does not implement the game runtime. No migration was required.

## Verification

- Backend integration suite: 129 passed, 0 failed (including signed-JWT role denial, recovery privacy, CompetitiveMarket team isolation, action ownership/phase checks, SignalR authorization and sanitized events).
- Frontend: 118 passed, 0 failed; TypeScript passed; Vite production build passed.
- Live browser: Student and Instructor shells, nine Instructor routes, 34 Instructor management API calls, own/other session recovery, same-tab account switching, no-team/no-role lobbies and SignalR membership checks passed.
- The authorization suite verifies endpoint policy denial before endpoint business execution. Resource-based ownership is separately verified for session recovery/setup/lifecycle.
