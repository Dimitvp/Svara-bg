export type SensitiveActionType =
  | 'AdjustChipsAboveThreshold'
  | 'BanUser'
  | 'UnbanUser'
  | 'ChangeAdminRole'
  | 'DeleteData'
  | 'ResetAdminTotp';

export type DualControlStatus = 'Pending' | 'Approved' | 'Rejected' | 'Expired';

export interface DualControlRequestDto {
  id: string;
  requestedByAdminUserId: string;
  actionType: SensitiveActionType;
  payloadJson: string;
  reason: string;
  status: DualControlStatus;
  createdAt: string;
  expiresAt: string;
}
