namespace Svara.Identity.Domain;

public enum ReplenishmentReason
{
    DailyRecoveryEmpty,     // balance was 0
    DailyRecoveryLow,       // balance was > 0 but < 50
    WeeklyBonusStandard,    // retired — old audit rows still reference it
    WeeklyBonusActive,      // retired — old audit rows still reference it
    AdminAdjustment,        // manual credit or debit by an admin
    DailyStreakBonus        // daily streak ladder, claimed after playing a round
}
