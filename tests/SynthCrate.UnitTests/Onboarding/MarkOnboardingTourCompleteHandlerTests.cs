using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Onboarding.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Onboarding;

public class MarkOnboardingTourCompleteHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public MarkOnboardingTourCompleteHandlerTests()
    {
        _user.UserId.Returns(_userId);
        _user.Role.Returns("label_manager");
    }

    private MarkOnboardingTourCompleteHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_NoExistingState_CreatesAndMarksComplete()
    {
        await CreateSut().Handle(new MarkOnboardingTourCompleteCommand(new MarkOnboardingTourCompleteRequest("label_manager")), default);

        UserOnboardingState saved = _db.UserOnboardingStates.Single();
        saved.UserId.Should().Be(_userId);
        saved.Role.Should().Be("label_manager");
        saved.HasCompletedTour.Should().BeTrue();
        saved.CompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_ExistingIncompleteState_MarksItComplete_DoesNotCreateDuplicate()
    {
        _db.UserOnboardingStates.Add(UserOnboardingState.Create(_userId, "label_manager"));
        await _db.SaveChangesAsync();

        await CreateSut().Handle(new MarkOnboardingTourCompleteCommand(new MarkOnboardingTourCompleteRequest("label_manager")), default);

        _db.UserOnboardingStates.Should().ContainSingle();
        _db.UserOnboardingStates.Single().HasCompletedTour.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_AlreadyCompleted_IsIdempotent()
    {
        UserOnboardingState state = UserOnboardingState.Create(_userId, "label_manager");
        state.MarkComplete();
        _db.UserOnboardingStates.Add(state);
        await _db.SaveChangesAsync();
        DateTime? firstCompletedAt = state.CompletedAt;

        await CreateSut().Handle(new MarkOnboardingTourCompleteCommand(new MarkOnboardingTourCompleteRequest("label_manager")), default);

        _db.UserOnboardingStates.Should().ContainSingle();
        _db.UserOnboardingStates.Single().HasCompletedTour.Should().BeTrue();
        firstCompletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Handle_RoleDoesNotMatchCurrentUserRole_ThrowsForbidden()
    {
        Func<Task> act = () => CreateSut().Handle(
            new MarkOnboardingTourCompleteCommand(new MarkOnboardingTourCompleteRequest("admin")), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        _db.UserOnboardingStates.Should().BeEmpty();
    }
}
