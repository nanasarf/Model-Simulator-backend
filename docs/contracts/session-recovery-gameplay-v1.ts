/** Additive metadata in GET /api/v1/sessions/{id}/state (Batch 4H-C1).
 * This contract version is distinct from the scenario's gameplay version.
 */
export interface FrozenGameplayBinding {
  /** Opaque frozen identifier. An identifier alone does not establish support. */
  identifier: string;
  /** Frozen integer version; do not coerce an unknown version to 1 or 2. */
  version: number;
}

/** Intersection with the existing session recovery response; no other fields change. */
export interface SessionRecoveryGameplayMetadata {
  /** Always emitted by a C1 backend, explicitly null for an unbound scenario. */
  gameplay: FrozenGameplayBinding | null;
}

/** Older backend responses may omit the property; absence is not evidence of native gameplay. */
export type RollingDeploymentGameplayMetadata = Partial<SessionRecoveryGameplayMetadata>;
