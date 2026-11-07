# Classroom and session admission verification — 2026-10-10

> **Superseded in part:** session codes and session join requests are retired. See [classroom-session-workflow.md](./classroom-session-workflow.md).

## Contracts and diagnosis
Vite `/api` proxy is active. The live target is http://127.0.0.1:5070 (the configured default is http://localhost:5070).
Instructor nana@instruct.com owns classroom 55f176d6-beb5-495d-924e-803bba3004e3. Authenticated GET `/api/v1/classrooms/{id}` returned 200, not 404. The historical detail-request 404 was not reproduced.
The canonical GET `/api/v1/classrooms/{id}/join-code` returned 404 because this existing classroom had zero persisted join-code rows. Current classroom creation already creates a code transactionally. Missing-code GET remains read-only and now returns ProblemDetails with `classroom.join_code_missing`, detail, errorCode, and traceId. Unauthorized classroom/code access remains 404.
The card offers Generate class code via existing POST `/api/v1/classrooms/{id}/join-code/rotate`, preserves ProblemDetails, and disables automatic retries/focus/reconnect refetch on code failures. Copy and Rotate work against persisted codes.
Unlaunched sessions return Draft; the session list now opens their existing setup/admission page instead of the runtime.

## Admission contracts
Student POST `/api/v1/classroom-join-requests` and `/api/v1/session-join-requests` both accept `{ "code": "..." }`. Codes are trimmed and case normalized. A new request returns 202 Pending; an existing pending request returns 200 with the same request ID; actual membership/participation returns 200 Approved.
Instructor queues: GET `/api/v1/classrooms/{id}/join-requests` and `/api/v1/sessions/{id}/join-requests`. Approval: POST those paths followed by `/{requestId}/approve` (200).
Recovery uses GET `/api/v1/classroom-join-requests/mine`, `/session-join-requests/mine`, `/me/classrooms`, and `/me/sessions`. Membership is authoritative over request history. Rejected requests retain retry guidance.
A nonmember session join returns 422, title `session.classroom_membership_required`, detail `Approved classroom membership is required.`, traceId, and nullable validationIssues. The frontend explains classroom approval first; a pending classroom request gets a specific waiting message. Exact owning-classroom membership is required and remains enforced.

## Actual browser acceptance
Instructor nana@instruct.com; disposable Student admission-1791614246173@example.test.
Existing classroom 251 and existing Draft session 3322cc73-c2b4-401a-b7b0-aff19d9d6f01 use published CompetitiveMarket scenario version 1.
- Classroom details 200; initial code GET 404; Generate POST 200; subsequent GET 200; copy verified through clipboard.
- Session request before enrollment 422 with exact membership-required ProblemDetails; friendly UI message verified.
- Classroom request 202 Pending; repeated request 200 same ID; instructor approval 200; roster and Student refresh recover membership.
- Session code visible in setup; session request 202 Pending; repeated request 200 same ID; instructor approval 200; Student refresh recovers assigned session.
- Participant teamId is null, isReady false, and no simulation role assignment exists.
- Already-participant request 200 Approved.
- Additional negative-test classroom d9c41281-0057-4dbd-b331-51229ffe3c82 and session 8c82397d-b0ca-432a-8d85-933d072ed283: Student belonging only to classroom 251 is rejected with 422 membership-required.
The disposable account and clearly named cross-classroom verification resources remain in the local development database. No credentials/tokens are recorded here. No runtime or AI changes, no migrations, no automatic commit.

## Verification
Backend admission-focused integration: 42 passed / 0 failed, including secure ownership, persistence, revoked code, duplicate safety, exact classroom scope, and no automatic team/role/readiness assignment. Backend compilation passed.
Frontend final verification is recorded in the completion report. The browser evidence is stored in ignored `.artifacts/acceptance-browser/admission-live.json`.
