using System.Text.Json;
using FluentAssertions;
using MediatR;
using NSubstitute;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Common;

public record PlainAuditFakeCommand : IRequest<string>;

public record AuditableFakeCommand(Guid TargetId) : IRequest<string>, IAuditableCommand
{
    public string AuditAction => "Fake.Done";
    public string AuditTargetType => "Fake";
    public Guid AuditTargetId => TargetId;
}

public class AuditLogBehaviorTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _actorId = Guid.NewGuid();

    public AuditLogBehaviorTests()
    {
        _currentUser.UserId.Returns(_actorId);
        _currentUser.Role.Returns("label_manager");
    }

    private AuditLogBehavior<TRequest, string> CreateSut<TRequest>() where TRequest : notnull =>
        new(_db, _currentUser);

    [Fact]
    public async Task Handle_PlainCommand_DoesNotWriteAuditLog()
    {
        AuditLogBehavior<PlainAuditFakeCommand, string> behavior = CreateSut<PlainAuditFakeCommand>();

        string result = await behavior.Handle(
            new PlainAuditFakeCommand(), _ => Task.FromResult("ok"), CancellationToken.None);

        result.Should().Be("ok");
        _db.AuditLogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_AuditableCommand_WritesAuditLogAfterSuccess()
    {
        Guid targetId = Guid.NewGuid();
        AuditLogBehavior<AuditableFakeCommand, string> behavior = CreateSut<AuditableFakeCommand>();

        await behavior.Handle(
            new AuditableFakeCommand(targetId), _ => Task.FromResult("ok"), CancellationToken.None);

        _db.AuditLogEntries.Should().ContainSingle(e =>
            e.Action == "Fake.Done" &&
            e.TargetType == "Fake" &&
            e.TargetId == targetId &&
            e.ActorUserId == _actorId &&
            e.ActorRole == "label_manager");
    }

    [Fact]
    public async Task Handle_HandlerThrows_DoesNotWriteAuditLog()
    {
        AuditLogBehavior<AuditableFakeCommand, string> behavior = CreateSut<AuditableFakeCommand>();

        Func<Task> act = () => behavior.Handle(
            new AuditableFakeCommand(Guid.NewGuid()),
            _ => throw new InvalidOperationException("boom"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _db.AuditLogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_AuditableCommand_MetadataContainsNoPiiShapedFields()
    {
        AuditLogBehavior<AuditableFakeCommand, string> behavior = CreateSut<AuditableFakeCommand>();

        await behavior.Handle(
            new AuditableFakeCommand(Guid.NewGuid()), _ => Task.FromResult("ok"), CancellationToken.None);

        string metadata = _db.AuditLogEntries.Single().Metadata;
        using JsonDocument doc = JsonDocument.Parse(metadata);
        foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
        {
            prop.Name.Should().NotMatchRegex("(?i)email|phone|name|address|note");
        }
    }
}
