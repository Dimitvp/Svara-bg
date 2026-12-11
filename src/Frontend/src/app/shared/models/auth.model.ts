export interface TokenResponse {
  access_token:  string;
  token_type:    string;
  expires_in:    number;
  refresh_token?: string;
  scope?:        string;
}

export interface UserInfo {
  sub:            string;
  email?:         string;
  name:           string;
  chips?:         number;
  picture?:       string;
  avatarOffsetX?: number;
  avatarOffsetY?: number;
  avatarZoom?:    number;
  isGuest?:       boolean;
}

export interface UsernameHistoryEntry {
  username:  string;
  changedAt: string;
}

export interface ChipHistoryEntry {
  amountAdded:   number;
  balanceBefore: number;
  balanceAfter:  number;
  reason:        string;
  triggeredAt:   string;
  note:          string | null;
}

export interface ProfileDto {
  userId:               string;
  username:             string;
  email:                string;
  chips:                number;
  avatarUrl:            string | null;
  avatarOffsetX:        number | null;
  avatarOffsetY:        number | null;
  avatarZoom:           number | null;
  lastUsernameChangedAt: string | null;
  canChangeUsername:    boolean;
  nextUsernameChangeAt: string | null;
  usernameHistory:      UsernameHistoryEntry[];
}
