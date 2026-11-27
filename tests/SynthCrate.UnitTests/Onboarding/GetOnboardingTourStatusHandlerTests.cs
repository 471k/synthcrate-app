using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Onboarding.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Onboarding;

public class GetOnboardingTourStatusHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public GetOnboardingTourStatusHandlerTests()
    {
        _user.UserId.Returns(_userId);
        _user.Role.Returns("listener");
    }

    private GetOnboardingTourStatusHandler CreateSut() => new(_db, _user);

    [Fact]
    public async Task Handle_NoState_ReturnsNotCompleted()
    {
        OnboardingTourStatusResponse result = await CreateSut().Handle(new GetOnboardingTourStatusQuery("listener"), default);

        result.HasCompletedTour.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_CompletedState_ReturnsCompleted()
    {
        UserOnboardingState state = UserOnboardingState.Create(_userId, "listener");
        state.MarkComplete();
        _db.UserOnboardingStates.Add(state);
        await _db.SaveChangesAsync();

        OnboardingTourStatusResponse result = await CreateSut().Handle(new GetOnboardingTourStatusQuery("listener"), default);

        result.HasCompletedTour.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_RoleDoesNotMatchCurrentUserRole_ThrowsForbidden()
    {
        Func<Task> act = () => CreateSut().Handle(new GetOnboardingTourStatusQuery("label_manager"), default);

        await act.Should().ThrowAsync<ForbiddenException>();
    }
}
