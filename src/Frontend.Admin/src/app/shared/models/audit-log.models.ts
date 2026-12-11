export interface AuditLogEntryDto {
  id: string;
  actorAdminUserId: string;
  action: string;
  targetType: string | null;
  targetId: string | null;
  reason: string | null;
  occurredAt: string;
}
