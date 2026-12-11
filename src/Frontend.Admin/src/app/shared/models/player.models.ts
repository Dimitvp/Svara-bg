export interface PlayerEntry {
  id: string;
  userName: string;
  email: string;
  chips: number;
  isBanned: boolean;
  lockoutEnd: string | null;
}

export interface PlayerReplenishmentEntry {
  id: string;
  userId: string;
  amountAdded: number;
  balanceBefore: number;
  balanceAfter: number;
  reason: string;
  triggeredAt: string;
  note: string | null;
}

export interface PlayerDetail extends PlayerEntry {
  roles: string[];
  recentReplenishments: PlayerReplenishmentEntry[];
}

export interface PagedResult<T> {
  items: T[];
  total: number;
  page: number;
  size: number;
}
