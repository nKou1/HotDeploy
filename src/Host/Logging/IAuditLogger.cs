namespace Host.Logging;

public interface IAuditLogger
{
    void Write(AuditEvent ev);
}