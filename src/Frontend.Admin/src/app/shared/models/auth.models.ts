export interface LoginResponse {
  requiresEnrollment: boolean;
  requiresTotp: boolean;
  pendingToken: string;
}

export interface SessionResponse {
  sessionToken: string;
  displayName: string;
}

export interface BeginEnrollmentResponse {
  otpAuthUri: string;
  manualEntrySecret: string;
}

export interface ConfirmEnrollmentResponse {
  sessionToken: string;
  backupCodes: string[];
}

export interface StepUpResponse {
  stepUpToken: string;
}

export interface PendingTotpResetResponse {
  requestId: string | null;
  requestedByDisplayName: string | null;
  reason: string | null;
  createdAt: string | null;
}

export interface AdminUserSummary {
  id: string;
  email: string;
  displayName: string;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
}
