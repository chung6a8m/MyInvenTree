using MyInvenTree.Core.Security;
using Xunit;

namespace MyInvenTree.UnitTests;

public sealed class PermissionEvaluatorTests
{
    private sealed record Actor(string? SubjectId, bool IsAuthenticated) : ICurrentActor;

    private sealed class GrantSource(params PermissionGrant[] grants) : IPermissionGrantSource
    {
        public string? RequestedSubject { get; private set; }

        public ValueTask<IReadOnlyCollection<PermissionGrant>> GetGrantsAsync(string subjectId, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            RequestedSubject = subjectId;
            return ValueTask.FromResult<IReadOnlyCollection<PermissionGrant>>(grants);
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("user-1", false)]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(" ", true)]
    public async Task InvalidActorDeniedBeforeGrantLookup(string? subject, bool authenticated)
    {
        var source = new GrantSource(new PermissionGrant("part", "view", null));
        var evaluator = new PermissionEvaluator(new Actor(subject, authenticated), source);
        Assert.False(await evaluator.IsGrantedAsync("part", "view", null, TestContext.Current.CancellationToken));
        Assert.Null(source.RequestedSubject);
    }

    [Theory]
    [InlineData("part", "view", "42", true)]
    [InlineData("part", "view", null, true)]
    [InlineData("part", "view", "43", false)]
    [InlineData("part", "change", "42", false)]
    [InlineData("stock", "view", "42", false)]
    [InlineData("Part", "view", "42", false)]
    [InlineData("part", "VIEW", "42", false)]
    [InlineData("part", "unknown", "42", false)]
    [InlineData("*", "view", "42", false)]
    [InlineData("part", "view", "*", false)]
    [InlineData("", "view", null, false)]
    public async Task OnlyExactExplicitGrantsAreAllowed(string resource, string action, string? id, bool allowed)
    {
        var source = new GrantSource(new PermissionGrant("part", "view", "42"), new PermissionGrant("part", "view", null));
        var evaluator = new PermissionEvaluator(new Actor("user-1", true), source);
        Assert.Equal(allowed, await evaluator.IsGrantedAsync(resource, action, id, TestContext.Current.CancellationToken));
        if (allowed)
            Assert.Equal("user-1", source.RequestedSubject);
    }

    [Fact]
    public async Task EmptyGrantSetDenies()
    {
        var evaluator = new PermissionEvaluator(new Actor("user-1", true), new GrantSource());
        Assert.False(await evaluator.IsGrantedAsync("part", "add", null, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CollectionGrantDoesNotAuthorizeAnObject()
    {
        var evaluator = new PermissionEvaluator(new Actor("user-1", true),
            new GrantSource(new PermissionGrant("part", "view", null)));
        Assert.False(await evaluator.IsGrantedAsync("part", "view", "42", TestContext.Current.CancellationToken));
    }
}
