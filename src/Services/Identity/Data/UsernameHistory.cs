namespace Svara.Identity.Data;

public sealed class UsernameHistory
{
    public int      Id         { get; set; }
    public string   UserId     { get; set; } = null!;
    public string   Username   { get; set; } = null!;
    public DateTime ChangedAt  { get; set; }
}
