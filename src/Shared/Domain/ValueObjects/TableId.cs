namespace Svara.Shared.Domain.ValueObjects;

public readonly record struct TableId(Guid Value)
{
    public static TableId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
