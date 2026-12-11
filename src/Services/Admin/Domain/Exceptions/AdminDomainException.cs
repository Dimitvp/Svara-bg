namespace Svara.Admin.Domain.Exceptions;

public abstract class AdminDomainException(string message) : Exception(message);

public sealed class InvalidCredentialsException() : AdminDomainException("Невалиден имейл или парола.");

public sealed class InvalidTotpCodeException() : AdminDomainException("Невалиден TOTP код.");

public sealed class InvalidBackupCodeException() : AdminDomainException("Невалиден резервен код.");

public sealed class TotpLockedException() : AdminDomainException("Твърде много грешни опити. Опитайте отново след няколко минути.");

public sealed class InvalidPendingTokenException() : AdminDomainException("Сесията за вход е невалидна или е изтекла. Влезте отново.");

public sealed class TotpAlreadyEnabledException() : AdminDomainException("Двуфакторната автентикация вече е активирана за този акаунт.");

public sealed class DualControlRequestNotFoundException() : AdminDomainException("Заявката не е намерена.");

public sealed class InvalidBotLimitException(int capacity)
    : AdminDomainException($"Броят ботове трябва да е между 0 и {capacity}.");

public sealed class BotTableNotFoundException() : AdminDomainException("Масата не е намерена.");
