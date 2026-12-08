namespace EstokDemo.Infrastructure.Auditing;

/// <summary>Denetim kaydına yazılacak işlemi yapan (istek kullanıcısı; arka plan işlerinde "system").</summary>
public interface IAuditActor
{
    AuditActorInfo Current { get; }
}

public sealed record AuditActorInfo(string Username, int? UserId, string? IpAddress)
{
    public static AuditActorInfo System { get; } = new("system", null, null);
}
