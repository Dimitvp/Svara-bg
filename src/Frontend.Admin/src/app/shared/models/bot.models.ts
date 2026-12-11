/** One house table the bots keep alive, as Svara.Admin reports it (BotTableSettingDto). */
export interface BotTableSetting {
  tableName: string;
  /** Bot accounts Svara.Bots has for this table. */
  capacity: number;
  /** The most bots admins allow there; 0 = the table's bots are off. */
  maxBots: number;
  humansSeated: number;
  botsSeated: number;
  lastReportAt: string;
  limitChangedAt: string | null;
}
