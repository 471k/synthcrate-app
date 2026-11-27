using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Help.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Help;

public class LogHelpSearchHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public LogHelpSearchHandlerTests()
    {
        _user.UserId.Returns(_userId);
        _user.Role.Returns("listener");
    }

    private LogHelpSearchHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_ValidRequest_CreatesAndPersistsLog()
    {
        LogHelpSearchCommand command = new(new LogHelpSearchRequest("book appointment", 3));

        await CreateSut().Handle(command, default);

        HelpSearchLog saved = _db.HelpSearchLogs.Single();
        saved.UserId.Should().Be(_userId);
        saved.Role.Should().Be("listener");
        saved.Query.Should().Be("book appointment");
        saved.ResultCount.Should().Be(3);
    }

    [Fact]
    public async Task Handle_QueryWithMixedCaseAndWhitespace_IsTrimmedAndLowercased()
    {
        LogHelpSearchCommand command = new(new LogHelpSearchRequest("  Book APPOINTMENT  ", 1));

        await CreateSut().Handle(command, default);

        _db.HelpSearchLogs.Single().Query.Should().Be("book appointment");
    }

    [Fact]
    public async Task Handle_ZeroResultQuery_PersistsResultCountZero()
    {
        LogHelpSearchCommand command = new(new LogHelpSearchRequest("xyzzy", 0));

        await CreateSut().Handle(command, default);

        _db.HelpSearchLogs.Single().ResultCount.Should().Be(0);
    }
}
