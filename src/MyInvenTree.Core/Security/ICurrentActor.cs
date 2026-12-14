namespace MyInvenTree.Core.Security;

public interface ICurrentActor
{
    string? SubjectId { get; }
    bool IsAuthenticated { get; }
}
